using Pathfinding.Serialization.JsonFx;
using UnityEngine;

public class BuildCustomizationLoader : Singleton<BuildCustomizationLoader>
{
	public bool IsChina
	{
		get
		{
			return this.m_configuration.BuildTypeChina;
		}
	}

	public string SVNRevisionNumber
	{
		get
		{
			return this.m_configuration.SvnRevision;
		}
	}

	public string ApplicationVersion
	{
		get
		{
			return this.m_configuration.ApplicationVersion;
		}
	}

	public bool IsContentLimited
	{
		get
		{
			return this.m_configuration.BuildTypeContentLimited;
		}
	}

	public bool IsHDVersion
	{
		get
		{
			return this.m_configuration.BuildTypeHD;
		}
	}

	public bool IsDevelopmentBuild
	{
		get
		{
			return this.m_configuration.DevelopmentBuild;
		}
	}

	public bool CheatsEnabled
	{
		get
		{
			return this.m_configuration.EnableCheats;
		}
	}

	public bool LessCheats
	{
		get
		{
			return this.m_configuration.LessCheats;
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
		base.SetAsPersistant();
		TextAsset textAsset = Resources.Load<TextAsset>("gameConfig");
		this.m_configuration = JsonReader.Deserialize<BuildConfiguration>(textAsset.text);
		if (this.m_gameBuildParamLoader)
		{
			this.m_gameBuildParamLoader = UnityEngine.Object.Instantiate<GameObject>(this.m_gameBuildParamLoader);
			this.m_gameBuildParamLoader.SetActive(true);
		}
	}

	public GameObject m_gameBuildParamLoader;

	[SerializeField]
	private BuildConfiguration m_configuration;
}
