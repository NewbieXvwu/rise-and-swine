using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Store;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SandboxSelector : MonoBehaviour
	{
		/// <summary>
		/// The scene name FindLevelFile returns for an identifier without a
		/// sandbox, after logging the miss; save keys are built from it.
		/// </summary>
		public const string UndefinedLevelFile = "UndefinedSandboxFile";

		public IReadOnlyList<LevelDefinition> Levels
		{
			get
			{
				return LevelRegistry.LevelsOf(LevelRegistry.Sandbox);
			}
		}

		public LevelDefinition FindLevel(string identifier)
		{
			return LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Sandbox, identifier);
		}

		public string FindLevelFile(string identifier)
		{
			LevelDefinition level = LevelRegistry.FindByIdentifier(LevelRegistry.Sandbox, identifier);
			if (level != null)
			{
				return level.SceneName();
			}
			// The original returns a placeholder scene name; callers build save
			// keys and level loads from it, so it stays, but the miss is logged.
			Debug.LogError($"SandboxSelector has no sandbox level with the identifier '{identifier}'.", this);
			return UndefinedLevelFile;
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

		// Read by nothing: the sandboxes come from LevelRegistry. It goes with
		// the episode prefabs, once the scenes no longer name it.
		public SandboxLevels m_sandboxLevels;
	}
}
