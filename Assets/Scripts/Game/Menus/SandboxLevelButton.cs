using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SandboxLevelButton : MonoBehaviour
	{
		private void OnEnable()
		{
			if (m_sandboxSelector != null && m_sandboxIdentifier.Equals("S-F") && GameProgress.GetSandboxUnlocked(m_sandboxIdentifier))
			{
				UnlockSandboxSequence unlockSequence = GetComponent<UnlockSandboxSequence>();
				GameProgress.ButtonUnlockState buttonUnlockState = GameProgress.GetButtonUnlockState("SandboxLevelButton_" + m_sandboxIdentifier);
				if (unlockSequence == null && buttonUnlockState == GameProgress.ButtonUnlockState.Locked)
				{
					gameObject.AddComponent<UnlockSandboxSequence>();
				}
				Button button = GetComponent<Button>();
				button.SetAction(button.ActionOf<SandboxSelectorAction>().Set(m_sandboxSelector, SandboxSelectorAction.Kind.LoadSandboxLevel, m_sandboxIdentifier));
				string starBoxCount = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Sandbox, m_sandboxIdentifier).StarBoxCount.ToString();
				m_starsText.text = GameProgress.SandboxStarCount(m_sandboxSelector.FindLevelFile(m_sandboxIdentifier)).ToString() + "/" + starBoxCount;
				for (int unlockedIndex = 0; unlockedIndex < hideOnContentUnlocked.Length; unlockedIndex++)
				{
					hideOnContentUnlocked[unlockedIndex].SetActive(false);
				}
				for (int lockedIndex = 0; lockedIndex < hideOnContentLocked.Length; lockedIndex++)
				{
					hideOnContentLocked[lockedIndex].SetActive(true);
				}
			}
		}

		private void Awake()
		{
			if (m_sandboxIdentifier.Equals("S-M"))
			{
				Transform priceRoot = base.transform.Find("Price");
				if (priceRoot != null)
				{
					priceLabels = priceRoot.GetComponentsInChildren<TextMeshPro>();
					if (priceLabels != null && priceLabels.Length > 0)
					{
						for (int priceIndex = 0; priceIndex < priceLabels.Length; priceIndex++)
						{
							priceLabels[priceIndex].text = string.Empty;
						}
					}
				}
			}
		}

		private void Start()
		{
			if (isBigSandboxButton && transform.parent != null)
			{
				m_sandboxSelector = transform.parent.GetComponent<SandboxSelector>();
			}
			if (m_sandboxSelector == null && transform.parent != null && transform.parent.parent != null)
			{
				m_sandboxSelector = transform.parent.parent.GetComponent<SandboxSelector>();
			}
			starSet = transform.Find("StarSet");
			if (starSet != null && !isBigSandboxButton)
			{
				starSet.parent = transform.parent;
			}
			UnlockSandboxSequence unlockSequence = GetComponent<UnlockSandboxSequence>();
			bool sandboxUnlocked = GameProgress.GetSandboxUnlocked(m_sandboxIdentifier);
			bool isOdyssey = Singleton<BuildCustomizationLoader>.Instance.IsOdyssey;
			if (isOdyssey && (m_sandboxIdentifier.Equals("S-M") || m_sandboxIdentifier.Equals("S-F")))
			{
				sandboxUnlocked = true;
			}
			if (!sandboxUnlocked && m_sandboxIdentifier.Equals("S-M"))
			{
				// A locked sandbox is a normal state: the button below shows its
				// unlock dialog, so this path must not log an error.
				int unlockPrice = GetUnlockPrice(m_sandboxIdentifier);
				AddSMSandboxUnlockDialog(GetComponent<Button>(), unlockPrice, m_sandboxIdentifier, () => GameProgress.SnoutCoinCount() >= unlockPrice);
			}
			else if (!sandboxUnlocked && m_sandboxIdentifier.Equals("S-F"))
			{
				AddBuyFieldOfDreamsButton(GetComponent<Button>());
			}
			else if (!sandboxUnlocked && !isOdyssey)
			{
				if (SandboxLevelButton.sandboxUnlockDialog == null)
				{
					GameObject dialogObject = Instantiate<GameObject>(Singleton<GameManager>.Instance.gameData.m_sandboxUnlockDialog);
					dialogObject.transform.position = new Vector3(0f, 0f, -10f);
					SandboxLevelButton.sandboxUnlockDialog = dialogObject.GetComponent<SandboxUnlockDialog>();
					SandboxLevelButton.sandboxUnlockDialog.Close();
				}
				int unlockPrice = GetUnlockPrice(m_sandboxIdentifier);
				AddSandboxUnlockDialog(GetComponent<Button>(), SandboxLevelButton.sandboxUnlockDialog, m_sandboxIdentifier, unlockPrice, () => GameProgress.SnoutCoinCount() >= unlockPrice);
			}
			else if (!sandboxUnlocked && isOdyssey)
			{
				TooltipInfo tooltipInfo = GetComponent<TooltipInfo>();
				if (tooltipInfo != null)
				{
					setTooltipButton = GetComponent<Button>();
					setTooltipButton.SetAction(setTooltipButton.ActionOf<TooltipInfoAction>().Set(tooltipInfo));
				}
			}
			GameProgress.ButtonUnlockState buttonUnlockState = GameProgress.GetButtonUnlockState("SandboxLevelButton_" + m_sandboxIdentifier);
			if (sandboxUnlocked)
			{
				if (unlockSequence == null && buttonUnlockState == GameProgress.ButtonUnlockState.Locked)
				{
					gameObject.AddComponent<UnlockSandboxSequence>();
				}
				Button button = GetComponent<Button>();
				button.SetAction(button.ActionOf<SandboxSelectorAction>().Set(m_sandboxSelector, SandboxSelectorAction.Kind.LoadSandboxLevel, m_sandboxIdentifier));
				string starBoxCount = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Sandbox, m_sandboxIdentifier).StarBoxCount.ToString();
				m_starsText.text = GameProgress.SandboxStarCount(m_sandboxSelector.FindLevelFile(m_sandboxIdentifier)).ToString() + "/" + starBoxCount;
				for (int unlockedIndex = 0; unlockedIndex < hideOnContentUnlocked.Length; unlockedIndex++)
				{
					hideOnContentUnlocked[unlockedIndex].SetActive(false);
				}
			}
			else if (!sandboxUnlocked && m_starsText != null)
			{
				string arg = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Sandbox, m_sandboxIdentifier).StarBoxCount.ToString();
				m_starsText.text = string.Format("{0}/{1}", 0, arg);
				for (int lockedIndex = 0; lockedIndex < hideOnContentLocked.Length; lockedIndex++)
				{
					hideOnContentLocked[lockedIndex].SetActive(false);
				}
			}
		}

		private void Update()
		{
			if (setTooltipButton != null)
			{
				setTooltipButton.Lock(false);
			}
		}

		private void AddSMSandboxUnlockDialog(Button button, int cost, string levelIdentifier, Func<bool> requirements)
		{
			GameData gameData = Singleton<GameManager>.Instance.gameData;
			if (gameData.m_lpaUnlockDialog != null)
			{
				GameObject dialogObject = Instantiate<GameObject>(gameData.m_lpaUnlockDialog);
				TextDialog dialog = dialogObject.GetComponent<TextDialog>();
				m_unlockDialog = dialog;
				dialogObject.transform.position = new Vector3(0f, 0f, -10f);
				button.SetAction(button.ActionOf<TextDialogAction>().Set(dialog, TextDialogAction.Kind.Open));
				dialog.ConfirmButtonText = string.Format("[snout] {0}", cost);
				dialog.Close();
				dialog.ShowConfirmEnabled = (() => true);
				dialog.SetOnConfirm(delegate
				{
					if (!GameProgress.GetSandboxUnlocked(levelIdentifier) && requirements() && GameProgress.UseSnoutCoins(cost))
					{
						GameProgress.SetSandboxUnlocked(levelIdentifier, true);
						GameProgress.SetButtonUnlockState("SandboxLevelButton_" + levelIdentifier, GameProgress.ButtonUnlockState.Locked);
						Singleton<GameManager>.Instance.ReloadCurrentLevel(true);
						ReportUnlockSandbox(cost, levelIdentifier);
						DontDestroyOnLoad(Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse));
					}
					else if (!requirements())
					{
						dialog.Close();
						NotEnoughCoinsPopup.Show();
					}
					else
					{
						dialog.Close();
					}
				});
			}
			if (priceLabels != null && priceLabels.Length > 0)
			{
				string priceText = string.Format("[snout] {0}", cost);
				for (int priceIndex = 0; priceIndex < priceLabels.Length; priceIndex++)
				{
					priceLabels[priceIndex].text = priceText;
					TextMeshSpriteIcons.EnsureSpriteIcon(priceLabels[priceIndex]);
				}
			}
		}

		private void AddSandboxUnlockDialog(Button button, SandboxUnlockDialog dialog, string levelIdentifier, int price, Func<bool> requirements)
		{
			button.SetAction(button.ActionOf<SandboxLevelButtonAction>().Set(this, SandboxLevelButtonAction.Kind.OpenSandboxUnlockDialog));
			onOpenUnlockDialog = delegate ()
			{
				dialog.SandboxIdentifier = levelIdentifier;
				dialog.Cost = price;
				dialog.ShowConfirmEnabled = requirements;
				dialog.SetOnConfirm(delegate
				{
					if (!GameProgress.GetSandboxUnlocked(levelIdentifier) && requirements() && GameProgress.UseSnoutCoins(price))
					{
						GameProgress.SetSandboxUnlocked(levelIdentifier, true);
						GameProgress.SetButtonUnlockState("SandboxLevelButton_" + levelIdentifier, GameProgress.ButtonUnlockState.Locked);
						Singleton<GameManager>.Instance.ReloadCurrentLevel(true);
						ReportUnlockSandbox(price, levelIdentifier);
						EventManager.Connect(new EventManager.OnEvent<LevelLoadedEvent>(DelayedPurchaseSound));
					}
					else if (!requirements())
					{
						dialog.Close();
						NotEnoughCoinsPopup.Show();
					}
					else
					{
						dialog.Close();
					}
				});
			};
		}

		private void DelayedPurchaseSound(LevelLoadedEvent data)
		{
			EventManager.Disconnect(new EventManager.OnEvent<LevelLoadedEvent>(DelayedPurchaseSound));
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
		}

		private void ReportUnlockSandbox(int cost, string levelIdentifier)
		{
		}

		private void AddBuyFieldOfDreamsButton(Button button)
		{
			episodeSelector = GameObject.Find("EpisodeSelector");
			button.SetAction(button.ActionOf<SandboxLevelButtonAction>().Set(this, SandboxLevelButtonAction.Kind.OpenFieldOfDreamsShopPage));
			button.Lock(false);
		}

		public void OpenSandboxUnlockDialog()
		{
			if (onOpenUnlockDialog != null)
			{
				onOpenUnlockDialog();
			}
			if (SandboxLevelButton.sandboxUnlockDialog != null)
			{
				SandboxLevelButton.sandboxUnlockDialog.Open();
			}
		}

		public void OpenFieldOfDreamsShopPage()
		{
			if (Singleton<ShopManager>.Instance != null)
			{
				episodeSelector.SetActive(false);
				Singleton<ShopManager>.Instance.OpenShopPage(delegate
				{
					episodeSelector.SetActive(true);
				}, "FieldOfDreams");
			}
		}

		private int GetUnlockPrice(string identifier)
		{
			if (Singleton<ShopManager>.Instance == null)
			{
				return int.MaxValue;
			}
			switch (identifier)
			{
				case "S-1":
				case "S-3":
				case "S-5":
				case "S-7":
				case "S-9":
					return Singleton<VirtualCatalogManager>.Instance.GetProductPrice("sandbox_normal_first_unlock");
				case "S-2":
				case "S-4":
				case "S-6":
				case "S-8":
				case "S-10":
					return Singleton<VirtualCatalogManager>.Instance.GetProductPrice("sandbox_normal_second_unlock");
				case "S-M":
					return Singleton<VirtualCatalogManager>.Instance.GetProductPrice("sandbox_lpa_unlock");
			}
			return int.MaxValue;
		}

		public string m_sandboxIdentifier;

		[SerializeField]
		private SandboxSelector m_sandboxSelector;

		[SerializeField]
		private TextMeshPro m_starsText;

		[SerializeField]
		public bool isBigSandboxButton;

		[SerializeField]
		private GameObject[] hideOnContentLocked;

		[SerializeField]
		private GameObject[] hideOnContentUnlocked;

		private Action onOpenUnlockDialog;

		private Transform starSet;

		private GameObject episodeSelector;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			SandboxLevelButton.sandboxUnlockDialog = null;
		}

		private static SandboxUnlockDialog sandboxUnlockDialog;

		private Button setTooltipButton;

		private TextMeshPro[] priceLabels;

		// The unlock dialog this button made for itself (the Little Pig
		// Adventure sandbox's), for UnlockDialog.
		private TextDialog m_unlockDialog;

		// Read by the PlayMode smoke test's SelectionButtonActionCheck, which
		// replays the MethodCaller.SetMethod calls this class made.
		internal SandboxSelector Selector => m_sandboxSelector;

		internal TextDialog UnlockDialog => m_unlockDialog;
	}
}
