using System;
using TMPro;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using UnityEngine;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Localization;
using RiseAndSwine.Online;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;

namespace RiseAndSwine.CakeRace
{
	public partial class CakeRaceMenu
	{
		// A new calendar day starts after this many hours.
		private const double HoursBetweenDays = 12.0;

		public void StartRace()
		{
			if (CakeRaceMenu.WinCount < 0 || !HasWeeklyData())
			{
				SetInfoLabel("Error getting cake race data");
				UpdateWeeklyTracks();
				return;
			}
			CakeRaceMenu.FindNewPlayer = false;
			CakeRaceMenu.UseDefaultReplay = false;
			useLocalOpponent = false;
			DateTime serverTime = Singleton<TimeManager>.Instance.ServerTime;
			DateTime firstPlayedDay = serverTime;
			if (!GameProgress.HasKey(ProgressKeys.CakeRaceFirstDay, GameProgress.Location.Local, null))
			{
				GameProgress.SetString(ProgressKeys.CakeRaceFirstDay, firstPlayedDay.ToShortDateString(), GameProgress.Location.Local);
			}
			else
			{
				firstPlayedDay = DateTime.Parse(GameProgress.GetString(ProgressKeys.CakeRaceFirstDay, string.Empty, GameProgress.Location.Local, null));
			}
			TimeSpan daysSinceFirstPlay = serverTime.Subtract(firstPlayedDay);
			DateTime lastPlayedDay = serverTime;
			if (GameProgress.HasKey(ProgressKeys.CakeRaceLastPlayed, GameProgress.Location.Local, null))
			{
				lastPlayedDay = DateTime.Parse(GameProgress.GetString(ProgressKeys.CakeRaceLastPlayed, DateTime.MinValue.ToShortDateString(), GameProgress.Location.Local, null));
			}
			GameProgress.SetString(ProgressKeys.CakeRaceLastPlayed, serverTime.ToShortDateString(), GameProgress.Location.Local);
			int daysPlayed = GameProgress.GetInt(ProgressKeys.CakeRaceDaysPlayed, 1, GameProgress.Location.Local, null);
			if (serverTime.Subtract(lastPlayedDay).TotalHours > HoursBetweenDays)
			{
				GameProgress.SetInt(ProgressKeys.CakeRaceDaysPlayed, ++daysPlayed, GameProgress.Location.Local);
			}
			GenerateNewWeeklyTrackIndex();
			if (CakeRaceMenu.IsTutorial)
			{
				CakeRaceMenu.UseDefaultReplay = true;
				OnReplayFetched(null);
			}
			else
			{
				FindOpponent();
			}
		}

		private void FindOpponent()
		{
			if (HasWeeklyData())
			{
				Singleton<GuiManager>.Instance.enabled = false;
				SetInfoLabel("Searching for opponent");
				useLocalOpponent = OfflineCakeRace.Active;
				if (useLocalOpponent)
				{
					OnReplayFetched(null);
					return;
				}
				Singleton<PlayFabManager>.Instance.MatchMaking.FindOpponentReplay(GetWeeklyTrackIndex(), Singleton<PlayerProgress>.Instance.Level, GetSeasonHandicap(), new Action<string>(OnOpponentReplayFetched));
			}
			else
			{
				SetInfoLabel("Error fetching tracks");
				UpdateWeeklyTracks();
			}
		}

		private void OnOpponentReplayFetched(string replayJson)
		{
			if (string.IsNullOrEmpty(replayJson))
			{
				// fetchOpponentReplay failed or returned nothing. Keep the race
				// playable by building the opponent from the local baseline.
				useLocalOpponent = true;
			}
			OnReplayFetched(replayJson);
		}

		private int GetSeasonHandicap()
		{
			string currentSeasonID = CakeRaceMode.GetCurrentSeasonID();
			int wins = GameProgress.GetInt(ProgressKeys.CakeRaceSeasonWins(currentSeasonID), 0, GameProgress.Location.Local, null);
			int losses = GameProgress.GetInt(ProgressKeys.CakeRaceSeasonLosses(currentSeasonID), 0, GameProgress.Location.Local, null);
			return wins - losses;
		}

