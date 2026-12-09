using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class Episode : MonoBehaviour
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

		public bool OverrideInFlightMusic
		{
			get
			{
				return m_overrideInFlightMusic;
			}
		}

		public bool OverrideBuildMusic
		{
			get
			{
				return m_overrideBuildingMusic;
			}
		}

		public GameObject InFlightMusic
		{
			get
			{
				return inFlightMusic.LoadValue<GameObject>();
			}
		}

		public GameObject BuildingMusic
		{
			get
			{
				return buildingMusic.LoadValue<GameObject>();
			}
		}

		// The music without loading it, for LevelRegistry.
		public BundleDataObject InFlightMusicAsset => inFlightMusic;

		public BundleDataObject BuildingMusicAsset => buildingMusic;

		public List<EpisodeLevelInfo> LevelInfos
		{
			get
			{
				return m_levelInfos;
			}
		}

		public List<int> StarLevelLimits
		{
			get
			{
				return m_starLimits;
			}
		}

		public int TotalLevelCount
		{
			get
			{
				return totalLevelCount;
			}
		}

		private void Awake()
		{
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
		private bool m_overrideInFlightMusic;

		[SerializeField]
		private BundleDataObject inFlightMusic;

		[SerializeField]
		private bool m_overrideBuildingMusic;

		[SerializeField]
		private BundleDataObject buildingMusic;

		[SerializeField]
		private int totalLevelCount;

		public bool m_showStarLevelTransition = true;

		[HideInInspector]
		public List<EpisodeLevelInfo> m_levelInfos = new List<EpisodeLevelInfo>();

		[SerializeField]
		private List<int> m_starLimits = new List<int>();
	}
}
