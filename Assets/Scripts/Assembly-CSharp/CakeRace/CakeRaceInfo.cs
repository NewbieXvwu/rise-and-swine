using System;
using UnityEngine;

namespace CakeRace
{
	[Serializable]
	public struct CakeRaceInfo
	{
		public CakeRaceInfo(int episodeIndex, int levelIndex, int trackIndex)
		{
			m_episodeIndex = episodeIndex;
			m_levelIndex = levelIndex;
			m_identifier = string.Empty;
			m_trackIndex = trackIndex;
			m_timeLimit = 10;
			m_cakeLocations = new ObjectLocation[0];
			m_customParts = new LevelManager.PartCount[0];
			m_startInfo = default(StartInfo);
			m_jsonReplay = string.Empty;
			m_cameraLimits = new LevelManager.CameraLimits();
			m_props = new ObjectLocation[0];
			m_tutorialBookPrefab = null;
			m_gridCellPrefab = null;
			m_tag = CakeRaceInfo.Tag.Undefined;
			m_cakeZoomLevels = new float[0];
		}

		public CakeRaceInfo(string identifier, int trackIndex)
		{
			m_episodeIndex = -1;
			m_levelIndex = -1;
			m_identifier = identifier;
			m_trackIndex = trackIndex;
			m_timeLimit = 10;
			m_cakeLocations = new ObjectLocation[0];
			m_customParts = new LevelManager.PartCount[0];
			m_startInfo = default(StartInfo);
			m_jsonReplay = string.Empty;
			m_cameraLimits = new LevelManager.CameraLimits();
			m_props = new ObjectLocation[0];
			m_tutorialBookPrefab = null;
			m_gridCellPrefab = null;
			m_tag = CakeRaceInfo.Tag.Undefined;
			m_cakeZoomLevels = new float[0];
		}

		public int EpisodeIndex
		{
			get
			{
				return m_episodeIndex;
			}
		}

		public int LevelIndex
		{
			get
			{
				return m_levelIndex;
			}
		}

		public int TrackIndex
		{
			get
			{
				return m_trackIndex;
			}
		}

		public string Identifier
		{
			get
			{
				return m_identifier;
			}
		}

		public string UniqueIdentifier
		{
			get
			{
				return (!RegularLevel) ? string.Format("{0}_{1}", Identifier, TrackIndex) : string.Format("{0}-{1}_{2}", EpisodeIndex, LevelIndex, TrackIndex);
			}
		}

		public int TimeLimit
		{
			get
			{
				return m_timeLimit;
			}
		}

		public ObjectLocation[] CakeLocations
		{
			get
			{
				return m_cakeLocations;
			}
		}

		public LevelManager.PartCount[] CustomParts
		{
			get
			{
				return m_customParts;
			}
		}

		public StartInfo Start
		{
			get
			{
				return m_startInfo;
			}
		}

		public string Replay
		{
			get
			{
				return m_jsonReplay;
			}
		}

		public bool RegularLevel
		{
			get
			{
				return string.IsNullOrEmpty(m_identifier);
			}
		}

		public bool SpecialLevel
		{
			get
			{
				return !string.IsNullOrEmpty(m_identifier);
			}
		}

		public LevelManager.CameraLimits CameraLimits
		{
			get
			{
				return m_cameraLimits;
			}
		}

		public ObjectLocation[] Props
		{
			get
			{
				return m_props;
			}
		}

		public GameObject TutorialBookPrefab
		{
			get
			{
				return m_tutorialBookPrefab;
			}
		}

		public GameObject GridCellPrefab
		{
			get
			{
				return m_gridCellPrefab;
			}
		}

		public Tag InfoTag
		{
			get
			{
				return m_tag;
			}
		}

		public float[] CakeZoomLevels
		{
			get
			{
				return m_cakeZoomLevels;
			}
		}

		public static bool operator ==(CakeRaceInfo a, CakeRaceInfo b)
		{
			return a.Equals(b);
		}

		public static bool operator !=(CakeRaceInfo a, CakeRaceInfo b)
		{
			return !(a == b);
		}

		public override bool Equals(object obj)
		{
			if (!(obj is CakeRaceInfo))
			{
				return false;
			}
			CakeRaceInfo other = (CakeRaceInfo)obj;
			return Equals(other);
		}

		public bool Equals(CakeRaceInfo other)
		{
			return m_episodeIndex == other.m_episodeIndex && m_levelIndex == other.m_levelIndex && m_identifier == other.m_identifier && m_trackIndex == other.m_trackIndex;
		}

		public override int GetHashCode()
		{
			int hash = 17;
			hash *= m_episodeIndex * 23;
			hash *= m_levelIndex * 79;
			hash *= m_trackIndex * 773;
			return hash * m_identifier.GetHashCode();
		}

		private const int DEFAULT_TIME_LIMIT = 10;

		[SerializeField]
		private int m_episodeIndex;

		[SerializeField]
		private int m_levelIndex;

		[SerializeField]
		private string m_identifier;

		[SerializeField]
		private int m_trackIndex;

		[SerializeField]
		private int m_timeLimit;

		[SerializeField]
		private ObjectLocation[] m_cakeLocations;

		[SerializeField]
		private LevelManager.PartCount[] m_customParts;

		[SerializeField]
		private StartInfo m_startInfo;

		[SerializeField]
		private string m_jsonReplay;

		[SerializeField]
		private LevelManager.CameraLimits m_cameraLimits;

		[SerializeField]
		private ObjectLocation[] m_props;

		[SerializeField]
		private GameObject m_tutorialBookPrefab;

		[SerializeField]
		private GameObject m_gridCellPrefab;

		[SerializeField]
		private Tag m_tag;

		[SerializeField]
		private float[] m_cakeZoomLevels;

		public enum Tag
		{
			Undefined = -1,
			Easy,
			Normal,
			Hard,
			Locked
		}
	}
}
