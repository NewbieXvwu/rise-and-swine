using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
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
				UnlockSandboxSequence component = GetComponent<UnlockSandboxSequence>();
				GameProgress.ButtonUnlockState buttonUnlockState = GameProgress.GetButtonUnlockState("SandboxLevelButton_" + m_sandboxIdentifier);
				if (component == null && buttonUnlockState == GameProgress.ButtonUnlockState.Locked)
				{
					gameObject.AddComponent<UnlockSandboxSequence>();
				}
				Button component2 = GetComponent<Button>();
				component2.UseAction<SandboxSelectorAction>().Set(m_sandboxSelector, SandboxSelectorAction.Kind.LoadSandboxLevel, m_sandboxIdentifier);
				string str = WPFMonoBehaviour.gameData.m_sandboxLevels.GetLevelData(m_sandboxIdentifier).m_starBoxCount.ToString();
				m_starsText.text = GameProgress.SandboxStarCount(m_sandboxSelector.FindLevelFile(m_sandboxIdentifier)).ToString() + "/" + str;
				for (int i = 0; i < hideOnContentUnlocked.Length; i++)
				{
					hideOnContentUnlocked[i].SetActive(false);
				}
				for (int j = 0; j < hideOnContentLocked.Length; j++)
				{
					hideOnContentLocked[j].SetActive(true);
				}
			}
		}

		private void Awake()
		{
			if (m_sandboxIdentifier.Equals("S-M"))
			{
				Transform transform = base.transform.Find("Price");
				if (transform != null)
				{
					priceLabels = transform.GetComponentsInChildren<TextMeshPro>();
					if (priceLabels != null && priceLabels.Length > 0)
					{
						for (int i = 0; i < priceLabels.Length; i++)
						{
							priceLabels[i].text = string.Empty;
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
			UnlockSandboxSequence component = GetComponent<UnlockSandboxSequence>();
			bool flag = GameProgress.GetSandboxUnlocked(m_sandboxIdentifier);
			bool isOdyssey = Singleton<BuildCustomizationLoader>.Instance.IsOdyssey;
			if (isOdyssey && (m_sandboxIdentifier.Equals("S-M") || m_sandboxIdentifier.Equals("S-F")))
			{
				flag = true;
			}
			if (!flag && m_sandboxIdentifier.Equals("S-M"))
			{
				// A locked sandbox is a normal state: the button below shows its
				// unlock dialog, so this path must not log an error.
				int cost = GetUnlockPrice(m_sandboxIdentifier);
				AddSMSandboxUnlockDialog(GetComponent<Button>(), cost, m_sandboxIdentifier, () => GameProgress.SnoutCoinCount() >= cost);
			}
			else if (!flag && m_sandboxIdentifier.Equals("S-F"))
			{
				AddBuyFieldOfDreamsButton(GetComponent<Button>());
			}
			else if (!flag && !isOdyssey)
			{
				if (SandboxLevelButton.sandboxUnlockDialog == null)
				{
					GameObject gameObject = Instantiate<GameObject>(Singleton<GameManager>.Instance.gameData.m_sandboxUnlockDialog);
					gameObject.transform.position = new Vector3(0f, 0f, -10f);
					SandboxLevelButton.sandboxUnlockDialog = gameObject.GetComponent<SandboxUnlockDialog>();
					SandboxLevelButton.sandboxUnlockDialog.Close();
				}
				int cost = GetUnlockPrice(m_sandboxIdentifier);
				AddSandboxUnlockDialog(GetComponent<Button>(), SandboxLevelButton.sandboxUnlockDialog, m_sandboxIdentifier, cost, () => GameProgress.SnoutCoinCount() >= cost);
			}
			else if (!flag && isOdyssey)
			{
				TooltipInfo component2 = GetComponent<TooltipInfo>();
				if (component2 != null)
				{
					setTooltipButton = GetComponent<Button>();
					setTooltipButton.UseAction<TooltipInfoAction>().Set(component2);
				}
			}
			GameProgress.ButtonUnlockState buttonUnlockState = GameProgress.GetButtonUnlockState("SandboxLevelButton_" + m_sandboxIdentifier);
			if (flag)
			{
				if (component == null && buttonUnlockState == GameProgress.ButtonUnlockState.Locked)
				{
					gameObject.AddComponent<UnlockSandboxSequence>();
				}
				Button component3 = GetComponent<Button>();
				component3.UseAction<SandboxSelectorAction>().Set(m_sandboxSelector, SandboxSelectorAction.Kind.LoadSandboxLevel, m_sandboxIdentifier);
				string str = WPFMonoBehaviour.gameData.m_sandboxLevels.GetLevelData(m_sandboxIdentifier).m_starBoxCount.ToString();
				m_starsText.text = GameProgress.SandboxStarCount(m_sandboxSelector.FindLevelFile(m_sandboxIdentifier)).ToString() + "/" + str;
				for (int i = 0; i < hideOnContentUnlocked.Length; i++)
				{
					hideOnContentUnlocked[i].SetActive(false);
				}
			}
			else if (!flag && m_starsText != null)
			{
				string arg = WPFMonoBehaviour.gameData.m_sandboxLevels.GetLevelData(m_sandboxIdentifier).m_starBoxCount.ToString();
				m_starsText.text = string.Format("{0}/{1}", 0, arg);
				for (int j = 0; j < hideOnContentLocked.Length; j++)
				{
					hideOnContentLocked[j].SetActive(false);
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
				GameObject gameObject = Instantiate<GameObject>(gameData.m_lpaUnlockDialog);
				TextDialog dialog = gameObject.GetComponent<TextDialog>();
				gameObject.transform.position = new Vector3(0f, 0f, -10f);
				button.UseAction<TextDialogAction>().Set(dialog, TextDialogAction.Kind.Open);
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
				string text = string.Format("[snout] {0}", cost);
				for (int i = 0; i < priceLabels.Length; i++)
				{
					priceLabels[i].text = text;
					TextMeshSpriteIcons.EnsureSpriteIcon(priceLabels[i]);
				}
			}
		}

		private void AddSandboxUnlockDialog(Button button, SandboxUnlockDialog dialog, string levelIdentifier, int price, Func<bool> requirements)
		{
			button.UseAction<SandboxLevelButtonAction>().Set(this, SandboxLevelButtonAction.Kind.OpenSandboxUnlockDialog);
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
			button.UseAction<SandboxLevelButtonAction>().Set(this, SandboxLevelButtonAction.Kind.OpenFieldOfDreamsShopPage);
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

		private static SandboxUnlockDialog sandboxUnlockDialog;

		private Button setTooltipButton;

		private TextMeshPro[] priceLabels;

		// Read by the PlayMode smoke test's SelectionButtonActionCheck, which
		// replays the MethodCaller.SetMethod calls this class made.
		internal SandboxSelector Selector => m_sandboxSelector;
	}
}
