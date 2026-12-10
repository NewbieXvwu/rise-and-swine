using System;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Saves
{
	/// <summary>Shows its locked or unlocked container depending on whether the player has reached the level the game configuration's level_requirements table gives for its key.</summary>
	public class PlayerLevelRequirement : MonoBehaviour
	{
		public bool IsLocked
		{
			get
			{
				return isLocked;
			}
		}

		public int RequiredLevel
		{
			get
			{
				return levelRequirement;
			}
		}

		public static int GetRequiredLevel(string requirementKey)
		{
			int result = -1;
			if (Singleton<GameConfigurationManager>.Instance.HasValue("level_requirements", requirementKey))
			{
				result = Singleton<GameConfigurationManager>.Instance.GetValue<int>("level_requirements", requirementKey);
			}
			return result;
		}

		public string GetConfigKey()
		{
			return levelRequirementKey;
		}

		private void OnEnable()
		{
			int requiredLevel = PlayerLevelRequirement.GetRequiredLevel(levelRequirementKey);
			if (requiredLevel >= 0)
			{
				levelRequirement = requiredLevel;
			}
			Lock(levelRequirement > Singleton<PlayerProgress>.Instance.Level);
			EventManager.Connect(this, new EventManager.OnEvent<PlayerProgressEvent>(OnPlayerProgressEvent));
		}

		private void OnDisable()
		{
			EventManager.Disconnect(new EventManager.OnEvent<PlayerProgressEvent>(OnPlayerProgressEvent));
		}

		private void OnPlayerProgressEvent(PlayerProgressEvent data)
		{
			Lock(levelRequirement > Singleton<PlayerProgress>.Instance.Level);
		}

		private void Lock(bool doLock)
		{
			isLocked = doLock;
			if (lockedContainer)
			{
				lockedContainer.SetActive(doLock);
			}
			if (unlockedContainer)
			{
				unlockedContainer.SetActive(!doLock);
			}
			if (doLock)
			{
				TextMeshHelper.UpdateTextMeshes(levelLabel, levelRequirement.ToString(), false);
			}
			if (OnUnlock != null)
			{
				OnUnlock(!doLock);
			}
		}

		public Action<bool> OnUnlock;

		[SerializeField]
		private GameObject lockedContainer;

		[SerializeField]
		private GameObject unlockedContainer;

		[SerializeField]
		private Collider lockCollider;

		[SerializeField]
		private TextMeshPro[] levelLabel;

		[SerializeField]
		private int levelRequirement;

		[SerializeField]
		private string levelRequirementKey = string.Empty;

		private const string CONFIG_LEVEL_REQUIREMENT_KEY = "level_requirements";

		private bool isLocked = true;
	}
}
