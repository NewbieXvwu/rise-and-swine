using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

public class ConstructionUI : WPFMonoBehaviour
{
	public List<ConstructionUI.PartDesc> PartDescriptors
	{
		get
		{
			return m_partDescs;
		}
	}

	public bool DisableFunctionality
	{
		get
		{
			return m_disableFunctionality;
		}
		set
		{
			m_disableFunctionality = value;
		}
	}

	public List<ConstructionUI.PartDesc> UnlockedParts
	{
		get
		{
			return m_unlockedParts;
		}
	}

	public int RotationCount
	{
		get
		{
			return m_rotationCounter;
		}
	}

	public int MoveCount
	{
		get
		{
			return m_moveCounter;
		}
	}

	private void AddMove()
	{
		m_lastMoveTime = Time.time;
		m_moveCounter++;
	}

	private void OnDestroy()
	{
		EventManager.Disconnect<UIEvent>(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
		EventManager.Disconnect<CustomizePartUI.PartCustomizationEvent>(new EventManager.OnEvent<CustomizePartUI.PartCustomizationEvent>(OnPartCustomization));
	}

	public ConstructionUI.PartDesc FindPartDesc(BasePart.PartType partType)
	{
		foreach (ConstructionUI.PartDesc partDesc in m_partDescs)
		{
			if (partDesc.part.m_partType == partType)
			{
				return partDesc;
			}
		}
		return null;
	}

	public int PartSelectorRowCount()
	{
		return partSelector.UsedRows;
	}

	public void SetPartSelectorMaxRowCount(int rows)
	{
		partSelector.SetMaxRows(rows);
	}

	public GameObject FindPartButton(BasePart.PartType partType)
	{
		return partSelector.FindPartButton(FindPartDesc(partType));
	}

	public void AddUnlockedPart(BasePart.PartType partType, int count)
	{
		foreach (ConstructionUI.PartDesc partDesc in m_partDescs)
		{
			if (partDesc.part.m_partType == partType)
			{
				partDesc.maxCount += count;
				EventManager.Send<PartCountChanged>(new PartCountChanged(partType, partDesc.CurrentCount));
			}
		}
	}

	private void OnEnable()
	{
		SetButtonPositions();
		m_lastMoveTime = Time.time;
		EventManager.Connect<GameTimePaused>(new EventManager.OnEvent<GameTimePaused>(ReceiveGameTimePaused));
		KeyListener.keyPressed += HandleKeyPressed;
	}

	private void OnDisable()
	{
		EventManager.Disconnect<GameTimePaused>(new EventManager.OnEvent<GameTimePaused>(ReceiveGameTimePaused));
		KeyListener.keyPressed -= HandleKeyPressed;
	}

	// Q / E flip (rotate) the part under the mouse, the same action as clicking
	// a placed part without dragging it.
	private void HandleKeyPressed(KeyCode key)
	{
		if ((key == KeyCode.Q || key == KeyCode.E) && !Singleton<InputManager>.Instance.UsesTouchInput)
		{
			FlipPartUnderPointer();
		}
	}

	private void FlipPartUnderPointer()
	{
		if (m_disableFunctionality || m_draggedElement != -1 || WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Building)
		{
			return;
		}
		Vector3 vector = WPFMonoBehaviour.ScreenToZ0(InputManager.MousePosition) - base.transform.position;
		int x = Mathf.RoundToInt(vector.x);
		int y = Mathf.RoundToInt(vector.y);
		ChangeCoordinatesToSelectBigPart(ref x, ref y);
		BasePart basePart = m_contraption.FindPartAt(x, y);
		if (basePart == null)
		{
			return;
		}
		if (basePart.enclosedPart)
		{
			basePart = basePart.enclosedPart;
		}
		if (basePart.m_static)
		{
			return;
		}
		if (m_contraption.Flip(basePart))
		{
			AddMove();
			m_rotationCounter++;
			Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.rotatePart);
		}
	}

	private void OnApplicationPause(bool paused)
	{
		if (paused && m_draggedElement != -1)
		{
			partSelector.ResetSelection();
			if (m_draggedElement != -1)
			{
				SetDraggedElement(-1);
			}
		}
	}

	private void ReceiveGameTimePaused(GameTimePaused data)
	{
		if (data.paused && m_draggedElement != -1)
		{
			partSelector.ResetSelection();
			if (m_draggedElement != -1)
			{
				SetDraggedElement(-1);
			}
		}
	}

