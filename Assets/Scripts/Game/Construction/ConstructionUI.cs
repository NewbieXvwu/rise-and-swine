using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using UnityEngine.Serialization;

namespace RiseAndSwine.Construction
{
	public class ConstructionUI : WPFMonoBehaviour
	{
		public List<ConstructionUI.PartDesc> PartDescriptors
		{
			get
			{
				return m_partDescriptors;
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
			return FindPartDesc(LegacyPartIds.ToId(partType));
		}

		/// <summary>The first part of the build menu whose part is <paramref name="id" />, or null.</summary>
		public ConstructionUI.PartDesc FindPartDesc(ResourceId id)
		{
			foreach (ConstructionUI.PartDesc partDesc in m_partDescriptors)
			{
				if (partDesc.part.Id == id)
				{
					return partDesc;
				}
			}
			return null;
		}

		public int PartSelectorRowCount()
		{
			return m_partSelector.UsedRows;
		}

		public void SetPartSelectorMaxRowCount(int rows)
		{
			m_partSelector.SetMaxRows(rows);
		}

		public GameObject FindPartButton(BasePart.PartType partType)
		{
			return m_partSelector.FindPartButton(FindPartDesc(partType));
		}

		public void AddUnlockedPart(BasePart.PartType partType, int count)
		{
			foreach (ConstructionUI.PartDesc partDesc in m_partDescriptors)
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
			PositionClearAndPlayButtons();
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
			if (m_disableFunctionality || m_draggedPartIndex != -1 || WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Building)
			{
				return;
			}
			Vector3 relativePointer = WPFMonoBehaviour.ScreenToZ0(InputManager.MousePosition) - transform.position;
			int gridX = Mathf.RoundToInt(relativePointer.x);
			int gridY = Mathf.RoundToInt(relativePointer.y);
			ResolveLargePartAnchorCell(ref gridX, ref gridY);
			BasePart partUnderPointer = m_contraption.FindPartAt(gridX, gridY);
			if (partUnderPointer == null)
			{
				return;
			}
			if (partUnderPointer.enclosedPart)
			{
				partUnderPointer = partUnderPointer.enclosedPart;
			}
			if (partUnderPointer.m_static)
			{
				return;
			}
			if (m_contraption.Flip(partUnderPointer))
			{
				AddMove();
				m_rotationCounter++;
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.rotatePart);
			}
		}

		private void OnApplicationPause(bool paused)
		{
			if (paused && m_draggedPartIndex != -1)
			{
				m_partSelector.ResetSelection();
				if (m_draggedPartIndex != -1)
				{
					SetDraggedPart(-1);
				}
			}
		}

		private void ReceiveGameTimePaused(GameTimePaused data)
		{
			if (data.paused && m_draggedPartIndex != -1)
			{
				m_partSelector.ResetSelection();
				if (m_draggedPartIndex != -1)
				{
					SetDraggedPart(-1);
				}
			}
		}

