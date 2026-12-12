using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Construction
{
	public partial class PartListing
	{
		private int PartTierCount
		{
			get
			{
				if (cachedPartTierNames == null)
				{
					cachedPartTierNames = Enum.GetNames(typeof(BasePart.PartTier));
				}
				return cachedPartTierNames.Length;
			}
		}

		public void CreateSelectionIcons()
		{
			foreach (KeyValuePair<ResourceId, PartData> partEntry in parts)
			{
				GameObject selectionIcon = Instantiate<GameObject>(selectedIcon);
				selectionIcon.transform.parent = scrollPivot;
				selectionIcon.name = LegacyPartIds.SaveName(partEntry.Key).ToString();
				SetSortingLayer(selectionIcon, sortingLayer);
			}
		}

		public void UpdateSelectionIcon(ResourceId partId, string partName)
		{
			if (parts.ContainsKey(partId))
			{
				parts[partId].UpdateSelectionIcon(partName);
			}
		}

		public void ShowExperienceParticles(ResourceId partId, string partName)
		{
			if (parts.ContainsKey(partId))
			{
				parts[partId].ShowXPParticles(partName);
			}
		}

		public void PlaySelectionAudio(ResourceId partId, string partName)
		{
			if (parts.ContainsKey(partId))
			{
				parts[partId].PlaySelectionAudio(partName);
			}
		}

		public List<GameObject> GetPartTierInstances(ResourceId partId, BasePart.PartTier partTier)
		{
			if (parts != null && parts.ContainsKey(partId) && parts[partId].partInstances != null && parts[partId].partInstances.ContainsKey(partTier))
			{
				return parts[partId].partInstances[partTier];
			}
			return null;
		}

		// In the old part integer order, as the loop over the enum's values was:
		// the dictionary enumerates in insertion order, which is the order the
		// selection icons are created in. That loop also visited Unknown and
		// MAX, which CanListPartType refused without reading anything.
		private void FillPartData()
		{
			parts = new Dictionary<ResourceId, PartData>();
			foreach (LegacyPartIds.Row row in LegacyPartIds.InLegacyOrder)
			{
				if (CanListPartType(row.Id))
				{
					GameObject partPrefab = gameData.GetPart(row.Id);
					if (partPrefab != null)
					{
						parts.Add(row.Id, new PartData(partPrefab.GetComponent<BasePart>(), this));
					}
				}
			}
		}

		// MAX has no ID: ToId turns it into None, which is refused as it was.
		private bool CanListPartType(ResourceId partId)
		{
			if (partId == PartIds.Pumpkin)
			{
				return GameProgress.HasKey(ProgressKeys.SecretPumpkin, GameProgress.Location.Local, null);
			}
			return partId != ResourceId.None && partId != PartIds.ObsoleteWheel && partId != PartIds.JetEngine && partId != PartIds.TimeBomb;
		}

		private void CreateGUI()
		{
			ClearNewPartTags();
			int columnOffset = 0;
			int paddingIndex = 0;
			GameObject pivot = new GameObject("Pivot");
			pivot.transform.parent = transform;
			pivot.transform.localPosition = Vector3.zero;
			scrollPivot = pivot.transform;
			for (int partIndex = 0; partIndex < partOrder.Count; partIndex++)
			{
				ResourceId partId = partOrder[partIndex];
				if (CanListPartType(partId))
				{
					float rowX = (float)columnOffset * horizontalPadding + (float)paddingIndex * partPadding;
					PartData partData = parts[partId];
					totalWidth = rowX + (float)(partData.RowWidth() - 1) * horizontalPadding;
					CreatePartIcons(partData, rowX, pivot.transform, newPartTags);
					paddingIndex++;
					columnOffset += partData.RowWidth();
				}
			}
			scrollPivot.localPosition = new Vector3(GetTargetPosition(), scrollPivot.localPosition.y, scrollPivot.localPosition.z);
			targetPosition = GetTargetPosition();
			PopulateScrollbarNewPartTags();
		}

		private void CreatePartIcons(PartData data, float xPos, Transform parent, List<GameObject> newButtons)
		{
			for (int tierIndex = 0; tierIndex < PartTierCount - 1; tierIndex++)
			{
				for (int columnIndex = 0; columnIndex < data.RowWidth(); columnIndex++)
				{
					int index = columnIndex;
					Vector3 localPosition = new Vector3(xPos + (float)index * horizontalPadding, (float)(PartTierCount / 2) - (float)tierIndex * verticalPadding + verticalPadding);
					localPosition.y += ((tierIndex != 0) ? 0f : firstRowPadding);
					BasePart.PartTier tier = (BasePart.PartTier)tierIndex;
					bool hasPart;
					if (tier == BasePart.PartTier.Epic)
					{
						hasPart = (index < data.PartCount(tier) || data.PartCount(BasePart.PartTier.Legendary) > 0);
						if (index >= data.PartCount(tier))
						{
							index -= data.PartCount(tier);
							tier = BasePart.PartTier.Legendary;
						}
					}
					else
					{
						hasPart = (index < data.PartCount(tier));
					}
					if (!columnPositions.Contains(localPosition.x))
					{
						columnPositions.Add(localPosition.x);
					}
					if (hasPart)
					{
						GameObject iconBackground = Instantiate<GameObject>(GetIconBackground(tier));
						iconBackground.transform.parent = parent;
						iconBackground.transform.localPosition = localPosition;
						Sprite partIconSprite = data.GetIcon(tier, index);
						GameObject partIcon = null;
						if (partIconSprite != null)
						{
							partIcon = Instantiate<GameObject>(partIconSprite.gameObject);
							partIcon.transform.parent = iconBackground.transform;
							partIcon.transform.localPosition = new Vector3(0f, 0f, -0.1f);
							partIcon.transform.localScale = Vector3.one * iconScale;
						}
						if (tier != BasePart.PartTier.Regular)
						{
							SetIconGrayscale(iconBackground, !CustomizationManager.IsPartUnlocked(data.parts[tier][index]));
						}
						if (IsKingsFavorite(data.parts[tier][index]))
						{
							GameObject favoriteTag;
							AddKingsFavoriteTag(iconBackground, out favoriteTag);
						}
						GameObject newTag;
						if (CustomizationManager.IsPartNew(data.parts[tier][index]) && AddNewContentTag(iconBackground, out newTag))
						{
							newButtons.Add(newTag);
						}
						data.AddPartRoot(tier, iconBackground);
						Button partButton = iconBackground.GetComponentInChildren<Button>();
						GameObjectEvents partEvents = iconBackground.AddComponent<GameObjectEvents>();
						GameObjectEvents partEventsOnEnabled = partEvents;
						partEventsOnEnabled.OnEnabled += new Action<bool>(delegate (bool enabled)
						{
							if (enabled)
							{
								if (IsKingsFavorite(data.parts[tier][index]))
								{
									GameObject favoriteTag;
									AddKingsFavoriteTag(iconBackground, out favoriteTag);
								}
								else
								{
									ClearKingsFavoriteTag(iconBackground);
								}
								if (tier != BasePart.PartTier.Regular)
								{
									bool unlocked = CustomizationManager.IsPartUnlocked(data.parts[tier][index]);
									SetIconGrayscale(iconBackground, !unlocked);
									Collider iconCollider = iconBackground.GetComponent<Collider>();
									iconCollider.enabled = unlocked;
									partButton.enabled = unlocked;
									if (tier == BasePart.PartTier.Legendary)
									{
										if (partIcon)
										{
											partIcon.SetActive(unlocked);
										}
										iconBackground.transform.Find("QuestionMark").gameObject.SetActive(!unlocked);
									}
									int lastUsedPartIndex = CustomizationManager.GetLastUsedPartIndex(data.Part.Id);
									data.UpdateSelectionIcon(gameData.GetCustomPart(data.PartId, lastUsedPartIndex).name);
									if (CustomizationManager.IsPartNew(data.parts[tier][index]))
									{
										GameObject newTag;
										if (AddNewContentTag(iconBackground, out newTag))
										{
											newButtons.Add(newTag);
										}
									}
									else
									{
										ClearNewTags(iconBackground);
									}
								}
							}
						});
						GameObjectEvents partEventsOnVisible = partEvents;
						partEventsOnVisible.OnVisible += new Action<bool>(delegate (bool visible)
						{
							partButton.enabled = visible;
						});
						SetSortingLayer(iconBackground, sortingLayer);
					}
				}
			}
		}

		private void EnablePartIcons(PartData data, bool enable)
		{
			if (data.SelectedIcon != null)
			{
				data.SelectedIcon.gameObject.SetActive(enable);
			}
			for (int tierIndex = 0; tierIndex < PartTierCount; tierIndex++)
			{
				BasePart.PartTier tier = (BasePart.PartTier)tierIndex;
				if (data.partInstances != null && data.partInstances.ContainsKey(tier))
				{
					for (int iconIndex = 0; iconIndex < data.partInstances[tier].Count; iconIndex++)
					{
						data.partInstances[tier][iconIndex].SetActive(enable);
					}
				}
			}
		}

		private void RepositionIcons(PartData data, float xPos)
		{
			for (int tierIndex = 0; tierIndex < PartTierCount - 1; tierIndex++)
			{
				for (int columnIndex = 0; columnIndex < data.RowWidth(); columnIndex++)
				{
					int index = columnIndex;
					BasePart.PartTier tier = (BasePart.PartTier)tierIndex;
					Vector3 localPosition = new Vector3(xPos + (float)index * horizontalPadding, (float)(PartTierCount / 2) - (float)tierIndex * verticalPadding + verticalPadding);
					localPosition.y += ((tierIndex != 0) ? 0f : firstRowPadding);
					if (!columnPositions.Contains(localPosition.x))
					{
						columnPositions.Add(localPosition.x);
					}
					if (tier == BasePart.PartTier.Epic && index >= data.PartCount(tier))
					{
						index -= data.PartCount(tier);
						tier = BasePart.PartTier.Legendary;
					}
					if (data.partInstances.ContainsKey(tier) && index < data.partInstances[tier].Count)
					{
						data.partInstances[tier][index].transform.localPosition = localPosition;
						if (CustomizationManager.IsPartNew(data.parts[tier][index]))
						{
							PartData partData = data;
							GameObject newTag;
							if (AddNewContentTag(data.partInstances[tier][index], out newTag))
							{
								GameObjectEvents tagEvents = newTag.AddComponent<GameObjectEvents>();
								GameObjectEvents tagEventsVisible = tagEvents;
								tagEventsVisible.OnVisible += new Action<bool>(delegate (bool visible)
								{
									if (visible)
									{
										CustomizationManager.SetPartNew(partData.parts[tier][index], false);
									}
								});
								newPartTags.Add(newTag);
							}
						}
					}
				}
			}
			int lastUsedPartIndex = CustomizationManager.GetLastUsedPartIndex(data.Part.Id);
			data.UpdateSelectionIcon(gameData.GetCustomPart(data.PartId, lastUsedPartIndex).name);
		}
	}
}
