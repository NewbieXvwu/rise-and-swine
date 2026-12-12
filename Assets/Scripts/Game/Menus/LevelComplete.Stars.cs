using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using RiseAndSwine.Modding;
using UnityEngine;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using GridLayout = RiseAndSwine.Ui.GridLayout;

namespace RiseAndSwine.Menus
{
	public partial class LevelComplete
	{
		private void AddExperienceParticles(GameObject target, int count, float delay)
		{
			if (!target && !Singleton<PlayerProgress>.IsInstantiated() && !PlayerProgressBar.Instance)
			{
				return;
			}
			PlayerProgressBar.Instance.AddParticles(target, count, delay, 0f, null);
		}

		private IEnumerator ShowLonelyPig(float delay, int stars, bool bPlayRewardAnim = true)
		{
			yield return new WaitForSeconds(delay);
			Transform lonePig = transform.Find("Rewards/Pig/LonePig");
			Transform lp = transform.Find("Rewards/Pig/LonePig/LonePig1Star");
			Transform lp2 = transform.Find("Rewards/Pig/LonePig/LonePig2Star");
			Transform lp3 = transform.Find("Rewards/Pig/LonePig/LonePig3Star");
			ParticleSystem[] ps = transform.Find("Rewards/Pig/LonelyPigParticles").GetComponentsInChildren<ParticleSystem>();
			lonePig.GetComponent<Renderer>().enabled = true;
			lp.GetComponent<Renderer>().enabled = (stars == 1);
			lp2.GetComponent<Renderer>().enabled = (stars == 2);
			lp3.GetComponent<Renderer>().enabled = (stars == 3);
			if (bPlayRewardAnim)
			{
				Play(transform.Find("Rewards"), "RewardAnimation");
				yield return new WaitForSeconds(0.65f);
			}
			if (stars >= 2)
			{
				foreach (ParticleSystem particleSystem in ps)
				{
					particleSystem.Play();
				}
			}
			yield return new WaitForSeconds(0.1f);
			if (stars == 1)
			{
				Play(lp, "LevelCompleteLonePig1Star");
			}
			else if (stars == 2)
			{
				Play(lp2, "LevelCompleteLonePig1Star");
			}
			else
			{
				Play(lonePig, "PigLevelCompleteAnimation");
				Play(lp3, "LevelCompleteLonePig1Star");
				yield return new WaitForSeconds(0.73f);
				for (; ; )
				{
					foreach (ParticleSystem particleSystem2 in ps)
					{
						particleSystem2.Play();
					}
					yield return new WaitForSeconds(0.7f);
				}
			}
			yield break;
		}

		private void ShowDessertButton()
		{
			Transform transform = base.transform.FindChildRecursively("KingPigFeedButton");
			transform.gameObject.SetActive(WPFMonoBehaviour.levelManager.CollectedDessertsCount > 0);
			Transform transform2 = transform.Find("DessertReward");
			string text = "+" + WPFMonoBehaviour.levelManager.CollectedDessertsCount.ToString();
			transform2.Find("Icon/Text").GetComponent<TextMeshPro>().text = text;
			transform2.Find("Icon/Shadow").GetComponent<TextMeshPro>().text = text;
		}

		private IEnumerator ShowStarPanel(float delay)
		{
			yield return new WaitForSeconds(delay);
			float t = 0f;
			while (t < 1f)
			{
				t = Mathf.Min(t + Time.deltaTime / 0.3f, 1f);
				m_starPanel.transform.position = Vector3.Slerp(m_starPanelHidePosition, m_starPanelPosition, t);
				yield return 0;
			}
			yield break;
		}

		private IEnumerator ShowBackground(float delay1, float delay2)
		{
			yield return new WaitForSeconds(delay1);
			if (!WPFMonoBehaviour.levelManager || WPFMonoBehaviour.levelManager.IsRaceLevel)
			{
				m_backgroundPosition.y = m_backgroundPosition.y - 1.6f;
			}
			float t = 0f;
			while (t < 1f)
			{
				t = Mathf.Min(t + Time.deltaTime / 0.3f, 1f);
				m_background.transform.position = Vector3.Slerp(m_backgroundHidePosition, m_backgroundPosition, t);
				yield return 0;
			}
			if (!WPFMonoBehaviour.levelManager || WPFMonoBehaviour.levelManager.IsRaceLevel)
			{
				m_backgroundPosition.y = m_backgroundPosition.y + 1.6f;
			}
			yield return new WaitForSeconds(delay2);
			m_backgroundHidePosition = m_backgroundPosition;
			m_backgroundPosition.y = m_backgroundPosition.y - 12.5f;
			t = 0f;
			while (t < 1f)
			{
				t = Mathf.Min(t + Time.deltaTime / 0.3f, 1f);
				m_background.transform.position = Vector3.Slerp(m_backgroundHidePosition, m_backgroundPosition, t);
				yield return 0;
			}
			yield break;
		}

		private IEnumerator ShowControls(float delay)
		{
			SetNextLevelButtons();
			yield return new WaitForSeconds(delay);
			float t = 0f;
			while (t < 1f)
			{
				t = Mathf.Min(t + Time.deltaTime / 0.25f, 1f);
				m_controlsPanel.transform.position = Vector3.Slerp(m_controlsHidePosition, m_controlsPosition, t);
				yield return 0;
			}
			if (!m_hasDoubleRewards)
			{
				UpdateScreenPlacements(doubleRewardAnimation.transform.parent.gameObject);
				doubleRewardButton.gameObject.SetActive(true);
				doubleRewardButton.Show();
			}
			m_objectiveOne.GetComponent<Collider>().enabled = true;
			m_objectiveTwo.GetComponent<Collider>().enabled = true;
			m_objectiveThree.GetComponent<Collider>().enabled = true;
			if (SnoutButton.Instance != null)
			{
				SnoutButton.Instance.EnableButton(true);
			}
			yield break;
		}

