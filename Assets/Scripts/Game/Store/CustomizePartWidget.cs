using System;
using System.Collections.Generic;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class CustomizePartWidget : Widget
	{
		private void Start()
		{
			constructionUI = FindAnyObjectByType<ConstructionUI>();
			EventManager.Connect(new EventManager.OnEvent<PartSelectedEvent>(OnPartSelected));
			EventManager.Connect(new EventManager.OnEvent<LootCrateOpenDialog.LootCrateDelivered>(OnLootCrateDelivered));
			CreatePartListing();
			UpdateNewTagState();
			if (constructionUI != null)
			{
				ConstructionUI constructionUI = this.constructionUI;
				constructionUI.OnPartsUnlocked += new Action(OnPartsUnlocked);
			}
		}

		private void OnDestroy()
		{
			if (constructionUI != null)
			{
				ConstructionUI constructionUI = this.constructionUI;
				constructionUI.OnPartsUnlocked -= new Action(OnPartsUnlocked);
			}
			EventManager.Disconnect(new EventManager.OnEvent<PartSelectedEvent>(OnPartSelected));
			EventManager.Disconnect(new EventManager.OnEvent<LootCrateOpenDialog.LootCrateDelivered>(OnLootCrateDelivered));
		}

		private void OnPartsUnlocked()
		{
			CreatePartScope(FindAnyObjectByType<LevelManager>());
			partListing.SetPartScope(scope);
		}

		private void OnPartSelected(PartSelectedEvent evnt)
		{
			// The part listing still centres on a part type until I2-5c of the
			// resource IDs note; an ID without one (a mod's part) is Unknown.
			LegacyPartIds.TryToLegacy(evnt.partId, out centerPart);
		}

		private void OnLootCrateDelivered(LootCrateOpenDialog.LootCrateDelivered data)
		{
			UpdateNewTagState();
		}

		public void OpenCustomizationForPart(BasePart part, Action<BasePart.PartType> onClose = null)
		{
			onPartListClose = onClose;
			if (part)
			{
				centerPart = part.m_partType;
			}
			OpenPartList();
		}

		public void ClosePastList()
		{
			onPartListClose = null;
			if (closeButton != null)
			{
				closeButton.Activate();
			}
		}

		public void OpenPartList()
		{
			if (constructionUI != null)
			{
				constructionUI.SetEnabled(false, false);
			}
			if (partListing == null)
			{
				CreatePartListing();
			}
			LevelManager levelManager = FindAnyObjectByType<LevelManager>();
			LevelManager.GameState previousState = LevelManager.GameState.Building;
			if (levelManager != null)
			{
				previousState = levelManager.gameState;
				levelManager.SetGameState(LevelManager.GameState.CustomizingPart);
			}
			partListing.CenterOnPart(centerPart);
			partListing.Open(delegate
			{
				if (constructionUI != null)
				{
					constructionUI.SetEnabled(true, true);
					levelManager.SetGameState(previousState);
				}
				UpdateNewTagState();
			});
			if (customizeMenu == null)
			{
				customizeMenu = gameObject.AddComponent<CustomizePartUI>();
			}
			customizeMenu.customPartWidget = this;
			customizeMenu.InitButtons(partListing, onPartListClose);
			centerPart = BasePart.PartType.Unknown;
		}

		private void CreatePartListing()
		{
			if (partListing != null)
			{
				return;
			}
			partListing = PartListing.Create();
			partListing.transform.parent = transform.parent.parent;
			partListing.Close();
			if (scope == null)
			{
				CreatePartScope(FindAnyObjectByType<LevelManager>());
			}
			partListing.SetPartScope(scope);
		}

		private void CreatePartScope(LevelManager levelManager)
		{
			if (levelManager == null)
			{
				return;
			}
			scope = new List<BasePart.PartType>();
			for (int i = 0; i < levelManager.ConstructionUI.PartDescriptors.Count; i++)
			{
				scope.Add(levelManager.ConstructionUI.PartDescriptors[i].part.m_partType);
			}
			for (int j = 0; j < levelManager.ConstructionUI.UnlockedParts.Count; j++)
			{
				if (!scope.Contains(levelManager.ConstructionUI.UnlockedParts[j].part.m_partType))
				{
					scope.Add(levelManager.ConstructionUI.UnlockedParts[j].part.m_partType);
				}
			}
		}

		private bool IsRaceLevelUnlocked(BasePart.PartType type)
		{
			int starCount = GameProgress.GetAllStars() + GameProgress.GetRaceLevelUnlockedStars();
			string currentLevelIdentifier = Singleton<GameManager>.Instance.CurrentLevelIdentifier;
			RaceLevels.LevelUnlockablePartsData levelUnlockableData = WPFMonoBehaviour.gameData.m_raceLevels.GetLevelUnlockableData(currentLevelIdentifier);
			foreach (RaceLevels.UnlockableTier unlockableTier in levelUnlockableData.m_tiers)
			{
				if (unlockableTier.m_part == type)
				{
					return starCount >= unlockableTier.m_starLimit;
				}
			}
			return true;
		}

		public void UpdateNewTagState()
		{
			newTag.SetActive(NewPartsInScope());
		}

		private bool NewPartsInScope()
		{
			if (scope == null)
			{
				return CustomizationManager.HasNewParts();
			}
			for (int i = 0; i < scope.Count; i++)
			{
				List<BasePart> customParts = CustomizationManager.GetCustomParts(scope[i], false);
				for (int j = 0; j < customParts.Count; j++)
				{
					if (CustomizationManager.IsPartNew(customParts[j]))
					{
						return true;
					}
				}
			}
			return false;
		}

		[HideInInspector]
		public Button closeButton;

		[SerializeField]
		private GameObject newTag;

		private PartListing partListing;

		private ConstructionUI constructionUI;

		private CustomizePartUI customizeMenu;

		private BasePart.PartType centerPart;

		private List<BasePart.PartType> scope;

		private Action<BasePart.PartType> onPartListClose;
	}
}