		private void Awake()
		{
			EventManager.Connect<UIEvent>(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			EventManager.Connect<CustomizePartUI.PartCustomizationEvent>(new EventManager.OnEvent<CustomizePartUI.PartCustomizationEvent>(OnPartCustomization));
			int columnIndex = 0;
			int rowIndex = 0;
			int acceptedPartCount = 0;
			foreach (GameObject partPrefab in WPFMonoBehaviour.gameData.m_parts)
			{
				Transform partTransform = partPrefab.transform;
				m_partPrefabs.Add(partTransform);
				BasePart basePart = partPrefab.GetComponent<BasePart>();
				int partTypeCount = WPFMonoBehaviour.levelManager.GetPartTypeCount(basePart.m_partType);
				if (partTypeCount != 0 || m_purchasableParts.Contains(partTransform))
				{
					Transform partInstance = Instantiate<Transform>(partTransform);
					basePart = partInstance.GetComponent<BasePart>();
					partInstance.gameObject.SetActive(false);
					partInstance.parent = base.transform;
					MeshRenderer iconRenderer = partInstance.GetComponent<MeshRenderer>();
					if (basePart.m_constructionIconSprite)
					{
						iconRenderer = basePart.m_constructionIconSprite.GetComponent<MeshRenderer>();
					}
					if (iconRenderer)
					{
						if (iconRenderer.sharedMaterial)
						{
							Texture mainTexture = iconRenderer.sharedMaterial.mainTexture;
							if (mainTexture)
							{
								ConstructionUI.PartDesc partDesc = new ConstructionUI.PartDesc();
								partDesc.part = basePart;
								partDesc.tex = mainTexture;
								partDesc.coordX = columnIndex;
								partDesc.coordY = rowIndex;
								partDesc.useCount = 0;
								partDesc.maxCount = partTypeCount;
								partDesc.customPartIndex = 0;
								if (WPFMonoBehaviour.levelManager.IsSandbox && !(WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode))
								{
									int unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(basePart.m_partType);
									if (unlockedSandboxPartCount > 0)
									{
										GameProgress.SetUnlockedSandboxPartCount(basePart.m_partType, 0);
										ConstructionUI.PartDesc sandboxPartDesc = new ConstructionUI.PartDesc();
										sandboxPartDesc.part = partDesc.part;
										sandboxPartDesc.maxCount = unlockedSandboxPartCount;
										sandboxPartDesc.customPartIndex = 0;
										m_unlockedParts.Add(sandboxPartDesc);
										partDesc.maxCount -= unlockedSandboxPartCount;
									}
									unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, basePart.m_partType);
									if (unlockedSandboxPartCount > 0)
									{
										GameProgress.SetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, basePart.m_partType, 0);
										ConstructionUI.PartDesc scenePartDesc = new ConstructionUI.PartDesc();
										scenePartDesc.part = partDesc.part;
										scenePartDesc.maxCount = unlockedSandboxPartCount;
										scenePartDesc.customPartIndex = 0;
										m_unlockedParts.Add(scenePartDesc);
										partDesc.maxCount -= unlockedSandboxPartCount;
									}
								}
								m_partDescriptors.Add(partDesc);
								WPFMonoBehaviour.levelManager.TotalAvailableParts += partTypeCount;
								columnIndex++;
								if (columnIndex >= m_partsPerRow)
								{
									columnIndex = 0;
									rowIndex++;
								}
								acceptedPartCount++;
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
						parent = transform,
						localPosition = Vector3.zero
					}
				}.AddComponent<Contraption>();
			}
			m_gridCellPrefab = ((!WPFMonoBehaviour.levelManager.GridCellPrefab) ? m_gridCellPrefab : WPFMonoBehaviour.levelManager.GridCellPrefab.transform);
			if (m_gridCellPrefab)
			{
				GameObject gridRoot = new GameObject();
				gridRoot.transform.parent = transform;
				gridRoot.transform.localPosition = Vector3.zero;
				for (int gridRow = 0; gridRow < WPFMonoBehaviour.levelManager.GridHeight; gridRow++)
				{
					for (int gridColumn = WPFMonoBehaviour.levelManager.GridXMin; gridColumn <= WPFMonoBehaviour.levelManager.GridXMax; gridColumn++)
					{
						if (WPFMonoBehaviour.levelManager.CanPlacePartAtGridCell(gridColumn, gridRow))
						{
							Transform cell = Instantiate<Transform>(m_gridCellPrefab);
							cell.transform.parent = gridRoot.transform;
							cell.localPosition = new Vector3((float)gridColumn, (float)gridRow, 1f);
							int cellKey = gridRow * 1000 + gridColumn;
							m_gridCellsByKey[cellKey] = cell;
						}
					}
				}
				m_grid = gridRoot.transform;
			}
			GameObject ingameGui = GameObject.Find("InGameGUI");
			if (ingameGui)
			{
				clearButton = ingameGui.transform.Find("InGameBuildMenu").Find("ClearButton").gameObject;
				playButton = ingameGui.transform.Find("InGameBuildMenu").Find("PlayButton").gameObject;
				moveButtons = ingameGui.transform.Find("InGameBuildMenu").Find("MoveButtons").gameObject;
				moveLeftButton = moveButtons.transform.Find("MoveLeftButton").gameObject;
				moveRightButton = moveButtons.transform.Find("MoveRightButton").gameObject;
				moveUpButton = moveButtons.transform.Find("MoveUpButton").gameObject;
				moveDownButton = moveButtons.transform.Find("MoveDownButton").gameObject;
				m_partSelector = ingameGui.transform.Find("InGameBuildMenu").Find("PartSelector").GetComponent<PartSelector>();
				m_partSelector.SetParts(m_partDescriptors);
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
			if (m_draggedPartIndex != -1)
			{
				m_lastMoveTime = Time.time;
				if (m_dragIcon)
				{
					Vector3 pointerWorld = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(GuiManager.GetPointer().position);
					pointerWorld.z = WPFMonoBehaviour.hudCamera.transform.position.z + 2f;
					pointerWorld += m_dragOffset;
					pointerWorld += m_dragIconOffset;
					m_dragIcon.transform.position = pointerWorld;
				}
			}
			PositionClearAndPlayButtons();
			if (Touch.activeTouches.Count > 1)
			{
				CancelDrag();
			}
			HandleDragging();
		}

		private void PositionClearAndPlayButtons()
		{
			SetHudPositionFromRelativeLevelPosition(clearButton, new Vector3((float)WPFMonoBehaviour.levelManager.GridXMin - 1f, 0.5f * (float)(WPFMonoBehaviour.levelManager.GridHeight - 1), 0f), new Vector3(-1.2f, 0f, 0f));
			SetHudPositionFromRelativeLevelPosition(playButton, new Vector3((float)WPFMonoBehaviour.levelManager.GridXMax + 1f, 0.5f * (float)(WPFMonoBehaviour.levelManager.GridHeight - 1), 0f), new Vector3(1.2f, 0f, 0f));
		}

		public void CheckUnlockedParts()
		{
			List<ConstructionUI.PartDesc> sandboxUnlockedParts = new List<ConstructionUI.PartDesc>();
			List<ConstructionUI.PartDesc> unlockedPartDescs = new List<ConstructionUI.PartDesc>();
			int columnIndex = 0;
			int rowIndex = 0;
			int acceptedPartCount = 0;
			int unlockedCount = 0;
			foreach (Transform partPrefab in m_partPrefabs)
			{
				Transform partInstance = Instantiate<Transform>(partPrefab);
				BasePart basePart = partInstance.GetComponent<BasePart>();
				partInstance.gameObject.SetActive(false);
				int partTypeCount = WPFMonoBehaviour.levelManager.GetPartTypeCount(basePart.m_partType);
				if (partTypeCount == 0 && !m_purchasableParts.Contains(partPrefab))
				{
					Destroy(partInstance.gameObject);
				}
				else
				{
					partInstance.parent = base.transform;
					MeshRenderer iconRenderer = partInstance.GetComponent<MeshRenderer>();
					if (partInstance.GetComponent<BasePart>().m_constructionIconSprite)
					{
						iconRenderer = partInstance.GetComponent<BasePart>().m_constructionIconSprite.GetComponent<MeshRenderer>();
					}
					if (iconRenderer)
					{
						if (iconRenderer.sharedMaterial)
						{
							Texture mainTexture = iconRenderer.sharedMaterial.mainTexture;
							if (mainTexture)
							{
								ConstructionUI.PartDesc partDesc = new ConstructionUI.PartDesc();
								partDesc.part = basePart;
								partDesc.tex = mainTexture;
								partDesc.coordX = columnIndex;
								partDesc.coordY = rowIndex;
								partDesc.useCount = WPFMonoBehaviour.levelManager.ContraptionProto.GetPartCount(basePart.m_partType);
								partDesc.maxCount = partTypeCount;
								partDesc.customPartIndex = 0;
								if (WPFMonoBehaviour.levelManager.IsSandbox)
								{
									int unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(basePart.m_partType);
									if (unlockedSandboxPartCount > 0)
									{
										GameProgress.SetUnlockedSandboxPartCount(basePart.m_partType, 0);
										sandboxUnlockedParts.Add(new ConstructionUI.PartDesc
										{
											part = partDesc.part,
											maxCount = unlockedSandboxPartCount,
											customPartIndex = 0
										});
										partDesc.maxCount -= unlockedSandboxPartCount;
									}
									if (unlockedSandboxPartCount > 0)
									{
										unlockedCount += unlockedSandboxPartCount;
										WPFMonoBehaviour.levelManager.TotalAvailableParts += unlockedSandboxPartCount;
									}
									unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, basePart.m_partType);
									if (unlockedSandboxPartCount > 0)
									{
										GameProgress.SetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, basePart.m_partType, 0);
										sandboxUnlockedParts.Add(new ConstructionUI.PartDesc
										{
											part = partDesc.part,
											maxCount = unlockedSandboxPartCount,
											customPartIndex = 0
										});
										partDesc.maxCount -= unlockedSandboxPartCount;
									}
									if (unlockedSandboxPartCount > 0)
									{
										unlockedCount += unlockedSandboxPartCount;
										WPFMonoBehaviour.levelManager.TotalAvailableParts += unlockedSandboxPartCount;
									}
									columnIndex++;
									if (columnIndex >= m_partsPerRow)
									{
										columnIndex = 0;
										rowIndex++;
									}
									acceptedPartCount++;
								}
								unlockedPartDescs.Add(partDesc);
							}
						}
					}
				}
			}
			m_unlockedParts = sandboxUnlockedParts;
			if (unlockedCount > 0)
			{
				m_partDescriptors = unlockedPartDescs;
				RefreshButtons();
			}
			if (OnPartsUnlocked != null)
			{
				OnPartsUnlocked();
			}
		}

