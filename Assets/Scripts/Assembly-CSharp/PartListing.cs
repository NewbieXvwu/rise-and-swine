using System;
using System.Collections.Generic;
using UnityEngine;

public class PartListing : Widget
{
	private int PartTypeCount
	{
		get
		{
			if (cachedPartTypeNames == null)
			{
				cachedPartTypeNames = Enum.GetNames(typeof(BasePart.PartType));
			}
			return cachedPartTypeNames.Length;
		}
	}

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
		if (isInit)
		{
			return;
		}
		newButtons = new List<GameObject>();
		scrollbarNewTags = new Dictionary<GameObject, GameObject>();
		gameData = WPFMonoBehaviour.gameData;
		toggleButton.SetActive(false);
		emptyParts = new List<GameObject>();
		darkMaterials = new Dictionary<string, Material>();
		normalMaterials = new Dictionary<string, Material>();
		base.transform.position = WPFMonoBehaviour.hudCamera.transform.position + new Vector3(0f, 0f, 6f);
		columns = new List<float>();
		PartListing.instance = this;
		FillPartData();
		ReadPartOrder();
		isInit = true;
	}

	private void OnEnable()
	{
		if (scrollPivot == null)
		{
			CreateGUI();
		}
		BackgroundMask.Show(true, this, sortingLayer, base.transform, new Vector3(0f, 0f, 0.1f), false);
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
		foreach (KeyValuePair<string, Material> keyValuePair in darkMaterials)
		{
			if (keyValuePair.Value != null)
			{
				AtlasMaterials.Instance.RemoveMaterialInstance(keyValuePair.Value);
			}
		}
	}

	public static PartListing Create()
	{
		if (PartListing.instance != null)
		{
			return PartListing.instance;
		}
		PartListing.instance = UnityEngine.Object.Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_partListing).GetComponent<PartListing>();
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
		foreach (KeyValuePair<BasePart.PartType, PartData> keyValuePair in parts)
		{
			GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(selectedIcon);
			gameObject.transform.parent = scrollPivot;
			gameObject.name = keyValuePair.Key.ToString();
			SetSortingLayer(gameObject, sortingLayer);
		}
	}

	public void UpdateSelectionIcon(BasePart.PartType partType, string partName)
	{
		if (parts.ContainsKey(partType))
		{
			parts[partType].UpdateSelectionIcon(partName);
		}
	}

	public void ShowExperienceParticles(BasePart.PartType partType, string partName)
	{
		if (parts.ContainsKey(partType))
		{
			parts[partType].ShowXPParticles(partName);
		}
	}

	public void PlaySelectionAudio(BasePart.PartType partType, string partName)
	{
		if (parts.ContainsKey(partType))
		{
			parts[partType].PlaySelectionAudio(partName);
		}
	}

	public void OpenList()
	{
		SetPartScope(null);
		Open(null);
	}

	public void SetPartScope(List<BasePart.PartType> partScope)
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
		if (!isInit)
		{
			Init();
		}
		ClearNewTags(toggleButton);
		showAll = !showAll;
		int num = 0;
		int num2 = 0;
		columns.Clear();
		DisableEmptyIcons();
		if (showAll)
		{
			for (int i = 0; i < partOrder.Count; i++)
			{
				BasePart.PartType partType = partOrder[i];
				if (ValidPart(partType) && parts.ContainsKey(partType))
				{
					float num3 = (float)num * horizontalPadding + (float)num2 * partPadding;
					totalWidth = num3 + (float)(parts[partType].RowWidth() - 1) * horizontalPadding;
					RepositionIcons(parts[partType], num3);
					EnablePartIcons(parts[partType], true);
					num2++;
					num += parts[partType].RowWidth();
				}
			}
		}
		else if (!showAll && customPartScope != null)
		{
			for (int j = 0; j < partOrder.Count; j++)
			{
				BasePart.PartType partType2 = partOrder[j];
				if (ValidPart(partType2) && parts.ContainsKey(partType2))
				{
					if (customPartScope.Contains(partType2))
					{
						float num4 = (float)num * horizontalPadding + (float)num2 * partPadding;
						totalWidth = num4 + (float)(parts[partType2].RowWidth() - 1) * horizontalPadding;
						RepositionIcons(parts[partType2], num4);
						num2++;
						num += parts[partType2].RowWidth();
						EnablePartIcons(parts[partType2], true);
					}
					else
					{
						if (parts[partType2].ContainsNewParts())
						{
							AddNewContentTag(toggleButton);
						}
						EnablePartIcons(parts[partType2], false);
					}
				}
			}
		}
		toggleButton.transform.Find("Scoped").gameObject.SetActive(!showAll);
		toggleButton.transform.Find("Extended").gameObject.SetActive(showAll);
		targetPosition = GetTargetPosition();
		scrollbarNewTags.Clear();
		scrollbar.ClearNewPartButtons();
		InitNewButtons();
	}

	public void CenterOnPart(BasePart.PartType centerPart)
	{
		if (centerPart == BasePart.PartType.Unknown || (customPartScope != null && customPartScope.Contains(centerPart)))
		{
			this.centerPart = centerPart;
		}
	}

	public void Open(Action onClose)
	{
		this.onClose = onClose;
		Init();
		base.gameObject.SetActive(true);
		if (parts != null && parts.ContainsKey(centerPart))
		{
			MoveToPart(parts[centerPart].partInstances[BasePart.PartTier.Regular][0].transform);
		}
		scrollbarNewTags.Clear();
		scrollbar.ClearNewPartButtons();
		InitNewButtons();
	}

	public void Close()
	{
		base.gameObject.SetActive(false);
		if (onClose != null)
		{
			onClose();
		}
		onClose = null;
	}

	public List<GameObject> GetPartTierInstances(BasePart.PartType partType, BasePart.PartTier partTier)
	{
		if (parts != null && parts.ContainsKey(partType) && parts[partType].partInstances != null && parts[partType].partInstances.ContainsKey(partTier))
		{
			return parts[partType].partInstances[partTier];
		}
		return null;
	}

	public void SetRelativePosition(float x)
	{
		deltaX = 0f;
		targetPosition = GetTargetPosition(-Mathf.Abs(LeftLimit - RightLimit) * x + RightLimit);
	}

	private void FillPartData()
	{
		parts = new Dictionary<BasePart.PartType, PartData>();
		for (int i = 0; i < PartTypeCount; i++)
		{
			BasePart.PartType partType = (BasePart.PartType)i;
			if (ValidPart(partType))
			{
				GameObject part = gameData.GetPart(partType);
				if (part != null)
				{
					parts.Add(partType, new PartData(part.GetComponent<BasePart>(), this));
				}
			}
		}
	}

	private void ReadPartOrder()
	{
		partOrder = new List<BasePart.PartType>();
		string text = gameData.m_partOrderList.text;
		string[] array = text.Split(new char[]
		{
			'\n'
		});
		for (int i = 0; i < array.Length; i++)
		{
			if (!string.IsNullOrEmpty(array[i]))
			{
				try
				{
					partOrder.Add((BasePart.PartType)Enum.Parse(typeof(BasePart.PartType), array[i]));
				}
				catch
				{
				}
			}
		}
	}

	private bool ValidPart(BasePart.PartType type)
	{
		if (type == BasePart.PartType.Pumpkin)
		{
			return GameProgress.HasKey("SecretPumpkin", GameProgress.Location.Local, null);
		}
		return type != BasePart.PartType.Unknown && type != BasePart.PartType.MAX && type != BasePart.PartType.ObsoleteWheel && type != BasePart.PartType.JetEngine && type != BasePart.PartType.TimeBomb;
	}

	private void ClearGUI()
	{
		if (scrollPivot != null)
		{
			UnityEngine.Object.Destroy(scrollPivot.gameObject);
		}
		columns.Clear();
		for (int i = 0; i < PartTypeCount; i++)
		{
			if (parts.ContainsKey((BasePart.PartType)i))
			{
				parts[(BasePart.PartType)i].ClearPartRoots();
			}
		}
	}

	private void CreateGUI()
	{
		ClearNewbuttons();
		int num = 0;
		int num2 = 0;
		GameObject gameObject = new GameObject("Pivot");
		gameObject.transform.parent = base.transform;
		gameObject.transform.localPosition = Vector3.zero;
		scrollPivot = gameObject.transform;
		for (int i = 0; i < partOrder.Count; i++)
		{
			BasePart.PartType partType = partOrder[i];
			if (ValidPart(partType))
			{
				float num3 = (float)num * horizontalPadding + (float)num2 * partPadding;
				PartData partData = parts[partType];
				totalWidth = num3 + (float)(partData.RowWidth() - 1) * horizontalPadding;
				CreatePartIcons(partData, num3, gameObject.transform, newButtons);
				num2++;
				num += partData.RowWidth();
			}
		}
		scrollPivot.localPosition = new Vector3(GetTargetPosition(), scrollPivot.localPosition.y, scrollPivot.localPosition.z);
		targetPosition = GetTargetPosition();
		InitNewButtons();
	}

	private void CreatePartIcons(PartData data, float xPos, Transform parent, List<GameObject> newButtons)
	{
		for (int i = 0; i < PartTierCount - 1; i++)
		{
			for (int j = 0; j < data.RowWidth(); j++)
			{
				int index = j;
				Vector3 localPosition = new Vector3(xPos + (float)index * horizontalPadding, (float)(PartTierCount / 2) - (float)i * verticalPadding + verticalPadding);
				localPosition.y += ((i != 0) ? 0f : firstRowPadding);
				BasePart.PartTier tier = (BasePart.PartTier)i;
				bool flag;
				if (tier == BasePart.PartTier.Epic)
				{
					flag = (index < data.PartCount(tier) || data.PartCount(BasePart.PartTier.Legendary) > 0);
					if (index >= data.PartCount(tier))
					{
						index -= data.PartCount(tier);
						tier = BasePart.PartTier.Legendary;
					}
				}
				else
				{
					flag = (index < data.PartCount(tier));
				}
				if (!columns.Contains(localPosition.x))
				{
					columns.Add(localPosition.x);
				}
				if (flag)
				{
					GameObject bg = UnityEngine.Object.Instantiate<GameObject>(GetIconBackground(tier));
					bg.transform.parent = parent;
					bg.transform.localPosition = localPosition;
					Sprite icon2 = data.GetIcon(tier, index);
					GameObject icon = null;
					if (icon2 != null)
					{
						icon = UnityEngine.Object.Instantiate<GameObject>(icon2.gameObject);
						icon.transform.parent = bg.transform;
						icon.transform.localPosition = new Vector3(0f, 0f, -0.1f);
						icon.transform.localScale = Vector3.one * iconScale;
					}
					if (tier != BasePart.PartTier.Regular)
					{
						ToGray(bg, !CustomizationManager.IsPartUnlocked(data.parts[tier][index]));
					}
					if (IsKingsFavorite(data.parts[tier][index]))
					{
						GameObject gameObject;
						AddKingsFavoriteTag(bg, out gameObject);
					}
					GameObject item;
					if (CustomizationManager.IsPartNew(data.parts[tier][index]) && AddNewContentTag(bg, out item))
					{
						newButtons.Add(item);
					}
					data.AddPartRoot(tier, bg);
					Button button = bg.GetComponentInChildren<Button>();
					GameObjectEvents gameObjectEvents = bg.AddComponent<GameObjectEvents>();
					GameObjectEvents gameObjectEvents2 = gameObjectEvents;
					gameObjectEvents2.OnEnabled = (Action<bool>)Delegate.Combine(gameObjectEvents2.OnEnabled, new Action<bool>(delegate (bool enabled)
					{
						if (enabled)
						{
							if (IsKingsFavorite(data.parts[tier][index]))
							{
								GameObject gameObject2;
								AddKingsFavoriteTag(bg, out gameObject2);
							}
							else
							{
								ClearKingsFavoriteTag(bg);
							}
							if (tier != BasePart.PartTier.Regular)
							{
								bool flag2 = CustomizationManager.IsPartUnlocked(data.parts[tier][index]);
								ToGray(bg, !flag2);
								Collider component = bg.GetComponent<Collider>();
								component.enabled = flag2;
								button.enabled = flag2;
								if (tier == BasePart.PartTier.Legendary)
								{
									if (icon)
									{
										icon.SetActive(flag2);
									}
									bg.transform.Find("QuestionMark").gameObject.SetActive(!flag2);
								}
								int lastUsedPartIndex = CustomizationManager.GetLastUsedPartIndex(data.PartType);
								data.UpdateSelectionIcon(gameData.GetCustomPart(data.PartType, lastUsedPartIndex).name);
								if (CustomizationManager.IsPartNew(data.parts[tier][index]))
								{
									GameObject item2;
									if (AddNewContentTag(bg, out item2))
									{
										newButtons.Add(item2);
									}
								}
								else
								{
									ClearNewTags(bg);
								}
							}
						}
					}));
					GameObjectEvents gameObjectEvents3 = gameObjectEvents;
					gameObjectEvents3.OnVisible = (Action<bool>)Delegate.Combine(gameObjectEvents3.OnVisible, new Action<bool>(delegate (bool visible)
					{
						button.enabled = visible;
					}));
					SetSortingLayer(bg, sortingLayer);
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
		for (int i = 0; i < PartTierCount; i++)
		{
			BasePart.PartTier key = (BasePart.PartTier)i;
			if (data.partInstances != null && data.partInstances.ContainsKey(key))
			{
				for (int j = 0; j < data.partInstances[key].Count; j++)
				{
					data.partInstances[key][j].SetActive(enable);
				}
			}
		}
	}

	private void RepositionIcons(PartData data, float xPos)
	{
		for (int i = 0; i < PartTierCount - 1; i++)
		{
			for (int j = 0; j < data.RowWidth(); j++)
			{
				int index = j;
				BasePart.PartTier tier = (BasePart.PartTier)i;
				Vector3 localPosition = new Vector3(xPos + (float)index * horizontalPadding, (float)(PartTierCount / 2) - (float)i * verticalPadding + verticalPadding);
				localPosition.y += ((i != 0) ? 0f : firstRowPadding);
				if (!columns.Contains(localPosition.x))
				{
					columns.Add(localPosition.x);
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
						PartData data_ = data;
						GameObject gameObject;
						if (AddNewContentTag(data.partInstances[tier][index], out gameObject))
						{
							GameObjectEvents gameObjectEvents = gameObject.AddComponent<GameObjectEvents>();
							GameObjectEvents gameObjectEvents2 = gameObjectEvents;
							gameObjectEvents2.OnVisible = (Action<bool>)Delegate.Combine(gameObjectEvents2.OnVisible, new Action<bool>(delegate (bool visible)
							{
								if (visible)
								{
									CustomizationManager.SetPartNew(data_.parts[tier][index], false);
								}
							}));
							newButtons.Add(gameObject);
						}
					}
				}
			}
		}
		int lastUsedPartIndex = CustomizationManager.GetLastUsedPartIndex(data.PartType);
		data.UpdateSelectionIcon(gameData.GetCustomPart(data.PartType, lastUsedPartIndex).name);
	}

	private void ClearNewbuttons()
	{
		while (newButtons.Count > 0)
		{
			UnityEngine.Object.Destroy(newButtons[0]);
			newButtons.RemoveAt(0);
		}
		scrollbarNewTags.Clear();
		scrollbar.ClearNewPartButtons();
	}

	private void ClearNewTags(GameObject go)
	{
		Transform transform = go.transform.Find("NewContentTag");
		if (transform != null)
		{
			for (int i = 0; i < transform.transform.childCount; i++)
			{
				Transform child = transform.GetChild(i);
				if (child.name == "NewTag")
				{
					child.parent = null;
					UnityEngine.Object.Destroy(child.gameObject);
					i--;
				}
			}
		}
	}

	private void ClearKingsFavoriteTag(GameObject go)
	{
		Transform transform = go.transform.Find("NewContentTag");
		if (transform != null)
		{
			for (int i = 0; i < transform.transform.childCount; i++)
			{
				Transform child = transform.GetChild(i);
				if (child.name == "KingsFavorite")
				{
					child.parent = null;
					UnityEngine.Object.Destroy(child.gameObject);
					i--;
				}
			}
		}
	}

	private void InitNewButtons()
	{
		for (int i = 0; i < newButtons.Count; i++)
		{
			if (newButtons[i] == null)
			{
				newButtons.RemoveAt(i--);
			}
			else if (newButtons[i].activeInHierarchy && !(newButtons[i].transform.parent == null) && !(newButtons[i].transform.parent.parent == null))
			{
				GameObject value = scrollbar.SetNewPartButton(CalculateRelativePosition(RightLimit - newButtons[i].transform.parent.parent.localPosition.x));
				scrollbarNewTags.Add(newButtons[i].transform.parent.parent.gameObject, value);
			}
		}
	}

	private void ToDark(GameObject go, bool dark)
	{
		Renderer[] componentsInChildren = go.GetComponentsInChildren<Renderer>();
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			if (!(componentsInChildren[i].gameObject.name == "NewTag") && !(componentsInChildren[i].gameObject.name == "New") && !(componentsInChildren[i].gameObject.name == "KingsFavorite"))
			{
				componentsInChildren[i].sharedMaterial = ((!dark) ? GetNormalMaterial(componentsInChildren[i].sharedMaterial) : GetDarkMaterial(componentsInChildren[i].sharedMaterial));
			}
		}
	}

	private void ToGray(GameObject go, bool gray)
	{
		Renderer[] componentsInChildren = go.GetComponentsInChildren<Renderer>(true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			if (!(componentsInChildren[i].gameObject.name == "NewTag") && !(componentsInChildren[i].gameObject.name == "New") && !(componentsInChildren[i].gameObject.name == "KingsFavorite"))
			{
				if (!gray || !IsGrayMaterial(componentsInChildren[i].sharedMaterial))
				{
					componentsInChildren[i].sharedMaterial = ((!gray) ? GetNormalMaterial(componentsInChildren[i].sharedMaterial) : GetGreyMaterial(componentsInChildren[i].sharedMaterial));
				}
			}
		}
	}

	private void SetSortingLayer(GameObject go, string layer)
	{
		Renderer[] componentsInChildren = go.GetComponentsInChildren<Renderer>();
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			componentsInChildren[i].sortingLayerName = layer;
		}
	}

	private Material GetDarkMaterial(Material mat)
	{
		if (darkMaterials.ContainsKey(mat.name))
		{
			return darkMaterials[mat.name];
		}
		Material material = new Material(mat);
		AtlasMaterials.Instance.AddMaterialInstance(material);
		material.color = ((!IsGrayMaterial(mat)) ? darken : darkenGray);
		darkMaterials.Add(mat.name, material);
		if (!normalMaterials.ContainsKey(mat.name))
		{
			normalMaterials.Add(material.name, mat);
		}
		return material;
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
		Transform transform = parent.transform.Find("NewContentTag");
		if (transform != null && transform.childCount <= 0)
		{
			GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(newContentTag);
			gameObject.transform.parent = transform;
			gameObject.transform.localPosition = Vector3.zero;
			gameObject.name = "NewTag";
			SetSortingLayer(gameObject, sortingLayer);
			return true;
		}
		return false;
	}

	private bool AddNewContentTag(GameObject parent, out GameObject tag)
	{
		Transform transform = parent.transform.Find("NewContentTag");
		if (transform != null && transform.childCount <= 0)
		{
			tag = UnityEngine.Object.Instantiate<GameObject>(newContentTag);
			tag.transform.parent = transform;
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
		Transform transform = parent.transform.Find("NewContentTag");
		if (transform != null && transform.childCount <= 0)
		{
			tag = UnityEngine.Object.Instantiate<GameObject>(kingsFavoriteTag);
			tag.transform.parent = transform;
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
		for (int i = 0; i < emptyParts.Count; i++)
		{
			if (emptyParts[i] == null)
			{
				emptyParts.RemoveAt(i--);
			}
			else
			{
				emptyParts[i].SetActive(false);
			}
		}
	}

	private GameObject GetUnusedEmptyIcon()
	{
		for (int i = 0; i < emptyParts.Count; i++)
		{
			if (!(emptyParts[i] == null))
			{
				if (!emptyParts[i].activeSelf)
				{
					return emptyParts[i];
				}
			}
		}
		return UnityEngine.Object.Instantiate<GameObject>(emptyIcon);
	}

	private bool IsKingsFavorite(BasePart part)
	{
		return (WPFMonoBehaviour.levelManager == null || WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode) && GameProgress.GetBool("CakeRaceUnlockShown", false, GameProgress.Location.Local, null) && Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite != null && Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite.name == part.name;
	}

	private void Update()
	{
		GuiManager.Pointer pointer = GuiManager.GetPointer();
		if (pointer.dragging && !interacting && PointerIsTouching(pointer.position))
		{
			lastInputPos = pointer.position;
			interacting = true;
			if (OnPartListDragBegin != null)
			{
				OnPartListDragBegin();
			}
		}
		if (pointer.dragging && interacting)
		{
			Vector3 vector = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(lastInputPos);
			Vector3 vector2 = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(pointer.position);
			lastInputPos = pointer.position;
			deltaX = vector2.x - vector.x;
			lastMovement += Mathf.Abs(deltaX);
			if (Mathf.Abs(deltaX) > 0f)
			{
				Move(deltaX, true);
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
			if (Mathf.Abs(deltaX) > 0.1f)
			{
				Move(deltaX, true);
				deltaX -= deltaX / (float)momentumSlide;
			}
			else if (Time.unscaledTime >= scrollActiveUntil)
			{
				float num = scrollPivot.localPosition.x - targetPosition;
				float num2 = Mathf.SmoothDamp(num, 0f, ref xVelocity, 0.2f);
				Move(num2 - num, false);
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
		if (scrollDelta == Vector2.zero || !PointerIsTouching(InputManager.MousePosition))
		{
			return;
		}
		float num = (Mathf.Abs(scrollDelta.x) <= Mathf.Abs(scrollDelta.y)) ? scrollDelta.y : scrollDelta.x;
		float num2;
		if (TrackpadInput.IsPreciseScroll)
		{
			num2 = TrackpadInput.LinesToPixels(num) * 2f * WPFMonoBehaviour.hudCamera.orthographicSize / (float)Screen.height;
		}
		else
		{
			float num3 = (columns.Count <= 1) ? 2f : (totalWidth / (float)columns.Count);
			num2 = num * Mathf.Max(1f, num3);
		}
		deltaX = 0f;
		xVelocity = 0f;
		Move(num2, true);
		scrollActiveUntil = Time.unscaledTime + 0.15f;
		TrackpadInput.ClaimScroll();
	}

	private bool PointerIsTouching(Vector3 pointerPos)
	{
		Vector3 vector = base.transform.InverseTransformPoint(WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(pointerPos));
		return vector.y < 6.5f && vector.y > -6f;
	}

	private void Move(float delta, bool checkTarget = true)
	{
		if (checkTarget && scrollPivot.localPosition.x < LeftLimit - limitMargin && delta < 0f)
		{
			deltaX = 0f;
			targetPosition = GetTargetPosition();
		}
		else if (checkTarget && scrollPivot.localPosition.x > RightLimit + limitMargin && delta > 0f)
		{
			deltaX = 0f;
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
		float num = scrollPivot.localPosition.x - targetPosition;
		deltaX = 0f;
		Move(-num, false);
	}

	private float GetTargetPosition(float forPosition)
	{
		float num = float.MaxValue;
		int i = 0;
		while (i < columns.Count)
		{
			if (num > Mathf.Abs(forPosition + columns[i] - RightLimit))
			{
				num = Mathf.Abs(forPosition + columns[i] - RightLimit);
				i++;
			}
			else
			{
				if (i == 1)
				{
					return Mathf.Clamp(-columns[i - 1] + RightLimit, LeftLimit, RightLimit);
				}
				return Mathf.Clamp(-columns[i - 1] + RightLimit - sideMargin + iconScale, LeftLimit, RightLimit);
			}
		}
		return Mathf.Clamp(-num, LeftLimit, RightLimit);
	}

	private float GetTargetPosition()
	{
		return GetTargetPosition(scrollPivot.localPosition.x);
	}

	private Material GetGreyMaterial(Material material)
	{
		AtlasMaterials atlasMaterials = AtlasMaterials.Instance;
		for (int i = 0; i < atlasMaterials.NormalMaterials.Count; i++)
		{
			if (material.name.Equals(atlasMaterials.NormalMaterials[i].name))
			{
				if (!normalMaterials.ContainsKey(atlasMaterials.GrayMaterials[i].name))
				{
					normalMaterials.Add(atlasMaterials.GrayMaterials[i].name, material);
				}
				return atlasMaterials.GrayMaterials[i];
			}
		}
		for (int j = 0; j < atlasMaterials.NormalMaterials.Count; j++)
		{
			if (material.name.Equals(atlasMaterials.RenderQueueMaterials[j].name))
			{
				if (!normalMaterials.ContainsKey(atlasMaterials.GrayMaterials[j].name))
				{
					normalMaterials.Add(atlasMaterials.GrayMaterials[j].name, material);
				}
				return atlasMaterials.GrayMaterials[j];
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
		for (int i = 0; i < atlasMaterials.GrayMaterials.Count; i++)
		{
			if (material.name.Equals(atlasMaterials.GrayMaterials[i].name))
			{
				return true;
			}
		}
		return material.name.Contains("Gray");
	}

	private float CalculateRelativePosition(float position)
	{
		float num = Mathf.Abs(position - RightLimit);
		float num2 = Mathf.Abs(LeftLimit - RightLimit);
		if (num2 == 0f)
		{
			return 0.5f;
		}
		if (position > RightLimit)
		{
			return Mathf.Clamp01(-(num / num2));
		}
		return Mathf.Clamp01(num / num2);
	}

	public void OpenShop()
	{
		base.gameObject.SetActive(false);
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

	[SerializeField]
	private GameObject newContentTag;

	[SerializeField]
	private GameObject kingsFavoriteTag;

	[SerializeField]
	private GameObject toggleButton;

	[SerializeField]
	private string sortingLayer;

	private static PartListing instance;

	private Dictionary<string, Material> darkMaterials;

	private Dictionary<string, Material> normalMaterials;

	private Vector2 lastInputPos;

	private float deltaX;

	private float totalWidth;

	private float targetPosition;

	private float lastMovement;

	private bool interacting;

	private bool targeting;

	private Transform scrollPivot;

	private List<float> columns;

	private float xVelocity;

	private bool isInit;

	private bool showAll = true;

	private Action onClose;

	private Dictionary<BasePart.PartType, PartData> parts;

	private Dictionary<GameObject, GameObject> scrollbarNewTags;

	private List<GameObject> newButtons;

	private List<BasePart.PartType> partOrder;

	private List<BasePart.PartType> customPartScope;

	private List<GameObject> emptyParts;

	private BasePart.PartType centerPart;

	private GameData gameData;

	private string[] cachedPartTypeNames;

	private string[] cachedPartTierNames;

	private class PartData
	{
		public PartData(BasePart part, PartListing partListInstance)
		{
			PartListing.PartData.partList = partListInstance;
			parts = new Dictionary<BasePart.PartTier, List<BasePart>>();
			parts.Add(part.m_partTier, new List<BasePart>());
			parts[part.m_partTier].Add(part);
			type = part.m_partType;
			CustomPartInfo customPart = WPFMonoBehaviour.gameData.GetCustomPart(part.m_partType);
			partInstances = new Dictionary<BasePart.PartTier, List<GameObject>>();
			partInstances.Add(part.m_partTier, new List<GameObject>());
			selectedIcon = null;
			if (customPart == null)
			{
				return;
			}
			for (int i = 0; i < customPart.PartList.Count; i++)
			{
				if (customPart.PartList[i].VisibleOnPartListBeforeUnlocking)
				{
					if (!parts.ContainsKey(customPart.PartList[i].m_partTier))
					{
						parts.Add(customPart.PartList[i].m_partTier, new List<BasePart>());
					}
					parts[customPart.PartList[i].m_partTier].Add(customPart.PartList[i]);
					if (!partInstances.ContainsKey(customPart.PartList[i].m_partTier))
					{
						partInstances.Add(customPart.PartList[i].m_partTier, new List<GameObject>());
					}
				}
			}
		}

		public BasePart.PartType PartType
		{
			get
			{
				return type;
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
			int num = 0;
			foreach (KeyValuePair<BasePart.PartTier, List<BasePart>> keyValuePair in parts)
			{
				if (keyValuePair.Value.Count > num)
				{
					num = keyValuePair.Value.Count;
				}
			}
			if (parts.ContainsKey(BasePart.PartTier.Epic) && parts.ContainsKey(BasePart.PartTier.Legendary))
			{
				int num2 = parts[BasePart.PartTier.Epic].Count + parts[BasePart.PartTier.Legendary].Count;
				num = ((num2 <= num) ? num : num2);
			}
			return num;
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
			int lastUsedPartIndex = CustomizationManager.GetLastUsedPartIndex(type);
			UpdateSelectionIcon(WPFMonoBehaviour.gameData.GetCustomPart(type, lastUsedPartIndex).name);
		}

		public void UpdateSelectionIcon(string partName)
		{
			if (partInstances != null)
			{
				foreach (KeyValuePair<BasePart.PartTier, List<GameObject>> keyValuePair in partInstances)
				{
					int num = 0;
					foreach (GameObject gameObject in keyValuePair.Value)
					{
						if (partName == gameObject.name)
						{
							PartListing.PartData.partList.ToDark(gameObject, false);
							PartListing.PartData.partList.ClearNewTags(gameObject);
							if (PartListing.PartData.partList.scrollbarNewTags.ContainsKey(gameObject))
							{
								UnityEngine.Object.Destroy(PartListing.PartData.partList.scrollbarNewTags[gameObject]);
								PartListing.PartData.partList.scrollbarNewTags.Remove(gameObject);
							}
						}
						else if (gameObject != null)
						{
							PartListing.PartData.partList.ToDark(gameObject, true);
						}
						num++;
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
			foreach (KeyValuePair<BasePart.PartTier, List<GameObject>> keyValuePair in partInstances)
			{
				int i = 0;
				while (i < keyValuePair.Value.Count)
				{
					if (partName == keyValuePair.Value[i].name)
					{
						GameObject gameObject;
						switch (keyValuePair.Key)
						{
							case BasePart.PartTier.Common:
								gameObject = WPFMonoBehaviour.gameData.m_xpParticlesSmall;
								break;
							case BasePart.PartTier.Rare:
								gameObject = WPFMonoBehaviour.gameData.m_xpParticlesMedium;
								break;
							case BasePart.PartTier.Epic:
							case BasePart.PartTier.Legendary:
								gameObject = WPFMonoBehaviour.gameData.m_xpParticlesLarge;
								break;
							default:
								gameObject = null;
								break;
						}
						if (gameObject == null)
						{
							return;
						}
						GameObject gameObject2 = UnityEngine.Object.Instantiate<GameObject>(gameObject, keyValuePair.Value[i].transform.position + Vector3.back, Quaternion.identity);
						LayerHelper.SetLayer(gameObject2, keyValuePair.Value[i].layer, true);
						LayerHelper.SetOrderInLayer(gameObject2, 1, true);
						LayerHelper.SetSortingLayer(gameObject2, keyValuePair.Value[i].GetComponent<Renderer>().sortingLayerName, true);
						gameObject2.GetComponent<Renderer>().sortingLayerID = keyValuePair.Value[i].GetComponent<Renderer>().sortingLayerID;
						ParticleSystem component = gameObject2.GetComponent<ParticleSystem>();
						UnityEngine.Object.Destroy(gameObject2, component.time + component.main.startLifetimeMultiplier);
						return;
					}
					else
					{
						i++;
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
			foreach (KeyValuePair<BasePart.PartTier, List<BasePart>> keyValuePair in parts)
			{
				for (int i = 0; i < keyValuePair.Value.Count; i++)
				{
					if (keyValuePair.Value[i].name == partName)
					{
						for (int j = 0; j < keyValuePair.Value[i].tags.Count; j++)
						{
							string text = keyValuePair.Value[i].tags[j];
							if (text != null)
							{
								if (!(text == "Xmas_pig"))
								{
									if (!(text == "Alien_pig"))
									{
										if (text == "Alien_part")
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
			foreach (KeyValuePair<BasePart.PartTier, List<BasePart>> keyValuePair in parts)
			{
				for (int i = 0; i < keyValuePair.Value.Count; i++)
				{
					if (CustomizationManager.IsPartNew(keyValuePair.Value[i]))
					{
						return true;
					}
				}
			}
			return false;
		}

		public void ClearPartRoots()
		{
			foreach (KeyValuePair<BasePart.PartTier, List<GameObject>> keyValuePair in partInstances)
			{
				keyValuePair.Value.Clear();
			}
		}

		private static PartListing partList;

		public Dictionary<BasePart.PartTier, List<BasePart>> parts;

		public Dictionary<BasePart.PartTier, List<GameObject>> partInstances;

		private Transform selectedIcon;

		private BasePart.PartType type;
	}
}
