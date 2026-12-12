using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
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
			m_episodeBundleName = BundleName(m_type, m_episodeLevelsGameDataIndex, m_episodeBundleName);
			if (m_contentLock)
			{
				GameObject contentLock = Instantiate<GameObject>(m_contentLock);
				contentLock.transform.parent = base.gameObject.transform;
				contentLock.transform.localPosition = new Vector3(0f, -0.5f, 0f);
				contentLock.GetComponent<ContentLock>().Activate(false);
			}
			if (!EpisodeButton.IsAvailable(m_episodeBundleName) && m_contentNotAvailable)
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
			Transform background = transform.Find("Background");
			// The Field of Dreams sandbox button has no Background to colour.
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
				foreach (LevelDefinition sandbox in LevelRegistry.LevelsOf(LevelRegistry.Sandbox))
				{
					maxStarCount += sandbox.StarBoxCount;
				}
			}
			else if (m_type == GameManager.EpisodeType.Race)
			{
				starCount = CalculateRaceLevelStars();
				maxStarCount = 3 * LevelRegistry.LevelsOf(LevelRegistry.Race).Count;
			}
			else
			{
				starCount = CalculateEpisodeStars();
				maxStarCount = 3 * LevelRegistry.LevelsOf(LevelRegistry.MainEpisodes[m_episodeLevelsGameDataIndex]).Count;
				if ((pageTwoComingSoon || pageThreeComingSoon) && maxStarCount >= 90)
				{
					maxStarCount -= 45 * ((!pageTwoComingSoon || !pageThreeComingSoon || maxStarCount < 135) ? 1 : 2);
				}
			}
			Transform starText = transform.Find("StarText");
			// The sandbox buttons show their stars in their own button prefabs, not in a StarText.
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
			// Not every sandbox button has an episode animation.
			if (episodeAnimation != null)
			{
				episodeAnimation.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>().sortingOrder = 1;
			}
		}

		/// <summary>
		/// Whether a button whose content is in this bundle can be pressed: it
		/// needs no bundle (the race levels and the sandboxes, whose bundles
		/// held only their binary level data), or its bundle is staged.
		/// </summary>
		public static bool IsAvailable(string bundle)
		{
			return string.IsNullOrEmpty(bundle) || Bundle.HasBundle(bundle);
		}

		/// <summary>
		/// The bundle whose absence makes a button unavailable: its own, when
		/// it names one, or its episode's default; none for an episode whose
		/// levels need no bundle.
		/// </summary>
		public static string BundleName(GameManager.EpisodeType type, int episodeIndex, string ownBundle)
		{
			return BundleName(type, episodeIndex, ownBundle, LevelRegistry.MainEpisodes, LevelRegistry.Episodes);
		}

		// BundleName over given registries, for LevelRegistryTestSupport.
		internal static string BundleName(GameManager.EpisodeType type, int episodeIndex, string ownBundle,
			IReadOnlyList<EpisodeDefinition> mainEpisodes, Registry<EpisodeDefinition> episodes)
		{
			if (!string.IsNullOrEmpty(ownBundle))
			{
				return ownBundle;
			}
			switch (type)
			{
				case GameManager.EpisodeType.Normal:
					return mainEpisodes[episodeIndex].DefaultBundle;
				case GameManager.EpisodeType.Race:
					return episodes.Get(LegacyEpisodeIds.Race).DefaultBundle;
				case GameManager.EpisodeType.Sandbox:
					return episodes.Get(LegacyEpisodeIds.Sandbox).DefaultBundle;
				default:
					return ownBundle;
			}
		}

		// The serialized fields BundleName reads, for LevelRegistryTestSupport.
		internal GameManager.EpisodeType Type => m_type;

		internal string OwnBundleName => m_episodeBundleName;

		private void OnDestroy()
		{
			if (AtlasMaterials.IsInstantiated)
			{
				AtlasMaterials.Instance.RemoveMaterialInstance(materialInstance);
			}
		}

		public void GoToLevelSelection(string levelSelectionPage)
		{
			UserSettings.SetString(SettingsKeys.CurrentEpisode, gameObject.name);
			Singleton<GameManager>.Instance.LoadLevelSelection(levelSelectionPage, false);
		}

		private int CalculateEpisodeStars()
		{
			int starCount = 0;
			foreach (LevelDefinition level in LevelRegistry.LevelsOf(LevelRegistry.MainEpisodes[m_episodeLevelsGameDataIndex]))
			{
				starCount += GameProgress.GetInt(ProgressKeys.LevelStars(level.SceneName()), 0, GameProgress.Location.Local, null);
			}
			return starCount;
		}

		private int CalculateSandboxStars()
		{
			int starCount = 0;
			foreach (LevelDefinition sandbox in LevelRegistry.LevelsOf(LevelRegistry.Sandbox))
			{
				starCount += GameProgress.GetInt(ProgressKeys.LevelStars(sandbox.SceneName()), 0, GameProgress.Location.Local, null);
			}
			return starCount;
		}

		private int CalculateRaceLevelStars()
		{
			int starCount = 0;
			foreach (LevelDefinition raceLevel in LevelRegistry.LevelsOf(LevelRegistry.Race))
			{
				starCount += GameProgress.GetInt(ProgressKeys.LevelStars(raceLevel.SceneName()), 0, GameProgress.Location.Local, null);
			}
			return starCount;
		}

		public Color m_bgcolor;

		[SerializeField]
		private GameManager.EpisodeType m_type = GameManager.EpisodeType.Normal;

		[SerializeField]
		private int m_episodeLevelsGameDataIndex;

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
