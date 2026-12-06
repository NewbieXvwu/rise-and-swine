using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class InGameGUI : MonoBehaviour
	{
		public InGameBuildMenu BuildMenu
		{
			get
			{
				return buildMenu;
			}
		}

		public InGameFlightMenu FlightMenu
		{
			get
			{
				return flightMenu;
			}
		}

		public PreviewMenu PreviewMenu
		{
			get
			{
				return previewMenu;
			}
		}

		public PausePage PauseMenu
		{
			get
			{
				return pauseMenu;
			}
		}

		public LevelComplete LevelCompleteMenu
		{
			get
			{
				return levelCompleteMenu;
			}
		}

		public TutorialBook TutorialBook
		{
			get
			{
				return tutorialBook;
			}
		}

		public InGameMechanicGift MechanicGiftScreen
		{
			get
			{
				return mechanicGiftScreen;
			}
		}

		public CakeRaceHUD CakeRaceHUD
		{
			get
			{
				return cakeRaceHud;
			}
		}

		private void Awake()
		{
			buildMenuGo = InstantiateMenu(buildMenuPrefab);
			flightMenuGo = InstantiateMenu(flightMenuPrefab);
			previewMenuGo = InstantiateMenu(previewMenuPrefab);
			pauseMenuGo = InstantiateMenu(pauseMenuPrefab);
			levelCompleteMenuGo = InstantiateMenu(levelCompleteMenuPrefab);
			tutorialBookMenuGo = InstantiateMenu(tutorialBookMenuPrefab);
			mechanicGiftScreenGo = InstantiateMenu(mechanicGiftScreenPrefab);
			cakeRaceCompleteMenuGo = InstantiateMenu(cakeRaceCompleteMenuPrefab);
			buildMenu = buildMenuGo.GetComponent<InGameBuildMenu>();
			flightMenu = flightMenuGo.GetComponent<InGameFlightMenu>();
			previewMenu = previewMenuGo.GetComponent<PreviewMenu>();
			pauseMenu = pauseMenuGo.GetComponent<PausePage>();
			levelCompleteMenu = levelCompleteMenuGo.GetComponent<LevelComplete>();
			tutorialBook = tutorialBookMenuGo.GetComponent<TutorialBook>();
			mechanicGiftScreen = mechanicGiftScreenGo.GetComponent<InGameMechanicGift>();
			cakeRaceCompleteMenu = cakeRaceCompleteMenuGo.GetComponent<CakeRaceComplete>();
			cakeRaceHud = flightMenuGo.GetComponentInChildren<CakeRaceHUD>();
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
			EventManager.Connect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangedEvent));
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
					SetMenu(buildMenuGo);
					break;
				case LevelManager.GameState.PreviewWhileBuilding:
					SetMenu(previewMenuGo);
					break;
				case LevelManager.GameState.PreviewWhileRunning:
					SetMenu(previewMenuGo);
					break;
				case LevelManager.GameState.Running:
				case LevelManager.GameState.Continue:
					SetMenu(flightMenuGo);
					break;
				case LevelManager.GameState.Completed:
					SetMenu(levelCompleteMenuGo);
					break;
				case LevelManager.GameState.PausedWhileRunning:
					SetMenu(pauseMenuGo);
					break;
				case LevelManager.GameState.PausedWhileBuilding:
					SetMenu(pauseMenuGo);
					break;
				case LevelManager.GameState.TutorialBook:
					SetMenu(tutorialBookMenuGo);
					break;
				case LevelManager.GameState.ShowingUnlockedParts:
					SetMenu(buildMenuGo);
					break;
				case LevelManager.GameState.MechanicGiftScreen:
					SetMenu(mechanicGiftScreenGo);
					break;
				case LevelManager.GameState.LootCrateOpening:
					SetMenu(null);
					break;
				case LevelManager.GameState.CakeRaceCompleted:
					SetMenu(cakeRaceCompleteMenuGo);
					break;
			}
		}

		private void SetMenu(GameObject menu)
		{
			if (menu == currentMenu)
			{
				return;
			}
			ShowCurrentMenu(false);
			currentMenu = menu;
			if (currentMenu)
			{
				currentMenu.SetActive(true);
			}
		}

		public void ShowCurrentMenu(bool show = true)
		{
			if (currentMenu)
			{
				currentMenu.SetActive(show);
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

		public GameObject buildMenuPrefab;

		public GameObject flightMenuPrefab;

		public GameObject previewMenuPrefab;

		public GameObject pauseMenuPrefab;

		public GameObject levelCompleteMenuPrefab;

		public GameObject tutorialBookMenuPrefab;

		public GameObject mechanicGiftScreenPrefab;

		public GameObject cakeRaceCompleteMenuPrefab;

		private GameObject buildMenuGo;

		private GameObject flightMenuGo;

		private GameObject previewMenuGo;

		private GameObject pauseMenuGo;

		private GameObject levelCompleteMenuGo;

		private GameObject tutorialBookMenuGo;

		private GameObject mechanicGiftScreenGo;

		private GameObject cakeRaceCompleteMenuGo;

		private InGameBuildMenu buildMenu;

		private InGameFlightMenu flightMenu;

		private PreviewMenu previewMenu;

		private PausePage pauseMenu;

		private LevelComplete levelCompleteMenu;

		private TutorialBook tutorialBook;

		private InGameMechanicGift mechanicGiftScreen;

		private CakeRaceComplete cakeRaceCompleteMenu;

		private CakeRaceHUD cakeRaceHud;

		private GameObject currentMenu;
	}
}