		private void OnReplayFetched(string replayJson)
		{
			if (!CanHandleServerResponse())
			{
				return;
			}
			if (CakeRaceMenu.UseDefaultReplay || string.IsNullOrEmpty(replayJson))
			{
				if (useLocalOpponent)
				{
					LoadOfflineReplay();
				}
				else
				{
					LoadDefaultReplay();
				}
			}
			else
			{
				UnityEngine.Debug.LogWarning("[OnReplayFetched]\n" + replayJson);
				Singleton<GuiManager>.Instance.enabled = true;
				CakeRaceReplay replay = new CakeRaceReplay(replayJson);
				if (replay.IsValid)
				{
					if (CakeRaceMenu.IsWeeklyTrack(currentWeeklyTrackIndex, replay.UniqueIdentifier, false))
					{
						CakeRaceInfo? cakeRaceInfo;
						if (WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(replay.UniqueIdentifier, out cakeRaceInfo))
						{
							CakeRaceMode.OpponentReplay = replay;
							SetInfoLabel("Opponent found");
							LoadCakeRaceLevel(cakeRaceInfo.Value);
						}
						else
						{
							SetInfoLabel("Opponent replay has unknown level");
							LoadDefaultReplay();
						}
					}
					else
					{
						SetInfoLabel("Opponent replay not from this week");
						LoadDefaultReplay();
					}
				}
				else
				{
					SetInfoLabel("Opponent replay is invalid");
					LoadDefaultReplay();
				}
			}
		}

		private void LoadOfflineReplay()
		{
			useLocalOpponent = false;
			CakeRaceMenu.UseDefaultReplay = false;
			bool handedOff = false;
			try
			{
				string[] tracks = CakeRaceMenu.WeeklyTrackIdentifiers;
				int trackIndex = GetWeeklyTrackIndex();
				if (tracks == null || trackIndex < 0 || trackIndex >= tracks.Length)
				{
					SetInfoLabel("Error fetching tracks");
					return;
				}
				CakeRaceInfo? info;
				if (!WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(tracks[trackIndex], out info))
				{
					SetInfoLabel("Error 404 for track " + tracks[trackIndex]);
					return;
				}
				CakeRaceReplay replay = OfflineCakeRace.CreateReplay(info.Value, Singleton<PlayerProgress>.Instance.Level, GetSeasonHandicap());
				if (replay == null)
				{
					SetInfoLabel("Error generating offline opponent");
					// Restore input before handing off; a successful level load
					// turns the GUI off again for the race.
					Singleton<GuiManager>.Instance.enabled = true;
					handedOff = true;
					LoadDefaultReplay();
					return;
				}
				Singleton<GuiManager>.Instance.enabled = true;
				CakeRaceMode.OpponentReplay = replay;
				ShowNotice(OnlineNotice.OfflineLocaleKey);
				SetInfoLabel("Offline opponent found");
				handedOff = true;
				LoadCakeRaceLevel(info.Value);
			}
			finally
			{
				if (!handedOff)
				{
					// FindOpponent disabled all input; every error return has to
					// re-enable it or the menu freezes.
					Singleton<GuiManager>.Instance.enabled = true;
				}
			}
		}

		private void LoadDefaultReplay()
		{
			useLocalOpponent = false;
			CakeRaceMenu.UseDefaultReplay = false;
			CakeRaceInfo? cakeRaceInfo;
			if (WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(CakeRaceMenu.WeeklyTrackIdentifiers[GetWeeklyTrackIndex()], out cakeRaceInfo))
			{
				CakeRaceMode.OpponentReplay = new CakeRaceReplay(cakeRaceInfo.Value.Replay);
				CakeRaceMode.OpponentReplay.SetPlayerLevel(Singleton<PlayerProgress>.Instance.Level);
				CakeRaceMode.OpponentReplay.SetPlayerName("Hogster");
				UnityEngine.Debug.LogWarning("[OnReplayFetched] DefaultOpponent\n" + cakeRaceInfo.Value.Replay);
				SetInfoLabel("Default Opponent found");
				LoadCakeRaceLevel(cakeRaceInfo.Value);
			}
			else
			{
				SetInfoLabel("Error 404 for track " + CakeRaceMenu.WeeklyTrackIdentifiers[GetWeeklyTrackIndex()]);
			}
		}

		private void LoadCakeRaceLevel(CakeRaceInfo info)
		{
			CakeRaceMode.CurrentCakeRaceInfo = info;
			if (!string.IsNullOrEmpty(info.Identifier))
			{
				if (info.Identifier.StartsWith("S"))
				{
					LevelManager.GameModeIndex = 1;
					Singleton<GameManager>.Instance.LoadSandboxLevel(info.Identifier, 0);
					Singleton<GuiManager>.Instance.enabled = false;
				}
				else if (info.Identifier.StartsWith("R"))
				{
					LevelManager.GameModeIndex = 1;
					Singleton<GameManager>.Instance.LoadRaceLevel(info.Identifier);
					Singleton<GuiManager>.Instance.enabled = false;
				}
				else
				{
					SetInfoLabel("Replay not supported");
				}
			}
			else
			{
				SetInfoLabel("Level type not supported");
			}
		}
	}
}
