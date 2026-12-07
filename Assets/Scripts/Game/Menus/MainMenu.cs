using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Online;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class MainMenu : MonoBehaviour
	{
		private bool CakeRaceIntroShown
		{
			get
			{
				return GameProgress.GetBool("CakeRaceIntroShown", false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool("CakeRaceIntroShown", value, GameProgress.Location.Local);
			}
		}

		private void Awake()
		{
			MainMenu.isGameHallExitOpened = false;
			shopButton = GameObject.Find("MainShopButton");
			m_crossPromotionOverlay = Instantiate<GameObject>(m_crossPromotionOverlay);
			m_crossPromotionOverlay.SetActive(false);
			if (m_settingsPopup != null)
			{
				m_settingsPopup.SetActive(false);
			}
			if (m_iapButton != null)
			{
				m_iapButton.SetActive(!GameProgress.GetSandboxUnlocked("S-F"));
			}
			AnimatedButton animatedButton = cakeRaceButton;
			animatedButton.OnOpenAnimationEvent += new Action<SpineCompactEvent>(OnCakeRaceUnlockAnimationEvent);
			HatchManager.onLoginSuccess += new Action(HideLockScreen);
			HatchManager.onLoginFailed += new Action(HideLockScreen);
			HatchManager.onLogout += new Action(LoggedOut);
		}

		private void HideLockScreen()
		{
			lockScreen.SetActive(false);
		}

		private void LoggedOut()
		{
			lockScreen.SetActive(true);
			lockScreen.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 0.5f;
		}

		private void CheckRewardCallback(string rewardData)
		{
			RewardPigRescuePopup.ProcessReward(rewardData);
			if (RewardPigRescuePopup.HasRewardPending)
			{
				ShowRewardPopup();
			}
		}

		private void ShowRewardPopup()
		{
			GameObject gameObject = Instantiate<GameObject>(m_pigRescueRewardPrefab);
			gameObject.transform.position = -Vector3.forward * 20f;
		}

		private void OnEnable()
		{
			KeyListener.keyReleased += HandleKeyListenerKeyReleased;
			if (GameProgress.HasKey("CakeRaceUnlockShown", GameProgress.Location.Local, null) && !GameProgress.GetBool("CakeRaceUnlockShown", false, GameProgress.Location.Local, null))
			{
				ForceCakeRaceButton();
			}
		}

		private void OnDisable()
		{
			KeyListener.keyReleased -= HandleKeyListenerKeyReleased;
		}

		public bool IsUserInMainMenu()
		{
			if (!mainMenuNode.activeInHierarchy)
			{
				return false;
			}
			GameObject gameObject = GameObject.Find("StartButton");
			Vector3 position = gameObject.transform.position;
			Vector3 position2 = Singleton<GuiManager>.Instance.FindCamera().transform.position;
			RaycastHit raycastHit;
			return GamePhysics.Raycast(position2, (position - position2) * 1.1f, out raycastHit) && raycastHit.collider.gameObject == gameObject;
		}

		private void HandleKeyListenerKeyReleased(KeyCode keyCode)
		{
			if (keyCode == KeyCode.Escape)
			{
				if (m_crossPromotionOverlay != null && m_crossPromotionOverlay.activeInHierarchy)
				{
					m_crossPromotionOverlay.GetComponent<CrossPromotionOverlay>().CloseDialog();
				}
				else if (creditsMenuInstance != null && creditsMenuInstance.activeInHierarchy)
				{
					CloseCredits();
				}
				else if (m_confirmationPopup != null && m_confirmationPopup.activeInHierarchy)
				{
					m_confirmationPopup.GetComponent<ConfirmationPopup>().DismissDialog();
				}
				else if (mainMenuNode != null && mainMenuNode.activeInHierarchy && Application.platform != RuntimePlatform.IPhonePlayer)
				{
					// Escape is Android's back button. iOS apps never quit themselves
					// (Application.Quit would look like a crash), so an iPad keyboard's
					// Esc key does not offer to.
					OpenConfirmationPopup();
				}
			}
			if (keyCode == KeyCode.Return && m_confirmationPopup != null && m_confirmationPopup.activeInHierarchy)
			{
				Application.Quit();
			}
		}

		private void InitButtons()
		{
			GameObject gameObject = GameObject.Find("HDBadge");
			if (gameObject != null)
			{
				gameObject.SetActive(Singleton<BuildCustomizationLoader>.Instance.IsHDVersion);
			}
			if (shopButton)
			{
				shopButton.SetActive(true);
			}
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
			HatchManager.onLoginSuccess -= new Action(HideLockScreen);
			HatchManager.onLoginFailed -= new Action(HideLockScreen);
			HatchManager.onLogout -= new Action(LoggedOut);
		}

		private void Start()
		{
			EventManager.Connect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
			creditsMenuInstance = Instantiate<GameObject>(creditsMenu);
			creditsMenuInstance.SetActive(false);
			InitButtons();
			Transform filmButton = mainMenuNode.transform.FindChildRecursively("FilmButton");
			if (filmButton != null)
			{
				// The film button opened the Rovio YouTube channel.
				filmButton.gameObject.SetActive(false);
			}
			Transform toonsLayout = mainMenuNode.transform.FindChildRecursively("ToonsTvLayout");
			if (toonsLayout != null)
			{
				// Toons.TV and the Rovio YouTube channel are gone, so remove the
				// button that opened the channel. Keep hiding Ruffle where the old
				// code did, and relayout the row either way.
				Transform toonsButton = toonsLayout.Find("ToonsButton");
				if (toonsButton != null)
				{
					toonsButton.gameObject.SetActive(false);
				}
				if (!HatchManager.IsInitialized)
				{
					Transform ruffleButton = toonsLayout.Find("RuffleButton");
					if (ruffleButton != null)
					{
						ruffleButton.gameObject.SetActive(false);
					}
				}
				FlowLayout layout = toonsLayout.GetComponent<FlowLayout>();
				if (layout != null)
				{
					layout.Layout();
				}
			}
#if UNITY_WEBGL && !UNITY_EDITOR
			// Release builds filter ordinary logs. Report readiness only to the browser smoke test.
			if (Application.absoluteURL.EndsWith("?ci-smoke", StringComparison.Ordinal))
				Debug.LogWarning("Web smoke: MainMenu ready with " + SystemInfo.graphicsDeviceType);
#endif
		}

		private void OnPlayerChanged(PlayerChangedEvent data)
		{
			if (creditsMenuInstance != null)
			{
				Destroy(creditsMenuInstance);
			}
			creditsMenuInstance = Instantiate<GameObject>(creditsMenu);
			creditsMenuInstance.SetActive(false);
		}

		public void OpenSandboxIAP()
		{
			Singleton<GameManager>.Instance.LoadSandboxLevelSelectionAndOpenIapMenu();
		}

		public void OpenLevelMenu()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			Singleton<GameManager>.Instance.LoadEpisodeSelection(false);
		}

		public void OpenCakeRaceMenu()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			if (cakeRaceRequirement.IsLocked)
			{
				if (cakeRaceLockedDialog == null)
				{
					GameObject gameObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_cakeRaceLockedPopup);
					gameObject.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 2f;
					cakeRaceLockedDialog = gameObject.GetComponent<CakeRaceLockedDialog>();
				}
				cakeRaceLockedDialog.Open();
				cakeRaceLockedDialog.SetLevelRequirement(cakeRaceRequirement.RequiredLevel);
			}
			else if (CakeRaceIntroShown)
			{
				Singleton<GameManager>.Instance.LoadCakeRaceMenu(false);
			}
			else if (!CakeRaceIntroShown)
			{
				CakeRaceIntroShown = true;
				Singleton<Loader>.Instance.LoadLevel("CakeRaceIntro", GameManager.GameState.Cutscene, true, true);
			}
		}

		[ContextMenu("Show cake race unlock")]
		public void ForceCakeRaceButton()
		{
			cakeRaceLockScreen.SetActive(true);
			cakeRaceButton.transform.parent = null;
			cakeRaceButton.transform.position = new Vector3(cakeRaceButton.transform.position.x, cakeRaceButton.transform.position.y, cakeRaceLockScreen.transform.position.z - 1f);
			UnlockCakeRaceButton();
			CreateCakeRaceButtonTutorial();
		}

		public void UnlockCakeRaceButton()
		{
			cakeRaceButton.UnlockSequence(true);
		}

		private void OnCakeRaceUnlockAnimationEvent(SpineCompactEvent e)
		{
			string name = e.Name;
			if (name != null)
			{
				if (name == "LockBreak")
				{
					Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.jokerLevelUnlocked);
				}
			}
		}

		private void CreateCakeRaceButtonTutorial()
		{
			GameObject pointer = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_tutorialPointer);
			GameObject gameObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_tutorialPointerClick);
			gameObject.SetActive(false);
			Tutorial.Pointer pointer2 = new Tutorial.Pointer(pointer, gameObject);
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(pointer2);
			List<Vector3> list = new List<Vector3>();
			list.Add(cakeRaceButton.transform.position + 21f * Vector3.down + Vector3.back);
			list.Add(cakeRaceButton.transform.position + 5f * Vector3.up + Vector3.back);
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.1f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Move(list, 2.5f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Press());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.5f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Release());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.75f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Hide());
			StartCoroutine(UpdateTimeline(pointerTimeLine));
		}

		private IEnumerator UpdateTimeline(Tutorial.PointerTimeLine timeline)
		{
			timeline.Start();
			for (; ; )
			{
				if (timeline.IsFinished())
				{
					timeline.Start();
				}
				timeline.Update();
				yield return null;
			}
			yield break;
		}

		public void CloseCredits()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			mainMenuNode.SetActive(true);
			creditsMenuInstance.SetActive(false);
		}

		public void OpenCredits()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			m_settingsPopup.SetActive(false);
			mainMenuNode.SetActive(false);
			creditsMenuInstance.SetActive(true);
		}

		public void OpenGameCenter()
		{
			// The Game Center button is a leftover from the iOS build. The scene
			// still names this method, so keep it as a no-op.
		}

		public void SocialButtonpressed()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			GameObject gameObject = GameObject.Find("SocialButton");
			GameObject gameObject2 = GameObject.Find("BackgroundSocialBtn");
			if (gameObject.GetComponent<AnimationPlayback>().IsPlaying)
			{
				return;
			}
			bool reverse = bSocialButtonsOut;
			InitAnimationStates(reverse, new PlaybackState[]
			{
				gameObject.GetComponent<AnimationPlayback>()["SocialButtonSlide"],
				gameObject2.GetComponent<AnimationPlayback>()["MainMenuArrowAnimation"]
			});
			gameObject2.GetComponent<AnimationPlayback>().Play();
			gameObject.GetComponent<AnimationPlayback>().Play();
			bSocialButtonsOut = !bSocialButtonsOut;
		}

		private void InitAnimationStates(bool reverse, params PlaybackState[] states)
		{
			foreach (PlaybackState state in states)
			{
				state.Speed = (float)((!reverse) ? 1 : -1);
				state.Time = ((!reverse) ? 0f : state.Length);
			}
		}

		public void LaunchFacebook()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			Singleton<URLManager>.Instance.OpenURL(URLManager.LinkType.Facebook);
		}

		public void LaunchYoutubeFilm()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			Singleton<URLManager>.Instance.OpenURL(URLManager.LinkType.Youtube);
		}

		public void LaunchTwitter()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			Singleton<URLManager>.Instance.OpenURL(URLManager.LinkType.Twitter);
		}

		public void ShowAboutScreen()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			GameObject original = Resources.Load("UI/AboutPage", typeof(GameObject)) as GameObject;
			Instantiate<GameObject>(original);
		}

		public void OpenShop()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			if (gearButtonAnimation != null && gearButtonAnimation.IsPlaying)
			{
				return;
			}
			mainMenuNode.SetActive(false);
			Singleton<ShopManager>.Instance.OpenShopPage(delegate
			{
				mainMenuNode.SetActive(true);
			}, null);
		}

		public void OpenRovioProductsOverlay()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			m_crossPromotionOverlay.SetActive(true);
		}

		public void OpenToons()
		{
			if (MainMenu.isGameHallExitOpened)
			{
				return;
			}
			// The button is hidden, but scene MethodCaller data still names this
			// method, so keep it and send stale callers to the project page.
			Singleton<URLManager>.Instance.OpenURL(URLManager.LinkType.Youtube);
		}

		public void OpenConfirmationPopup()
		{
			m_confirmationPopup.SetActive(true);
		}

		public void SetFullscreen()
		{
			Singleton<GuiManager>.Instance.SetFullscreen();
		}

		private void OnApplicationFocus(bool focus)
		{
			if (focus && MainMenu.isGameHallExitOpened)
			{
				MainMenu.isGameHallExitOpened = false;
			}
		}

		[SerializeField]
		private GameObject mainMenuNode;

		[SerializeField]
		private GameObject creditsMenu;

		private GameObject creditsMenuInstance;

		[SerializeField]
		private GameObject m_confirmationPopup;

		[SerializeField]
		private GameObject m_ShopDialog;

		[SerializeField]
		private GameObject m_ToonsDialog;

		[SerializeField]
		private GameObject m_settingsPopup;

		[SerializeField]
		private GameObject m_pigRescueRewardPrefab;

		[SerializeField]
		private GameObject m_crossPromotionOverlay;

		[SerializeField]
		private AnimationPlayback gearButtonAnimation;

		[SerializeField]
		private PlayerLevelRequirement cakeRaceRequirement;

		[SerializeField]
		private GameObject lockScreen;

		[SerializeField]
		private GameObject cakeRaceLockScreen;

		[SerializeField]
		private AnimatedButton cakeRaceButton;

		[SerializeField]
		private GameObject optionsNotConnectedBubble;

		private CakeRaceLockedDialog cakeRaceLockedDialog;

		private GameObject shopButton;

		private bool bSocialButtonsOut;

		private static bool s_optionsBubbleShowed;

		[SerializeField]
		private GameObject m_socialButton;

		[SerializeField]
		private GameObject m_infoButton;

		[SerializeField]
		private GameObject m_iapButton;

		public Transform toonsButton;

		public Transform startLayout;

		[SerializeField]
		private GameObject m_xboxLayout;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			MainMenu.isGameHallExitOpened = false;
		}

		private static bool isGameHallExitOpened;
	}
}