		public void RefreshButtons()
		{
			m_partSelector.SetParts(m_partDescriptors);
		}

		private void HandlePreviewSwipe()
		{
			if (m_draggedPartIndex == -1)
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
						float swipeDistance = Vector3.Distance(m_previewSwipeStartPosition, pointer.position);
						swipeDistance /= (float)Screen.width;
						if (swipeDistance > 0.4f)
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
			Vector3 levelPosition = transform.position + levelOffset;
			Vector3 screenPosition = Camera.main.WorldToScreenPoint(levelPosition);
			return WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(screenPosition);
		}

		private void SetHudPositionFromRelativeLevelPosition(GameObject obj, Vector3 levelOffset, Vector3 hudOffset)
		{
			Vector3 currentPosition = obj.transform.position;
			float currentZ = currentPosition.z;
			Vector3 levelPosition = transform.position + levelOffset;
			Vector3 screenPosition = Camera.main.WorldToScreenPoint(levelPosition);
			Vector3 hudPosition = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(screenPosition);
			hudPosition += hudOffset;
			hudPosition.z = currentZ;
			if (Vector3.SqrMagnitude(currentPosition - hudPosition) > 1E-06f)
			{
				obj.transform.position = hudPosition;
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

		private void RefreshMoveButtonsAfterPartChange(int x, int y)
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
			bool canMove = m_contraption.CanMoveOnGrid(dx, dy);
			if (dx == -1)
			{
				moveLeftButton.GetComponent<Renderer>().enabled = canMove;
				moveLeftButton.GetComponent<Collider>().enabled = canMove;
			}
			else if (dx == 1)
			{
				moveRightButton.GetComponent<Renderer>().enabled = canMove;
				moveRightButton.GetComponent<Collider>().enabled = canMove;
			}
			else if (dy == 1)
			{
				moveUpButton.GetComponent<Renderer>().enabled = canMove;
				moveUpButton.GetComponent<Collider>().enabled = canMove;
			}
			else if (dy == -1)
			{
				moveDownButton.GetComponent<Renderer>().enabled = canMove;
				moveDownButton.GetComponent<Collider>().enabled = canMove;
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
			m_selectedPartIndex = -1;
			for (int partIndex = 0; partIndex < m_partDescriptors.Count; partIndex++)
			{
				if (m_partDescriptors[partIndex].part == partDesc.part)
				{
					m_selectedPartIndex = partIndex;
					break;
				}
			}
		}

		public void StartDrag(ConstructionUI.PartDesc partDesc)
		{
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building)
			{
				int draggedPartIndex = -1;
				for (int partIndex = 0; partIndex < m_partDescriptors.Count; partIndex++)
				{
					if (m_partDescriptors[partIndex] == partDesc)
					{
						if (m_partDescriptors[partIndex].useCount < m_partDescriptors[partIndex].maxCount)
						{
							m_partDescriptors[partIndex].useCount++;
							EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, m_partDescriptors[partIndex].CurrentCount));
							draggedPartIndex = partIndex;
						}
						break;
					}
				}
				SetDraggedPart(draggedPartIndex);
			}
		}

