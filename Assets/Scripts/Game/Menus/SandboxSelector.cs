using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Store;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SandboxSelector : MonoBehaviour
	{
		public List<SandboxLevels.LevelData> Levels
		{
			get
			{
				return m_sandboxLevels.Levels;
			}
		}

		public SandboxLevels.LevelData FindLevel(string identifier)
		{
			return m_sandboxLevels.GetRequiredLevelData(identifier);
		}

		public string FindLevelFile(string identifier)
		{
			SandboxLevels.LevelData levelData = m_sandboxLevels.GetLevelData(identifier);
			if (levelData != null)
			{
				return levelData.SceneName;
			}
			return "UndefinedSandboxFile";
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
			Singleton<GameManager>.Instance.OpenSandboxEpisode(this);
		}

		public void LoadSandboxLevel(string identifier)
		{
			Singleton<GameManager>.Instance.LoadSandboxLevel(identifier, 0);
		}

		public void GoToEpisodeSelection()
		{
			Singleton<GameManager>.Instance.LoadEpisodeSelection(false);
		}

		public void OpenIAPPopup()
		{
			CompactEpisodeSelector episodeSelector = CompactEpisodeSelector.Instance;
			Action onClose = null;
			if (episodeSelector != null)
			{
				episodeSelector.gameObject.SetActive(false);
				onClose = delegate ()
				{
					episodeSelector.gameObject.SetActive(true);
				};
			}
			Singleton<ShopManager>.Instance.OpenShopPage(onClose, "FieldOfDreams");
		}

		public static string SANDBOX_BUNDLE = "Episode_Sandbox_Levels";

		public static string SANDBOX_BUNDLE_2 = "Episode_Sandbox_Levels_2";

		public SandboxLevels m_sandboxLevels;
	}
}
