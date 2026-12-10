using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Online;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class ComicPlayer : MonoBehaviour
	{
		private IEnumerator Start()
		{
			for (int stripIndex = 0; stripIndex < m_comicStrips.Count; stripIndex++)
			{
				ComicStrip comicStrip = m_comicStrips[stripIndex];
				float stripWidth = comicStrip.m_strip.GetComponent<UnmanagedSprite>().Size.x;
				m_startPos = -10f * (float)Screen.width / (float)Screen.height + 0.5f * stripWidth + 4f * (float)Screen.width / (float)Screen.height;
				m_startPos_3_2 = -15f + 0.5f * stripWidth + 6f;
				comicStrip.m_strip.transform.position = new Vector3(m_startPos, 0f, (float)stripIndex);
				float initialAlpha = 0f;
				m_comicStrips[stripIndex].m_strip.GetComponent<Renderer>().material.SetColor("_Color", new Color(1f, 1f, 1f, initialAlpha));
				FadeChildren(initialAlpha, m_comicStrips[stripIndex], false);
			}
			m_continueButton.SetActive(GameProgress.GetInt(ProgressKeys.CutscenePlayed(Singleton<GameManager>.Instance.CurrentSceneName), 0, GameProgress.Location.Local, null) == 1);
			if (ScreenPlacement.IsAspectRatioNarrowerThan(4f, 3f))
			{
				m_continueButton.transform.Translate(-2.5f, 0f, 0f);
			}
			m_layoutWidth = Screen.width;
			m_layoutHeight = Screen.height;
			m_layoutNarrow = ScreenPlacement.IsAspectRatioNarrowerThan(4f, 3f);
			m_layoutReady = true;
			StartCoroutine(UpdateStrips());
			yield return null;
			if (m_soundTrack && m_currentStrip == 0)
			{
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(m_soundTrack);
			}
			for (int previousStripIndex = 0; previousStripIndex < m_currentStrip; previousStripIndex++)
			{
				m_time += GetComicPageTime(previousStripIndex);
			}
			yield break;
		}

		private float GetComicPageTime(int index)
		{
			float stripWidth = m_comicStrips[index].m_strip.GetComponent<UnmanagedSprite>().Size.x;
			float endPosition = -0.15f * stripWidth;
			if (ScreenPlacement.IsAspectRatioNarrowerThan(4f, 3f))
			{
				endPosition -= 2.5f;
			}
			float speedFactor = (m_startPos - endPosition) / (m_startPos_3_2 - endPosition);
			float effectiveSpeed = speedFactor * m_comicStrips[index].m_speed;
			float travelTime = Mathf.Abs(m_startPos - endPosition) / effectiveSpeed;
			float fadeTime = 2f * (1f / m_comicStrips[index].m_fadingSpeed);
			return travelTime + fadeTime;
		}

		private IEnumerator UpdateStrips()
		{
			float alpha = 0f;
			while (m_currentStrip < m_comicStrips.Count)
			{
				float comicWidth = m_comicStrips[m_currentStrip].m_strip.GetComponent<UnmanagedSprite>().Size.x;
				float endPos = -0.15f * comicWidth;
				float speedFactor = (m_startPos - endPos) / (m_startPos_3_2 - endPos);
				if (ScreenPlacement.IsAspectRatioNarrowerThan(4f, 3f))
				{
					endPos -= 2.5f;
				}
				if (m_comicStrips[m_currentStrip].m_strip.transform.position.x <= endPos)
				{
					m_comicStrips[m_currentStrip].m_strip.transform.position = new Vector3(endPos, 0f);
					if (m_currentStrip < m_comicStrips.Count - 1)
					{
						while (alpha > 0f)
						{
							alpha -= Time.deltaTime * m_comicStrips[m_currentStrip].m_fadingSpeed;
							m_comicStrips[m_currentStrip].m_strip.GetComponent<Renderer>().material.SetColor("_Color", new Color(1f, 1f, 1f, alpha));
							FadeChildren(alpha, m_comicStrips[m_currentStrip], false);
							yield return new WaitForEndOfFrame();
						}
						Destroy(m_comicStrips[m_currentStrip].m_strip);
					}
					m_comicStrips[m_currentStrip] = null;
					m_currentStrip++;
				}
				else
				{
					while (alpha < 1f)
					{
						alpha += Time.deltaTime * m_comicStrips[m_currentStrip].m_fadingSpeed;
						m_comicStrips[m_currentStrip].m_strip.GetComponent<Renderer>().material.SetColor("_Color", new Color(1f, 1f, 1f, alpha));
						FadeChildren(alpha, m_comicStrips[m_currentStrip], true);
						yield return new WaitForEndOfFrame();
					}
					m_comicStrips[m_currentStrip].m_strip.transform.position -= Vector3.right * speedFactor * m_comicStrips[m_currentStrip].m_speed * Time.deltaTime;
					yield return new WaitForEndOfFrame();
				}
			}
			m_continueButton.SetActive(true);
			yield break;
		}

		private void FadeChildren(float alpha, ComicStrip currentStrip, bool activateChild)
		{
			for (int childIndex = 0; childIndex < currentStrip.m_strip.transform.childCount; childIndex++)
			{
				Transform child = currentStrip.m_strip.transform.GetChild(childIndex);
				if (activateChild)
				{
					child.gameObject.SetActive(true);
				}
				child.GetComponent<Renderer>().material.SetColor("_Color", new Color(1f, 1f, 1f, alpha));
			}
		}

		// Strip start/end positions depend on the aspect ratio. When the window is
		// resized mid-comic, move every strip to the equivalent spot of the new
		// layout (keeping the current strip's progress) instead of leaving it offset.
		private void RelayoutForScreen()
		{
			float oldAspect = (float)m_layoutWidth / (float)m_layoutHeight;
			float newAspect = (float)Screen.width / (float)Screen.height;
			bool newLayoutNarrow = ScreenPlacement.IsAspectRatioNarrowerThan(4f, 3f);
			for (int stripIndex = m_currentStrip; stripIndex < m_comicStrips.Count; stripIndex++)
			{
				ComicStrip comicStrip = m_comicStrips[stripIndex];
				if (comicStrip == null || comicStrip.m_strip == null)
				{
					continue;
				}
				float stripWidth = comicStrip.m_strip.GetComponent<UnmanagedSprite>().Size.x;
				float oldStartPosition = -10f * oldAspect + 0.5f * stripWidth + 4f * oldAspect;
				float newStartPosition = -10f * newAspect + 0.5f * stripWidth + 4f * newAspect;
				float oldEndPosition = -0.15f * stripWidth - ((!m_layoutNarrow) ? 0f : 2.5f);
				float newEndPosition = -0.15f * stripWidth - ((!newLayoutNarrow) ? 0f : 2.5f);
				Vector3 stripPosition = comicStrip.m_strip.transform.position;
				if (stripIndex > m_currentStrip || Mathf.Abs(oldStartPosition - oldEndPosition) < 0.0001f)
				{
					stripPosition.x = newStartPosition;
				}
				else
				{
					float stripProgress = Mathf.Clamp01((oldStartPosition - stripPosition.x) / (oldStartPosition - oldEndPosition));
					stripPosition.x = newStartPosition - stripProgress * (newStartPosition - newEndPosition);
				}
				comicStrip.m_strip.transform.position = stripPosition;
			}
			if (m_comicStrips.Count > 0)
			{
				ComicStrip lastStrip = m_comicStrips[m_comicStrips.Count - 1];
				if (lastStrip != null && lastStrip.m_strip != null)
				{
					float lastStripWidth = lastStrip.m_strip.GetComponent<UnmanagedSprite>().Size.x;
					m_startPos = -10f * newAspect + 0.5f * lastStripWidth + 4f * newAspect;
				}
			}
			if (newLayoutNarrow != m_layoutNarrow && m_continueButton != null)
			{
				m_continueButton.transform.Translate((!newLayoutNarrow) ? 2.5f : -2.5f, 0f, 0f);
			}
			m_layoutWidth = Screen.width;
			m_layoutHeight = Screen.height;
			m_layoutNarrow = newLayoutNarrow;
		}

		private void Update()
		{
			if (m_layoutReady && (m_layoutWidth != Screen.width || m_layoutHeight != Screen.height) && Screen.height > 0)
			{
				RelayoutForScreen();
			}
			if (GuiManager.GetPointer().up)
			{
				m_continueButton.SetActive(true);
			}
			UpdateSounds();
			m_time += Time.deltaTime;
		}

		private void UpdateSounds()
		{
			if (m_soundIndex < m_soundEffects.Count)
			{
				SoundEffect soundEffect = m_soundEffects[m_soundIndex];
				if (m_time >= soundEffect.time)
				{
					if (soundEffect.source == null)
					{
					}
					else
					{
						AudioSource audioSource = Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(soundEffect.source);
						if (audioSource)
						{
							audioSource.volume = soundEffect.volume;
						}
					}
					m_soundIndex++;
				}
			}
		}

		public void Continue()
		{
			switch (m_cutsceneType)
			{
				case ComicPlayer.Type.EpisodeStart:
					if (GameProgress.GetInt(ProgressKeys.CutscenePlayed(Singleton<GameManager>.Instance.CurrentSceneName), 0, GameProgress.Location.Local, null) == 1)
					{
						Singleton<GameManager>.Instance.LoadLevelSelection(Singleton<GameManager>.Instance.CurrentEpisode, false);
					}
					else
					{
						Singleton<GameManager>.Instance.LoadLevel(0);
					}
					break;
				case ComicPlayer.Type.EpisodeEnd:
					Singleton<GameManager>.Instance.LoadEpisodeSelection(false);
					break;
				case ComicPlayer.Type.EpisodeOneTime:
					Singleton<GameManager>.Instance.LoadLevel(Singleton<GameManager>.Instance.CurrentLevel);
					break;
				case ComicPlayer.Type.EpisodeContinue:
					if (Singleton<GameManager>.Instance.IsCutsceneStartedFromLevelSelection || (Singleton<BuildCustomizationLoader>.Instance.IsChina && GameProgress.GetInt(ProgressKeys.Scenario31Stars, 0, GameProgress.Location.Local, null) != 3))
					{
						Singleton<GameManager>.Instance.LoadLevelSelection(Singleton<GameManager>.Instance.CurrentEpisode, false);
					}
					else if (LevelInfo.ValidLevelIndex(Singleton<GameManager>.Instance.CurrentEpisodeIndex, Singleton<GameManager>.Instance.NextLevel()))
					{
						Singleton<GameManager>.Instance.LoadNextLevelAfterCutScene();
					}
					else
					{
						Singleton<GameManager>.Instance.LoadLevelSelection(Singleton<GameManager>.Instance.CurrentEpisode, false);
					}
					break;
				case ComicPlayer.Type.DailyChallenge:
					Singleton<GameManager>.Instance.LoadEpisodeSelection(false);
					break;
				case ComicPlayer.Type.CakeRace:
					Singleton<GameManager>.Instance.LoadCakeRaceMenu(false);
					break;
			}
			GameProgress.SetInt(ProgressKeys.CutscenePlayed(Singleton<GameManager>.Instance.CurrentSceneName), 1, GameProgress.Location.Local);
		}

		public void CrossPromoLink()
		{
			Singleton<URLManager>.Instance.OpenURL(URLManager.LinkType.MajorLazerMusic);
		}

		public void ShowConfirmationPopup()
		{
			if (Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				return;
			}
			m_crossPromoConfirmationPopup.SetActive(true);
			SendStandardFlurryEvent("Music Promo dialog opened", "Music Promo Dialog Opened");
		}

		public void DismissConfirmationPopup()
		{
			m_crossPromoConfirmationPopup.SetActive(false);
			SendStandardFlurryEvent("Music Promo dialog closed", "Music Promo Dialog Closed");
		}

		public void SendStandardFlurryEvent(string eventName, string id)
		{
		}

		public AudioSource m_soundTrack;

		public GameObject m_continueButton;

		private float m_startPos_3_2;

		private float m_startPos;

		private int m_soundIndex;

		private float m_time;

		public int m_ContinueToLevelIndex;

		public bool m_muteDefaultMusic;

		public List<ComicStrip> m_comicStrips = new List<ComicStrip>();

		[SerializeField]
		private Type m_cutsceneType;

		[SerializeField]
		private List<SoundEffect> m_soundEffects = new List<SoundEffect>();

		private int m_currentStrip;

		private bool m_layoutReady;

		private int m_layoutWidth;

		private int m_layoutHeight;

		private bool m_layoutNarrow;

		public GameObject m_crossPromoConfirmationPopup;

		public enum Type
		{
			EpisodeStart,
			EpisodeEnd,
			EpisodeOneTime,
			EpisodeContinue,
			DailyChallenge,
			CakeRace
		}

		[Serializable]
		public class ComicStrip
		{
			public GameObject m_strip;

			public float m_speed = 2f;

			public float m_fadingSpeed = 1f;
		}

		[Serializable]
		public class SoundEffect
		{
			public float time;

			public AudioSource source;

			public float volume = 1f;
		}
	}
}
