using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public partial class WorkshopMenu : MonoBehaviour
	{
		public static bool FirstLootCrateCollected
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.CollectedFirstLootCrate, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.CollectedFirstLootCrate, value, GameProgress.Location.Local);
			}
		}

		public static bool AnyLootCrateCollected
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.AnyLootCrateCollected, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.AnyLootCrateCollected, value, GameProgress.Location.Local);
			}
		}

		private bool IsMachineLocked
		{
			get
			{
				return machineIsLocked || introPlaying;
			}
		}

		private SpriteText MachineLabel
		{
			get
			{
				return (!IsAlienMachine) ? normalMachineLabel : alienMachineLabel;
			}
		}

		private bool IsAlienMachine
		{
			get
			{
				return alienConverter.IsAlienMachine;
			}
		}

		private void Awake()
		{
			gameData = WPFMonoBehaviour.gameData;
			AlienCraftingMachineConverter beginUpgradeConverter = alienConverter;
			beginUpgradeConverter.OnBeginUpgrade += new Action(OnUpgradeMachineBegin);
			AlienCraftingMachineConverter behindCurtainConverter = alienConverter;
			behindCurtainConverter.OnMachineBehindCurtain += new Action(OnMachineBehindCurtain);
			AlienCraftingMachineConverter endUpgradeConverter = alienConverter;
			endUpgradeConverter.OnEndUpgrade += new Action(OnUpgradeMachineEnd);
			Transform partListTransform = base.transform.Find("LowerRightButtons/PartList");
			if (partListTransform != null)
			{
				partListingButton = partListTransform.GetComponent<CustomizePartWidget>();
			}
			else
			{
				Debug.LogError("WorkshopMenu: no LowerRightButtons/PartList child", this);
			}
			commonPrice = Singleton<GameConfigurationManager>.Instance.GetValue<int>(WorkshopMenu.CRAFT_PRICE_CONFIG_KEY, BasePart.PartTier.Common.ToString());
			rarePrice = Singleton<GameConfigurationManager>.Instance.GetValue<int>(WorkshopMenu.CRAFT_PRICE_CONFIG_KEY, BasePart.PartTier.Rare.ToString());
			epicPrice = Singleton<GameConfigurationManager>.Instance.GetValue<int>(WorkshopMenu.CRAFT_PRICE_CONFIG_KEY, BasePart.PartTier.Epic.ToString());
			ShopManager.onPurchaseSucceeded += OnItemPurchase;
			KeyListener.keyReleased += HandleKeyReleased;
			WorkshopMenu.isDestroyed = false;
		}

		private void OnUpgradeMachineBegin()
		{
			machineIsLocked = true;
		}

		private void OnMachineBehindCurtain()
		{
			UpdateLiquidTank((float)currentMachineScrapAmount, (float)AlienCustomizationManager.GetPrice(), false);
			UpdateAlienPartSilhouette();
		}

		private void OnUpgradeMachineEnd()
		{
			machineIsLocked = false;
			machineAnimation.State.End += OnMachineAnimationEnd;
			machineAnimation.State.Start += OnMachineAnimationStart;
			machineAnimation.State.Event += OnAnimationEvent;
		}

		private void HandleKeyReleased(KeyCode obj)
		{
			if (obj == KeyCode.Escape && !machineIsLocked)
			{
				Singleton<GameManager>.Instance.LoadEpisodeSelection(true);
			}
		}

		private void OnItemPurchase(ShopProduct type)
		{
			if (type == ShopProduct.WoodenLootCrate || type == ShopProduct.MetalLootCrate || type == ShopProduct.GoldenLootCrate)
			{
				partListingButton.UpdateNewTagState();
			}
		}

		private void OnEnable()
		{
			EventManager.Connect(this, new EventManager.OnEvent<CraftingMachineEvent>(OnCraftingMachineEvent));
			if (machineIdleLoop != null)
			{
				AudioSource idleLoopSource = machineIdleLoop.GetComponent<AudioSource>();
				if (idleLoopSource != null)
				{
					AudioOutput.Play(idleLoopSource);
				}
			}
		}

		private void Start()
		{
			CoroutineRunner.Instance.StartCoroutine(Init());
		}

		private IEnumerator Init()
		{
			if (alienConverter.IsAlienMachine && alienConverter.RoutineShown)
			{
				alienConverter.ConvertToAlien();
				UpdateAlienPartSilhouette();
				UpdateLiquidTank((float)currentMachineScrapAmount, (float)AlienCustomizationManager.GetPrice(), true);
			}
			SetMachineScrapAmount(GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null));
			currentMachineScrapAmount = targetMachineScrapAmount;
			UpdateMachineScrapLabel();
			pullChainButton.LockDragging(true);
			pullChainButton.SetPositionOffset(Vector3.up * 10f);
			machineAnimation.State.End += OnMachineAnimationEnd;
			machineAnimation.State.Start += OnMachineAnimationStart;
			machineAnimation.State.Event += OnAnimationEvent;
			SetMachineAnimation(introAnimationName, false, false, true);
			machineAnimation.TimeScale = 0f;
			yield return new WaitForSeconds(0.1f);
			if (WorkshopMenu.isDestroyed)
			{
				yield break;
			}
			machineAnimation.TimeScale = 1f;
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.machineIntro);
			int idleAnimationIndex = (int)GetPartTierFromAmount(GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null));
			SetMachineAnimation(idleAnimationNames[idleAnimationIndex], true, true, true);
			if (collectRewardButton != null)
			{
				collectRewardButton.SetActive(false);
			}
			yield return new WaitForSeconds(1f);
			if (WorkshopMenu.isDestroyed)
			{
				yield break;
			}
			SetMachineIdleSound(idleAnimationIndex);
			float remainingChainOffsetFactor = 1f;
			while (remainingChainOffsetFactor > 0f)
			{
				remainingChainOffsetFactor -= Time.deltaTime;
				pullChainButton.SetPositionOffset(Vector3.up * remainingChainOffsetFactor * 10f);
				yield return null;
				if (WorkshopMenu.isDestroyed)
				{
					yield break;
				}
			}
			pullChainButton.LockDragging(false);
			introPlaying = false;
			yield break;
		}

		private void OnDestroy()
		{
			WorkshopMenu.isDestroyed = true;
			// BackgroundMask keeps a static stack of layers across scenes. Left while the
			// reward is up, the menu used to release its layer only when the next level-up
			// reached its dead LevelUpEvent handler; now that the handler ends with the
			// menu, release it here, or every later popup leaves the screen darkened.
			if (m_rewardMaskShown)
			{
				BackgroundMask.Show(false, this, "Popup", null, Vector3.back, true);
				m_rewardMaskShown = false;
			}
			machineAnimation.State.End -= OnMachineAnimationEnd;
			machineAnimation.State.Start -= OnMachineAnimationStart;
			machineAnimation.State.Event -= OnAnimationEvent;
			AlienCraftingMachineConverter beginUpgradeConverter = alienConverter;
			beginUpgradeConverter.OnBeginUpgrade -= new Action(OnUpgradeMachineBegin);
			AlienCraftingMachineConverter behindCurtainConverter = alienConverter;
			behindCurtainConverter.OnMachineBehindCurtain -= new Action(OnMachineBehindCurtain);
			AlienCraftingMachineConverter endUpgradeConverter = alienConverter;
			endUpgradeConverter.OnEndUpgrade -= new Action(OnUpgradeMachineEnd);
			ShopManager.onPurchaseSucceeded -= OnItemPurchase;
			KeyListener.keyReleased -= HandleKeyReleased;
		}

		private void OnDisable()
		{
			EventManager.Disconnect(new EventManager.OnEvent<CraftingMachineEvent>(OnCraftingMachineEvent));
		}

		private void OnCraftingMachineEvent(CraftingMachineEvent data)
		{
			SetMachineScrapAmount(GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null));
		}

		public void OpenShop()
		{
			if (IsMachineLocked)
			{
				return;
			}
			SetActive(false);
			Singleton<ShopManager>.Instance.OpenShopPage(delegate
			{
				SetActive(true);
			}, "LootCrates");
		}

		private void SetActive(bool active)
		{
			foreach (GameObject workshopObject in hideObjects)
			{
				if (workshopObject)
				{
					workshopObject.SetActive(active);
				}
			}
			gameObject.SetActive(active);
		}

		public void OpenPartList()
		{
			if (pullLeverButton.IsActivating || (IsMachineLocked && !waitingAnimationToEnd.Equals(introAnimationName)))
			{
				return;
			}
			if (partListingButton)
			{
				partListingButton.OpenPartList();
			}
		}

		public void GoBack()
		{
			if (IsMachineLocked && !waitingAnimationToEnd.Equals(introAnimationName))
			{
				return;
			}
			if ((Singleton<GameManager>.Instance.GetPrevGameState() == GameManager.GameState.LevelSelection || Singleton<GameManager>.Instance.GetPrevGameState() == GameManager.GameState.Level) && Singleton<GameManager>.Instance.CurrentEpisode != string.Empty)
			{
				Singleton<GameManager>.Instance.LoadLevelSelection(Singleton<GameManager>.Instance.CurrentEpisode, true);
			}
			else
			{
				Singleton<GameManager>.Instance.LoadEpisodeSelection(true);
			}
		}

		private void Update()
		{
			if (machineArrow != null)
			{
				float stutteringTargetAngle = machineArrowTargetAngle + 360f + (FloatMath.Sin(Time.time * machineArrowStutterStrength) + FloatMath.Sin(Time.time * 2f * machineArrowStutterStrength) * machineArrowStutterStrength * 0.4f);
				Vector3 targetEulerAngles = Vector3.forward * Mathf.Clamp(stutteringTargetAngle, 1f, 359f);
				arrowAngleFade += GameTime.DeltaTime;
				machineArrow.localEulerAngles = Vector3.Lerp(Vector3.forward * machineArrowFromAngle, targetEulerAngles, arrowAngleFade);
			}
			if (targetMachineScrapAmount != currentMachineScrapAmount && Time.realtimeSinceStartup >= nextLabelUpdate)
			{
				nextLabelUpdate = Time.realtimeSinceStartup + SoftCurrencyButton.updateInterval;
				int scrapIncrement = SoftCurrencyButton.GetDeltaAmount(currentMachineScrapAmount, targetMachineScrapAmount);
				if (currentMachineScrapAmount < targetMachineScrapAmount)
				{
					currentMachineScrapAmount += scrapIncrement;
				}
				else if (currentMachineScrapAmount > targetMachineScrapAmount)
				{
					currentMachineScrapAmount -= scrapIncrement;
				}
				UpdateMachineScrapLabel();
			}
			if (!IsMachineLocked && queuedAddScrapActions > 0)
			{
				queuedAddScrapActions--;
				AddScrap(0);
			}
		}

		private void ShowGetMoreScrapDialog(int missingScrapAmount, BasePart.PartTier nextTier)
		{
			GameData dialogGameData = Singleton<GameManager>.Instance.gameData;
			int coinsPerScrap = Singleton<GameConfigurationManager>.Instance.GetValue<int>("scrap_to_coin_value", "value");
			if (coinsPerScrap > 0)
			{
				int coinCost = missingScrapAmount * coinsPerScrap;
				if (getMoreScrapDialog == null && dialogGameData.m_getMoreScrapDialog != null)
				{
					GameObject dialogObject = Instantiate<GameObject>(dialogGameData.m_getMoreScrapDialog);
					dialogObject.transform.position = new Vector3(0f, 0f, -15f);
					getMoreScrapDialog = dialogObject.GetComponent<GetMoreScrapDialog>();
				}
				if (getMoreScrapDialog != null)
				{
					getMoreScrapDialog.SetScrapAmount(missingScrapAmount, nextTier);
					getMoreScrapDialog.ConfirmButtonText = string.Format("[snout] {0}", coinCost);
					getMoreScrapDialog.ShowConfirmEnabled = (() => true);
					getMoreScrapDialog.Close();
					getMoreScrapDialog.SetOnConfirm(delegate
					{
						if (GameProgress.UseSnoutCoins(coinCost))
						{
							Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
							GameProgress.AddScrap(missingScrapAmount);
							SnoutButton.Instance.UpdateAmount(false);
							AddScrap(0);
							getMoreScrapDialog.Close();
						}
						else
						{
							getMoreScrapDialog.Close();
							NotEnoughCoinsPopup.Show();
						}
					});
					getMoreScrapDialog.Open();
				}
			}
		}

		private IEnumerator WaitForReward(GameObject reward, int exp)
		{
			Transform[] rewardTransforms = reward.GetComponentsInChildren<Transform>();
			foreach (Transform rewardTransform in rewardTransforms)
			{
				rewardTransform.gameObject.layer = LayerMask.NameToLayer("Default");
			}
			MeshRenderer[] rewardRenderers = reward.GetComponentsInChildren<MeshRenderer>();
			foreach (MeshRenderer rewardRenderer in rewardRenderers)
			{
				rewardRenderer.sortingLayerName = "Default";
				rewardRenderer.sortingOrder = 0;
			}
			reward.SetActive(false);
			float remainingWait = 1f;
			while (remainingWait > 0f)
			{
				remainingWait -= Time.deltaTime;
				yield return null;
			}
			reward.SetActive(true);
			remainingWait = 6.18f;
			while (remainingWait > 0f)
			{
				remainingWait -= Time.deltaTime;
				yield return null;
			}
			if (IsAlienMachine)
			{
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.alienMachineReveal);
			}
			foreach (MeshRenderer rewardRenderer in rewardRenderers)
			{
				rewardRenderer.sortingLayerName = "Popup";
				rewardRenderer.sortingOrder = 0;
			}
			reward.transform.ResetPosition(TransformCategory.Axis.Z);
			BackgroundMask.Show(true, this, "Popup", null, Vector3.forward, true);
			m_rewardMaskShown = true;
			ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, true, false);
			foreach (Transform rewardTransform in rewardTransforms)
			{
				rewardTransform.gameObject.layer = LayerMask.NameToLayer("HUD");
			}
			yield return new WaitForSeconds(2f);
			if (PlayerProgressBar.Instance)
			{
				PlayerProgressBar.Instance.AddParticles(reward, exp, 0f, 0f, delegate (bool active)
				{
					if (active)
					{
						ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, true, true);
					}
				});
			}
			if (collectRewardButton != null)
			{
				collectRewardButton.SetActive(true);
			}
			// Only CollectReward disconnects. Left while the reward is up (the settings
			// panel's debug menu loads another scene), the dead menu used to get the next
			// level-up: it showed the snout coins on the live resource bar and then threw
			// MissingReferenceException, which skipped the rest of
			// PlayerProgress.CheckLevelUp and every LevelUpEvent handler after it.
			EventManager.Connect(this, new EventManager.OnEvent<LevelUpEvent>(OnPlayerLevelUp));
			yield break;
		}

