using System;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Menus
{
	public class InGameBuildMenu : WPFMonoBehaviour
	{
		public GameObject SuperBuildSelection
		{
			get
			{
				return superBuildSelection;
			}
		}

		public GameObject AutoBuildButton
		{
			get
			{
				return autoBuildButton;
			}
		}

		public GameObject TutorialButton
		{
			get
			{
				return tutorialButton;
			}
		}

		public GameObject PlayButton
		{
			get
			{
				return playButton;
			}
		}

		public PowerupButton NightVisionButton
		{
			get
			{
				return nightVisionButton;
			}
		}

		public PowerupButton SuperBluePrintButton
		{
			get
			{
				return superBlueprintButton;
			}
		}

		public PowerupButton TurboChargeButton
		{
			get
			{
				return turboChargeButton;
			}
		}

		public PowerupButton SuperMagnetButton
		{
			get
			{
				return superMagnetButton;
			}
		}

		public PowerupButton SuperGlueButton
		{
			get
			{
				return superGlueButton;
			}
		}

		public ToolboxButton ToolboxButton
		{
			get
			{
				return toolboxButton;
			}
		}

		public PartSelector PartSelector
		{
			get
			{
				return partSelector;
			}
		}

		public PigMechanic PigMechanic
		{
			get
			{
				return pigMechanic;
			}
		}

		private void Awake()
		{
			EventManager.Connect<PartPlacedEvent>(new EventManager.OnEvent<PartPlacedEvent>(OnPartPlaced));
			EventManager.Connect<PartRemovedEvent>(new EventManager.OnEvent<PartRemovedEvent>(OnPartRemoved));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect<PartPlacedEvent>(new EventManager.OnEvent<PartPlacedEvent>(OnPartPlaced));
			EventManager.Disconnect<PartRemovedEvent>(new EventManager.OnEvent<PartRemovedEvent>(OnPartRemoved));
		}

		private void OnPartRemoved(PartRemovedEvent data)
		{
			if (data.partType == BasePart.PartType.Egg && !WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.HasPart(BasePart.PartType.Egg, BasePart.PartTier.Legendary) && WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.HasAlienGlue)
			{
				WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.RemoveSuperGlue();
			}
		}

		private void OnPartPlaced(PartPlacedEvent data)
		{
			if (data.partType == BasePart.PartType.Egg && data.partTier == BasePart.PartTier.Legendary && !WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.HasSuperGlue)
			{
				WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.ApplySuperGlue(Glue.Type.Alien);
			}
		}

		private void Start()
		{
			if (WPFMonoBehaviour.levelManager)
			{
				superGlueButton.SetAvailable(WPFMonoBehaviour.levelManager.SuperGlueAllowed);
				superMagnetButton.SetAvailable(WPFMonoBehaviour.levelManager.SuperMagnetAllowed);
				turboChargeButton.SetAvailable(WPFMonoBehaviour.levelManager.TurboChargeAllowed);
				superBlueprintButton.SetAvailable(WPFMonoBehaviour.levelManager.SuperBluePrintsAllowed);
				nightVisionButton.SetAvailable(WPFMonoBehaviour.levelManager.m_darkLevel);
			}
		}

		private void UpdatePowerupCountLabel(PowerupButton powerupButton, int amount)
		{
			string text = (amount != 0 || !Singleton<ShopManager>.IsInstantiated()) ? amount.ToString() : string.Empty;
			powerupButton.SetText(text);
		}

		private void OnEnable()
		{
			if (WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.HasPart(BasePart.PartType.Egg, BasePart.PartTier.Legendary))
			{
				WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.ApplySuperGlue(Glue.Type.Alien);
			}
			UpdatePowerupCountLabel(superBlueprintButton, GameProgress.BluePrintCount());
			UpdatePowerupCountLabel(superGlueButton, GameProgress.SuperGlueCount());
			UpdatePowerupCountLabel(superMagnetButton, GameProgress.SuperMagnetCount());
			UpdatePowerupCountLabel(turboChargeButton, GameProgress.TurboChargeCount());
			UpdatePowerupCountLabel(nightVisionButton, GameProgress.NightVisionCount());
			if (WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.ContraptionProto)
			{
				superGlueButton.SetUsedState(WPFMonoBehaviour.levelManager.ContraptionProto.HasRegularGlue);
				superMagnetButton.SetUsedState(WPFMonoBehaviour.levelManager.ContraptionProto.HasSuperMagnet);
				turboChargeButton.SetUsedState(WPFMonoBehaviour.levelManager.ContraptionProto.HasTurboCharge);
				nightVisionButton.SetUsedState(WPFMonoBehaviour.levelManager.ContraptionProto.HasNightVision);
			}
			else
			{
				superGlueButton.SetUsedState(false);
				superMagnetButton.SetUsedState(false);
				turboChargeButton.SetUsedState(false);
				nightVisionButton.SetUsedState(false);
			}
			bool @bool = GameProgress.GetBool(Singleton<GameManager>.Instance.CurrentSceneName + "_autobuild_available", false, GameProgress.Location.Local, null);
			superBlueprintButton.SetUsedState(@bool);
			SetSuperAutoBuildAvailable(@bool);
			EventManager.Connect<InGameBuildMenu.AutoBuildEvent>(new EventManager.OnEvent<InGameBuildMenu.AutoBuildEvent>(SetSuperAutoBuildButtonAmount));
			EventManager.Connect<InGameBuildMenu.ApplySuperGlueEvent>(new EventManager.OnEvent<InGameBuildMenu.ApplySuperGlueEvent>(SetSuperGlueButtonAmount));
			EventManager.Connect<InGameBuildMenu.ApplySuperMagnetEvent>(new EventManager.OnEvent<InGameBuildMenu.ApplySuperMagnetEvent>(SetSuperMagnetButtonAmount));
			EventManager.Connect<InGameBuildMenu.ApplyTurboChargeEvent>(new EventManager.OnEvent<InGameBuildMenu.ApplyTurboChargeEvent>(SetTurboChargeButtonAmount));
			EventManager.Connect<InGameBuildMenu.ApplyNightVisionEvent>(new EventManager.OnEvent<InGameBuildMenu.ApplyNightVisionEvent>(SetNightVisionButtonAmount));
			OnPurchaseSucceeded component = superGlueButton.GetComponent<OnPurchaseSucceeded>();
			if (component != null)
			{
				component.buildMenu = this;
			}
			component = superMagnetButton.GetComponent<OnPurchaseSucceeded>();
			if (component != null)
			{
				component.buildMenu = this;
			}
			component = turboChargeButton.GetComponent<OnPurchaseSucceeded>();
			if (component != null)
			{
				component.buildMenu = this;
			}
			component = nightVisionButton.GetComponent<OnPurchaseSucceeded>();
			if (component != null)
			{
				component.buildMenu = this;
			}
			component = superBlueprintButton.GetComponent<OnPurchaseSucceeded>();
			if (component != null)
			{
				component.buildMenu = this;
			}
		}

		private void OnDisable()
		{
			EventManager.Disconnect<InGameBuildMenu.AutoBuildEvent>(new EventManager.OnEvent<InGameBuildMenu.AutoBuildEvent>(SetSuperAutoBuildButtonAmount));
			EventManager.Disconnect<InGameBuildMenu.ApplySuperGlueEvent>(new EventManager.OnEvent<InGameBuildMenu.ApplySuperGlueEvent>(SetSuperGlueButtonAmount));
			EventManager.Disconnect<InGameBuildMenu.ApplySuperMagnetEvent>(new EventManager.OnEvent<InGameBuildMenu.ApplySuperMagnetEvent>(SetSuperMagnetButtonAmount));
			EventManager.Disconnect<InGameBuildMenu.ApplyTurboChargeEvent>(new EventManager.OnEvent<InGameBuildMenu.ApplyTurboChargeEvent>(SetTurboChargeButtonAmount));
			EventManager.Disconnect<InGameBuildMenu.ApplyNightVisionEvent>(new EventManager.OnEvent<InGameBuildMenu.ApplyNightVisionEvent>(SetNightVisionButtonAmount));
		}

		public void SetSuperAutoBuildAvailable(bool available)
		{
			if (available)
			{
				autoBuildButton.gameObject.SetActive(false);
				superBuildSelection.gameObject.SetActive(true);
			}
		}

		public void RefreshPowerUpCounts()
		{
			SetSuperAutoBuildButtonAmount(new InGameBuildMenu.AutoBuildEvent(GameProgress.BluePrintCount(), false));
			SetSuperGlueButtonAmount(new InGameBuildMenu.ApplySuperGlueEvent(GameProgress.SuperGlueCount(), false));
			SetSuperMagnetButtonAmount(new InGameBuildMenu.ApplySuperMagnetEvent(GameProgress.SuperMagnetCount(), false));
			SetTurboChargeButtonAmount(new InGameBuildMenu.ApplyTurboChargeEvent(GameProgress.TurboChargeCount(), false));
			SetNightVisionButtonAmount(new InGameBuildMenu.ApplyNightVisionEvent(GameProgress.NightVisionCount(), false));
		}

		private void SetSuperAutoBuildButtonAmount(InGameBuildMenu.AutoBuildEvent eventData)
		{
			UpdatePowerupCountLabel(superBlueprintButton, eventData.availableBlueprints);
			superBlueprintButton.SetUsedState(eventData.usedState);
		}

		private void SetSuperGlueButtonAmount(InGameBuildMenu.ApplySuperGlueEvent eventData)
		{
			UpdatePowerupCountLabel(superGlueButton, eventData.availableSuperGlue);
			superGlueButton.SetUsedState(eventData.usedState);
		}

		private void SetSuperMagnetButtonAmount(InGameBuildMenu.ApplySuperMagnetEvent eventData)
		{
			UpdatePowerupCountLabel(superMagnetButton, eventData.availableSuperMagnet);
			superMagnetButton.SetUsedState(eventData.usedState);
		}

		private void SetTurboChargeButtonAmount(InGameBuildMenu.ApplyTurboChargeEvent eventData)
		{
			UpdatePowerupCountLabel(turboChargeButton, eventData.availableTurboCharge);
			turboChargeButton.SetUsedState(eventData.usedState);
		}

		private void SetNightVisionButtonAmount(InGameBuildMenu.ApplyNightVisionEvent eventData)
		{
			UpdatePowerupCountLabel(nightVisionButton, eventData.availableNightVision);
			nightVisionButton.SetUsedState(eventData.usedState);
		}

		[SerializeField]
		private PartSelector partSelector;

		[SerializeField]
		private PowerupButton superGlueButton;

		[SerializeField]
		private PowerupButton superMagnetButton;

		[SerializeField]
		private PowerupButton turboChargeButton;

		[FormerlySerializedAs("superBluePrintButton")]
		[SerializeField]
		private PowerupButton superBlueprintButton;

		[SerializeField]
		private PowerupButton nightVisionButton;

		[SerializeField]
		private ToolboxButton toolboxButton;

		[SerializeField]
		private PigMechanic pigMechanic;

		[SerializeField]
		private GameObject tutorialButton;

		[SerializeField]
		private GameObject autoBuildButton;

		[SerializeField]
		private GameObject superBuildSelection;

		[SerializeField]
		private GameObject playButton;

		public struct AutoBuildEvent : EventManager.Event
		{
			public AutoBuildEvent(int availableBlueprints, bool usedState)
			{
				this.availableBlueprints = availableBlueprints;
				this.usedState = usedState;
			}

			public int availableBlueprints;

			public bool usedState;
		}

		public struct ApplySuperGlueEvent : EventManager.Event
		{
			public ApplySuperGlueEvent(int availableSuperGlue, bool usedState)
			{
				this.availableSuperGlue = availableSuperGlue;
				this.usedState = usedState;
			}

			public int availableSuperGlue;

			public bool usedState;
		}

		public struct ApplySuperMagnetEvent : EventManager.Event
		{
			public ApplySuperMagnetEvent(int availableSuperMagnet, bool usedState)
			{
				this.availableSuperMagnet = availableSuperMagnet;
				this.usedState = usedState;
			}

			public int availableSuperMagnet;

			public bool usedState;
		}

		public struct ApplyTurboChargeEvent : EventManager.Event
		{
			public ApplyTurboChargeEvent(int availableTurboCharge, bool usedState)
			{
				this.availableTurboCharge = availableTurboCharge;
				this.usedState = usedState;
			}

			public int availableTurboCharge;

			public bool usedState;
		}

		public struct ApplyNightVisionEvent : EventManager.Event
		{
			public ApplyNightVisionEvent(int availableNightVision, bool usedState)
			{
				this.availableNightVision = availableNightVision;
				this.usedState = usedState;
			}

			public int availableNightVision;

			public bool usedState;
		}
	}
}