		public bool IsDragging()
		{
			return m_draggedPartIndex != -1;
		}

		public void CancelDrag(ConstructionUI.PartDesc partDesc)
		{
			SetDraggedPart(-1);
		}

		public void CancelDrag()
		{
			if (m_draggedPartIndex != -1)
			{
				if (m_draggingFromContraption)
				{
					ConstructionUI.PartDesc partDesc = m_partDescriptors[m_draggedPartIndex];
					partDesc.useCount++;
					EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
					BasePart placedPart = SetPartAt(m_draggedPartOriginX, m_draggedPartOriginY, partDesc.part, true);
					RefreshMoveButtonsAfterPartChange(m_draggedPartOriginX, m_draggedPartOriginY);
					EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(partDesc.part.m_partType, partDesc.part.m_partTier, placedPart.transform.position));
				}
				SetDraggedPart(-1);
			}
		}

		private void SetDraggedPart(int element)
		{
			SetDraggedPart(element, false, 0, 0);
		}

		private void SetDraggedPart(int element, bool fromContraption, int contraptionX, int contraptionY)
		{
			m_draggingFromContraption = fromContraption;
			m_draggedPartOriginX = contraptionX;
			m_draggedPartOriginY = contraptionY;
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
			if (m_draggedPartIndex != -1)
			{
				ConstructionUI.PartDesc partDesc = m_partDescriptors[m_draggedPartIndex];
				partDesc.useCount--;
				EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
			}
			m_draggedPartIndex = element;
			if (element == -1)
			{
				if (m_dragIcon)
				{
					Destroy(m_dragIcon);
					m_dragIcon = null;
				}
			}
			else
			{
				if (m_dragIcon)
				{
					Destroy(m_dragIcon);
				}
				GameObject iconPrefab = null;
				BasePart customPart = null;
				if (m_draggingFromContraption)
				{
					customPart = WPFMonoBehaviour.gameData.GetCustomPart(m_partDescriptors[element].part.m_partType, m_draggedPartCustomizationIndex);
				}
				if (customPart != null)
				{
					iconPrefab = customPart.m_constructionIconSprite.gameObject;
				}
				if (iconPrefab == null)
				{
					iconPrefab = m_partDescriptors[element].part.m_constructionIconSprite.gameObject;
				}
				m_dragIcon = Instantiate<GameObject>(iconPrefab);
				float iconScale = Vector3.Distance(GridPositionToGuiPosition(0, 0), GridPositionToGuiPosition(1, 0));
				ConstructionUI.SetSortingOrder(m_dragIcon, 0, "Popup");
				m_dragIcon.transform.localScale = new Vector3(iconScale, iconScale, iconScale);
				EventManager.Send<DragStartedEvent>(new DragStartedEvent(m_partDescriptors[element].part.m_partType));
			}
		}

		public static void SetSortingOrder(GameObject target, int sortingOrder, string sortingLayer = "")
		{
			if (target == null)
			{
				return;
			}
			Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
			if (renderers == null || renderers.Length == 0)
			{
				return;
			}
			for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
			{
				if (!string.IsNullOrEmpty(sortingLayer))
				{
					renderers[rendererIndex].sortingLayerName = sortingLayer;
				}
				renderers[rendererIndex].sortingOrder = sortingOrder;
			}
		}

		private int FindPartIndex(BasePart part)
		{
			for (int partIndex = 0; partIndex < m_partDescriptors.Count; partIndex++)
			{
				if (m_partDescriptors[partIndex].part.m_partType == part.m_partType)
				{
					return partIndex;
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
			int constructionUiRows = m_partDescriptors.Count / m_partsPerRow + ((m_partDescriptors.Count % m_partsPerRow != 0) ? 1 : 0);
			WPFMonoBehaviour.levelManager.ConstructionUiRows = constructionUiRows;
			if (pointer.down && !pointer.onWidget && m_draggedPartIndex == -1 && !m_dragStarted)
			{
				Vector3 pointerLevel = WPFMonoBehaviour.ScreenToZ0(pointer.position);
				Vector3 pointerOffset = pointerLevel - transform.position;
				int gridX = Mathf.RoundToInt(pointerOffset.x);
				int gridY = Mathf.RoundToInt(pointerOffset.y);
				ResolveLargePartAnchorCell(ref gridX, ref gridY);
				BasePart partUnderPointer = m_contraption.FindPartAt(gridX, gridY);
				if (partUnderPointer)
				{
					if (partUnderPointer.enclosedPart)
					{
						partUnderPointer = partUnderPointer.enclosedPart;
					}
					if (!partUnderPointer.m_static)
					{
						m_dragStartPosition = pointer.position;
						m_dragStarted = true;
					}
				}
			}
			if (pointer.up)
			{
				if (m_dragStarted && m_draggedPartIndex == -1)
				{
					Vector3 pressLevel = WPFMonoBehaviour.ScreenToZ0(m_dragStartPosition);
					Vector3 pressOffset = pressLevel - transform.position;
					int pressGridX = Mathf.RoundToInt(pressOffset.x);
					int pressGridY = Mathf.RoundToInt(pressOffset.y);
					BasePart pressedPart = m_contraption.FindPartAt(pressGridX, pressGridY);
					if (pressedPart)
					{
						if (pressedPart.enclosedPart)
						{
							pressedPart = pressedPart.enclosedPart;
						}
						bool flipped = m_contraption.Flip(pressedPart);
						if (flipped)
						{
							AddMove();
							m_rotationCounter++;
							Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.rotatePart);
						}
					}
				}
				m_dragStarted = false;
			}
			float dragThreshold = 1f;
			if (Singleton<InputManager>.Instance.UsesTouchInput)
			{
				dragThreshold = ((!m_useDragOffset) ? 10f : 20f);
			}
			if (m_dragStarted && m_draggedPartIndex == -1 && Vector3.Distance(pointer.position, m_dragStartPosition) >= dragThreshold)
			{
				Vector3 dragStartLevel = WPFMonoBehaviour.ScreenToZ0(m_dragStartPosition);
				Vector3 dragStartOffset = dragStartLevel - transform.position;
				int dragStartGridX = Mathf.RoundToInt(dragStartOffset.x);
				int dragStartGridY = Mathf.RoundToInt(dragStartOffset.y);
				BasePart partAtDragStart = m_contraption.FindPartAt(dragStartGridX, dragStartGridY);
				if (!partAtDragStart || (partAtDragStart.m_partType != BasePart.PartType.Rope && partAtDragStart.m_partType != BasePart.PartType.Spring))
				{
					ResolveLargePartAnchorCell(ref dragStartGridX, ref dragStartGridY);
				}
				BasePart removedPart = m_contraption.RemovePartAt(dragStartGridX, dragStartGridY);
				if (removedPart)
				{
					m_draggedPartCustomizationIndex = removedPart.customPartIndex;
					EventManager.Send<PartRemovedEvent>(new PartRemovedEvent(removedPart.m_partType, removedPart.transform.position));
					m_draggedPartRotation = removedPart.m_gridRotation;
					m_draggedPartFlipped = removedPart.m_flipped;
					for (int partIndex = 0; partIndex < m_partDescriptors.Count; partIndex++)
					{
						if (m_partDescriptors[partIndex].part.m_partType == removedPart.m_partType)
						{
							m_dragStartedFromContraption = true;
							SetDraggedPart(partIndex, true, dragStartGridX, dragStartGridY);
							m_selectedPartIndex = partIndex;
							m_partSelector.SetSelection(m_partDescriptors[m_selectedPartIndex]);
							break;
						}
					}
					Destroy(removedPart.gameObject);
					RefreshMoveButtonsAfterPartChange(dragStartGridX, dragStartGridY);
					PlayDragSound();
				}
			}
			if (m_draggedPartIndex != -1)
			{
				ConstructionUI.PartDesc partDesc = m_partDescriptors[m_draggedPartIndex];
				Vector3 iconWorldPosition = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(pointer.position) + m_dragOffset;
				Vector3 iconScreenPosition = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().WorldToScreenPoint(iconWorldPosition);
				Vector3 dragWorldPosition = Camera.main.ScreenToWorldPoint(iconScreenPosition);
				EventManager.Send<DraggingPartEvent>(new DraggingPartEvent(partDesc.part.m_partType, dragWorldPosition));
				Vector3 gridOffset = dragWorldPosition - transform.position;
				int gridX = Mathf.RoundToInt(gridOffset.x);
				int gridY = Mathf.RoundToInt(gridOffset.y);
				if (m_useDragOffset)
				{
					int cellKey = gridY * 1000 + gridX;
					Transform hoveredCell;
					if (m_gridCellsByKey.TryGetValue(cellKey, out hoveredCell))
					{
						if (m_highlightedGridCell)
						{
							m_highlightedGridCell.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
						}
						m_highlightedGridCell = hoveredCell;
						hoveredCell.transform.localScale = new Vector3(0.33f, 0.33f, 0.33f);
					}
					else if (m_highlightedGridCell)
					{
						m_highlightedGridCell.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
					}
				}
				if (pointer.up)
				{
					partDesc.customPartIndex = m_draggedPartCustomizationIndex;
					AddMove();
					if (WPFMonoBehaviour.levelManager.CanPlacePartAtGridCell(gridX, gridY) && m_contraption.CanPlaceSpecificPartAt(gridX, gridY, partDesc.part))
					{
						partDesc.useCount++;
						EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
						BasePart partToPlace = partDesc.part;
						if (m_draggingFromContraption)
						{
							partToPlace = WPFMonoBehaviour.gameData.GetCustomPart(partToPlace.m_partType, m_draggedPartCustomizationIndex);
						}
						BasePart placedPart = SetPartAt(gridX, gridY, partToPlace, true);
						RefreshMoveButtonsAfterPartChange(gridX, gridY);
						PlayPartPlacedSound();
						EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(partDesc.part.m_partType, partDesc.part.m_partTier, placedPart.transform.position));
					}
					else
					{
						PlayRemoveSound();
					}
					SetDraggedPart(-1);
				}
			}
			else if (m_selectedPartIndex != -1 && m_draggedPartIndex == -1)
			{
				ConstructionUI.PartDesc selectedPartDesc = m_partDescriptors[m_selectedPartIndex];
				Vector3 pointerLevel = WPFMonoBehaviour.ScreenToZ0(pointer.position);
				Vector3 pointerOffset = pointerLevel - transform.position;
				int gridX = Mathf.RoundToInt(pointerOffset.x);
				int gridY = Mathf.RoundToInt(pointerOffset.y);
				BasePart partAtCell = m_contraption.FindPartAt(gridX, gridY);
				if (!partAtCell && (pointer.down || (m_allowDragPlacement && pointer.dragging)) && selectedPartDesc.useCount < selectedPartDesc.maxCount)
				{
					bool placed = TryPlacePartAtGridCell(gridX, gridY, selectedPartDesc);
					if (placed)
					{
						AddMove();
					}
				}
				else if (partAtCell && partAtCell.CanEncloseParts() && selectedPartDesc.part.CanBeEnclosed() && pointer.up && (!partAtCell.enclosedPart || selectedPartDesc.part.m_partType != partAtCell.enclosedPart.m_partType) && selectedPartDesc.useCount < selectedPartDesc.maxCount)
				{
					bool enclosed = TryPlacePartAtGridCell(gridX, gridY, selectedPartDesc);
					if (enclosed)
					{
						AddMove();
					}
				}
			}
			if (pointer.secondaryDown)
			{
				m_rightDragStartPosition = pointer.position;
			}
			if (m_draggedPartIndex == -1 && (pointer.secondaryDown || (pointer.secondaryDragging && pointer.position != m_rightDragStartPosition && !pointer.dragging)))
			{
				Vector3 secondaryLevel = WPFMonoBehaviour.ScreenToZ0(pointer.position);
				Vector3 secondaryOffset = secondaryLevel - transform.position;
				int gridX = Mathf.RoundToInt(secondaryOffset.x);
				int gridY = Mathf.RoundToInt(secondaryOffset.y);
				BasePart partUnderCursor = m_contraption.FindPartAt(gridX, gridY);
				if (partUnderCursor && partUnderCursor.enclosedPart)
				{
					partUnderCursor = partUnderCursor.enclosedPart;
				}
				if (partUnderCursor && !partUnderCursor.m_static)
				{
					BasePart removedPart = m_contraption.RemovePartAt(gridX, gridY);
					if (removedPart)
					{
						EventManager.Send<PartRemovedEvent>(new PartRemovedEvent(removedPart.m_partType, removedPart.transform.position));
						for (int partIndex = 0; partIndex < m_partDescriptors.Count; partIndex++)
						{
							if (m_partDescriptors[partIndex].part.m_partType == removedPart.m_partType)
							{
								ConstructionUI.PartDesc removedPartDesc = m_partDescriptors[partIndex];
								removedPartDesc.useCount--;
								EventManager.Send<PartCountChanged>(new PartCountChanged(removedPartDesc.part.m_partType, removedPartDesc.CurrentCount));
								AddMove();
								break;
							}
						}
						Destroy(removedPart.gameObject);
						RefreshMoveButtonsAfterPartChange(gridX, gridY);
					}
				}
			}
			if (m_draggedPartIndex == -1 && m_highlightedGridCell)
			{
				m_highlightedGridCell.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
				m_highlightedGridCell = null;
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
			if (pointer.down && !pointer.onWidget && m_draggedPartIndex == -1 && !m_dragStarted && ConstructionUI.DeleteModifierHeld())
			{
				m_modifierDeleteActive = true;
			}
			if (!m_modifierDeleteActive)
			{
				return pointer;
			}
			GuiManager.Pointer deletePointer = new GuiManager.Pointer();
			deletePointer.touching = pointer.touching;
			deletePointer.position = pointer.position;
			deletePointer.fingerId = pointer.fingerId;
			deletePointer.widget = pointer.widget;
			deletePointer.onWidget = pointer.onWidget;
			deletePointer.touchUsed = pointer.touchUsed;
			deletePointer.secondaryDown = pointer.secondaryDown || pointer.down;
			deletePointer.secondaryUp = pointer.secondaryUp || pointer.up;
			deletePointer.secondaryDragging = pointer.secondaryDragging || (pointer.dragging && !pointer.up);
			if (pointer.up || !pointer.dragging)
			{
				m_modifierDeleteActive = false;
			}
			return deletePointer;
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
				BasePart placedPart = SetPartAt(m_dragStartedX, m_dragStartedY, partDesc.part, true);
				RefreshMoveButtonsAfterPartChange(m_dragStartedX, m_dragStartedY);
				EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(partDesc.part.m_partType, partDesc.part.m_partTier, placedPart.transform.position));
			}
			m_dragStartedFromContraption = false;
		}

		private void ResolveLargePartAnchorCell(ref int coordX, ref int coordY)
		{
			for (int rowOffset = -1; rowOffset <= 0; rowOffset++)
			{
				for (int columnOffset = -1; columnOffset <= 1; columnOffset++)
				{
					if (columnOffset != 0 || rowOffset != 0)
					{
						int neighborX = coordX + columnOffset;
						int neighborY = coordY + rowOffset;
						BasePart neighborPart = m_contraption.FindPartAt(neighborX, neighborY);
						if (neighborPart)
						{
							if (neighborPart.enclosedPart)
							{
								neighborPart = neighborPart.enclosedPart;
							}
							if (neighborX + neighborPart.m_gridXmin <= coordX && neighborX + neighborPart.m_gridXmax >= coordX && neighborY + neighborPart.m_gridYmin <= coordY && neighborY + neighborPart.m_gridYmax >= coordY)
							{
								coordX = neighborX;
								coordY = neighborY;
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
				BasePart placedPart = SetPartAt(coordX, coordY, partDesc.part, true);
				RefreshMoveButtonsAfterPartChange(coordX, coordY);
				PlayPartPlacedSound();
				EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(placedPart.m_partType, placedPart.m_partTier, placedPart.transform.position));
				return true;
			}
			return false;
		}

		private void ClearNonChassisPart(int coordX, int coordY)
		{
			BasePart partAtCell = m_contraption.FindPartAt(coordX, coordY);
			if (partAtCell && (!partAtCell.IsPartOfChassis() || partAtCell.enclosedPart))
			{
				partAtCell = m_contraption.RemovePartAt(coordX, coordY);
				for (int partIndex = 0; partIndex < m_partDescriptors.Count; partIndex++)
				{
					if (m_partDescriptors[partIndex].part.m_partType == partAtCell.m_partType)
					{
						ConstructionUI.PartDesc partDesc = m_partDescriptors[partIndex];
						partDesc.useCount--;
						EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
						break;
					}
				}
				UnityEngine.Object.Destroy(partAtCell.gameObject);
				RefreshMoveButtonsAfterPartChange(coordX, coordY);
			}
		}

		public Vector3 GridPositionToGuiPosition(int x, int y)
		{
			Vector3 contraptionPosition = m_contraption.transform.position;
			Vector3 gridWorldPosition = contraptionPosition + Vector3.right * (float)x + Vector3.up * (float)y;
			Vector3 screenPosition = Camera.main.WorldToScreenPoint(gridWorldPosition);
			return WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(screenPosition);
		}

		public Vector3 GridPositionToWorldPosition(int x, int y)
		{
			Vector3 contraptionPosition = m_contraption.transform.position;
			return contraptionPosition + Vector3.right * (float)x + Vector3.up * (float)y;
		}

		private void ClearCollidingParts(int coordX, int coordY, BasePart part)
		{
			for (int partY = part.m_gridYmin; partY <= part.m_gridYmax; partY++)
			{
				for (int partX = part.m_gridXmin; partX <= part.m_gridXmax; partX++)
				{
					if (partX != 0 || partY != 0)
					{
						if (part.m_partType == BasePart.PartType.GoldenPig)
						{
							BasePart partAtCell = m_contraption.FindPartAt(coordX + partX, coordY + partY);
							if (partAtCell && (partAtCell.m_partType == BasePart.PartType.Rope || partAtCell.m_partType == BasePart.PartType.Spring))
							{
								continue;
							}
						}
						ClearNonChassisPart(coordX + partX, coordY + partY);
					}
				}
			}
			if (!part.IsPartOfChassis())
			{
				for (int offsetY = -1; offsetY <= 0; offsetY++)
				{
					for (int offsetX = -1; offsetX <= 1; offsetX++)
					{
						BasePart neighborPart = m_contraption.FindPartAt(coordX + offsetX, coordY + offsetY);
						if (neighborPart)
						{
							if (neighborPart.enclosedPart)
							{
								neighborPart = neighborPart.enclosedPart;
							}
							if (neighborPart.m_partType == BasePart.PartType.KingPig || neighborPart.m_partType == BasePart.PartType.GoldenPig)
							{
								if ((part.m_partType != BasePart.PartType.Rope && part.m_partType != BasePart.PartType.Spring) || neighborPart.m_partType != BasePart.PartType.GoldenPig)
								{
									ClearNonChassisPart(coordX + offsetX, coordY + offsetY);
								}
							}
						}
					}
				}
			}
		}

		public BasePart SetPartAt(int coordX, int coordY, BasePart part, bool autoalign = true)
		{
			GameObject partInstance = Instantiate<GameObject>(part.gameObject);
			partInstance.SetActive(true);
			BasePart partComponent = partInstance.GetComponent<BasePart>();
			ClearCollidingParts(coordX, coordY, partComponent);
			partComponent.PrePlaced();
			BasePart previousPart = m_contraption.SetPartAt(coordX, coordY, partComponent, autoalign);
			if (autoalign)
			{
				m_contraption.AutoAlign(partComponent);
			}
			if (previousPart)
			{
				EventManager.Send<PartRemovedEvent>(new PartRemovedEvent(previousPart.m_partType, previousPart.transform.position));
				CollectPart(previousPart);
			}
			return partComponent;
		}

		protected void CollectPart(BasePart part)
		{
			if (!part)
			{
				return;
			}
			foreach (ConstructionUI.PartDesc partDesc in m_partDescriptors)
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
			Destroy(part.gameObject);
		}

		public void SetEnabled(bool enableUI, bool enableGrid)
		{
			if (m_grid)
			{
				m_grid.gameObject.SetActive(enableGrid);
			}
			m_partSelector.SetConstructionUI(this);
			if (enableUI)
			{
				m_contraption.RefreshConnections();
			}
			gameObject.SetActive(enableUI || enableGrid);
			enabled = enableUI;
		}

		public void ClearContraption()
		{
			m_contraption.RemoveAllDynamicParts();
			foreach (ConstructionUI.PartDesc partDesc in m_partDescriptors)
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

		[FormerlySerializedAs("m_cellPrefab")]
		public Transform m_gridCellPrefab;

		[FormerlySerializedAs("m_itemsPerRow")]
		public int m_partsPerRow = 14;

		public float m_offsetX = 0.2f;

		public float m_offsetY = 0.2f;

		public float m_spacingX = 0.06f;

		public float m_scale = 0.1f;

		public Texture2D m_cellTextureValid;

		public Texture2D m_cellTextureInvalid;

		public Texture2D m_textureSelected;

		protected Transform m_grid;

		protected Dictionary<int, Transform> m_gridCellsByKey = new Dictionary<int, Transform>();

		protected List<Transform> m_partInstances = new List<Transform>();

		protected List<ConstructionUI.PartDesc> m_partDescriptors = new List<ConstructionUI.PartDesc>();

		protected List<ConstructionUI.PartDesc> m_purchasablePartDescs = new List<ConstructionUI.PartDesc>();

		protected List<ConstructionUI.PartDesc> m_unlockedParts = new List<ConstructionUI.PartDesc>();

		protected Contraption m_contraption;

		protected int m_draggedPartIndex = -1;

		protected int m_draggedPartCustomizationIndex;

		protected bool m_draggingFromContraption;

		private bool m_dragStartedFromContraption;

		protected int m_draggedPartOriginX;

		protected int m_draggedPartOriginY;

		private int m_dragStartedX;

		private int m_dragStartedY;

		protected int m_flipCount;

		protected int m_selectedPartIndex = -1;

		protected BasePart.GridRotation m_draggedPartRotation;

		protected bool m_draggedPartFlipped;

		protected GUIStyle m_textStyle;

		private GameObject clearButton;

		private GameObject playButton;

		private GameObject moveButtons;

		private GameObject moveLeftButton;

		private GameObject moveRightButton;

		private GameObject moveUpButton;

		private GameObject moveDownButton;

		private List<Transform> m_partPrefabs = new List<Transform>();

		private PartSelector m_partSelector;

		private GameObject m_dragIcon;

		private bool m_useDragOffset = true;

		private Vector3 m_dragOffset;

		private Vector3 m_dragIconOffset = Vector3.zero;

		private Transform m_highlightedGridCell;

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
}
