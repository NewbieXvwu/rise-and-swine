using System;
using System.Collections;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class LeaderboardCupInfo : MonoBehaviour
	{
		private void OnEnable()
		{
			Init(null);
			if (m_leaderboardDialog != null && m_leaderboardDialog.ShowingCupAnimation)
			{
				return;
			}
			int currentLeaderboardCup = (int)CakeRaceMenu.GetCurrentLeaderboardCup();
			for (int i = 1; i <= m_cups.Length; i++)
			{
				EnableCup((PlayFabLeaderboard.Leaderboard)i, i == currentLeaderboardCup);
			}
		}

		private void OnDisable()
		{
			for (int i = 0; i < m_cups.Length; i++)
			{
				GameObject gameObject = m_cups[i].Find("CupIcon").gameObject;
				AnimationPlayback playback = (!gameObject) ? null : gameObject.GetComponent<AnimationPlayback>();
				if (playback)
				{
					playback.Stop();
				}
			}
		}

		public void Init(LeaderboardDialog newDialog = null)
		{
			if (m_initialized)
			{
				return;
			}
			if (newDialog != null)
			{
				m_leaderboardDialog = newDialog;
			}
			if (m_cups == null)
			{
				m_cups = new Transform[6];
				for (int i = 1; i <= 6; i++)
				{
					string name = string.Format("CupGrid/Cup{0}", i);
					m_cups[i - 1] = transform.Find(name);
				}
			}
			m_initialized = true;
		}

		private IEnumerator AnimEnableCup(PlayFabLeaderboard.Leaderboard cup, bool enable)
		{
			Init(null);
			if (m_cups == null)
			{
				yield break;
			}
			int cupIndex = (int)cup;
			cupIndex--;
			if (cupIndex >= 0 && cupIndex < m_cups.Length && m_cups[cupIndex] != null)
			{
				Transform currentCupGraphics = m_cups[cupIndex].Find("BarYou");
				Transform shine = m_cups[cupIndex].Find("Shine");
				if (currentCupGraphics.gameObject.activeSelf == enable)
				{
					yield break;
				}
				if (!enable && shine)
				{
					shine.gameObject.SetActive(true);
					shine.transform.localScale = Vector3.one;
					yield return StartCoroutine(CoroutineRunner.DeltaAction(0.5f, false, delegate (float t)
					{
						shine.transform.localScale = Vector3.Lerp(Vector3.zero, Vector3.one, t);
					}));
					shine.gameObject.SetActive(false);
				}
				else if (enable && shine)
				{
					shine.gameObject.SetActive(true);
					shine.transform.localScale = Vector3.zero;
					yield return StartCoroutine(CoroutineRunner.DeltaAction(0.5f, false, delegate (float t)
					{
						shine.transform.localScale = Vector3.Lerp(Vector3.one, Vector3.zero, t);
					}));
					GameObject icon = m_cups[cupIndex].Find("CupIcon").gameObject;
					AnimationPlayback playback = (!icon) ? null : icon.GetComponent<AnimationPlayback>();
					if (playback)
					{
						playback.Play();
					}
				}
				else
				{
					Debug.LogError("LeaderboardCupInfo: no Shine child", this);
				}
				if (currentCupGraphics != null)
				{
					currentCupGraphics.gameObject.SetActive(enable);
				}
			}
			yield break;
		}

		private void EnableCup(PlayFabLeaderboard.Leaderboard cup, bool enable)
		{
			Init(null);
			if (m_cups == null)
			{
				return;
			}
			int cupIndex = cup - PlayFabLeaderboard.Leaderboard.CakeRaceCupF;
			if (cupIndex >= 0 && cupIndex < m_cups.Length && m_cups[cupIndex] != null)
			{
				Transform transform = m_cups[cupIndex].Find("BarYou");
				Transform shineTransform = m_cups[cupIndex].Find("Shine");
				if (transform)
				{
					transform.gameObject.SetActive(enable);
				}
				else
				{
					Debug.LogError("LeaderboardCupInfo: no BarYou child", this);
				}
				if (shineTransform)
				{
					shineTransform.gameObject.SetActive(enable);
				}
				else
				{
					Debug.LogError("LeaderboardCupInfo: no Shine child", this);
				}
			}
		}

		public void ShowCupAnimation(int cupIndex, Action callback)
		{
			StartCoroutine(PlayCupAdvanceAnimation((PlayFabLeaderboard.Leaderboard)cupIndex, callback));
		}

		private IEnumerator PlayCupAdvanceAnimation(PlayFabLeaderboard.Leaderboard newCup, Action callback)
		{
			int oldCupIndex = newCup - PlayFabLeaderboard.Leaderboard.CakeRaceCupF;
			for (int i = 0; i <= m_cups.Length; i++)
			{
				EnableCup((PlayFabLeaderboard.Leaderboard)i, false);
			}
			EnableCup((PlayFabLeaderboard.Leaderboard)oldCupIndex, true);
			yield return new WaitForSeconds(0.75f);
			yield return StartCoroutine(AnimEnableCup((PlayFabLeaderboard.Leaderboard)oldCupIndex, false));
			yield return StartCoroutine(AnimEnableCup(newCup, true));
			if (callback != null)
			{
				callback();
			}
			yield break;
		}

		private Transform[] m_cups;

		private LeaderboardDialog m_leaderboardDialog;

		private bool m_initialized;
	}
}
