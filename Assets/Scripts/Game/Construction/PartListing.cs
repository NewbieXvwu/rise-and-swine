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
	public class PartListing : Widget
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

		private float MoveLimit
		{
			get
			{
				return WPFMonoBehaviour.hudCamera.orthographicSize * (float)Screen.width / (float)Screen.height - sideMargin;
			}
		}

		private float RightLimit
		{
			get
			{
				return -MoveLimit;
			}
		}

		private float LeftLimit
		{
			get
			{
				if (RightLimit < -(totalWidth - MoveLimit))
				{
					return RightLimit;
				}
				return -(totalWidth - MoveLimit);
			}
		}

		public float LastMovement
		{
			get
			{
				return lastMovement;
			}
		}

		private void Awake()
		{
			Init();
		}

		public void Init()
		{
			if (isInitialized)
			{
				return;
			}
			newPartTags = new List<GameObject>();
			scrollbarTagsByIcon = new Dictionary<GameObject, GameObject>();
			gameData = WPFMonoBehaviour.gameData;
			toggleButton.SetActive(false);
			emptyParts = new List<GameObject>();
			darkMaterials = new Dictionary<string, Material>();
			normalMaterials = new Dictionary<string, Material>();
			transform.position = WPFMonoBehaviour.hudCamera.transform.position + new Vector3(0f, 0f, 6f);
			columnPositions = new List<float>();
			PartListing.instance = this;
			FillPartData();
			ReadPartOrder();
			isInitialized = true;
		}

		private void OnEnable()
		{
			if (scrollPivot == null)
			{
				CreateGUI();
			}
			BackgroundMask.Show(true, this, sortingLayer, transform, new Vector3(0f, 0f, 0.1f), false);
			Singleton<KeyListener>.Instance.GrabFocus(this);
			KeyListener.keyReleased += HandleKeyReleased;
		}

		private void OnDisable()
		{
			if (BackgroundMask.Instantiated)
			{
				BackgroundMask.Show(false, this, string.Empty, null, default(Vector3), false);
			}
			if (Singleton<KeyListener>.IsInstantiated())
			{
				Singleton<KeyListener>.Instance.ReleaseFocus(this);
				KeyListener.keyReleased -= HandleKeyReleased;
			}
		}

		private void OnDestroy()
		{
			if (!AtlasMaterials.IsInstantiated || darkMaterials == null)
			{
				return;
			}
			foreach (KeyValuePair<string, Material> darkMaterialPair in darkMaterials)
			{
				if (darkMaterialPair.Value != null)
				{
					AtlasMaterials.Instance.RemoveMaterialInstance(darkMaterialPair.Value);
				}
			}
		}

		public static PartListing Create()
		{
			if (PartListing.instance != null)
			{
				return PartListing.instance;
			}
			PartListing.instance = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_partListing).GetComponent<PartListing>();
			return PartListing.instance;
		}

		private void HandleKeyReleased(KeyCode key)
		{
			if (key == KeyCode.Escape)
			{
				Close();
			}
		}

		public void CreateSelectionIcons()
		{
			foreach (KeyValuePair<ResourceId, PartData> partEntry in parts)
			{
				GameObject selectionIcon = Instantiate<GameObject>(selectedIcon);
				selectionIcon.transform.parent = scrollPivot;
				selectionIcon.name = LegacyPartIds.SaveName(partEntry.Key);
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

		public void OpenList()
		{
			SetPartScope(null);
			Open(null);
		}

		public void SetPartScope(List<ResourceId> partScope)
		{
			customPartScope = partScope;
			if (customPartScope == null)
			{
				toggleButton.SetActive(false);
				showAll = true;
			}
			else
			{
				showAll = true;
				toggleButton.SetActive(true);
				ToggleScope();
			}
		}

		public void ToggleScope()
		{
			if (!isInitialized)
			{
				Init();
			}
			ClearNewTags(toggleButton);
			showAll = !showAll;
			int columnOffset = 0;
			int paddingIndex = 0;
			columnPositions.Clear();
			DisableEmptyIcons();
			if (showAll)
			{
				for (int partIndex = 0; partIndex < partOrder.Count; partIndex++)
				{
					ResourceId partId = partOrder[partIndex];
					if (CanListPartType(partId) && parts.ContainsKey(partId))
					{
						float rowX = (float)columnOffset * horizontalPadding + (float)paddingIndex * partPadding;
						totalWidth = rowX + (float)(parts[partId].RowWidth() - 1) * horizontalPadding;
						RepositionIcons(parts[partId], rowX);
						EnablePartIcons(parts[partId], true);
						paddingIndex++;
						columnOffset += parts[partId].RowWidth();
					}
				}
			}
			else if (!showAll && customPartScope != null)
			{
				for (int partIndex = 0; partIndex < partOrder.Count; partIndex++)
				{
					ResourceId partId = partOrder[partIndex];
					if (CanListPartType(partId) && parts.ContainsKey(partId))
					{
						if (customPartScope.Contains(partId))
						{
							float rowX = (float)columnOffset * horizontalPadding + (float)paddingIndex * partPadding;
							totalWidth = rowX + (float)(parts[partId].RowWidth() - 1) * horizontalPadding;
							RepositionIcons(parts[partId], rowX);
							paddingIndex++;
							columnOffset += parts[partId].RowWidth();
							EnablePartIcons(parts[partId], true);
						}
						else
						{
							if (parts[partId].ContainsNewParts())
							{
								AddNewContentTag(toggleButton);
							}
							EnablePartIcons(parts[partId], false);
						}
					}
				}
			}
			toggleButton.transform.Find("Scoped").gameObject.SetActive(!showAll);
			toggleButton.transform.Find("Extended").gameObject.SetActive(showAll);
			targetPosition = GetTargetPosition();
			scrollbarTagsByIcon.Clear();
			scrollbar.ClearNewPartButtons();
			PopulateScrollbarNewPartTags();
		}

		public void CenterOnPart(ResourceId centerPart)
		{
			if (centerPart == ResourceId.None || (customPartScope != null && customPartScope.Contains(centerPart)))
			{
				this.centerPart = centerPart;
			}
		}

		public void Open(Action onClose)
		{
			this.onClose = onClose;
			Init();
			gameObject.SetActive(true);
			if (parts != null && parts.ContainsKey(centerPart))
			{
				MoveToPart(parts[centerPart].partInstances[BasePart.PartTier.Regular][0].transform);
			}
			scrollbarTagsByIcon.Clear();
			scrollbar.ClearNewPartButtons();
			PopulateScrollbarNewPartTags();
		}

		public void Close()
		{
			gameObject.SetActive(false);
			if (onClose != null)
			{
				onClose();
			}
			onClose = null;
		}

		public List<GameObject> GetPartTierInstances(ResourceId partId, BasePart.PartTier partTier)
		{
			if (parts != null && parts.ContainsKey(partId) && parts[partId].partInstances != null && parts[partId].partInstances.ContainsKey(partTier))
			{
				return parts[partId].partInstances[partTier];
			}
			return null;
		}

		public void SetRelativePosition(float x)
		{
			scrollDeltaX = 0f;
			targetPosition = GetTargetPosition(-Mathf.Abs(LeftLimit - RightLimit) * x + RightLimit);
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

		// PartOrder.bytes names the parts by their old enum names, parsed with
		// Enum.Parse as before, so a number is still accepted. A line that does
		// not parse is still left out, now with an error. A number without a
		// row becomes None, with ToId's error, and is never listed: MAX was not
		// listed before either, and any other such number made CreateGUI throw.
		// The shipped list holds names only.
		private void ReadPartOrder()
		{
			partOrder = new List<ResourceId>();
			string orderList = gameData.m_partOrderList.text;
			string[] partNames = orderList.Split(new char[]
			{
				'\n'
			});
			for (int nameIndex = 0; nameIndex < partNames.Length; nameIndex++)
			{
				if (!string.IsNullOrEmpty(partNames[nameIndex]))
				{
					try
					{
						partOrder.Add(LegacyPartIds.ToId((BasePart.PartType)Enum.Parse(typeof(BasePart.PartType), partNames[nameIndex])));
					}
					catch (Exception exception)
					{
						Debug.LogError("PartListing: '" + partNames[nameIndex] + "' in the part order list is not a part: " + exception.Message);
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
									int lastUsedPartIndex = CustomizationManager.GetLastUsedPartIndex(data.Part.m_partType);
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
			int lastUsedPartIndex = CustomizationManager.GetLastUsedPartIndex(data.Part.m_partType);
			data.UpdateSelectionIcon(gameData.GetCustomPart(data.PartId, lastUsedPartIndex).name);
		}

		private void ClearNewPartTags()
		{
			while (newPartTags.Count > 0)
			{
				Destroy(newPartTags[0]);
				newPartTags.RemoveAt(0);
			}
			scrollbarTagsByIcon.Clear();
			scrollbar.ClearNewPartButtons();
		}

		private void ClearNewTags(GameObject go)
		{
			Transform tagRoot = go.transform.Find("NewContentTag");
			if (tagRoot != null)
			{
				for (int childIndex = 0; childIndex < tagRoot.transform.childCount; childIndex++)
				{
					Transform child = tagRoot.GetChild(childIndex);
					if (child.name == "NewTag")
					{
						child.parent = null;
						Destroy(child.gameObject);
						childIndex--;
					}
				}
			}
		}

		private void ClearKingsFavoriteTag(GameObject go)
		{
			Transform tagRoot = go.transform.Find("NewContentTag");
			if (tagRoot != null)
			{
				for (int childIndex = 0; childIndex < tagRoot.transform.childCount; childIndex++)
				{
					Transform child = tagRoot.GetChild(childIndex);
					if (child.name == "KingsFavorite")
					{
						child.parent = null;
						Destroy(child.gameObject);
						childIndex--;
					}
				}
			}
		}

		private void PopulateScrollbarNewPartTags()
		{
			for (int buttonIndex = 0; buttonIndex < newPartTags.Count; buttonIndex++)
			{
				if (newPartTags[buttonIndex] == null)
				{
					newPartTags.RemoveAt(buttonIndex--);
				}
				else if (newPartTags[buttonIndex].activeInHierarchy && !(newPartTags[buttonIndex].transform.parent == null) && !(newPartTags[buttonIndex].transform.parent.parent == null))
				{
					GameObject scrollbarTag = scrollbar.SetNewPartButton(CalculateRelativePosition(RightLimit - newPartTags[buttonIndex].transform.parent.parent.localPosition.x));
					scrollbarTagsByIcon.Add(newPartTags[buttonIndex].transform.parent.parent.gameObject, scrollbarTag);
				}
			}
		}

		private void SetIconDarkened(GameObject go, bool dark)
		{
			Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
			for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
			{
				if (!(renderers[rendererIndex].gameObject.name == "NewTag") && !(renderers[rendererIndex].gameObject.name == "New") && !(renderers[rendererIndex].gameObject.name == "KingsFavorite"))
				{
					renderers[rendererIndex].sharedMaterial = ((!dark) ? GetNormalMaterial(renderers[rendererIndex].sharedMaterial) : GetDarkMaterial(renderers[rendererIndex].sharedMaterial));
				}
			}
		}

		private void SetIconGrayscale(GameObject go, bool gray)
		{
			Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
			for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
			{
				if (!(renderers[rendererIndex].gameObject.name == "NewTag") && !(renderers[rendererIndex].gameObject.name == "New") && !(renderers[rendererIndex].gameObject.name == "KingsFavorite"))
				{
					if (!gray || !IsGrayMaterial(renderers[rendererIndex].sharedMaterial))
					{
						renderers[rendererIndex].sharedMaterial = ((!gray) ? GetNormalMaterial(renderers[rendererIndex].sharedMaterial) : GetGreyMaterial(renderers[rendererIndex].sharedMaterial));
					}
				}
			}
		}

		private void SetSortingLayer(GameObject go, string layer)
		{
			Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
			for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
			{
				renderers[rendererIndex].sortingLayerName = layer;
			}
		}

		private Material GetDarkMaterial(Material mat)
		{
			if (darkMaterials.ContainsKey(mat.name))
			{
				return darkMaterials[mat.name];
			}
			Material darkMaterial = new Material(mat);
			AtlasMaterials.Instance.AddMaterialInstance(darkMaterial);
			darkMaterial.color = ((!IsGrayMaterial(mat)) ? darken : darkenGray);
			darkMaterials.Add(mat.name, darkMaterial);
			if (!normalMaterials.ContainsKey(mat.name))
			{
				normalMaterials.Add(darkMaterial.name, mat);
			}
			return darkMaterial;
		}

		private Material GetNormalMaterial(Material mat)
		{
			if (normalMaterials.ContainsKey(mat.name))
			{
				return normalMaterials[mat.name];
			}
			return mat;
		}

		private bool AddNewContentTag(GameObject parent)
		{
			Transform tagRoot = parent.transform.Find("NewContentTag");
			if (tagRoot != null && tagRoot.childCount <= 0)
			{
				GameObject tagObject = Instantiate<GameObject>(newContentTagPrefab);
				tagObject.transform.parent = tagRoot;
				tagObject.transform.localPosition = Vector3.zero;
				tagObject.name = "NewTag";
				SetSortingLayer(tagObject, sortingLayer);
				return true;
			}
			return false;
		}

		private bool AddNewContentTag(GameObject parent, out GameObject tag)
		{
			Transform tagRoot = parent.transform.Find("NewContentTag");
			if (tagRoot != null && tagRoot.childCount <= 0)
			{
				tag = Instantiate<GameObject>(newContentTagPrefab);
				tag.transform.parent = tagRoot;
				tag.transform.localPosition = Vector3.zero;
				tag.name = "NewTag";
				SetSortingLayer(tag, sortingLayer);
				return true;
			}
			tag = null;
			return false;
		}

		private bool AddKingsFavoriteTag(GameObject parent, out GameObject tag)
		{
			Transform tagRoot = parent.transform.Find("NewContentTag");
			if (tagRoot != null && tagRoot.childCount <= 0)
			{
				tag = Instantiate<GameObject>(kingsFavoriteTagPrefab);
				tag.transform.parent = tagRoot;
				tag.transform.localPosition = Vector3.zero;
				tag.name = "KingsFavorite";
				SetSortingLayer(tag, sortingLayer);
				return true;
			}
			tag = null;
			return false;
		}

		private GameObject GetIconBackground(BasePart.PartTier tier)
		{
			switch (tier)
			{
				default:
					return regularIcon;
				case BasePart.PartTier.Common:
					return commonIcon;
				case BasePart.PartTier.Rare:
					return rareIcon;
				case BasePart.PartTier.Epic:
					return epicIcon;
				case BasePart.PartTier.Legendary:
					return legendaryIcon;
			}
		}

		private void DisableEmptyIcons()
		{
			for (int partIndex = 0; partIndex < emptyParts.Count; partIndex++)
			{
				if (emptyParts[partIndex] == null)
				{
					emptyParts.RemoveAt(partIndex--);
				}
				else
				{
					emptyParts[partIndex].SetActive(false);
				}
			}
		}

		private bool IsKingsFavorite(BasePart part)
		{
			return (WPFMonoBehaviour.levelManager == null || WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode) && GameProgress.GetBool(ProgressKeys.CakeRaceUnlockShown, false, GameProgress.Location.Local, null) && Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite != null && Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite.name == part.name;
		}

		private void Update()
		{
			GuiManager.Pointer pointer = GuiManager.GetPointer();
			if (pointer.dragging && !interacting && IsPointerWithinListHeight(pointer.position))
			{
				lastPointerScreenPosition = pointer.position;
				interacting = true;
				if (OnPartListDragBegin != null)
				{
					OnPartListDragBegin();
				}
			}
			if (pointer.dragging && interacting)
			{
				Vector3 previousPointerWorld = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(lastPointerScreenPosition);
				Vector3 pointerWorld = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(pointer.position);
				lastPointerScreenPosition = pointer.position;
				scrollDeltaX = pointerWorld.x - previousPointerWorld.x;
				lastMovement += Mathf.Abs(scrollDeltaX);
				if (Mathf.Abs(scrollDeltaX) > 0f)
				{
					Move(scrollDeltaX, true);
				}
			}
			if (pointer.up && interacting)
			{
				interacting = false;
				lastMovement = 0f;
			}
			if (!interacting)
			{
				HandleScrollInput();
				if (Mathf.Abs(scrollDeltaX) > 0.1f)
				{
					Move(scrollDeltaX, true);
					scrollDeltaX -= scrollDeltaX / (float)momentumSlide;
				}
				else if (Time.unscaledTime >= scrollActiveUntil)
				{
					float distanceToTarget = scrollPivot.localPosition.x - targetPosition;
					float step = Mathf.SmoothDamp(distanceToTarget, 0f, ref snapVelocityX, 0.2f);
					Move(step - distanceToTarget, false);
				}
			}
		}

		// Two-finger swipes (either axis) and the mouse wheel browse the part list;
		// it snaps back to a column once the scrolling stops.
		private void HandleScrollInput()
		{
			if (Singleton<InputManager>.Instance.UsesTouchInput || scrollPivot == null)
			{
				return;
			}
			Vector2 scrollDelta = TrackpadInput.ScrollDelta;
			if (scrollDelta == Vector2.zero || !IsPointerWithinListHeight(InputManager.MousePosition))
			{
				return;
			}
			float scrollAmount = (Mathf.Abs(scrollDelta.x) <= Mathf.Abs(scrollDelta.y)) ? scrollDelta.y : scrollDelta.x;
			float scrollWorld;
			if (TrackpadInput.IsPreciseScroll)
			{
				scrollWorld = TrackpadInput.LinesToPixels(scrollAmount) * 2f * WPFMonoBehaviour.hudCamera.orthographicSize / (float)Screen.height;
			}
			else
			{
				float columnWidth = (columnPositions.Count <= 1) ? 2f : (totalWidth / (float)columnPositions.Count);
				scrollWorld = scrollAmount * Mathf.Max(1f, columnWidth);
			}
			scrollDeltaX = 0f;
			snapVelocityX = 0f;
			Move(scrollWorld, true);
			scrollActiveUntil = Time.unscaledTime + 0.15f;
			TrackpadInput.ClaimScroll();
		}

		private bool IsPointerWithinListHeight(Vector3 pointerPos)
		{
			Vector3 localPointer = transform.InverseTransformPoint(WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(pointerPos));
			return localPointer.y < 6.5f && localPointer.y > -6f;
		}

		private void Move(float delta, bool checkTarget = true)
		{
			if (checkTarget && scrollPivot.localPosition.x < LeftLimit - limitMargin && delta < 0f)
			{
				scrollDeltaX = 0f;
				targetPosition = GetTargetPosition();
			}
			else if (checkTarget && scrollPivot.localPosition.x > RightLimit + limitMargin && delta > 0f)
			{
				scrollDeltaX = 0f;
				targetPosition = GetTargetPosition();
			}
			else
			{
				scrollPivot.localPosition = new Vector3(scrollPivot.localPosition.x + delta, scrollPivot.localPosition.y, scrollPivot.localPosition.z);
				if (OnPartListingMoved != null)
				{
					OnPartListingMoved(CalculateRelativePosition(scrollPivot.localPosition.x));
				}
			}
			if (checkTarget)
			{
				targetPosition = GetTargetPosition();
			}
		}

		private void MoveToPart(Transform targetTf)
		{
			if (targetTf == null)
			{
				return;
			}
			targetPosition = GetTargetPosition(-targetTf.localPosition.x);
			float distance = scrollPivot.localPosition.x - targetPosition;
			scrollDeltaX = 0f;
			Move(-distance, false);
		}

		private float GetTargetPosition(float forPosition)
		{
			float closestDistance = float.MaxValue;
			int columnIndex = 0;
			while (columnIndex < columnPositions.Count)
			{
				if (closestDistance > Mathf.Abs(forPosition + columnPositions[columnIndex] - RightLimit))
				{
					closestDistance = Mathf.Abs(forPosition + columnPositions[columnIndex] - RightLimit);
					columnIndex++;
				}
				else
				{
					if (columnIndex == 1)
					{
						return Mathf.Clamp(-columnPositions[columnIndex - 1] + RightLimit, LeftLimit, RightLimit);
					}
					return Mathf.Clamp(-columnPositions[columnIndex - 1] + RightLimit - sideMargin + iconScale, LeftLimit, RightLimit);
				}
			}
			return Mathf.Clamp(-closestDistance, LeftLimit, RightLimit);
		}

		private float GetTargetPosition()
		{
			return GetTargetPosition(scrollPivot.localPosition.x);
		}

		private Material GetGreyMaterial(Material material)
		{
			AtlasMaterials atlasMaterials = AtlasMaterials.Instance;
			for (int materialIndex = 0; materialIndex < atlasMaterials.NormalMaterials.Count; materialIndex++)
			{
				if (material.name.Equals(atlasMaterials.NormalMaterials[materialIndex].name))
				{
					if (!normalMaterials.ContainsKey(atlasMaterials.GrayMaterials[materialIndex].name))
					{
						normalMaterials.Add(atlasMaterials.GrayMaterials[materialIndex].name, material);
					}
					return atlasMaterials.GrayMaterials[materialIndex];
				}
			}
			for (int renderQueueIndex = 0; renderQueueIndex < atlasMaterials.NormalMaterials.Count; renderQueueIndex++)
			{
				if (material.name.Equals(atlasMaterials.RenderQueueMaterials[renderQueueIndex].name))
				{
					if (!normalMaterials.ContainsKey(atlasMaterials.GrayMaterials[renderQueueIndex].name))
					{
						normalMaterials.Add(atlasMaterials.GrayMaterials[renderQueueIndex].name, material);
					}
					return atlasMaterials.GrayMaterials[renderQueueIndex];
				}
			}
			if (!normalMaterials.ContainsKey(grayMaterial.name))
			{
				normalMaterials.Add(grayMaterial.name, material);
			}
			return grayMaterial;
		}

		private bool IsGrayMaterial(Material material)
		{
			AtlasMaterials atlasMaterials = AtlasMaterials.Instance;
			for (int materialIndex = 0; materialIndex < atlasMaterials.GrayMaterials.Count; materialIndex++)
			{
				if (material.name.Equals(atlasMaterials.GrayMaterials[materialIndex].name))
				{
					return true;
				}
			}
			return material.name.Contains("Gray");
		}

		private float CalculateRelativePosition(float position)
		{
			float distanceToRight = Mathf.Abs(position - RightLimit);
			float range = Mathf.Abs(LeftLimit - RightLimit);
			if (range == 0f)
			{
				return 0.5f;
			}
			if (position > RightLimit)
			{
				return Mathf.Clamp01(-(distanceToRight / range));
			}
			return Mathf.Clamp01(distanceToRight / range);
		}

		public void OpenShop()
		{
			gameObject.SetActive(false);
			LevelManager levelManager = WPFMonoBehaviour.levelManager;
			if (levelManager != null)
			{
				levelManager.InGameGUI.Hide();
				Singleton<ShopManager>.Instance.OpenShopPage(delegate
				{
					gameObject.SetActive(true);
					levelManager.InGameGUI.Show();
				}, "FieldOfDreams");
			}
			else
			{
				Singleton<ShopManager>.Instance.OpenShopPage(delegate
				{
					gameObject.SetActive(true);
				}, "FieldOfDreams");
			}
		}

		public Action<float> OnPartListingMoved;

		public Action OnPartListDragBegin;

		[SerializeField]
		private float verticalPadding;

		[SerializeField]
		private float horizontalPadding;

		[SerializeField]
		private float partPadding;

		[SerializeField]
		private float firstRowPadding;

		[SerializeField]
		private GameObject regularIcon;

		[SerializeField]
		private GameObject commonIcon;

		[SerializeField]
		private GameObject rareIcon;

		[SerializeField]
		private GameObject epicIcon;

		[SerializeField]
		private GameObject legendaryIcon;

		[SerializeField]
		private GameObject emptyIcon;

		[SerializeField]
		private GameObject selectedIcon;

		[SerializeField]
		private PartListingScrollbar scrollbar;

		[SerializeField]
		private int momentumSlide;

		private float scrollActiveUntil;

		[SerializeField]
		private float limitMargin;

		[SerializeField]
		private float sideMargin;

		[SerializeField]
		private float iconScale;

		[SerializeField]
		private Color darken;

		[SerializeField]
		private Color darkenGray;

		[SerializeField]
		private Material grayMaterial;

		[FormerlySerializedAs("newContentTag")]
		[SerializeField]
		private GameObject newContentTagPrefab;

		[FormerlySerializedAs("kingsFavoriteTag")]
		[SerializeField]
		private GameObject kingsFavoriteTagPrefab;

		[SerializeField]
		private GameObject toggleButton;

		[SerializeField]
		private string sortingLayer;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			PartListing.instance = null;
		}

		private static PartListing instance;

		private Dictionary<string, Material> darkMaterials;

		private Dictionary<string, Material> normalMaterials;

		private Vector2 lastPointerScreenPosition;

		private float scrollDeltaX;

		private float totalWidth;

		private float targetPosition;

		private float lastMovement;

		private bool interacting;

		private Transform scrollPivot;

		private List<float> columnPositions;

		private float snapVelocityX;

		private bool isInitialized;

		private bool showAll = true;

		private Action onClose;

		private Dictionary<ResourceId, PartData> parts;

		private Dictionary<GameObject, GameObject> scrollbarTagsByIcon;

		private List<GameObject> newPartTags;

		private List<ResourceId> partOrder;

		private List<ResourceId> customPartScope;

		private List<GameObject> emptyParts;

		private ResourceId centerPart;

		private GameData gameData;

		private string[] cachedPartTierNames;

		private class PartData
		{
			public PartData(BasePart part, PartListing partListInstance)
			{
				PartListing.PartData.partList = partListInstance;
				parts = new Dictionary<BasePart.PartTier, List<BasePart>>();
				parts.Add(part.m_partTier, new List<BasePart>());
				parts[part.m_partTier].Add(part);
				m_part = part;
				CustomPartInfo customPart = WPFMonoBehaviour.gameData.GetCustomPart(part.Id);
				partInstances = new Dictionary<BasePart.PartTier, List<GameObject>>();
				partInstances.Add(part.m_partTier, new List<GameObject>());
				selectedIcon = null;
				if (customPart == null)
				{
					return;
				}
				for (int customPartIndex = 0; customPartIndex < customPart.PartList.Count; customPartIndex++)
				{
					if (customPart.PartList[customPartIndex].VisibleOnPartListBeforeUnlocking)
					{
						if (!parts.ContainsKey(customPart.PartList[customPartIndex].m_partTier))
						{
							parts.Add(customPart.PartList[customPartIndex].m_partTier, new List<BasePart>());
						}
						parts[customPart.PartList[customPartIndex].m_partTier].Add(customPart.PartList[customPartIndex]);
						if (!partInstances.ContainsKey(customPart.PartList[customPartIndex].m_partTier))
						{
							partInstances.Add(customPart.PartList[customPartIndex].m_partTier, new List<GameObject>());
						}
					}
				}
			}

			/// <summary>The part's prefab, whose ID the listing is keyed by.</summary>
			public BasePart Part
			{
				get
				{
					return m_part;
				}
			}

			public ResourceId PartId
			{
				get
				{
					return m_part.Id;
				}
			}

			public Transform SelectedIcon
			{
				get
				{
					return selectedIcon;
				}
			}

			public int PartCount(BasePart.PartTier tier)
			{
				return (!parts.ContainsKey(tier)) ? 0 : parts[tier].Count;
			}

			public int RowWidth()
			{
				int width = 0;
				foreach (KeyValuePair<BasePart.PartTier, List<BasePart>> tierParts in parts)
				{
					if (tierParts.Value.Count > width)
					{
						width = tierParts.Value.Count;
					}
				}
				if (parts.ContainsKey(BasePart.PartTier.Epic) && parts.ContainsKey(BasePart.PartTier.Legendary))
				{
					int epicAndLegendaryCount = parts[BasePart.PartTier.Epic].Count + parts[BasePart.PartTier.Legendary].Count;
					width = ((epicAndLegendaryCount <= width) ? width : epicAndLegendaryCount);
				}
				return width;
			}

			public Sprite GetIcon(BasePart.PartTier tier, int index)
			{
				BasePart basePart = (index >= PartCount(tier)) ? null : parts[tier][index];
				return basePart.m_constructionIconSprite;
			}

			public void AddPartRoot(BasePart.PartTier partTier, GameObject partRoot)
			{
				if (partInstances.ContainsKey(partTier) && parts.ContainsKey(partTier))
				{
					partRoot.name = parts[partTier][partInstances[partTier].Count].name;
					partInstances[partTier].Add(partRoot);
				}
			}

			public void AddSelectedIcon(Transform icon)
			{
				selectedIcon = icon;
				int lastUsedPartIndex = CustomizationManager.GetLastUsedPartIndex(m_part.m_partType);
				UpdateSelectionIcon(WPFMonoBehaviour.gameData.GetCustomPart(PartId, lastUsedPartIndex).name);
			}

			public void UpdateSelectionIcon(string partName)
			{
				if (partInstances != null)
				{
					foreach (KeyValuePair<BasePart.PartTier, List<GameObject>> tierInstances in partInstances)
					{
						int iconIndex = 0;
						foreach (GameObject icon in tierInstances.Value)
						{
							if (partName == icon.name)
							{
								PartListing.PartData.partList.SetIconDarkened(icon, false);
								PartListing.PartData.partList.ClearNewTags(icon);
								if (PartListing.PartData.partList.scrollbarTagsByIcon.ContainsKey(icon))
								{
									Destroy(PartListing.PartData.partList.scrollbarTagsByIcon[icon]);
									PartListing.PartData.partList.scrollbarTagsByIcon.Remove(icon);
								}
							}
							else if (icon != null)
							{
								PartListing.PartData.partList.SetIconDarkened(icon, true);
							}
							iconIndex++;
						}
					}
				}
			}

			public void ShowXPParticles(string partName)
			{
				if (partInstances == null)
				{
					return;
				}
				foreach (KeyValuePair<BasePart.PartTier, List<GameObject>> tierInstances in partInstances)
				{
					int iconIndex = 0;
					while (iconIndex < tierInstances.Value.Count)
					{
						if (partName == tierInstances.Value[iconIndex].name)
						{
							GameObject particlesPrefab;
							switch (tierInstances.Key)
							{
								case BasePart.PartTier.Common:
									particlesPrefab = WPFMonoBehaviour.gameData.m_xpParticlesSmall;
									break;
								case BasePart.PartTier.Rare:
									particlesPrefab = WPFMonoBehaviour.gameData.m_xpParticlesMedium;
									break;
								case BasePart.PartTier.Epic:
								case BasePart.PartTier.Legendary:
									particlesPrefab = WPFMonoBehaviour.gameData.m_xpParticlesLarge;
									break;
								default:
									particlesPrefab = null;
									break;
							}
							if (particlesPrefab == null)
							{
								return;
							}
							GameObject particles = Instantiate<GameObject>(particlesPrefab, tierInstances.Value[iconIndex].transform.position + Vector3.back, Quaternion.identity);
							LayerHelper.SetLayer(particles, tierInstances.Value[iconIndex].layer, true);
							LayerHelper.SetOrderInLayer(particles, 1, true);
							LayerHelper.SetSortingLayer(particles, tierInstances.Value[iconIndex].GetComponent<Renderer>().sortingLayerName, true);
							particles.GetComponent<Renderer>().sortingLayerID = tierInstances.Value[iconIndex].GetComponent<Renderer>().sortingLayerID;
							ParticleSystem particlesSystem = particles.GetComponent<ParticleSystem>();
							Destroy(particles, particlesSystem.time + particlesSystem.main.startLifetimeMultiplier);
							return;
						}
						else
						{
							iconIndex++;
						}
					}
				}
			}

			public void PlaySelectionAudio(string partName)
			{
				if (parts == null)
				{
					return;
				}
				foreach (KeyValuePair<BasePart.PartTier, List<BasePart>> tierParts in parts)
				{
					for (int partIndex = 0; partIndex < tierParts.Value.Count; partIndex++)
					{
						if (tierParts.Value[partIndex].name == partName)
						{
							for (int tagIndex = 0; tagIndex < tierParts.Value[partIndex].tags.Count; tagIndex++)
							{
								string tagName = tierParts.Value[partIndex].tags[tagIndex];
								if (tagName != null)
								{
									if (!(tagName == "Xmas_pig"))
									{
										if (!(tagName == "Alien_pig"))
										{
											if (tagName == "Alien_part")
											{
												Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.alienBeepBoop, WPFMonoBehaviour.mainCamera.transform.position);
											}
										}
										else
										{
											AudioSource[] alienLanguage = WPFMonoBehaviour.gameData.commonAudioCollection.alienLanguage;
											AudioSource effectSource = alienLanguage[UnityEngine.Random.Range(0, alienLanguage.Length)];
											Singleton<AudioManager>.Instance.SpawnOneShotEffect(effectSource, WPFMonoBehaviour.mainCamera.transform.position);
										}
									}
									else
									{
										Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.jingleBell, WPFMonoBehaviour.mainCamera.transform.position);
									}
								}
							}
						}
					}
				}
			}

			public bool ContainsNewParts()
			{
				foreach (KeyValuePair<BasePart.PartTier, List<BasePart>> tierParts in parts)
				{
					for (int partIndex = 0; partIndex < tierParts.Value.Count; partIndex++)
					{
						if (CustomizationManager.IsPartNew(tierParts.Value[partIndex]))
						{
							return true;
						}
					}
				}
				return false;
			}

			public void ClearPartRoots()
			{
				foreach (KeyValuePair<BasePart.PartTier, List<GameObject>> tierInstances in partInstances)
				{
					tierInstances.Value.Clear();
				}
			}

			// Without a domain reload, put back what the type initializer set.
			[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
			private static void ResetStatics()
			{
				PartListing.PartData.partList = null;
			}

			private static PartListing partList;

			public Dictionary<BasePart.PartTier, List<BasePart>> parts;

			public Dictionary<BasePart.PartTier, List<GameObject>> partInstances;

			private Transform selectedIcon;

			// CustomizationManager keys the last used skin by the part's enum
			// value until I2-5d of the resource IDs note, so callers pass
			// Part.m_partType to it.
			private BasePart m_part;
		}
	}
}
