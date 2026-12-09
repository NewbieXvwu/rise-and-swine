using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class RaceLevelSelector : WPFMonoBehaviour
	{
		public IReadOnlyList<LevelDefinition> Levels
		{
			get
			{
				return LevelRegistry.LevelsOf(LevelRegistry.Race);
			}
		}

		public string FindLevelFile(string identifier)
		{
			LevelDefinition level = LevelRegistry.FindByIdentifier(LevelRegistry.Race, identifier);
			if (level != null)
			{
				return level.SceneName();
			}
			// The original returns a placeholder scene name; RaceLevelButton
			// builds a save key from it, so it stays, but the miss is logged.
			Debug.LogError($"RaceLevelSelector has no race level with the identifier '{identifier}'.", this);
			return "UndefinedRaceLevelFile";
		}

		private void OnEnable()
		{
			KeyListener.keyPressed += HandleKeyListenerkeyPressed;
		}

		private void OnDisable()
		{
			KeyListener.keyPressed -= HandleKeyListenerkeyPressed;
		}

		private void Awake()
		{
			if (GameTime.IsPaused())
			{
				GameTime.Pause(false);
			}
		}

		private void Start()
		{
			Singleton<GameManager>.Instance.OpenRaceEpisode(this);
		}

		public void LoadRaceLevel(string identifier)
		{
			Singleton<GameManager>.Instance.LoadRaceLevel(identifier);
		}

		public void GoToEpisodeSelection()
		{
			Singleton<GameManager>.Instance.LoadEpisodeSelection(false);
		}

		public void OpenLeaderboard()
		{
			// Race leaderboards used Apple Game Center. The race menu still names
			// this method, so keep it as a no-op.
		}

		private void HandleKeyListenerkeyPressed(KeyCode obj)
		{
			if (obj == KeyCode.Escape)
			{
				GoToEpisodeSelection();
			}
		}

		// Read by nothing: the race levels come from LevelRegistry. It goes
		// with the episode prefabs, once the scene no longer names it.
		public RaceLevels m_raceLevels;

	}
}