#if UNITY_EDITOR
		// Shows a reward as crafting does, without the crafting, for the smoke test
		// that leaves the Workshop while the reward is up.
		internal void ShowRewardForTests(GameObject reward)
		{
			StartCoroutine(WaitForReward(reward, 0));
		}
#endif

		private void OnPlayerLevelUp(LevelUpEvent data)
		{
			CollectReward(false);
		}

		public void CollectReward(bool hideProgressBar = true)
		{
			EventManager.Disconnect(new EventManager.OnEvent<LevelUpEvent>(OnPlayerLevelUp));
			if (collectRewardButton != null)
			{
				collectRewardButton.SetActive(false);
			}
			if (rewardGameObject != null)
			{
				Destroy(rewardGameObject);
			}
			machineIsLocked = false;
			BackgroundMask.Show(false, this, "Popup", null, Vector3.back, true);
			m_rewardMaskShown = false;
			if (hideProgressBar)
			{
				ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, false, true);
			}
			ResourceBar.Instance.ShowItem(ResourceBar.Item.SnoutCoin, true, true);
			SetMachineAnimation(hideRewardAnimationName, false, false, true);
			partListingButton.UpdateNewTagState();
			if (!IsAlienMachine)
			{
				customizationsFullCheck.Check();
			}
			else
			{
				UpdateAlienPartSilhouette();
			}
			alienConverter.Check();
		}

		public static string CRAFT_PRICE_CONFIG_KEY = "part_crafting_prices";

		public static string SALVAGE_PRICE_CONFIG_KEY = "part_salvage_rewards";

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			WorkshopMenu.isDestroyed = true;
		}

		public static bool isDestroyed = true;

		[SerializeField]
		private SpriteText normalMachineLabel;

		[SerializeField]
		private SpriteText alienMachineLabel;

		[SerializeField]
		private Transform machineArrow;

		[SerializeField]
		private GameObject collectRewardButton;

		[SerializeField]
		private GameObject[] lootRewardBackgrounds;

		[SerializeField]
		private GameObject checkMark;

		[SerializeField]
		private GameObject rewardSpawnRoot;

		[SerializeField]
		private GameObject[] hideObjects;

		[SerializeField]
		private SpineCompactPlayback machineAnimation;

		[SerializeField]
		private string introAnimationName;

		[SerializeField]
		private string hideRewardAnimationName;

		[SerializeField]
		private string meterFillAnimationName;

		[SerializeField]
		private string resetAnimationName;

		[SerializeField]
		private string craftAnimationName;

		[SerializeField]
		private string slimeCraftAnimationName;

		[SerializeField]
		private string chainPullAnimationName;

		[SerializeField]
		private string insufficientScrapAnimationName;

		[SerializeField]
		private string[] feedAnimationNames;

		[SerializeField]
		private string[] idleAnimationNames;

		[SerializeField]
		private GameObject[] nutPrefabs;

		[SerializeField]
		private Transform nutRootUpper;

		[SerializeField]
		private Transform nutRootLower;

		[SerializeField]
		private PullButton pullChainButton;

		[SerializeField]
		private PullButton pullLeverButton;

		[SerializeField]
		private PartListing partListing;

		[SerializeField]
		private ParticleSystem machineDropEffect;

		[SerializeField]
		private ParticleSystem machineCraftEmptyEffect;

		[SerializeField]
		private ParticleSystem machineSmokePuffEffect;

		[SerializeField]
		private CustomizationsFullCheck customizationsFullCheck;

		private CustomizePartWidget partListingButton;

		[SerializeField]
		private AlienCraftingMachineConverter alienConverter;

		[SerializeField]
		private Transform liquidFillOverride;

		[SerializeField]
		private float maxFill;

		[SerializeField]
		private CustomShaderSprite nextAlienPartIcon;

		[SerializeField]
		private string alienSkinName;

		private GameData gameData;

		private bool machineIsLocked = true;

		private bool m_rewardMaskShown;

		private bool introPlaying = true;

		private string waitingAnimationToEnd = string.Empty;

		private float machineArrowFromAngle;

		private float machineArrowTargetAngle;

		private float machineArrowStutterStrength = 1f;

		private GameObject rewardGameObject;

		private int queuedAddScrapActions;

		private GetMoreScrapDialog getMoreScrapDialog;

		private int commonPrice;

		private int rarePrice;

		private int epicPrice;

		private int targetMachineScrapAmount;

		private int currentMachineScrapAmount;

		protected float nextLabelUpdate;

		private GameObject machineIdleLoop;

		private int partsCraftedWhileInScreen;

		private float arrowAngleFade;

		public enum CraftingMachineAction
		{
			None,
			Idle,
			ResetScrap,
			AddScrap,
			RemoveScrap,
			CraftPart
		}

		public struct CraftingMachineEvent : EventManager.Event
		{
			public CraftingMachineEvent(CraftingMachineAction action, int scrapAmountInMachine = 0)
			{
				this.action = action;
				this.scrapAmountInMachine = scrapAmountInMachine;
			}

			public CraftingMachineAction action;

			public int scrapAmountInMachine;
		}
	}
}
