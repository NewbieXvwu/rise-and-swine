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
				return m_superBuildSelection;
			}
		}

		public GameObject AutoBuildButton
		{
			get
			{
				return m_autoBuildButton;
			}
		}

		public GameObject TutorialButton
		{
			get
			{
				return m_tutorialButton;
			}
		}

		public GameObject PlayButton
		{
			get
			{
				return m_playButton;
			}
		}

		public PowerupButton NightVisionButton
		{
			get
			{
				return m_nightVisionButton;
			}
		}

		public PowerupButton SuperBluePrintButton
		{
			get
			{
				return m_superBlueprintButton;
			}
		}

		public PowerupButton TurboChargeButton
		{
			get
			{
				return m_turboChargeButton;
			}
		}

		public PowerupButton SuperMagnetButton
		{
			get
			{
				return m_superMagnetButton;
			}
		}

		public PowerupButton SuperGlueButton
		{
			get
			{
				return m_superGlueButton;
			}
		}

		public ToolboxButton ToolboxButton
		{
			get
			{
				return m_toolboxButton;
			}
		}

		public PartSelector PartSelector
		{
			get
			{
				return m_partSelectorPanel;
			}
		}

		public PigMechanic PigMechanic
		{
			get
			{
				return m_pigMechanic;
			}
		}

		private void Awake()
		{
			EventManager.Connect<PartPlacedEvent>(this, new EventManager.OnEvent<PartPlacedEvent>(OnPartPlaced));
			EventManager.Connect<PartRemovedEvent>(this, new EventManager.OnEvent<PartRemovedEvent>(OnPartRemoved));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect<PartPlacedEvent>(new EventManager.OnEvent<PartPlacedEvent>(OnPartPlaced));
			EventManager.Disconnect<PartRemovedEvent>(new EventManager.OnEvent<PartRemovedEvent>(OnPartRemoved));
		}

		private void OnPartRemoved(PartRemovedEvent data)
		{
			if (data.partId == PartIds.Egg && !WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.HasPart(PartIds.Egg, BasePart.PartTier.Legendary) && WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.HasAlienGlue)
			{
				WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.RemoveSuperGlue();
			}
		}

		private void OnPartPlaced(PartPlacedEvent data)
		{
			if (data.partId == PartIds.Egg && data.partTier == BasePart.PartTier.Legendary && !WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.HasSuperGlue)
			{
				WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.ApplySuperGlue(Glue.Type.Alien);
			}
		}

		private void Start()
		{
			if (WPFMonoBehaviour.levelManager)
			{
				m_superGlueButton.SetAvailable(WPFMonoBehaviour.levelManager.SuperGlueAllowed);
				m_superMagnetButton.SetAvailable(WPFMonoBehaviour.levelManager.SuperMagnetAllowed);
				m_turboChargeButton.SetAvailable(WPFMonoBehaviour.levelManager.TurboChargeAllowed);
				m_superBlueprintButton.SetAvailable(WPFMonoBehaviour.levelManager.SuperBlueprintsAllowed);
				m_nightVisionButton.SetAvailable(WPFMonoBehaviour.levelManager.IsDarkLevel);
			}
		}

		private void UpdatePowerupCountLabel(PowerupButton powerupButton, int amount)
		{
			string text = (amount != 0 || !Singleton<ShopManager>.IsInstantiated()) ? amount.ToString() : string.Empty;
			powerupButton.SetText(text);
		}

		private void OnEnable()
		{
			if (WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.HasPart(PartIds.Egg, BasePart.PartTier.Legendary))
			{
				WPFMonoBehaviour.levelManager.CurrentGameMode.ContraptionProto.ApplySuperGlue(Glue.Type.Alien);
			}
			UpdatePowerupCountLabel(m_superBlueprintButton, GameProgress.BluePrintCount());
			UpdatePowerupCountLabel(m_superGlueButton, GameProgress.SuperGlueCount());
			UpdatePowerupCountLabel(m_superMagnetButton, GameProgress.SuperMagnetCount());
			UpdatePowerupCountLabel(m_turboChargeButton, GameProgress.TurboChargeCount());
			UpdatePowerupCountLabel(m_nightVisionButton, GameProgress.NightVisionCount());
			if (WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.ContraptionProto)
			{
				m_superGlueButton.SetUsedState(WPFMonoBehaviour.levelManager.ContraptionProto.HasRegularGlue);
				m_superMagnetButton.SetUsedState(WPFMonoBehaviour.levelManager.ContraptionProto.HasSuperMagnet);
				m_turboChargeButton.SetUsedState(WPFMonoBehaviour.levelManager.ContraptionProto.HasTurboCharge);
				m_nightVisionButton.SetUsedState(WPFMonoBehaviour.levelManager.ContraptionProto.HasNightVision);
			}
			else
			{
				m_superGlueButton.SetUsedState(false);
				m_superMagnetButton.SetUsedState(false);
				m_turboChargeButton.SetUsedState(false);
				m_nightVisionButton.SetUsedState(false);
			}
			bool @bool = GameProgress.GetBool(ProgressKeys.AutoBuildAvailable(Singleton<GameManager>.Instance.CurrentSceneName), false, GameProgress.Location.Local, null);
			m_superBlueprintButton.SetUsedState(@bool);
			SetSuperAutoBuildAvailable(@bool);
			EventManager.Connect<InGameBuildMenu.AutoBuildEvent>(this, new EventManager.OnEvent<InGameBuildMenu.AutoBuildEvent>(SetSuperAutoBuildButtonAmount));
			EventManager.Connect<InGameBuildMenu.ApplySuperGlueEvent>(this, new EventManager.OnEvent<InGameBuildMenu.ApplySuperGlueEvent>(SetSuperGlueButtonAmount));
			EventManager.Connect<InGameBuildMenu.ApplySuperMagnetEvent>(this, new EventManager.OnEvent<InGameBuildMenu.ApplySuperMagnetEvent>(SetSuperMagnetButtonAmount));
			EventManager.Connect<InGameBuildMenu.ApplyTurboChargeEvent>(this, new EventManager.OnEvent<InGameBuildMenu.ApplyTurboChargeEvent>(SetTurboChargeButtonAmount));
			EventManager.Connect<InGameBuildMenu.ApplyNightVisionEvent>(this, new EventManager.OnEvent<InGameBuildMenu.ApplyNightVisionEvent>(SetNightVisionButtonAmount));
			OnPurchaseSucceeded component = m_superGlueButton.GetComponent<OnPurchaseSucceeded>();
			if (component != null)
			{
				component.buildMenu = this;
			}
			component = m_superMagnetButton.GetComponent<OnPurchaseSucceeded>();
			if (component != null)
			{
				component.buildMenu = this;
			}
			component = m_turboChargeButton.GetComponent<OnPurchaseSucceeded>();
			if (component != null)
			{
				component.buildMenu = this;
			}
			component = m_nightVisionButton.GetComponent<OnPurchaseSucceeded>();
			if (component != null)
			{
				component.buildMenu = this;
			}
			component = m_superBlueprintButton.GetComponent<OnPurchaseSucceeded>();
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
				m_autoBuildButton.gameObject.SetActive(false);
				m_superBuildSelection.gameObject.SetActive(true);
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
			UpdatePowerupCountLabel(m_superBlueprintButton, eventData.AvailableBlueprints);
			m_superBlueprintButton.SetUsedState(eventData.UsedState);
		}

		private void SetSuperGlueButtonAmount(InGameBuildMenu.ApplySuperGlueEvent eventData)
		{
			UpdatePowerupCountLabel(m_superGlueButton, eventData.AvailableSuperGlue);
			m_superGlueButton.SetUsedState(eventData.UsedState);
		}

		private void SetSuperMagnetButtonAmount(InGameBuildMenu.ApplySuperMagnetEvent eventData)
		{
			UpdatePowerupCountLabel(m_superMagnetButton, eventData.AvailableSuperMagnet);
			m_superMagnetButton.SetUsedState(eventData.UsedState);
		}

		private void SetTurboChargeButtonAmount(InGameBuildMenu.ApplyTurboChargeEvent eventData)
		{
			UpdatePowerupCountLabel(m_turboChargeButton, eventData.AvailableTurboCharge);
			m_turboChargeButton.SetUsedState(eventData.UsedState);
		}

		private void SetNightVisionButtonAmount(InGameBuildMenu.ApplyNightVisionEvent eventData)
		{
			UpdatePowerupCountLabel(m_nightVisionButton, eventData.AvailableNightVision);
			m_nightVisionButton.SetUsedState(eventData.UsedState);
		}

		[FormerlySerializedAs("partSelector")]
		[SerializeField]
		private PartSelector m_partSelectorPanel;

		[FormerlySerializedAs("superGlueButton")]
		[SerializeField]
		private PowerupButton m_superGlueButton;

		[FormerlySerializedAs("superMagnetButton")]
		[SerializeField]
		private PowerupButton m_superMagnetButton;

		[FormerlySerializedAs("turboChargeButton")]
		[SerializeField]
		private PowerupButton m_turboChargeButton;

		[FormerlySerializedAs("superBlueprintButton")]
		[FormerlySerializedAs("superBluePrintButton")]
		[SerializeField]
		private PowerupButton m_superBlueprintButton;

		[FormerlySerializedAs("nightVisionButton")]
		[SerializeField]
		private PowerupButton m_nightVisionButton;

		[FormerlySerializedAs("toolboxButton")]
		[SerializeField]
		private ToolboxButton m_toolboxButton;

		[FormerlySerializedAs("pigMechanic")]
		[SerializeField]
		private PigMechanic m_pigMechanic;

		[FormerlySerializedAs("tutorialButton")]
		[SerializeField]
		private GameObject m_tutorialButton;

		[FormerlySerializedAs("autoBuildButton")]
		[SerializeField]
		private GameObject m_autoBuildButton;

		[FormerlySerializedAs("superBuildSelection")]
		[SerializeField]
		private GameObject m_superBuildSelection;

		[FormerlySerializedAs("playButton")]
		[SerializeField]
		private GameObject m_playButton;

		public struct AutoBuildEvent : EventManager.Event
		{
			public AutoBuildEvent(int availableBlueprints, bool usedState)
			{
				this.AvailableBlueprints = availableBlueprints;
				this.UsedState = usedState;
			}

			public int AvailableBlueprints;

			public bool UsedState;
		}

		public struct ApplySuperGlueEvent : EventManager.Event
		{
			public ApplySuperGlueEvent(int availableSuperGlue, bool usedState)
			{
				this.AvailableSuperGlue = availableSuperGlue;
				this.UsedState = usedState;
			}

			public int AvailableSuperGlue;

			public bool UsedState;
		}

		public struct ApplySuperMagnetEvent : EventManager.Event
		{
			public ApplySuperMagnetEvent(int availableSuperMagnet, bool usedState)
			{
				this.AvailableSuperMagnet = availableSuperMagnet;
				this.UsedState = usedState;
			}

			public int AvailableSuperMagnet;

			public bool UsedState;
		}

		public struct ApplyTurboChargeEvent : EventManager.Event
		{
			public ApplyTurboChargeEvent(int availableTurboCharge, bool usedState)
			{
				this.AvailableTurboCharge = availableTurboCharge;
				this.UsedState = usedState;
			}

			public int AvailableTurboCharge;

			public bool UsedState;
		}

		public struct ApplyNightVisionEvent : EventManager.Event
		{
			public ApplyNightVisionEvent(int availableNightVision, bool usedState)
			{
				this.AvailableNightVision = availableNightVision;
				this.UsedState = usedState;
			}

			public int AvailableNightVision;

			public bool UsedState;
		}
	}
}
