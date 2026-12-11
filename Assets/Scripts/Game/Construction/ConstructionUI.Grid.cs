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
				EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
				BasePart placedPart = SetPartAt(coordX, coordY, partDesc.part, true);
				RefreshMoveButtonsAfterPartChange(coordX, coordY);
				PlayPartPlacedSound();
				EventManager.Send<PartPlacedEvent>(new PartPlacedEvent(placedPart.Id, placedPart.m_partTier, placedPart.transform.position));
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
					if (m_partDescriptors[partIndex].part.Id == partAtCell.Id)
					{
						ConstructionUI.PartDesc partDesc = m_partDescriptors[partIndex];
						partDesc.useCount--;
						EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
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
						if (part.Id == PartIds.GoldenPig)
						{
							BasePart partAtCell = m_contraption.FindPartAt(coordX + partX, coordY + partY);
							if (partAtCell && (partAtCell.Id == PartIds.Rope || partAtCell.Id == PartIds.Spring))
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
							if (neighborPart.Id == PartIds.KingPig || neighborPart.Id == PartIds.GoldenPig)
							{
								if ((part.Id != PartIds.Rope && part.Id != PartIds.Spring) || neighborPart.Id != PartIds.GoldenPig)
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
				EventManager.Send<PartRemovedEvent>(new PartRemovedEvent(previousPart.Id, previousPart.transform.position));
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
				if (partDesc != null && partDesc.part != null && partDesc.part.Id == part.Id)
				{
					partDesc.useCount--;
					EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
				}
			}
			if (part.enclosedPart)
			{
				CollectPart(part.enclosedPart);
			}
			Destroy(part.gameObject);
		}

		public void ClearContraption()
		{
			m_contraption.RemoveAllDynamicParts();
			foreach (ConstructionUI.PartDesc partDesc in m_partDescriptors)
			{
				partDesc.useCount = 0;
				EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
			}
			SetMoveButtonStates();
			m_moveCounter = 0;
		}
	}
}
