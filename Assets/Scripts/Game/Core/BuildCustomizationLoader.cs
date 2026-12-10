using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Reads the build settings from Resources/gameConfig at startup and answers them for the rest of the game.</summary>
	public class BuildCustomizationLoader : Singleton<BuildCustomizationLoader>
	{
		public bool IsChina
		{
			get
			{
				return m_configuration.BuildTypeChina;
			}
		}

		public string SVNRevisionNumber
		{
			get
			{
				return m_configuration.SvnRevision;
			}
		}

		public string ApplicationVersion
		{
			get
			{
				return m_configuration.ApplicationVersion;
			}
		}

		public bool IsContentLimited
		{
			get
			{
				return m_configuration.BuildTypeContentLimited;
			}
		}

		public bool IsHDVersion
		{
			get
			{
				return m_configuration.BuildTypeHD;
			}
		}

		public bool IsDevelopmentBuild
		{
			get
			{
				return m_configuration.DevelopmentBuild;
			}
		}

		public bool CheatsEnabled
		{
			get
			{
				return m_configuration.EnableCheats;
			}
		}

		public bool LessCheats
		{
			get
			{
				return m_configuration.LessCheats;
			}
		}

		public bool IsOdyssey
		{
			get
			{
				// The Odyssey data set is not shipped by this fork.
				return false;
			}
		}

		private void Awake()
		{
			SetAsPersistant();
			TextAsset textAsset = Resources.Load<TextAsset>("gameConfig");
			m_configuration = BuildConfigurationReader.Read(textAsset.text);
			if (m_gameBuildParamLoader)
			{
				m_gameBuildParamLoader = Instantiate<GameObject>(m_gameBuildParamLoader);
				m_gameBuildParamLoader.SetActive(true);
			}
		}

		public GameObject m_gameBuildParamLoader;

		[SerializeField]
		private BuildConfiguration m_configuration;
	}
}
