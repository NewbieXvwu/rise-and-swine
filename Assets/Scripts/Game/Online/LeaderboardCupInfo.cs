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
			if (leaderboardDialog != null && leaderboardDialog.ShowingCupAnimation)
			{
				return;
			}
			int currentLeaderboardCup = (int)CakeRaceMenu.GetCurrentLeaderboardCup();
			for (int i = 1; i <= cups.Length; i++)
			{
				EnableCup((PlayFabLeaderboard.Leaderboard)i, i == currentLeaderboardCup);
			}
		}

		private void OnDisable()
		{
			for (int i = 0; i < cups.Length; i++)
			{
				GameObject gameObject = cups[i].Find("CupIcon").gameObject;
				AnimationPlayback playback = (!gameObject) ? null : gameObject.GetComponent<AnimationPlayback>();
				if (playback)
				{
					playback.Stop();
				}
			}
		}

		public void Init(LeaderboardDialog newDialog = null)
		{
			if (initialized)
			{
				return;
			}
			if (newDialog != null)
			{
				leaderboardDialog = newDialog;
			}
			if (cups == null)
			{
				cups = new Transform[6];
				for (int i = 1; i <= 6; i++)
				{
					string name = string.Format("CupGrid/Cup{0}", i);
					cups[i - 1] = transform.Find(name);
				}
			}
			initialized = true;
		}

		private IEnumerator AnimEnableCup(PlayFabLeaderboard.Leaderboard cup, bool enable)
		{
			Init(null);
			if (cups == null)
			{
				yield break;
			}
			int cupIndex = (int)cup;
			cupIndex--;
			if (cupIndex >= 0 && cupIndex < cups.Length && cups[cupIndex] != null)
			{
				Transform currentCupGraphics = cups[cupIndex].Find("BarYou");
				Transform shine = cups[cupIndex].Find("Shine");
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
					GameObject icon = cups[cupIndex].Find("CupIcon").gameObject;
					AnimationPlayback playback = (!icon) ? null : icon.GetComponent<AnimationPlayback>();
					if (playback)
					{
						playback.Play();
					}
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
			if (cups == null)
			{
				return;
			}
			int cupIndex = cup - PlayFabLeaderboard.Leaderboard.CakeRaceCupF;
			if (cupIndex >= 0 && cupIndex < cups.Length && cups[cupIndex] != null)
			{
				Transform transform = cups[cupIndex].Find("BarYou");
				Transform shineTransform = cups[cupIndex].Find("Shine");
				if (transform)
				{
					transform.gameObject.SetActive(enable);
				}
				if (shineTransform)
				{
					shineTransform.gameObject.SetActive(enable);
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
			for (int i = 0; i <= cups.Length; i++)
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

		private Transform[] cups;

		private LeaderboardDialog leaderboardDialog;

		private bool initialized;
	}
}
