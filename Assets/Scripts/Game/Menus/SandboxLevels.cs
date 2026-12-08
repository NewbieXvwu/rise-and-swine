using System;
using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SandboxLevels : MonoBehaviour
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

		public string ClearAchievement
		{
			get
			{
				return m_clearAchievement;
			}
		}

		public string ThreeStarAchievement
		{
			get
			{
				return m_3starAchievement;
			}
		}

		public string SpecialThreeStarAchievement
		{
			get
			{
				return m_special3StarAchievement;
			}
		}

		public List<LevelData> Levels
		{
			get
			{
				return m_levels;
			}
		}

		// A miss is normal for some callers (StarsCounter),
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
				Debug.LogError($"SandboxLevels has no level with the identifier '{identifier}'.", this);
			}
			return levelData;
		}

		[SerializeField]
		private string m_name;

		[SerializeField]
		private string m_label;

		[SerializeField]
		private string m_flurryID;

		[SerializeField]
		private string m_clearAchievement;

		[SerializeField]
		private string m_3starAchievement;

		[SerializeField]
		private string m_special3StarAchievement;

		[SerializeField]
		private List<LevelData> m_levels = new List<LevelData>();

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

			public int m_starBoxCount;

			public string m_levelLoaderPath;

			public string m_levelLoaderGUID;

			private string m_sceneName;
		}
	}
}
