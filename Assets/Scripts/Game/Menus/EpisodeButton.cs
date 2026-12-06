using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class EpisodeButton : WPFMonoBehaviour
	{
		public int Index
		{
			get
			{
				return m_episodeLevelsGameDataIndex;
			}
		}

		private void Awake()
		{
			if (string.IsNullOrEmpty(m_episodeBundleName))
			{
				GameManager.EpisodeType type = m_type;
				if (type != GameManager.EpisodeType.Normal)
				{
					if (type != GameManager.EpisodeType.Race)
					{
						if (type == GameManager.EpisodeType.Sandbox)
						{
							m_episodeBundleName = "Episode_Sandbox_Levels";
						}
					}
					else
					{
						m_episodeBundleName = "Episode_Race_Levels";
					}
				}
				else
				{
					m_episodeBundleName = Bundle.GetAssetBundleID(m_episodeLevelsGameDataIndex);
				}
			}
			if (m_contentLock)
			{
				GameObject gameObject = Instantiate<GameObject>(m_contentLock);
				gameObject.transform.parent = base.gameObject.transform;
				gameObject.transform.localPosition = new Vector3(0f, -0.5f, 0f);
				gameObject.GetComponent<ContentLock>().Activate(false);
			}
			if (!Bundle.HasBundle(m_episodeBundleName) && m_contentNotAvailable)
			{
				Button component = GetComponent<Button>();
				if (component != null)
				{
					DestroyImmediate(component);
				}
				GameObject gameObject2 = Instantiate<GameObject>(m_contentNotAvailable);
				gameObject2.transform.parent = gameObject.transform;
				gameObject2.transform.localPosition = new Vector3(0f, -0.5f, 0f);
				if (m_hideOnContentNotAvailable != null)
				{
					for (int i = 0; i < m_hideOnContentNotAvailable.Length; i++)
					{
						if (m_hideOnContentNotAvailable[i] != null)
						{
							m_hideOnContentNotAvailable[i].SetActive(false);
						}
					}
				}
			}
			if (m_newContent && Bundle.HasBundle(m_episodeBundleName) && GameProgress.GetBool(m_episodeBundleName + "_new_content", true, GameProgress.Location.Local, null))
			{
				Transform transform = base.transform.Find("NewTag");
				if (transform)
				{
					m_newContent = Instantiate<GameObject>(m_newContent);
					m_newContent.transform.parent = transform;
					m_newContent.transform.localPosition = Vector3.zero;
				}
				else
				{
					m_newContent = null;
				}
			}
			Transform transform2 = transform.Find("Background");
			if (transform2 != null)
			{
				materialInstance = transform2.GetComponent<Renderer>().material;
				materialInstance.color = m_bgcolor;
				AtlasMaterials.Instance.AddMaterialInstance(materialInstance);
			}
			int num = 0;
			int num2 = 0;
			if (m_type == GameManager.EpisodeType.Sandbox)
			{
				num = CalculateSandboxStars();
				foreach (SandboxLevels.LevelData levelData in WPFMonoBehaviour.gameData.m_sandboxLevels.Levels)
				{
					num2 += levelData.m_starBoxCount;
				}
			}
			else if (m_type == GameManager.EpisodeType.Race)
			{
				num = CalculateRaceLevelStars();
				num2 = 3 * WPFMonoBehaviour.gameData.m_raceLevels.Levels.Count;
			}
			else
			{
				num = CalculateEpisodeStars();
				num2 = 3 * WPFMonoBehaviour.gameData.m_episodeLevels[m_episodeLevelsGameDataIndex].LevelInfos.Count;
				if ((pageTwoComingSoon || pageThreeComingSoon) && num2 >= 90)
				{
					num2 -= 45 * ((!pageTwoComingSoon || !pageThreeComingSoon || num2 < 135) ? 1 : 2);
				}
			}
			Transform transform3 = transform.Find("StarText");
			if (transform3 != null)
			{
				transform3.GetComponent<TextMeshPro>().text = string.Concat(new object[]
				{
					string.Empty,
					num,
					"/",
					num2
				});
			}
			Transform transform4 = transform.Find("EpisodeAnimation");
			if (transform4 != null)
			{
				transform4.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>().sortingOrder = 1;
			}
		}

		private void OnDestroy()
		{
			if (AtlasMaterials.IsInstantiated)
			{
				AtlasMaterials.Instance.RemoveMaterialInstance(materialInstance);
			}
		}

		public void GoToLevelSelection(string levelSelectionPage)
		{
			if (m_newContent)
			{
				GameProgress.SetBool(m_episodeBundleName + "_new_content", false, GameProgress.Location.Local);
			}
			UserSettings.SetString(CompactEpisodeSelector.CurrentEpisodeKey, gameObject.name);
			Singleton<GameManager>.Instance.LoadLevelSelection(levelSelectionPage, false);
		}

		private int CalculateEpisodeStars()
		{
			int num = 0;
			foreach (EpisodeLevelInfo episodeLevelInfo in WPFMonoBehaviour.gameData.m_episodeLevels[m_episodeLevelsGameDataIndex].LevelInfos)
			{
				num += GameProgress.GetInt(episodeLevelInfo.sceneName + "_stars", 0, GameProgress.Location.Local, null);
			}
			return num;
		}

		private int CalculateSandboxStars()
		{
			int num = 0;
			foreach (SandboxLevels.LevelData levelData in WPFMonoBehaviour.gameData.m_sandboxLevels.Levels)
			{
				num += GameProgress.GetInt(levelData.SceneName + "_stars", 0, GameProgress.Location.Local, null);
			}
			return num;
		}

		private int CalculateRaceLevelStars()
		{
			int num = 0;
			foreach (RaceLevels.LevelData levelData in WPFMonoBehaviour.gameData.m_raceLevels.Levels)
			{
				num += GameProgress.GetInt(levelData.SceneName + "_stars", 0, GameProgress.Location.Local, null);
			}
			return num;
		}

		public Color m_bgcolor;

		[SerializeField]
		private GameManager.EpisodeType m_type = GameManager.EpisodeType.Normal;

		[SerializeField]
		private int m_episodeLevelsGameDataIndex;

		[SerializeField]
		private GameObject m_newContent;

		[SerializeField]
		private GameObject m_contentLock;

		[SerializeField]
		private GameObject m_contentNotAvailable;

		[SerializeField]
		private bool pageTwoComingSoon;

		[SerializeField]
		private bool pageThreeComingSoon;

		[SerializeField]
		private GameObject[] m_hideOnContentNotAvailable;

		[SerializeField]
		private string m_episodeBundleName = string.Empty;

		private Material materialInstance;
	}
}
