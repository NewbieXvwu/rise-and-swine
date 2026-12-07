using System;
using System.Collections.Generic;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class CustomizePartUI : WPFMonoBehaviour
	{
		public void InitButtons(PartListing partListing, Action<BasePart.PartType> onButtonPressed)
		{
			cachedPartListing = partListing;
			this.onButtonPressed = onButtonPressed;
			if (initButtonsDone)
			{
				return;
			}
			if (customPartWidget != null)
			{
				Transform closeTransform = cachedPartListing.transform.Find("Close");
				if (closeTransform)
				{
					customPartWidget.closeButton = closeTransform.GetComponent<Button>();
				}
			}
			for (int i = 0; i < Enum.GetNames(typeof(BasePart.PartType)).Length; i++)
			{
				for (int j = 0; j < Enum.GetNames(typeof(BasePart.PartTier)).Length; j++)
				{
					BasePart.PartType partType = (BasePart.PartType)i;
					List<GameObject> partTierInstances = cachedPartListing.GetPartTierInstances(partType, (BasePart.PartTier)j);
					if (partTierInstances != null)
					{
						for (int k = 0; k < partTierInstances.Count; k++)
						{
							bool isEnabled = j == 0;
							int customPartIndex = WPFMonoBehaviour.gameData.GetCustomPartIndex(partType, partTierInstances[k].name);
							if (j > 0)
							{
								isEnabled = CustomizationManager.IsPartUnlocked(WPFMonoBehaviour.gameData.GetCustomPart(partType, customPartIndex));
							}
							BoxCollider boxCollider = partTierInstances[k].GetComponent<BoxCollider>();
							if (boxCollider != null)
							{
								boxCollider.enabled = isEnabled;
								Button button = partTierInstances[k].GetComponent<Button>();
								button.MethodToCall.SetMethod(this, nameof(CustomButtonPressed), new object[]
								{
									i,
									customPartIndex
								});
							}
						}
					}
				}
			}
			cachedPartListing.CreateSelectionIcons();
			initButtonsDone = true;
		}

		public void CustomButtonPressed(int partTypeIndex, int partIndex)
		{
			if (cachedPartListing.LastMovement > 1.5f)
			{
				return;
			}
			BasePart customPart = WPFMonoBehaviour.gameData.GetCustomPart((BasePart.PartType)partTypeIndex, partIndex);
			cachedPartListing.UpdateSelectionIcon((BasePart.PartType)partTypeIndex, customPart.name);
			cachedPartListing.PlaySelectionAudio((BasePart.PartType)partTypeIndex, customPart.name);
			if (!CustomizationManager.IsPartUsed(customPart))
			{
				cachedPartListing.ShowExperienceParticles((BasePart.PartType)partTypeIndex, customPart.name);
				CustomizationManager.SetPartUsed(customPart, true);
			}
			if (CustomizationManager.IsPartNew(customPart))
			{
				CustomizationManager.SetPartNew(customPart, false);
			}
			CustomizationManager.SetLastUsedPartIndex((BasePart.PartType)partTypeIndex, partIndex);
			EventManager.Send(new PartCustomizationEvent(LegacyPartIds.ToId(partTypeIndex), partIndex));
			if (onButtonPressed != null)
			{
				onButtonPressed((BasePart.PartType)partTypeIndex);
				if (customPartWidget != null)
				{
					customPartWidget.ClosePastList();
				}
			}
		}

		public CustomizePartWidget customPartWidget;

		private bool initButtonsDone;

		private Action<BasePart.PartType> onButtonPressed;

		private PartListing cachedPartListing;

		public struct PartCustomizationEvent : EventManager.Event
		{
			public PartCustomizationEvent(ResourceId customizedPart, int customPartIndex)
			{
				this.customizedPart = customizedPart;
				this.customPartIndex = customPartIndex;
			}

			public ResourceId customizedPart;

			public int customPartIndex;
		}
	}
}
