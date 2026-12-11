using System;
using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Online
{
	// Read-only leaderboard access. The score upload paths were removed when the
	// online features became strictly read-only.
	public class PlayFabLeaderboard : MonoBehaviour
	{
		private const int DefaultMaxEntries = 50;

		public static Leaderboard LowestCup()
		{
			return Leaderboard.CakeRaceCupF;
		}

		public static Leaderboard HighestCup()
		{
			return Leaderboard.CakeRaceCupA;
		}

		public void GetScore(Leaderboard board, Action<PlayFabRest.PlayerStatisticsResult> cb, Action<string> errorCb)
		{
			StartCoroutine(Singleton<PlayFabManager>.Instance.Rest.GetPlayerStatistics(new List<string>
			{
				board.ToString()
			}, cb, errorCb));
		}

		public void GetLeaderboard(Leaderboard board, Action<PlayFabRest.LeaderboardResult> cb, Action<string> errorCb, bool previousSeason = false, int startPosition = 0, int maxCount = DefaultMaxEntries)
		{
			StartCoroutine(Singleton<PlayFabManager>.Instance.Rest.GetLeaderboard(GetBoardName(board, previousSeason), startPosition, maxCount, cb, errorCb));
		}

		public void GetLeaderboardAroundPlayer(Leaderboard board, Action<PlayFabRest.LeaderboardResult> cb, Action<string> errorCb, bool previousSeason = false, int maxCount = 1)
		{
			StartCoroutine(Singleton<PlayFabManager>.Instance.Rest.GetLeaderboardAroundPlayer(GetBoardName(board, previousSeason), maxCount, cb, errorCb));
		}

		private static string GetBoardName(Leaderboard board, bool previousSeason = false)
		{
			if ((!previousSeason && CakeRaceMenu.CurrentCakeRaceWeek() % 2 != 0) || (previousSeason && CakeRaceMenu.CurrentCakeRaceWeek() % 2 == 0))
			{
				switch (board)
				{
					case Leaderboard.CakeRaceCupF:
					case Leaderboard.CakeRaceCupE:
					case Leaderboard.CakeRaceCupD:
					case Leaderboard.CakeRaceCupC:
					case Leaderboard.CakeRaceCupB:
					case Leaderboard.CakeRaceCupA:
						return string.Format("{0}2", board.ToString());
				}
			}
			return board.ToString();
		}

		public enum Leaderboard
		{
			CakeRaceWins,
			CakeRaceCupF,
			CakeRaceCupE,
			CakeRaceCupD,
			CakeRaceCupC,
			CakeRaceCupB,
			CakeRaceCupA
		}
	}
}
