using System;
using RiseAndSwine.Levels;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	[Serializable]
	public struct CakeRaceInfo
	{
		// Time limit, in seconds, until the track data sets its own.
		private const int DefaultTimeLimit = 10;

		// Factors of the original hash. It multiplies instead of combining,
		// so any index of 0 makes the hash 0; equal races still hash equal.
		private const int HashSeed = 17;

		private const int EpisodeHashFactor = 23;

		private const int LevelHashFactor = 79;

		private const int TrackHashFactor = 773;

		public CakeRaceInfo(int episodeIndex, int levelIndex, int trackIndex)
		{
			m_episodeIndex = episodeIndex;
			m_levelIndex = levelIndex;
			m_identifier = string.Empty;
			m_trackIndex = trackIndex;
			m_timeLimit = DefaultTimeLimit;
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
			m_timeLimit = DefaultTimeLimit;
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
			int hash = HashSeed;
			hash *= m_episodeIndex * EpisodeHashFactor;
			hash *= m_levelIndex * LevelHashFactor;
			hash *= m_trackIndex * TrackHashFactor;
			return hash * m_identifier.GetHashCode();
		}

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
