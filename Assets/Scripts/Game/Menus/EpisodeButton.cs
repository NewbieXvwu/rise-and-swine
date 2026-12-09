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
				GameManager.EpisodeType episodeType = m_type;
				if (episodeType != GameManager.EpisodeType.Normal)
				{
					if (episodeType != GameManager.EpisodeType.Race)
					{
						if (episodeType == GameManager.EpisodeType.Sandbox)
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
				GameObject contentLock = Instantiate<GameObject>(m_contentLock);
				contentLock.transform.parent = base.gameObject.transform;
				contentLock.transform.localPosition = new Vector3(0f, -0.5f, 0f);
				contentLock.GetComponent<ContentLock>().Activate(false);
			}
			if (!Bundle.HasBundle(m_episodeBundleName) && m_contentNotAvailable)
			{
				Button button = GetComponent<Button>();
				if (button != null)
				{
					DestroyImmediate(button);
				}
				GameObject contentNotAvailable = Instantiate<GameObject>(m_contentNotAvailable);
				contentNotAvailable.transform.parent = gameObject.transform;
				contentNotAvailable.transform.localPosition = new Vector3(0f, -0.5f, 0f);
				if (m_hideOnContentNotAvailable != null)
				{
					for (int index = 0; index < m_hideOnContentNotAvailable.Length; index++)
					{
						if (m_hideOnContentNotAvailable[index] != null)
						{
							m_hideOnContentNotAvailable[index].SetActive(false);
						}
					}
				}
			}
			if (m_newContent && Bundle.HasBundle(m_episodeBundleName) && GameProgress.GetBool(ProgressKeys.EpisodeNewContent(m_episodeBundleName), true, GameProgress.Location.Local, null))
			{
				Transform newTag = base.transform.Find("NewTag");
				if (newTag)
				{
					m_newContent = Instantiate<GameObject>(m_newContent);
					m_newContent.transform.parent = newTag;
					m_newContent.transform.localPosition = Vector3.zero;
				}
				else
				{
					m_newContent = null;
				}
			}
			Transform background = transform.Find("Background");
			if (background != null)
			{
				materialInstance = background.GetComponent<Renderer>().material;
				materialInstance.color = m_bgcolor;
				AtlasMaterials.Instance.AddMaterialInstance(materialInstance);
			}
			int starCount = 0;
			int maxStarCount = 0;
			if (m_type == GameManager.EpisodeType.Sandbox)
			{
				starCount = CalculateSandboxStars();
				foreach (SandboxLevels.LevelData levelData in WPFMonoBehaviour.gameData.m_sandboxLevels.Levels)
				{
					maxStarCount += levelData.m_starBoxCount;
				}
			}
			else if (m_type == GameManager.EpisodeType.Race)
			{
				starCount = CalculateRaceLevelStars();
				maxStarCount = 3 * WPFMonoBehaviour.gameData.m_raceLevels.Levels.Count;
			}
			else
			{
				starCount = CalculateEpisodeStars();
				maxStarCount = 3 * WPFMonoBehaviour.gameData.m_episodeLevels[m_episodeLevelsGameDataIndex].LevelInfos.Count;
				if ((pageTwoComingSoon || pageThreeComingSoon) && maxStarCount >= 90)
				{
					maxStarCount -= 45 * ((!pageTwoComingSoon || !pageThreeComingSoon || maxStarCount < 135) ? 1 : 2);
				}
			}
			Transform starText = transform.Find("StarText");
			if (starText != null)
			{
				starText.GetComponent<TextMeshPro>().text = string.Concat(new object[]
				{
					string.Empty,
					starCount,
					"/",
					maxStarCount
				});
			}
			Transform episodeAnimation = transform.Find("EpisodeAnimation");
			if (episodeAnimation != null)
			{
				episodeAnimation.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>().sortingOrder = 1;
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
				GameProgress.SetBool(ProgressKeys.EpisodeNewContent(m_episodeBundleName), false, GameProgress.Location.Local);
			}
			UserSettings.SetString(SettingsKeys.CurrentEpisode, gameObject.name);
			Singleton<GameManager>.Instance.LoadLevelSelection(levelSelectionPage, false);
		}

		private int CalculateEpisodeStars()
		{
			int starCount = 0;
			foreach (EpisodeLevelInfo episodeLevelInfo in WPFMonoBehaviour.gameData.m_episodeLevels[m_episodeLevelsGameDataIndex].LevelInfos)
			{
				starCount += GameProgress.GetInt(ProgressKeys.LevelStars(episodeLevelInfo.sceneName), 0, GameProgress.Location.Local, null);
			}
			return starCount;
		}

		private int CalculateSandboxStars()
		{
			int starCount = 0;
			foreach (SandboxLevels.LevelData levelData in WPFMonoBehaviour.gameData.m_sandboxLevels.Levels)
			{
				starCount += GameProgress.GetInt(ProgressKeys.LevelStars(levelData.SceneName), 0, GameProgress.Location.Local, null);
			}
			return starCount;
		}

		private int CalculateRaceLevelStars()
		{
			int starCount = 0;
			foreach (RaceLevels.LevelData levelData in WPFMonoBehaviour.gameData.m_raceLevels.Levels)
			{
				starCount += GameProgress.GetInt(ProgressKeys.LevelStars(levelData.SceneName), 0, GameProgress.Location.Local, null);
			}
			return starCount;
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