		private void UpdateScreenPlacements(GameObject target)
		{
			ScreenPlacement[] componentsInChildren = target.GetComponentsInChildren<ScreenPlacement>();
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].gameObject.SetActive(false);
				componentsInChildren[i].gameObject.SetActive(true);
			}
		}

		private IEnumerator ShowEpisodeThreeStarred(float delay)
		{
			yield return new WaitForSeconds(delay);
			string episode = Singleton<GameManager>.Instance.CurrentEpisode;
			int episodeIndex = Singleton<GameManager>.Instance.CurrentEpisodeIndex;
			if (episode != string.Empty && Singleton<GameManager>.Instance.CurrentEpisodeThreeStarred() && !GameProgress.IsEpisodeThreeStarred(episode))
			{
				GameProgress.SetEpisodeThreeStarred(episode, true);
				Play(m_episodeThreeStarStamp);
				GameObject gameObject = (!(episode == "RaceLevelSelection")) ? Instantiate<GameObject>(episodeTitles[episodeIndex]) : Instantiate<GameObject>(roadHogsTitle);
				gameObject.transform.parent = m_episodeThreeStarStamp.transform;
				gameObject.transform.localPosition = new Vector3(0f, 0.345f, 0f);
				gameObject.transform.rotation = Quaternion.identity;
			}
			yield break;
		}

		private IEnumerator PlayStarEffects(ObjectiveSlot objective, GameObject star, Challenge challenge, float delay, AudioSource starAudio, string anim)
		{
			yield return new WaitForSeconds(delay);
			StartCoroutine(PlayStarEffects(objective, star, 0.25f, starAudio, anim));
			yield break;
		}

		private IEnumerator ShakeCamera(float power)
		{
			GameObject go = GameObject.Find("CameraSystem");
			bShakeCamera = true;
			Vector3 originalPos = go.transform.position;
			while (bShakeCamera)
			{
				Vector2 newPosition = UnityEngine.Random.insideUnitCircle * power;
				Vector3 pos = go.transform.position;
				go.transform.position = new Vector3(pos.x + newPosition.x * Time.deltaTime, pos.y + newPosition.y * Time.deltaTime, pos.z);
				yield return new WaitForEndOfFrame();
			}
			go.transform.position = originalPos;
			yield break;
		}

		private IEnumerator PlayStarEffects(ObjectiveSlot objective, GameObject star, float delay, AudioSource starAudio, string anim)
		{
			yield return new WaitForSeconds(delay);
			star.SetActive(true);
			Play(star, anim);
			yield return new WaitForSeconds(0.5f);
			Singleton<AudioManager>.Instance.Play2dEffect(starAudio);
			StartCoroutine(ShakeCamera(16f));
			foreach (ParticleSystem particleSystem in star.GetComponentsInChildren<ParticleSystem>())
			{
				particleSystem.Play();
			}
			yield return new WaitForSeconds(0.1f);
			objective.SetSucceeded();
			yield return new WaitForSeconds(0.2f);
			bShakeCamera = false;
			yield break;
		}

		private IEnumerator PlayOldStarEffects(ObjectiveSlot objective, GameObject star, float delay, bool completedInThisRun, AudioSource starAudio, string anim)
		{
			if (completedInThisRun)
			{
				yield return new WaitForSeconds(delay);
				star.SetActive(true);
				Play(star, anim);
				yield return new WaitForSeconds(0.5f);
				if (starAudio)
				{
					Singleton<AudioManager>.Instance.Play2dEffect(starAudio);
				}
				StartCoroutine(ShakeCamera(16f));
				foreach (ParticleSystem particleSystem in star.GetComponentsInChildren<ParticleSystem>())
				{
					particleSystem.Play();
				}
				yield return new WaitForSeconds(0.1f);
				objective.SetSucceeded();
				yield return new WaitForSeconds(0.2f);
				bShakeCamera = false;
			}
			else
			{
				star.SetActive(true);
			}
			yield break;
		}

		private IEnumerator StartMusic(float delay, AudioSource music)
		{
			yield return new WaitForSeconds(delay);
			WPFMonoBehaviour.levelManager.StopAmbient();
			m_music = Singleton<AudioManager>.Instance.SpawnLoopingEffect(music, transform);
			yield break;
		}

		private static void Play(GameObject target, string clip)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				playback.Play(clip);
				return;
			}
			Debug.LogError($"LevelComplete cannot play '{clip}': {PathOf(target)} has no AnimationPlayback.", target);
		}

		private static void Play(Transform target, string clip)
		{
			Play(target ? target.gameObject : null, clip);
		}

		private static void Play(GameObject target)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				playback.Play();
				return;
			}
			Debug.LogError($"LevelComplete cannot play the default clip: {PathOf(target)} has no AnimationPlayback.", target);
		}



		private static string PathOf(GameObject target)
		{
			if (!target)
			{
				return "<missing>";
			}
			string path = target.name;
			for (Transform parent = target.transform.parent; parent; parent = parent.parent)
			{
				path = parent.name + "/" + path;
			}
			return path;
		}

		private static void Play(Transform target)
		{
			Play(target ? target.gameObject : null);
		}

		private static void PlayLoop(GameObject target, string clip)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				playback.WrapMode = PlaybackWrapMode.Loop;
				playback.Play(clip);
				return;
			}
			Debug.LogError($"LevelComplete cannot loop '{clip}': {PathOf(target)} has no AnimationPlayback.", target);
		}

		private static void PlayLoop(Transform target, string clip)
		{
			PlayLoop(target ? target.gameObject : null, clip);
		}
	}
}