	private void Awake()
	{
		EventManager.Connect<UIEvent>(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
		EventManager.Connect<CustomizePartUI.PartCustomizationEvent>(new EventManager.OnEvent<CustomizePartUI.PartCustomizationEvent>(OnPartCustomization));
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (GameObject gameObject in WPFMonoBehaviour.gameData.m_parts)
		{
			Transform transform = gameObject.transform;
			m_parts.Add(transform);
			BasePart component = gameObject.GetComponent<BasePart>();
			int partTypeCount = WPFMonoBehaviour.levelManager.GetPartTypeCount(component.m_partType);
			if (partTypeCount != 0 || m_purchasableParts.Contains(transform))
			{
				Transform transform2 = UnityEngine.Object.Instantiate<Transform>(transform);
				component = transform2.GetComponent<BasePart>();
				transform2.gameObject.SetActive(false);
				transform2.parent = base.transform;
				MeshRenderer component2 = transform2.GetComponent<MeshRenderer>();
				if (component.m_constructionIconSprite)
				{
					component2 = component.m_constructionIconSprite.GetComponent<MeshRenderer>();
				}
				if (component2)
				{
					if (component2.sharedMaterial)
					{
						Texture mainTexture = component2.sharedMaterial.mainTexture;
						if (mainTexture)
						{
							ConstructionUI.PartDesc partDesc = new ConstructionUI.PartDesc();
							partDesc.part = component;
							partDesc.tex = mainTexture;
							partDesc.coordX = num;
							partDesc.coordY = num2;
							partDesc.useCount = 0;
							partDesc.maxCount = partTypeCount;
							partDesc.customPartIndex = 0;
							if (WPFMonoBehaviour.levelManager.m_sandbox && !(WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode))
							{
								int unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(component.m_partType);
								if (unlockedSandboxPartCount > 0)
								{
									GameProgress.SetUnlockedSandboxPartCount(component.m_partType, 0);
									ConstructionUI.PartDesc partDesc2 = new ConstructionUI.PartDesc();
									partDesc2.part = partDesc.part;
									partDesc2.maxCount = unlockedSandboxPartCount;
									partDesc2.customPartIndex = 0;
									m_unlockedParts.Add(partDesc2);
									partDesc.maxCount -= unlockedSandboxPartCount;
								}
								unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, component.m_partType);
								if (unlockedSandboxPartCount > 0)
								{
									GameProgress.SetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, component.m_partType, 0);
									ConstructionUI.PartDesc partDesc3 = new ConstructionUI.PartDesc();
									partDesc3.part = partDesc.part;
									partDesc3.maxCount = unlockedSandboxPartCount;
									partDesc3.customPartIndex = 0;
									m_unlockedParts.Add(partDesc3);
									partDesc.maxCount -= unlockedSandboxPartCount;
								}
							}
							m_partDescs.Add(partDesc);
							WPFMonoBehaviour.levelManager.m_totalAvailableParts += partTypeCount;
							num++;
							if (num >= m_itemsPerRow)
							{
								num = 0;
								num2++;
							}
							num3++;
						}
					}
				}
			}
		}
		if (WPFMonoBehaviour.levelManager)
		{
			m_contraption = WPFMonoBehaviour.levelManager.ContraptionProto;
		}
		if (!m_contraption)
		{
			m_contraption = new GameObject("Contraption")
			{
				transform =
				{
					parent = base.transform,
					localPosition = Vector3.zero
				}
			}.AddComponent<Contraption>();
		}
		m_cellPrefab = ((!WPFMonoBehaviour.levelManager.GridCellPrefab) ? m_cellPrefab : WPFMonoBehaviour.levelManager.GridCellPrefab.transform);
		if (m_cellPrefab)
		{
			GameObject gameObject2 = new GameObject();
			gameObject2.transform.parent = base.transform;
			gameObject2.transform.localPosition = Vector3.zero;
			for (int i = 0; i < WPFMonoBehaviour.levelManager.GridHeight; i++)
			{
				for (int j = WPFMonoBehaviour.levelManager.GridXMin; j <= WPFMonoBehaviour.levelManager.GridXMax; j++)
				{
					if (WPFMonoBehaviour.levelManager.CanPlacePartAtGridCell(j, i))
					{
						Transform transform3 = UnityEngine.Object.Instantiate<Transform>(m_cellPrefab);
						transform3.transform.parent = gameObject2.transform;
						transform3.localPosition = new Vector3((float)j, (float)i, 1f);
						int key = i * 1000 + j;
						m_cellMap[key] = transform3;
					}
				}
			}
			m_grid = gameObject2.transform;
		}
		GameObject gameObject3 = GameObject.Find("InGameGUI");
		if (gameObject3)
		{
			clearButton = gameObject3.transform.Find("InGameBuildMenu").Find("ClearButton").gameObject;
			playButton = gameObject3.transform.Find("InGameBuildMenu").Find("PlayButton").gameObject;
			moveButtons = gameObject3.transform.Find("InGameBuildMenu").Find("MoveButtons").gameObject;
			moveLeftButton = moveButtons.transform.Find("MoveLeftButton").gameObject;
			moveRightButton = moveButtons.transform.Find("MoveRightButton").gameObject;
			moveUpButton = moveButtons.transform.Find("MoveUpButton").gameObject;
			moveDownButton = moveButtons.transform.Find("MoveDownButton").gameObject;
			partSelector = gameObject3.transform.Find("InGameBuildMenu").Find("PartSelector").GetComponent<PartSelector>();
			partSelector.SetParts(m_partDescs);
		}
	}

	public void SetCurrentContraption()
	{
		m_contraption = WPFMonoBehaviour.levelManager.ContraptionProto;
	}

	private void Update()
	{
		m_useDragOffset = (Singleton<InputManager>.Instance.UsesTouchInput && !Singleton<BuildCustomizationLoader>.Instance.IsHDVersion);
		m_allowDragPlacement = !Singleton<InputManager>.Instance.UsesTouchInput;

		if (m_disableFunctionality)
		{
			return;
		}
		if (m_draggedElement != -1)
		{
			m_lastMoveTime = Time.time;
			if (m_dragIcon)
			{
				Vector3 vector = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(GuiManager.GetPointer().position);
				vector.z = WPFMonoBehaviour.hudCamera.transform.position.z + 2f;
				vector += m_dragOffset;
				vector += m_dragIconOffset;
				m_dragIcon.transform.position = vector;
			}
		}
		SetButtonPositions();
		if (Touch.activeTouches.Count > 1)
		{
			CancelDrag();
		}
		HandleDragging();
	}

	private void SetButtonPositions()
	{
		SetHudPositionFromRelativeLevelPosition(clearButton, new Vector3((float)WPFMonoBehaviour.levelManager.GridXMin - 1f, 0.5f * (float)(WPFMonoBehaviour.levelManager.GridHeight - 1), 0f), new Vector3(-1.2f, 0f, 0f));
		SetHudPositionFromRelativeLevelPosition(playButton, new Vector3((float)WPFMonoBehaviour.levelManager.GridXMax + 1f, 0.5f * (float)(WPFMonoBehaviour.levelManager.GridHeight - 1), 0f), new Vector3(1.2f, 0f, 0f));
	}

	public void CheckUnlockedParts()
	{
		List<ConstructionUI.PartDesc> list = new List<ConstructionUI.PartDesc>();
		List<ConstructionUI.PartDesc> list2 = new List<ConstructionUI.PartDesc>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		foreach (Transform transform in m_parts)
		{
			Transform transform2 = UnityEngine.Object.Instantiate<Transform>(transform);
			BasePart component = transform2.GetComponent<BasePart>();
			transform2.gameObject.SetActive(false);
			int partTypeCount = WPFMonoBehaviour.levelManager.GetPartTypeCount(component.m_partType);
			if (partTypeCount == 0 && !m_purchasableParts.Contains(transform))
			{
				UnityEngine.Object.Destroy(transform2.gameObject);
			}
			else
			{
				transform2.parent = base.transform;
				MeshRenderer component2 = transform2.GetComponent<MeshRenderer>();
				if (transform2.GetComponent<BasePart>().m_constructionIconSprite)
				{
					component2 = transform2.GetComponent<BasePart>().m_constructionIconSprite.GetComponent<MeshRenderer>();
				}
				if (component2)
				{
					if (component2.sharedMaterial)
					{
						Texture mainTexture = component2.sharedMaterial.mainTexture;
						if (mainTexture)
						{
							ConstructionUI.PartDesc partDesc = new ConstructionUI.PartDesc();
							partDesc.part = component;
							partDesc.tex = mainTexture;
							partDesc.coordX = num;
							partDesc.coordY = num2;
							partDesc.useCount = WPFMonoBehaviour.levelManager.ContraptionProto.GetPartCount(component.m_partType);
							partDesc.maxCount = partTypeCount;
							partDesc.customPartIndex = 0;
							if (WPFMonoBehaviour.levelManager.m_sandbox)
							{
								int unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(component.m_partType);
								if (unlockedSandboxPartCount > 0)
								{
									GameProgress.SetUnlockedSandboxPartCount(component.m_partType, 0);
									list.Add(new ConstructionUI.PartDesc
									{
										part = partDesc.part,
										maxCount = unlockedSandboxPartCount,
										customPartIndex = 0
									});
									partDesc.maxCount -= unlockedSandboxPartCount;
								}
								if (unlockedSandboxPartCount > 0)
								{
									num4 += unlockedSandboxPartCount;
									WPFMonoBehaviour.levelManager.m_totalAvailableParts += unlockedSandboxPartCount;
								}
								unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, component.m_partType);
								if (unlockedSandboxPartCount > 0)
								{
									GameProgress.SetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, component.m_partType, 0);
									list.Add(new ConstructionUI.PartDesc
									{
										part = partDesc.part,
										maxCount = unlockedSandboxPartCount,
										customPartIndex = 0
									});
									partDesc.maxCount -= unlockedSandboxPartCount;
								}
								if (unlockedSandboxPartCount > 0)
								{
									num4 += unlockedSandboxPartCount;
									WPFMonoBehaviour.levelManager.m_totalAvailableParts += unlockedSandboxPartCount;
								}
								num++;
								if (num >= m_itemsPerRow)
								{
									num = 0;
									num2++;
								}
								num3++;
							}
							list2.Add(partDesc);
						}
					}
				}
			}
		}
		m_unlockedParts = list;
		if (num4 > 0)
		{
			m_partDescs = list2;
			RefreshButtons();
		}
		if (OnPartsUnlocked != null)
		{
			OnPartsUnlocked();
		}
	}

	public void RefreshButtons()
	{
		partSelector.SetParts(m_partDescs);
	}

	private void HandlePreviewSwipe()
	{
		if (m_draggedElement == -1)
		{
			GuiManager.Pointer pointer = GuiManager.GetPointer();
			if (pointer.down)
			{
				m_previewSwipeStarted = true;
				m_previewSwipeStartPosition = pointer.position;
			}
			if (pointer.up)
			{
				if (m_previewSwipeStarted)
				{
					float num = Vector3.Distance(m_previewSwipeStartPosition, pointer.position);
					num /= (float)Screen.width;
					if (num > 0.4f)
					{
						EventManager.Send<UIEvent>(new UIEvent(UIEvent.Type.Preview));
					}
				}
				m_previewSwipeStarted = false;
			}
		}
		else
		{
			m_previewSwipeStarted = false;
		}
	}

	private void HandleTutorialButton()
	{
		if (!m_tutorialPulseDone)
		{
			int tutorialBookOpenCount = GameProgress.GetTutorialBookOpenCount();
			if (tutorialBookOpenCount < 3)
			{
				if (Time.time - m_lastMoveTime > 7.5f * (float)tutorialBookOpenCount)
				{
					EventManager.Send<PulseButtonEvent>(new PulseButtonEvent(UIEvent.Type.OpenTutorial, true));
					m_tutorialPulseDone = true;
				}
			}
			else
			{
				m_tutorialPulseDone = true;
			}
		}
	}

	public Vector3 RelativeLevelPositionToHudPosition(Vector3 levelOffset)
	{
		Vector3 position = base.transform.position + levelOffset;
		Vector3 position2 = Camera.main.WorldToScreenPoint(position);
		return WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(position2);
	}

	private void SetHudPositionFromRelativeLevelPosition(GameObject obj, Vector3 levelOffset, Vector3 hudOffset)
	{
		Vector3 position = obj.transform.position;
		float z = position.z;
		Vector3 position2 = base.transform.position + levelOffset;
		Vector3 position3 = Camera.main.WorldToScreenPoint(position2);
		Vector3 vector = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(position3);
		vector += hudOffset;
		vector.z = z;
		if (Vector3.SqrMagnitude(position - vector) > 1E-06f)
		{
			obj.transform.position = vector;
		}
	}

	private void ReceiveUIEvent(UIEvent data)
	{
		switch (data.type)
		{
			case UIEvent.Type.MoveContraptionLeft:
				MoveContraption(-1, 0);
				break;
			case UIEvent.Type.MoveContraptionRight:
				MoveContraption(1, 0);
				break;
			case UIEvent.Type.MoveContraptionUp:
				MoveContraption(0, 1);
				break;
			case UIEvent.Type.MoveContraptionDown:
				MoveContraption(0, -1);
				break;
		}
	}

	private void ContraptionPartChanged(int x, int y)
	{
		if (m_contraption.Parts.Count < 2)
		{
			SetMoveButtonStates();
			return;
		}
		if (x == WPFMonoBehaviour.levelManager.GridXMin)
		{
			SetMoveButtonState(-1, 0);
		}
		if (x == WPFMonoBehaviour.levelManager.GridXMax)
		{
			SetMoveButtonState(1, 0);
		}
		if (y == 0)
		{
			SetMoveButtonState(0, -1);
		}
		if (y == WPFMonoBehaviour.levelManager.GridHeight - 1)
		{
			SetMoveButtonState(0, 1);
		}
	}

	public void SetMoveButtonStates()
	{
		SetMoveButtonState(1, 0);
		SetMoveButtonState(-1, 0);
		SetMoveButtonState(0, 1);
		SetMoveButtonState(0, -1);
	}

	private void SetMoveButtonState(int dx, int dy)
	{
		bool enabled = m_contraption.CanMoveOnGrid(dx, dy);
		if (dx == -1)
		{
			moveLeftButton.GetComponent<Renderer>().enabled = enabled;
			moveLeftButton.GetComponent<Collider>().enabled = enabled;
		}
		else if (dx == 1)
		{
			moveRightButton.GetComponent<Renderer>().enabled = enabled;
			moveRightButton.GetComponent<Collider>().enabled = enabled;
		}
		else if (dy == 1)
		{
			moveUpButton.GetComponent<Renderer>().enabled = enabled;
			moveUpButton.GetComponent<Collider>().enabled = enabled;
		}
		else if (dy == -1)
		{
			moveDownButton.GetComponent<Renderer>().enabled = enabled;
			moveDownButton.GetComponent<Collider>().enabled = enabled;
		}
	}

	private void MoveContraption(int dx, int dy)
	{
		AddMove();
		m_contraption.MoveOnGrid(dx, dy);
		if (dx != 0)
		{
			SetMoveButtonState(1, 0);
			SetMoveButtonState(-1, 0);
		}
		if (dy != 0)
		{
			SetMoveButtonState(0, 1);
			SetMoveButtonState(0, -1);
		}
	}

	public void SelectPart(ConstructionUI.PartDesc partDesc)
	{
		m_selectedElement = -1;
		for (int i = 0; i < m_partDescs.Count; i++)
		{
			if (m_partDescs[i].part == partDesc.part)
			{
				m_selectedElement = i;
				break;
			}
		}
	}

	public void StartDrag(ConstructionUI.PartDesc partDesc)
	{
		if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building)
		{
			int draggedElement = -1;
			for (int i = 0; i < m_partDescs.Count; i++)
			{
				if (m_partDescs[i] == partDesc)
				{
					if (m_partDescs[i].useCount < m_partDescs[i].maxCount)
					{
						m_partDescs[i].useCount++;
						EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, m_partDescs[i].CurrentCount));
						draggedElement = i;
					}
					break;
				}
			}
			SetDraggedElement(draggedElement);
		}
	}

	public bool IsDragging()
	{
		return m_draggedElement != -1;
	}

	public void CancelDrag(ConstructionUI.PartDesc partDesc)
	{
		SetDraggedElement(-1);
	}

	public void CancelDrag()
	{
		if (m_draggedElement != -1)
		{
			if (m_draggingFromContraption)
			{
				ConstructionUI.PartDesc partDesc = m_partDescs[m_draggedElement];
				partDesc.useCount++;
				EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
				BasePart basePart = SetPartAt(m_contraptionDragX, m_contraptionDragY, partDesc.part, true);
				ContraptionPartChanged(m_contraptionDragX, m_contraptionDragY);
				EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(partDesc.part.m_partType, partDesc.part.m_partTier, basePart.transform.position));
			}
			SetDraggedElement(-1);
		}
	}

	private void SetDraggedElement(int element)
	{
		SetDraggedElement(element, false, 0, 0);
	}

	private void SetDraggedElement(int element, bool fromContraption, int contraptionX, int contraptionY)
	{
		m_draggingFromContraption = fromContraption;
		m_contraptionDragX = contraptionX;
		m_contraptionDragY = contraptionY;
		m_dragStarted = false;
		if (m_useDragOffset)
		{
			if (fromContraption)
			{
				m_dragOffset = new Vector3(0f, 0.75f, 0f);
			}
			else
			{
				m_dragOffset = new Vector3(0f, 3f, 0f);
			}
		}
		if (m_draggedElement != -1)
		{
			ConstructionUI.PartDesc partDesc = m_partDescs[m_draggedElement];
			partDesc.useCount--;
			EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
		}
		m_draggedElement = element;
		if (element == -1)
		{
			if (m_dragIcon)
			{
				UnityEngine.Object.Destroy(m_dragIcon);
				m_dragIcon = null;
			}
		}
		else
		{
			if (m_dragIcon)
			{
				UnityEngine.Object.Destroy(m_dragIcon);
			}
			GameObject gameObject = null;
			BasePart basePart = null;
			if (m_draggingFromContraption)
			{
				basePart = WPFMonoBehaviour.gameData.GetCustomPart(m_partDescs[element].part.m_partType, m_draggedElementCustomizationIndex);
			}
			if (basePart != null)
			{
				gameObject = basePart.m_constructionIconSprite.gameObject;
			}
			if (gameObject == null)
			{
				gameObject = m_partDescs[element].part.m_constructionIconSprite.gameObject;
			}
			m_dragIcon = UnityEngine.Object.Instantiate<GameObject>(gameObject);
			float num = Vector3.Distance(GridPositionToGuiPosition(0, 0), GridPositionToGuiPosition(1, 0));
			ConstructionUI.SetSortingOrder(m_dragIcon, 0, "Popup");
			m_dragIcon.transform.localScale = new Vector3(num, num, num);
			EventManager.Send<DragStartedEvent>(new DragStartedEvent(m_partDescs[element].part.m_partType));
		}
	}

	public static void SetSortingOrder(GameObject target, int sortingOrder, string sortingLayer = "")
	{
		if (target == null)
		{
			return;
		}
		Renderer[] componentsInChildren = target.GetComponentsInChildren<Renderer>();
		if (componentsInChildren == null || componentsInChildren.Length == 0)
		{
			return;
		}
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			if (!string.IsNullOrEmpty(sortingLayer))
			{
				componentsInChildren[i].sortingLayerName = sortingLayer;
			}
			componentsInChildren[i].sortingOrder = sortingOrder;
		}
	}

	private int FindPartIndex(BasePart part)
	{
		for (int i = 0; i < m_partDescs.Count; i++)
		{
			if (m_partDescs[i].part.m_partType == part.m_partType)
			{
				return i;
			}
		}
		return -1;
	}

	private void OnPartCustomization(CustomizePartUI.PartCustomizationEvent data)
	{
		ConstructionUI.PartDesc partDesc = FindPartDesc(data.customizedPart);
		if (partDesc != null)
		{
			EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
		}
	}

	private void OnPartListingClosed()
	{
		OnCustomPartListClosed(BasePart.PartType.Unknown);
	}

	private void HandleDragging()
	{
		if (WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Building)
		{
			m_modifierDeleteActive = false;
			return;
		}
		GuiManager.Pointer pointer = ApplyDeleteModifier(GuiManager.GetPointer());
		int constructionUiRows = m_partDescs.Count / m_itemsPerRow + ((m_partDescs.Count % m_itemsPerRow != 0) ? 1 : 0);
		WPFMonoBehaviour.levelManager.m_constructionUiRows = constructionUiRows;
		if (pointer.down && !pointer.onWidget && m_draggedElement == -1 && !m_dragStarted)
		{
			Vector3 a = WPFMonoBehaviour.ScreenToZ0(pointer.position);
			Vector3 vector = a - base.transform.position;
			int x = Mathf.RoundToInt(vector.x);
			int y = Mathf.RoundToInt(vector.y);
			ChangeCoordinatesToSelectBigPart(ref x, ref y);
			BasePart basePart = m_contraption.FindPartAt(x, y);
			if (basePart)
			{
				if (basePart.enclosedPart)
				{
					basePart = basePart.enclosedPart;
				}
				if (!basePart.m_static)
				{
					m_dragStartPosition = pointer.position;
					m_dragStarted = true;
				}
			}
		}
		if (pointer.up)
		{
			if (m_dragStarted && m_draggedElement == -1)
			{
				Vector3 a2 = WPFMonoBehaviour.ScreenToZ0(m_dragStartPosition);
				Vector3 vector2 = a2 - base.transform.position;
				int x2 = Mathf.RoundToInt(vector2.x);
				int y2 = Mathf.RoundToInt(vector2.y);
				BasePart basePart2 = m_contraption.FindPartAt(x2, y2);
				if (basePart2)
				{
					if (basePart2.enclosedPart)
					{
						basePart2 = basePart2.enclosedPart;
					}
					bool flag = m_contraption.Flip(basePart2);
					if (flag)
					{
						AddMove();
						m_rotationCounter++;
						Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.rotatePart);
					}
				}
			}
			m_dragStarted = false;
		}
		float num = 1f;
		if (Singleton<InputManager>.Instance.UsesTouchInput)
		{
			num = ((!m_useDragOffset) ? 10f : 20f);
		}
		if (m_dragStarted && m_draggedElement == -1 && Vector3.Distance(pointer.position, m_dragStartPosition) >= num)
		{
			Vector3 a3 = WPFMonoBehaviour.ScreenToZ0(m_dragStartPosition);
			Vector3 vector3 = a3 - base.transform.position;
			int num2 = Mathf.RoundToInt(vector3.x);
			int num3 = Mathf.RoundToInt(vector3.y);
			BasePart basePart3 = m_contraption.FindPartAt(num2, num3);
			if (!basePart3 || (basePart3.m_partType != BasePart.PartType.Rope && basePart3.m_partType != BasePart.PartType.Spring))
			{
				ChangeCoordinatesToSelectBigPart(ref num2, ref num3);
			}
			BasePart basePart4 = m_contraption.RemovePartAt(num2, num3);
			if (basePart4)
			{
				m_draggedElementCustomizationIndex = basePart4.customPartIndex;
				EventManager.Send<PartRemovedEvent>(new PartRemovedEvent(basePart4.m_partType, basePart4.transform.position));
				draggedPartRotation = basePart4.m_gridRotation;
				draggedPartFlipped = basePart4.m_flipped;
				for (int i = 0; i < m_partDescs.Count; i++)
				{
					if (m_partDescs[i].part.m_partType == basePart4.m_partType)
					{
						m_dragStartedFromContraption = true;
						SetDraggedElement(i, true, num2, num3);
						m_selectedElement = i;
						partSelector.SetSelection(m_partDescs[m_selectedElement]);
						break;
					}
				}
				UnityEngine.Object.Destroy(basePart4.gameObject);
				ContraptionPartChanged(num2, num3);
				PlayDragSound();
			}
		}
		if (m_draggedElement != -1)
		{
			ConstructionUI.PartDesc partDesc = m_partDescs[m_draggedElement];
			Vector3 position = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(pointer.position) + m_dragOffset;
			Vector3 position2 = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().WorldToScreenPoint(position);
			Vector3 vector4 = Camera.main.ScreenToWorldPoint(position2);
			EventManager.Send<DraggingPartEvent>(new DraggingPartEvent(partDesc.part.m_partType, vector4));
			Vector3 vector5 = vector4 - base.transform.position;
			int num4 = Mathf.RoundToInt(vector5.x);
			int num5 = Mathf.RoundToInt(vector5.y);
			if (m_useDragOffset)
			{
				int key = num5 * 1000 + num4;
				Transform transform;
				if (m_cellMap.TryGetValue(key, out transform))
				{
					if (m_mouseOverCell)
					{
						m_mouseOverCell.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
					}
					m_mouseOverCell = transform;
					transform.transform.localScale = new Vector3(0.33f, 0.33f, 0.33f);
				}
				else if (m_mouseOverCell)
				{
					m_mouseOverCell.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
				}
			}
			if (pointer.up)
			{
				partDesc.customPartIndex = m_draggedElementCustomizationIndex;
				AddMove();
				if (WPFMonoBehaviour.levelManager.CanPlacePartAtGridCell(num4, num5) && m_contraption.CanPlaceSpecificPartAt(num4, num5, partDesc.part))
				{
					partDesc.useCount++;
					EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
					BasePart basePart5 = partDesc.part;
					if (m_draggingFromContraption)
					{
						basePart5 = WPFMonoBehaviour.gameData.GetCustomPart(basePart5.m_partType, m_draggedElementCustomizationIndex);
					}
					BasePart basePart6 = SetPartAt(num4, num5, basePart5, true);
					ContraptionPartChanged(num4, num5);
					PlayPartPlacedSound();
					EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(partDesc.part.m_partType, partDesc.part.m_partTier, basePart6.transform.position));
				}
				else
				{
					PlayRemoveSound();
				}
				SetDraggedElement(-1);
			}
		}
		else if (m_selectedElement != -1 && m_draggedElement == -1)
		{
			ConstructionUI.PartDesc partDesc2 = m_partDescs[m_selectedElement];
			Vector3 a4 = WPFMonoBehaviour.ScreenToZ0(pointer.position);
			Vector3 vector6 = a4 - base.transform.position;
			int num6 = Mathf.RoundToInt(vector6.x);
			int num7 = Mathf.RoundToInt(vector6.y);
			BasePart basePart7 = m_contraption.FindPartAt(num6, num7);
			if (!basePart7 && (pointer.down || (m_allowDragPlacement && pointer.dragging)) && partDesc2.useCount < partDesc2.maxCount)
			{
				bool flag2 = TryPlacePartAtGridCell(num6, num7, partDesc2);
				if (flag2)
				{
					AddMove();
				}
			}
			else if (basePart7 && basePart7.CanEncloseParts() && partDesc2.part.CanBeEnclosed() && pointer.up && (!basePart7.enclosedPart || partDesc2.part.m_partType != basePart7.enclosedPart.m_partType) && partDesc2.useCount < partDesc2.maxCount)
			{
				bool flag3 = TryPlacePartAtGridCell(num6, num7, partDesc2);
				if (flag3)
				{
					AddMove();
				}
			}
		}
		if (pointer.secondaryDown)
		{
			m_rightDragStartPosition = pointer.position;
		}
		if (m_draggedElement == -1 && (pointer.secondaryDown || (pointer.secondaryDragging && pointer.position != m_rightDragStartPosition && !pointer.dragging)))
		{
			Vector3 a5 = WPFMonoBehaviour.ScreenToZ0(pointer.position);
			Vector3 vector7 = a5 - base.transform.position;
			int x3 = Mathf.RoundToInt(vector7.x);
			int y3 = Mathf.RoundToInt(vector7.y);
			BasePart basePart8 = m_contraption.FindPartAt(x3, y3);
			if (basePart8 && basePart8.enclosedPart)
			{
				basePart8 = basePart8.enclosedPart;
			}
			if (basePart8 && !basePart8.m_static)
			{
				BasePart basePart9 = m_contraption.RemovePartAt(x3, y3);
				if (basePart9)
				{
					EventManager.Send<PartRemovedEvent>(new PartRemovedEvent(basePart9.m_partType, basePart9.transform.position));
					for (int j = 0; j < m_partDescs.Count; j++)
					{
						if (m_partDescs[j].part.m_partType == basePart9.m_partType)
						{
							ConstructionUI.PartDesc partDesc3 = m_partDescs[j];
							partDesc3.useCount--;
							EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc3.part.m_partType, partDesc3.CurrentCount));
							AddMove();
							break;
						}
					}
					UnityEngine.Object.Destroy(basePart9.gameObject);
					ContraptionPartChanged(x3, y3);
				}
			}
		}
		if (m_draggedElement == -1 && m_mouseOverCell)
		{
			m_mouseOverCell.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
			m_mouseOverCell = null;
		}
	}

	// Option (or Control) + left click / drag deletes parts exactly like the right
	// mouse button does, which is far easier on a trackpad than a two-finger drag.
	// The gesture is latched on press, so releasing the key mid-drag keeps deleting.
	private GuiManager.Pointer ApplyDeleteModifier(GuiManager.Pointer pointer)
	{
		if (Singleton<InputManager>.Instance.UsesTouchInput)
		{
			m_modifierDeleteActive = false;
			return pointer;
		}
		if (pointer.down && !pointer.onWidget && m_draggedElement == -1 && !m_dragStarted && ConstructionUI.DeleteModifierHeld())
		{
			m_modifierDeleteActive = true;
		}
		if (!m_modifierDeleteActive)
		{
			return pointer;
		}
		GuiManager.Pointer pointer2 = new GuiManager.Pointer();
		pointer2.touching = pointer.touching;
		pointer2.position = pointer.position;
		pointer2.fingerId = pointer.fingerId;
		pointer2.widget = pointer.widget;
		pointer2.onWidget = pointer.onWidget;
		pointer2.touchUsed = pointer.touchUsed;
		pointer2.secondaryDown = pointer.secondaryDown || pointer.down;
		pointer2.secondaryUp = pointer.secondaryUp || pointer.up;
		pointer2.secondaryDragging = pointer.secondaryDragging || (pointer.dragging && !pointer.up);
		if (pointer.up || !pointer.dragging)
		{
			m_modifierDeleteActive = false;
		}
		return pointer2;
	}

	private static bool DeleteModifierHeld()
	{
		var keyboard = Keyboard.current;
		return keyboard != null && (keyboard.altKey.isPressed || keyboard.ctrlKey.isPressed);
	}

	private void OnCustomPartListClosed(BasePart.PartType partType = BasePart.PartType.Unknown)
	{
		if (m_dragStartedFromContraption && partType != BasePart.PartType.Unknown && m_currentCustomizablePartType == partType)
		{
			ConstructionUI.PartDesc partDesc = FindPartDesc(partType);
			partDesc.useCount++;
			EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
			BasePart basePart = SetPartAt(m_dragStartedX, m_dragStartedY, partDesc.part, true);
			ContraptionPartChanged(m_dragStartedX, m_dragStartedY);
			EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(partDesc.part.m_partType, partDesc.part.m_partTier, basePart.transform.position));
		}
		m_dragStartedFromContraption = false;
	}

	private void ChangeCoordinatesToSelectBigPart(ref int coordX, ref int coordY)
	{
		for (int i = -1; i <= 0; i++)
		{
			for (int j = -1; j <= 1; j++)
			{
				if (j != 0 || i != 0)
				{
					int num = coordX + j;
					int num2 = coordY + i;
					BasePart basePart = m_contraption.FindPartAt(num, num2);
					if (basePart)
					{
						if (basePart.enclosedPart)
						{
							basePart = basePart.enclosedPart;
						}
						if (num + basePart.m_gridXmin <= coordX && num + basePart.m_gridXmax >= coordX && num2 + basePart.m_gridYmin <= coordY && num2 + basePart.m_gridYmax >= coordY)
						{
							coordX = num;
							coordY = num2;
							return;
						}
					}
				}
			}
		}
	}

	private bool TryPlacePartAtGridCell(int coordX, int coordY, ConstructionUI.PartDesc partDesc)
	{
		if (WPFMonoBehaviour.levelManager.CanPlacePartAtGridCell(coordX, coordY) && m_contraption.CanPlaceSpecificPartAt(coordX, coordY, partDesc.part))
		{
			partDesc.useCount++;
			EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
			BasePart basePart = SetPartAt(coordX, coordY, partDesc.part, true);
			ContraptionPartChanged(coordX, coordY);
			PlayPartPlacedSound();
			EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(basePart.m_partType, basePart.m_partTier, basePart.transform.position));
			return true;
		}
		return false;
	}

	private void ClearNonChassisPart(int coordX, int coordY)
	{
		BasePart basePart = m_contraption.FindPartAt(coordX, coordY);
		if (basePart && (!basePart.IsPartOfChassis() || basePart.enclosedPart))
		{
			basePart = m_contraption.RemovePartAt(coordX, coordY);
			for (int i = 0; i < m_partDescs.Count; i++)
			{
				if (m_partDescs[i].part.m_partType == basePart.m_partType)
				{
					ConstructionUI.PartDesc partDesc = m_partDescs[i];
					partDesc.useCount--;
					EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
					break;
				}
			}
			UnityEngine.Object.Destroy(basePart.gameObject);
			ContraptionPartChanged(coordX, coordY);
		}
	}

	public Vector3 GridPositionToGuiPosition(int x, int y)
	{
		Vector3 position = m_contraption.transform.position;
		Vector3 position2 = position + Vector3.right * (float)x + Vector3.up * (float)y;
		Vector3 position3 = Camera.main.WorldToScreenPoint(position2);
		return WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(position3);
	}

	public Vector3 GridPositionToWorldPosition(int x, int y)
	{
		Vector3 position = m_contraption.transform.position;
		return position + Vector3.right * (float)x + Vector3.up * (float)y;
	}

	private void ClearCollidingParts(int coordX, int coordY, BasePart part)
	{
		for (int i = part.m_gridYmin; i <= part.m_gridYmax; i++)
		{
			for (int j = part.m_gridXmin; j <= part.m_gridXmax; j++)
			{
				if (j != 0 || i != 0)
				{
					if (part.m_partType == BasePart.PartType.GoldenPig)
					{
						BasePart basePart = m_contraption.FindPartAt(coordX + j, coordY + i);
						if (basePart && (basePart.m_partType == BasePart.PartType.Rope || basePart.m_partType == BasePart.PartType.Spring))
						{
							goto IL_79;
						}
					}
					ClearNonChassisPart(coordX + j, coordY + i);
				}
			IL_79:;
			}
		}
		if (!part.IsPartOfChassis())
		{
			for (int k = -1; k <= 0; k++)
			{
				for (int l = -1; l <= 1; l++)
				{
					BasePart basePart2 = m_contraption.FindPartAt(coordX + l, coordY + k);
					if (basePart2)
					{
						if (basePart2.enclosedPart)
						{
							basePart2 = basePart2.enclosedPart;
						}
						if (basePart2.m_partType == BasePart.PartType.KingPig || basePart2.m_partType == BasePart.PartType.GoldenPig)
						{
							if ((part.m_partType != BasePart.PartType.Rope && part.m_partType != BasePart.PartType.Spring) || basePart2.m_partType != BasePart.PartType.GoldenPig)
							{
								ClearNonChassisPart(coordX + l, coordY + k);
							}
						}
					}
				}
			}
		}
	}

	public BasePart SetPartAt(int coordX, int coordY, BasePart part, bool autoalign = true)
	{
		GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(part.gameObject);
		gameObject.SetActive(true);
		BasePart component = gameObject.GetComponent<BasePart>();
		ClearCollidingParts(coordX, coordY, component);
		component.PrePlaced();
		BasePart basePart2 = m_contraption.SetPartAt(coordX, coordY, component, autoalign);
		if (autoalign)
		{
			m_contraption.AutoAlign(component);
		}
		if (basePart2)
		{
			EventManager.Send<PartRemovedEvent>(new PartRemovedEvent(basePart2.m_partType, basePart2.transform.position));
			CollectPart(basePart2);
		}
		return component;
	}

	protected void CollectPart(BasePart part)
	{
		if (!part)
		{
			return;
		}
		foreach (ConstructionUI.PartDesc partDesc in m_partDescs)
		{
			if (partDesc != null && partDesc.part != null && partDesc.part.m_partType == part.m_partType)
			{
				partDesc.useCount--;
				EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
			}
		}
		if (part.enclosedPart)
		{
			CollectPart(part.enclosedPart);
		}
		UnityEngine.Object.Destroy(part.gameObject);
	}

	public void SetEnabled(bool enableUI, bool enableGrid)
	{
		if (m_grid)
		{
			m_grid.gameObject.SetActive(enableGrid);
		}
		partSelector.SetConstructionUI(this);
		if (enableUI)
		{
			m_contraption.RefreshConnections();
		}
		base.gameObject.SetActive(enableUI || enableGrid);
		base.enabled = enableUI;
	}

	public void ClearContraption()
	{
		m_contraption.RemoveAllDynamicParts();
		foreach (ConstructionUI.PartDesc partDesc in m_partDescs)
		{
			partDesc.useCount = 0;
			EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
		}
		SetMoveButtonStates();
		m_moveCounter = 0;
	}

	public void ApplySuperGlue(bool apply)
	{
		m_contraption.ApplySuperGlue(Glue.Type.Regular);
	}

	public void ApplySuperMagnet(bool apply)
	{
		m_contraption.HasSuperMagnet = apply;
	}

	public void ApplyTurboCharge(bool apply)
	{
		m_contraption.HasTurboCharge = apply;
	}

	public void ApplyNightVision(bool apply)
	{
		m_contraption.HasNightVision = apply;
	}

	public void PlayPartPlacedSound()
	{
		if (Singleton<AudioManager>.IsInstantiated())
		{
			Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.placePart);
		}
	}

	public void PlayDragSound()
	{
		if (WPFMonoBehaviour.gameData.commonAudioCollection.dragPart != null && Singleton<AudioManager>.IsInstantiated())
		{
			Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.dragPart);
		}
	}

	public void PlayRemoveSound()
	{
		if (Singleton<AudioManager>.IsInstantiated())
		{
			Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.removePart);
		}
	}

	public Action OnPartsUnlocked;

	public List<Transform> m_purchasableParts = new List<Transform>();

	public Transform m_gridPrefab;

	public Transform m_cellPrefab;

	public int m_itemsPerRow = 14;

	public float m_offsetX = 0.2f;

	public float m_offsetY = 0.2f;

	public float m_spacingX = 0.06f;

	public float m_scale = 0.1f;

	public Texture2D m_cellTextureValid;

	public Texture2D m_cellTextureInvalid;

	public Texture2D m_textureSelected;

	protected Transform m_grid;

	protected Dictionary<int, Transform> m_cellMap = new Dictionary<int, Transform>();

	protected List<Transform> m_partInstances = new List<Transform>();

	protected List<ConstructionUI.PartDesc> m_partDescs = new List<ConstructionUI.PartDesc>();

	protected List<ConstructionUI.PartDesc> m_purchasablePartDescs = new List<ConstructionUI.PartDesc>();

	protected List<ConstructionUI.PartDesc> m_unlockedParts = new List<ConstructionUI.PartDesc>();

	protected Contraption m_contraption;

	protected int m_draggedElement = -1;

	protected int m_draggedElementCustomizationIndex;

	protected bool m_draggingFromContraption;

	private bool m_dragStartedFromContraption;

	protected int m_contraptionDragX;

	protected int m_contraptionDragY;

	private int m_dragStartedX;

	private int m_dragStartedY;

	protected int m_flipCount;

	protected int m_selectedElement = -1;

	protected BasePart.GridRotation draggedPartRotation;

	protected bool draggedPartFlipped;

	protected GUIStyle m_textStyle;

	private GameObject clearButton;

	private GameObject playButton;

	private GameObject moveButtons;

	private GameObject moveLeftButton;

	private GameObject moveRightButton;

	private GameObject moveUpButton;

	private GameObject moveDownButton;

	private List<Transform> m_parts = new List<Transform>();

	private PartSelector partSelector;

	private GameObject m_dragIcon;

	private bool m_useDragOffset = true;

	private Vector3 m_dragOffset;

	private Vector3 m_dragIconOffset = Vector3.zero;

	private Transform m_mouseOverCell;

	private bool m_dragStarted;

	private Vector3 m_dragStartPosition;

	private Vector3 m_rightDragStartPosition;

	private bool m_modifierDeleteActive;

	private int m_moveCounter;

	private int m_rotationCounter;

	private float m_lastMoveTime;

	private bool m_tutorialPulseDone;

	private bool m_previewSwipeStarted;

	private Vector3 m_previewSwipeStartPosition;

	private bool m_allowDragPlacement;

	private bool m_disableFunctionality;

	private BasePart.PartType m_currentCustomizablePartType;

	public class PartDesc
	{
		public int CurrentCount
		{
			get
			{
				return maxCount - useCount;
			}
		}

		public BasePart part;

		public Texture tex;

		public int coordX;

		public int coordY;

		public int useCount;

		public int maxCount;

		public int sortKey;

		public int customPartIndex;

		public Transform currentPartIcon;
	}
}
