using System;
using System.Collections.Generic;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class RaceLevels : MonoBehaviour
	{
		public string Name
		{
			get
			{
				return m_name;
			}
		}

		public string Label
		{
			get
			{
				return m_label;
			}
		}

		public string FlurryID
		{
			get
			{
				return m_flurryID;
			}
		}

		public List<LevelData> Levels
		{
			get
			{
				return m_levels;
			}
		}

		public int GetLevelIndex(string identifier)
		{
			int result = -1;
			for (int i = 0; i < m_levels.Count; i++)
			{
				if (m_levels[i].m_identifier == identifier)
				{
					result = i;
					break;
				}
			}
			return result;
		}

		// A miss is normal for some callers (GameManager.CurrentLevelLeaderboard),
		// so it is not logged here; callers that need the level use GetRequiredLevelData.
		public LevelData GetLevelData(string identifier)
		{
			foreach (LevelData levelData in m_levels)
			{
				if (levelData.m_identifier == identifier)
				{
					return levelData;
				}
			}
			return null;
		}

		// For callers that cannot do without the level: a miss is logged, and
		// the null still goes back, so the caller fails the way it always did.
		public LevelData GetRequiredLevelData(string identifier)
		{
			LevelData levelData = GetLevelData(identifier);
			if (levelData == null)
			{
				Debug.LogError($"RaceLevels has no level with the identifier '{identifier}'.", this);
			}
			return levelData;
		}

		public List<LevelUnlockablePartsData> LevelUnlockables
		{
			get
			{
				return m_unlockables;
			}
		}

		public LevelUnlockablePartsData GetLevelUnlockableData(string identifier)
		{
			foreach (LevelUnlockablePartsData levelUnlockablePartsData in m_unlockables)
			{
				if (levelUnlockablePartsData.m_identifier == identifier)
				{
					return levelUnlockablePartsData;
				}
			}
			return null;
		}

		[SerializeField]
		private string m_name;

		[SerializeField]
		private string m_label;

		[SerializeField]
		private string m_flurryID;

		[SerializeField]
		private List<LevelData> m_levels = new List<LevelData>();

		[SerializeField]
		private List<LevelUnlockablePartsData> m_unlockables = new List<LevelUnlockablePartsData>();

		[Serializable]
		public class LevelData
		{
			public string SceneName
			{
				get
				{
					if (string.IsNullOrEmpty(m_sceneName))
					{
						m_sceneName = m_levelLoaderPath.Substring(m_levelLoaderPath.LastIndexOf('/') + 1);
						m_sceneName = m_sceneName.Remove(m_sceneName.LastIndexOf('_'));
					}
					return m_sceneName;
				}
			}

			public string m_identifier;

			public string m_leaderboardId;

			public string m_levelLoaderPath;

			public string m_levelLoaderGUID;

			private string m_sceneName;
		}

		[Serializable]
		public class LevelUnlockablePartsData
		{
			public string m_identifier;

			public string m_levelNumber;

			public List<UnlockableTier> m_tiers;
		}

		[Serializable]
		public class UnlockableTier
		{
			public int m_starLimit;

			public BasePart.PartType m_part;

			/// <summary>
			/// The part the tier unlocks: <see cref="m_part" />, the old integer,
			/// until I2-7 of the resource IDs note moves the field itself.
			/// </summary>
			public ResourceId PartId => LegacyPartIds.ToId(m_part);
		}
	}
}
