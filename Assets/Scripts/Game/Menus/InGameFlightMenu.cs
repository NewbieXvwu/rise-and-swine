using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Ui;
using UnityEngine;
using GridLayout = RiseAndSwine.Ui.GridLayout;
using UnityEngine.Serialization;

namespace RiseAndSwine.Menus
{
	public class InGameFlightMenu : WPFMonoBehaviour
	{
		public GadgetButtonList ButtonList
		{
			get
			{
				return m_buttonList;
			}
		}

		private void OnEnable()
		{
			if (WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.ContraptionRunning)
			{
				SetGadgetButtonOrder(WPFMonoBehaviour.levelManager.ContraptionRunning.PartPlacements);
			}
			bool isCakeRace = WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode;
			if (!Singleton<BuildCustomizationLoader>.Instance.CheatsEnabled || WPFMonoBehaviour.levelManager.IsSandbox || isCakeRace)
			{
				m_cheatButton1Star.SetActive(false);
				m_cheatButton3Stars.SetActive(false);
			}
			m_editorButtons.SetActive(false);
			m_leftButtons[0].SetActive(!isCakeRace);
			m_leftButtons[1].SetActive(isCakeRace);
			m_leftButtons[2].SetActive(!isCakeRace);
			StartCoroutine(WaitEndOfAwake());
		}

		private IEnumerator WaitEndOfAwake()
		{
			yield return new WaitForEndOfFrame();
			GridLayout buttonGrid = m_leftButtons[0].transform.parent.GetComponent<GridLayout>();
			if (buttonGrid != null)
			{
				buttonGrid.UpdateLayout();
			}
			yield break;
		}

		private void SetGadgetButtonOrder(List<Contraption.PartPlacementInfo> parts)
		{
			int enabledButtonCount = 0;
			List<GadgetButton> gadgetButtons = m_buttonList.Buttons;
			for (int buttonIndex = 0; buttonIndex < gadgetButtons.Count; buttonIndex++)
			{
				gadgetButtons[buttonIndex].UpdateState();
				if (gadgetButtons[buttonIndex].VisibilityCondition != null)
				{
					gadgetButtons[buttonIndex].VisibilityCondition.UpdateState();
				}
				bool partAvailable = false;
				for (int partIndex = 0; partIndex < parts.Count; partIndex++)
				{
					if (InGameFlightMenu.CombinedTypeForGadgetButtonOrdering(parts[partIndex].partId) == gadgetButtons[buttonIndex].Id && parts[partIndex].direction == gadgetButtons[buttonIndex].m_direction)
					{
						gadgetButtons[buttonIndex].PlacementOrder = (float)partIndex;
						if (parts[partIndex].count > 0)
						{
							partAvailable = true;
							enabledButtonCount++;
						}
						break;
					}
				}
				gadgetButtons[buttonIndex].Enabled = partAvailable;
			}
			m_buttonList.Sort(new InGameFlightMenu.PartButtonOrder((float)enabledButtonCount / 2f + ((enabledButtonCount % 2 != 0) ? 0.5f : 0f)));
		}

		public static ResourceId CombinedTypeForGadgetButtonOrdering(ResourceId originalId)
		{
			ResourceId partId = BasePart.BaseType(originalId);
			if (partId == PartIds.EngineBig)
			{
				partId = PartIds.Engine;
			}
			else if (partId == PartIds.EngineSmall)
			{
				partId = PartIds.Engine;
			}
			return partId;
		}

		/// <summary>
		/// <see cref="CombinedTypeForGadgetButtonOrdering(ResourceId)" /> by part
		/// type. No game code calls it since I2-5b of the resource IDs note; the
		/// I2-1b per-value sample (PartSampleTestSupport) still does, so the
		/// enum-based answers it recorded keep being compared.
		/// </summary>
		public static BasePart.PartType CombinedTypeForGadgetButtonOrdering(BasePart.PartType originalType)
		{
			ResourceId originalId = LegacyPartIds.ToId(originalType);
			// Unknown, and MAX after the error ToId logs, have no ID; neither is
			// combined with another type, as before.
			if (originalId == ResourceId.None)
			{
				return originalType;
			}
			LegacyPartIds.TryToLegacy(CombinedTypeForGadgetButtonOrdering(originalId), out BasePart.PartType partType);
			return partType;
		}

		public void CompleteLevelWithThreeStars()
		{
		}

		public void CompleteLevelWithOneStar()
		{
		}

		[FormerlySerializedAs("superContraptionIndexButton")]
		[SerializeField]
		private Button m_superContraptionIndexButton;

		[FormerlySerializedAs("cheatButton1Star")]
		[SerializeField]
		private GameObject m_cheatButton1Star;

		[FormerlySerializedAs("cheatButton3Stars")]
		[SerializeField]
		private GameObject m_cheatButton3Stars;

		[FormerlySerializedAs("editorButtons")]
		[SerializeField]
		private GameObject m_editorButtons;

		[FormerlySerializedAs("leftButtons")]
		[SerializeField]
		private GameObject[] m_leftButtons;

		[FormerlySerializedAs("buttonList")]
		[SerializeField]
		private GadgetButtonList m_buttonList;

		public class PartButtonOrder : IComparer<GadgetButton>
		{
			public PartButtonOrder(float middle)
			{
				this.m_middle = middle;
			}

			public int Compare(GadgetButton obj1, GadgetButton obj2)
			{
				float firstPlacementOrder = m_middle;
				float secondPlacementOrder = m_middle;
				if (obj1)
				{
					firstPlacementOrder = obj1.PlacementOrder;
				}
				if (obj1)
				{
					secondPlacementOrder = obj2.PlacementOrder;
				}
				if (firstPlacementOrder < secondPlacementOrder)
				{
					return -1;
				}
				if (firstPlacementOrder > secondPlacementOrder)
				{
					return 1;
				}
				return 0;
			}

			private float m_middle;
		}
	}
}
