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
		public void InitButtons(PartListing partListing, Action<ResourceId> onButtonPressed)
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
			// In the old part integer order, as the loop over the enum's values
			// was. That loop also visited Unknown and MAX, for which the listing
			// has no icons. A button passes the old integer, as its
			// MethodCaller did (a MethodCaller argument could only be an int, a
			// bool, a string or an enum); CustomizePartUIAction keeps it.
			foreach (LegacyPartIds.Row row in LegacyPartIds.InLegacyOrder)
			{
				for (int j = 0; j < Enum.GetNames(typeof(BasePart.PartTier)).Length; j++)
				{
					List<GameObject> partTierInstances = cachedPartListing.GetPartTierInstances(row.Id, (BasePart.PartTier)j);
					if (partTierInstances != null)
					{
						for (int k = 0; k < partTierInstances.Count; k++)
						{
							bool isEnabled = j == 0;
							int customPartIndex = WPFMonoBehaviour.gameData.GetCustomPartIndex(row.Id, partTierInstances[k].name);
							if (j > 0)
							{
								isEnabled = CustomizationManager.IsPartUnlocked(WPFMonoBehaviour.gameData.GetCustomPart(row.Id, customPartIndex));
							}
							BoxCollider boxCollider = partTierInstances[k].GetComponent<BoxCollider>();
							if (boxCollider != null)
							{
								boxCollider.enabled = isEnabled;
								Button button = partTierInstances[k].GetComponent<Button>();
								button.SetAction(button.ActionOf<CustomizePartUIAction>().Set(this, row.Integer, customPartIndex));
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
			ResourceId partId = LegacyPartIds.ToId(partTypeIndex);
			BasePart customPart = WPFMonoBehaviour.gameData.GetCustomPart(partId, partIndex);
			cachedPartListing.UpdateSelectionIcon(partId, customPart.name);
			cachedPartListing.PlaySelectionAudio(partId, customPart.name);
			if (!CustomizationManager.IsPartUsed(customPart))
			{
				cachedPartListing.ShowExperienceParticles(partId, customPart.name);
				CustomizationManager.SetPartUsed(customPart, true);
			}
			if (CustomizationManager.IsPartNew(customPart))
			{
				CustomizationManager.SetPartNew(customPart, false);
			}
			// CustomizationManager keys the last used skin by part type until
			// I2-5d of the resource IDs note.
			CustomizationManager.SetLastUsedPartIndex((BasePart.PartType)partTypeIndex, partIndex);
			EventManager.Send(new PartCustomizationEvent(partId, partIndex));
			if (onButtonPressed != null)
			{
				onButtonPressed(partId);
				if (customPartWidget != null)
				{
					customPartWidget.ClosePastList();
				}
			}
		}

		public CustomizePartWidget customPartWidget;

		private bool initButtonsDone;

		private Action<ResourceId> onButtonPressed;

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
