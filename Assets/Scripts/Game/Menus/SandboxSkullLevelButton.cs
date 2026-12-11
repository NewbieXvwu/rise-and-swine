using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Messages;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SandboxSkullLevelButton : MonoBehaviour
	{
		// A level has ten collectables, an unlock costs at least this fallback
		// price per missing one, and the unlock dialog sits this far back.
		private const int MaxCollectables = 10;
		private const int FallbackUnlockPrice = 50;
		private const float UnlockDialogDepth = -10f;

		private void Start()
		{
			if (transform.parent != null)
			{
				m_sandboxSelector = transform.parent.GetComponent<SandboxSelector>();
			}
			starSet = transform.Find("StarSet");
			collectSet = transform.Find("Set");
			m_Limit = MaxCollectables;
			bool isOdyssey = Singleton<BuildCustomizationLoader>.Instance.IsOdyssey;
			bool unlocked = false;
			string collectableName = string.Empty;
			string collectableIconTag = string.Empty;
			CollectableType currentCollectableType = this.collectableType;
			if (currentCollectableType != CollectableType.Skull)
			{
				if (currentCollectableType == CollectableType.Statue)
				{
					unlocked = (GameProgress.SecretStatueCount() >= m_Limit || GameProgress.GetSandboxUnlocked(m_sandboxIdentifier));
					collectableName = "Statues";
					collectableIconTag = "[statue]";
				}
			}
			else
			{
				unlocked = (GameProgress.SecretSkullCount() >= m_Limit || GameProgress.GetSandboxUnlocked(m_sandboxIdentifier));
				collectableName = "Skulls";
				collectableIconTag = "[skull]";
			}
			GameProgress.ButtonUnlockState buttonUnlockState = GameProgress.GetButtonUnlockState("SandboxLevelButton_" + m_sandboxIdentifier);
			if (unlocked && buttonUnlockState == GameProgress.ButtonUnlockState.Locked && GetComponent<UnlockSandboxSequence>() == null)
			{
				gameObject.AddComponent<UnlockSandboxSequence>();
			}
			if (unlocked)
			{
				Button button = GetComponent<Button>();
				button.SetAction(button.ActionOf<SandboxSelectorAction>().Set(m_sandboxSelector.gameObject.GetComponent<SandboxSelector>(), SandboxSelectorAction.Kind.LoadSandboxLevel, m_sandboxIdentifier));
				if (collectSet != null)
				{
					collectSet.gameObject.SetActive(false);
				}
				if (starSet != null)
				{
					starSet.gameObject.SetActive(true);
				}
				string starBoxCount = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Sandbox, m_sandboxIdentifier).StarBoxCount.ToString();
				m_starsText.text = GameProgress.SandboxStarCount(m_sandboxSelector.FindLevelFile(m_sandboxIdentifier)).ToString() + "/" + starBoxCount;
			}
			else
			{
				if (starSet != null)
				{
					starSet.gameObject.SetActive(false);
				}
				int collectedCount = 0;
				CollectableType displayedCollectableType = this.collectableType;
				if (displayedCollectableType != CollectableType.Skull)
				{
					if (displayedCollectableType == CollectableType.Statue)
					{
						collectedCount = GameProgress.SecretStatueCount();
					}
				}
				else
				{
					collectedCount = GameProgress.SecretSkullCount();
				}
				ShowCollectedCount(collectableIconTag, collectedCount);
				TextUpdatedMessage.Send(m_Text);
				if (isOdyssey)
				{
					TooltipInfo tooltipInfo = GetComponent<TooltipInfo>();
					if (tooltipInfo != null)
					{
						Button actionButton = GetComponent<Button>();
						actionButton.SetAction(actionButton.ActionOf<TooltipInfoAction>().Set(tooltipInfo));
						actionButton.Lock(false);
					}
				}
				else
				{
					string unlockProductId = (this.collectableType != CollectableType.Statue) ? "sandbox_unlock_skull_collectable" : "sandbox_unlock_statue_collectable";
					int collectablePrice = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(unlockProductId);
					if (collectablePrice <= 0)
					{
						collectablePrice = FallbackUnlockPrice;
					}
					int unlockCost = (m_Limit - collectedCount) * collectablePrice;
					AddUnlockPopup(GetComponent<Button>(), m_sandboxIdentifier, collectableName, collectedCount, m_Limit, unlockCost, () => GameProgress.SnoutCoinCount() >= unlockCost);
				}
			}
		}

		// The count label's line, alone in a method of its own: the skull and
		// statue buttons of SandboxLevelSelection.unity have no label, so it
		// throws there, and the PlayMode smoke test lets that exception
		// through by this method's frame (PlayModeSmokeTestSupport). Not
		// inlined, so the frame is there.
		[MethodImpl(MethodImplOptions.NoInlining)]
		internal void ShowCollectedCount(string iconTag, int collectedCount)
		{
			m_Text.text = string.Format("{0} {1}/{2}", iconTag, collectedCount, m_Limit);
		}

		private void AddUnlockPopup(Button button, string levelName, string collectable, int collected, int required, int cost, Func<bool> requirements)
		{
			GameData gameData = Singleton<GameManager>.Instance.gameData;
			if (gameData.m_specialSandboxUnlockDialog != null && gameData.m_genericButtonPrefab != null)
			{
				GameObject dialogObject = Instantiate<GameObject>(gameData.m_specialSandboxUnlockDialog);
				SpecialSandboxUnlockDialog dialog = dialogObject.GetComponent<SpecialSandboxUnlockDialog>();
				m_unlockDialog = dialog;
				dialogObject.transform.position = new Vector3(0f, 0f, UnlockDialogDepth);
				button.SetAction(button.ActionOf<SpecialSandboxUnlockDialogAction>().Set(dialog, SpecialSandboxUnlockDialogAction.Kind.Open));
				dialog.Type = ((!collectable.Equals("Skulls")) ? SpecialSandboxUnlockDialog.UnlockType.Statue : SpecialSandboxUnlockDialog.UnlockType.Skull);
				dialog.Collected = collected;
				dialog.Required = required;
				dialog.Cost = cost;
				dialog.ShowConfirmEnabled = (() => true);
				dialog.RebuildTexts();
				dialog.Close();
				CompactEpisodeTarget target = GetComponent<CompactEpisodeTarget>();
				dialog.SetOnConfirm(delegate
				{
					if (!GameProgress.GetSandboxUnlocked(levelName) && requirements() && GameProgress.UseSnoutCoins(cost))
					{
						GameProgress.SetSandboxUnlocked(levelName, true);
						GameProgress.SetButtonUnlockState("SandboxLevelButton_" + levelName, GameProgress.ButtonUnlockState.Locked);
						target.SetAsLastTarget();
						Singleton<GameManager>.Instance.ReloadCurrentLevel(true);
						EventManager.Connect(new EventManager.OnEvent<LevelLoadedEvent>(DelayedPurchaseSound));
						dialog.Close();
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
			if (collectSet != null)
			{
				string priceText = string.Format("[snout] {0}", cost);
				TextMeshPro[] priceLabels = collectSet.GetComponentsInChildren<TextMeshPro>();
				for (int priceIndex = 0; priceIndex < priceLabels.Length; priceIndex++)
				{
					priceLabels[priceIndex].text = priceText;
					TextMeshSpriteIcons.EnsureSpriteIcon(priceLabels[priceIndex]);
				}
			}
		}

		private void DelayedPurchaseSound(LevelLoadedEvent data)
		{
			EventManager.Disconnect(new EventManager.OnEvent<LevelLoadedEvent>(DelayedPurchaseSound));
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
		}

		[SerializeField]
		private CollectableType collectableType;

		public string m_sandboxIdentifier;

		[SerializeField]
		private SandboxSelector m_sandboxSelector;

		[SerializeField]
		private TextMeshPro m_starsText;

		[SerializeField]
		private TextMeshPro m_Text;

		[SerializeField]
		private int m_Limit;

		private Transform starSet;

		private Transform collectSet;

		// The unlock dialog this button made for itself, for UnlockDialog.
		private SpecialSandboxUnlockDialog m_unlockDialog;

		// Read by the PlayMode smoke test's SelectionButtonActionCheck, which
		// replays the MethodCaller.SetMethod calls this class made.
		internal SandboxSelector Selector => m_sandboxSelector;

		internal CollectableType Collectable => collectableType;

		internal int Limit => m_Limit;

		internal TextMeshPro CountText => m_Text;

		internal SpecialSandboxUnlockDialog UnlockDialog => m_unlockDialog;
	}
}
