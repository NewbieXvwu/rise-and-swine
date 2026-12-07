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

namespace RiseAndSwine.Menus
{
	public class InGameFlightMenu : WPFMonoBehaviour
	{
		public GadgetButtonList ButtonList
		{
			get
			{
				return buttonList;
			}
		}

		private void OnEnable()
		{
			if (WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.ContraptionRunning)
			{
				SetGadgetButtonOrder(WPFMonoBehaviour.levelManager.ContraptionRunning.PartPlacements);
			}
			bool flag = WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode;
			if (!Singleton<BuildCustomizationLoader>.Instance.CheatsEnabled || WPFMonoBehaviour.levelManager.IsSandbox || flag)
			{
				cheatButton1Star.SetActive(false);
				cheatButton3Stars.SetActive(false);
			}
			editorButtons.SetActive(false);
			leftButtons[0].SetActive(!flag);
			leftButtons[1].SetActive(flag);
			leftButtons[2].SetActive(!flag);
			StartCoroutine(WaitEndOfAwake());
		}

		private IEnumerator WaitEndOfAwake()
		{
			yield return new WaitForEndOfFrame();
			GridLayout grid = leftButtons[0].transform.parent.GetComponent<GridLayout>();
			if (grid != null)
			{
				grid.UpdateLayout();
			}
			yield break;
		}

		private void SetGadgetButtonOrder(List<Contraption.PartPlacementInfo> parts)
		{
			int num = 0;
			List<GadgetButton> buttons = buttonList.Buttons;
			for (int i = 0; i < buttons.Count; i++)
			{
				buttons[i].UpdateState();
				if (buttons[i].VisibilityCondition != null)
				{
					buttons[i].VisibilityCondition.UpdateState();
				}
				bool enabled = false;
				for (int j = 0; j < parts.Count; j++)
				{
					if (InGameFlightMenu.CombinedTypeForGadgetButtonOrdering(parts[j].partType) == buttons[i].m_partType && parts[j].direction == buttons[i].m_direction)
					{
						buttons[i].PlacementOrder = (float)j;
						if (parts[j].count > 0)
						{
							enabled = true;
							num++;
						}
						break;
					}
				}
				buttons[i].Enabled = enabled;
			}
			buttonList.Sort(new InGameFlightMenu.PartButtonOrder((float)num / 2f + ((num % 2 != 0) ? 0.5f : 0f)));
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
		/// <see cref="CombinedTypeForGadgetButtonOrdering(ResourceId)" /> for the
		/// callers that still compare part types until their I2-5 step of the
		/// resource IDs note (the gadget buttons, Contraption's placements).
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

		public Button superContraptionIndexButton;

		[SerializeField]
		private GameObject cheatButton1Star;

		[SerializeField]
		private GameObject cheatButton3Stars;

		[SerializeField]
		private GameObject editorButtons;

		[SerializeField]
		private GameObject[] leftButtons;

		[SerializeField]
		private GadgetButtonList buttonList;

		public class PartButtonOrder : IComparer<GadgetButton>
		{
			public PartButtonOrder(float middle)
			{
				this.middle = middle;
			}

			public int Compare(GadgetButton obj1, GadgetButton obj2)
			{
				float placementOrder = middle;
				float placementOrder2 = middle;
				if (obj1)
				{
					placementOrder = obj1.PlacementOrder;
				}
				if (obj1)
				{
					placementOrder2 = obj2.PlacementOrder;
				}
				if (placementOrder < placementOrder2)
				{
					return -1;
				}
				if (placementOrder > placementOrder2)
				{
					return 1;
				}
				return 0;
			}

			private float middle;
		}
	}
}
