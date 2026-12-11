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
	public partial class ConstructionUI
	{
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
							EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, m_partDescriptors[partIndex].CurrentCount));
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
					EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
					BasePart placedPart = SetPartAt(m_draggedPartOriginX, m_draggedPartOriginY, partDesc.part, true);
					RefreshMoveButtonsAfterPartChange(m_draggedPartOriginX, m_draggedPartOriginY);
					EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(partDesc.part.Id, partDesc.part.m_partTier, placedPart.transform.position));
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
				EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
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
					customPart = WPFMonoBehaviour.gameData.GetCustomPart(m_partDescriptors[element].part.Id, m_draggedPartCustomizationIndex);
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
				EventManager.Send<DragStartedEvent>(new DragStartedEvent(m_partDescriptors[element].part.Id));
			}
		}

		private int FindPartIndex(BasePart part)
		{
			for (int partIndex = 0; partIndex < m_partDescriptors.Count; partIndex++)
			{
				if (m_partDescriptors[partIndex].part.Id == part.Id)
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
				EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
			}
		}

		private void OnPartListingClosed()
		{
			OnCustomPartListClosed(ResourceId.None);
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
				if (!partAtDragStart || (partAtDragStart.Id != PartIds.Rope && partAtDragStart.Id != PartIds.Spring))
				{
					ResolveLargePartAnchorCell(ref dragStartGridX, ref dragStartGridY);
				}
				BasePart removedPart = m_contraption.RemovePartAt(dragStartGridX, dragStartGridY);
				if (removedPart)
				{
					m_draggedPartCustomizationIndex = removedPart.customPartIndex;
					EventManager.Send<PartRemovedEvent>(new PartRemovedEvent(removedPart.Id, removedPart.transform.position));
					m_draggedPartRotation = removedPart.m_gridRotation;
					m_draggedPartFlipped = removedPart.m_flipped;
					for (int partIndex = 0; partIndex < m_partDescriptors.Count; partIndex++)
					{
						if (m_partDescriptors[partIndex].part.Id == removedPart.Id)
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
				EventManager.Send<DraggingPartEvent>(new DraggingPartEvent(partDesc.part.Id, dragWorldPosition));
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
						EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
						BasePart partToPlace = partDesc.part;
						if (m_draggingFromContraption)
						{
							partToPlace = WPFMonoBehaviour.gameData.GetCustomPart(partToPlace.Id, m_draggedPartCustomizationIndex);
						}
						BasePart placedPart = SetPartAt(gridX, gridY, partToPlace, true);
						RefreshMoveButtonsAfterPartChange(gridX, gridY);
						PlayPartPlacedSound();
						EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(partDesc.part.Id, partDesc.part.m_partTier, placedPart.transform.position));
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
				else if (partAtCell && partAtCell.CanEncloseParts() && selectedPartDesc.part.CanBeEnclosed() && pointer.up && (!partAtCell.enclosedPart || selectedPartDesc.part.Id != partAtCell.enclosedPart.Id) && selectedPartDesc.useCount < selectedPartDesc.maxCount)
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
						EventManager.Send<PartRemovedEvent>(new PartRemovedEvent(removedPart.Id, removedPart.transform.position));
						for (int partIndex = 0; partIndex < m_partDescriptors.Count; partIndex++)
						{
							if (m_partDescriptors[partIndex].part.Id == removedPart.Id)
							{
								ConstructionUI.PartDesc removedPartDesc = m_partDescriptors[partIndex];
								removedPartDesc.useCount--;
								EventManager.Send<PartCountChanged>(new PartCountChanged(removedPartDesc.part.Id, removedPartDesc.CurrentCount));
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

		private void OnCustomPartListClosed(ResourceId partId = default)
		{
			if (m_dragStartedFromContraption && partId != ResourceId.None && m_currentCustomizablePartId == partId)
			{
				ConstructionUI.PartDesc partDesc = FindPartDesc(partId);
				partDesc.useCount++;
				EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
				BasePart placedPart = SetPartAt(m_dragStartedX, m_dragStartedY, partDesc.part, true);
				RefreshMoveButtonsAfterPartChange(m_dragStartedX, m_dragStartedY);
				EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(partDesc.part.Id, partDesc.part.m_partTier, placedPart.transform.position));
			}
			m_dragStartedFromContraption = false;
		}
	}
}
