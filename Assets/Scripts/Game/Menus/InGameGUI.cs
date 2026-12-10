using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Menus
{
	public class InGameGUI : MonoBehaviour
	{
		public InGameBuildMenu BuildMenu
		{
			get
			{
				return m_buildMenu;
			}
		}

		public InGameFlightMenu FlightMenu
		{
			get
			{
				return m_flightMenu;
			}
		}

		public PreviewMenu PreviewMenu
		{
			get
			{
				return m_previewMenu;
			}
		}

		public PausePage PauseMenu
		{
			get
			{
				return m_pauseMenu;
			}
		}

		public LevelComplete LevelCompleteMenu
		{
			get
			{
				return m_levelCompleteMenu;
			}
		}

		public TutorialBook TutorialBook
		{
			get
			{
				return m_tutorialBook;
			}
		}

		public InGameMechanicGift MechanicGiftScreen
		{
			get
			{
				return m_mechanicGiftScreen;
			}
		}

		public CakeRaceHUD CakeRaceHUD
		{
			get
			{
				return m_cakeRaceHud;
			}
		}

		private void Awake()
		{
			m_buildMenuObject = InstantiateMenu(m_buildMenuPrefab);
			m_flightMenuObject = InstantiateMenu(m_flightMenuPrefab);
			m_previewMenuObject = InstantiateMenu(m_previewMenuPrefab);
			m_pauseMenuObject = InstantiateMenu(m_pauseMenuPrefab);
			m_levelCompleteMenuObject = InstantiateMenu(m_levelCompleteMenuPrefab);
			m_tutorialBookMenuObject = InstantiateMenu(m_tutorialBookMenuPrefab);
			m_mechanicGiftScreenObject = InstantiateMenu(m_mechanicGiftScreenPrefab);
			m_cakeRaceCompleteMenuObject = InstantiateMenu(m_cakeRaceCompleteMenuPrefab);
			m_buildMenu = m_buildMenuObject.GetComponent<InGameBuildMenu>();
			m_flightMenu = m_flightMenuObject.GetComponent<InGameFlightMenu>();
			m_previewMenu = m_previewMenuObject.GetComponent<PreviewMenu>();
			m_pauseMenu = m_pauseMenuObject.GetComponent<PausePage>();
			m_levelCompleteMenu = m_levelCompleteMenuObject.GetComponent<LevelComplete>();
			m_tutorialBook = m_tutorialBookMenuObject.GetComponent<TutorialBook>();
			m_mechanicGiftScreen = m_mechanicGiftScreenObject.GetComponent<InGameMechanicGift>();
			m_cakeRaceCompleteMenu = m_cakeRaceCompleteMenuObject.GetComponent<CakeRaceComplete>();
			m_cakeRaceHud = m_flightMenuObject.GetComponentInChildren<CakeRaceHUD>();
		}

		private GameObject InstantiateMenu(GameObject prefab)
		{
			GameObject gameObject = Instantiate<GameObject>(prefab);
			gameObject.name = prefab.name;
			gameObject.transform.position = transform.position;
			gameObject.transform.parent = transform;
			gameObject.SetActive(false);
			return gameObject;
		}

		private void OnEnable()
		{
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangedEvent));
		}

		private void OnDisable()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangedEvent));
		}

		private void ReceiveGameStateChangedEvent(GameStateChanged data)
		{
			switch (data.state)
			{
				case LevelManager.GameState.Building:
					SetMenu(m_buildMenuObject);
					break;
				case LevelManager.GameState.PreviewWhileBuilding:
					SetMenu(m_previewMenuObject);
					break;
				case LevelManager.GameState.PreviewWhileRunning:
					SetMenu(m_previewMenuObject);
					break;
				case LevelManager.GameState.Running:
				case LevelManager.GameState.Continue:
					SetMenu(m_flightMenuObject);
					break;
				case LevelManager.GameState.Completed:
					SetMenu(m_levelCompleteMenuObject);
					break;
				case LevelManager.GameState.PausedWhileRunning:
					SetMenu(m_pauseMenuObject);
					break;
				case LevelManager.GameState.PausedWhileBuilding:
					SetMenu(m_pauseMenuObject);
					break;
				case LevelManager.GameState.TutorialBook:
					SetMenu(m_tutorialBookMenuObject);
					break;
				case LevelManager.GameState.ShowingUnlockedParts:
					SetMenu(m_buildMenuObject);
					break;
				case LevelManager.GameState.MechanicGiftScreen:
					SetMenu(m_mechanicGiftScreenObject);
					break;
				case LevelManager.GameState.LootCrateOpening:
					SetMenu(null);
					break;
				case LevelManager.GameState.CakeRaceCompleted:
					SetMenu(m_cakeRaceCompleteMenuObject);
					break;
			}
		}

		private void SetMenu(GameObject menu)
		{
			if (menu == m_currentMenu)
			{
				return;
			}
			ShowCurrentMenu(false);
			m_currentMenu = menu;
			if (m_currentMenu)
			{
				m_currentMenu.SetActive(true);
			}
		}

		public void ShowCurrentMenu(bool show = true)
		{
			if (m_currentMenu)
			{
				m_currentMenu.SetActive(show);
			}
		}

		public void Hide()
		{
			gameObject.SetActive(false);
		}

		public void Show()
		{
			gameObject.SetActive(true);
		}

		[FormerlySerializedAs("buildMenuPrefab")]
		[SerializeField]
		private GameObject m_buildMenuPrefab;

		[FormerlySerializedAs("flightMenuPrefab")]
		[SerializeField]
		private GameObject m_flightMenuPrefab;

		[FormerlySerializedAs("previewMenuPrefab")]
		[SerializeField]
		private GameObject m_previewMenuPrefab;

		[FormerlySerializedAs("pauseMenuPrefab")]
		[SerializeField]
		private GameObject m_pauseMenuPrefab;

		[FormerlySerializedAs("levelCompleteMenuPrefab")]
		[SerializeField]
		private GameObject m_levelCompleteMenuPrefab;

		// The smoke test checks this prefab's buttons without opening the menu.
		public GameObject LevelCompleteMenuPrefab => m_levelCompleteMenuPrefab;

		[FormerlySerializedAs("tutorialBookMenuPrefab")]
		[SerializeField]
		private GameObject m_tutorialBookMenuPrefab;

		[FormerlySerializedAs("mechanicGiftScreenPrefab")]
		[SerializeField]
		private GameObject m_mechanicGiftScreenPrefab;

		[FormerlySerializedAs("cakeRaceCompleteMenuPrefab")]
		[SerializeField]
		private GameObject m_cakeRaceCompleteMenuPrefab;

		private GameObject m_buildMenuObject;

		private GameObject m_flightMenuObject;

		private GameObject m_previewMenuObject;

		private GameObject m_pauseMenuObject;

		private GameObject m_levelCompleteMenuObject;

		private GameObject m_tutorialBookMenuObject;

		private GameObject m_mechanicGiftScreenObject;

		private GameObject m_cakeRaceCompleteMenuObject;

		private InGameBuildMenu m_buildMenu;

		private InGameFlightMenu m_flightMenu;

		private PreviewMenu m_previewMenu;

		private PausePage m_pauseMenu;

		private LevelComplete m_levelCompleteMenu;

		private TutorialBook m_tutorialBook;

		private InGameMechanicGift m_mechanicGiftScreen;

		private CakeRaceComplete m_cakeRaceCompleteMenu;

		private CakeRaceHUD m_cakeRaceHud;

		private GameObject m_currentMenu;
	}
}
