using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Replay;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	public partial class Contraption
	{
		public void CalculatePartPlacement()
		{
			m_partPlacements.Clear();
			for (int i = 0; i < m_parts.Count; i++)
			{
				AddPartPlacement(m_parts[i]);
			}
			foreach (PartPlacementInfo partPlacementInfo in m_partPlacements)
			{
				partPlacementInfo.averagePosition /= (float)partPlacementInfo.count;
			}
			m_partPlacements.Sort(new PartOrder());
		}

		private void AddPartPlacement(BasePart part)
		{
			ResourceId partId = InGameFlightMenu.CombinedTypeForGadgetButtonOrdering(part.Id);
			foreach (PartPlacementInfo partPlacementInfo in m_partPlacements)
			{
				if (partPlacementInfo.partId == partId && partPlacementInfo.direction == part.EffectDirection())
				{
					partPlacementInfo.averagePosition += part.transform.position;
					partPlacementInfo.count++;
					return;
				}
			}
			m_partPlacements.Add(new PartPlacementInfo(partId, part.EffectDirection(), part.transform.position, 1));
		}

		public void MoveOnGrid(int dx, int dy)
		{
			m_partMap.Clear();
			foreach (BasePart part in m_parts)
			{
				int targetX = part.m_coordX + dx;
				int targetY = part.m_coordY + dy;
				if (targetX >= WPFMonoBehaviour.levelManager.GridXMin && targetX <= WPFMonoBehaviour.levelManager.GridXMax && targetY >= 0 && targetY < WPFMonoBehaviour.levelManager.GridHeight)
				{
					SetPartPos(targetX, targetY, part);
				}
			}
		}

		public bool CanMoveOnGrid(int dx, int dy)
		{
			if (m_parts.Count == 0)
			{
				return false;
			}
			foreach (BasePart part in m_parts)
			{
				int targetX = part.m_coordX + dx;
				int targetY = part.m_coordY + dy;
				if (targetX < WPFMonoBehaviour.levelManager.GridXMin || targetX > WPFMonoBehaviour.levelManager.GridXMax || targetY < 0 || targetY >= WPFMonoBehaviour.levelManager.GridHeight)
				{
					return false;
				}
			}
			return true;
		}

		private void SetPartPos(int x, int y, BasePart part)
		{
			if (part != null)
			{
				part.m_coordX = x;
				part.m_coordY = y;
				const int gridDepthRowWeight = 2;
				const float gridDepthDivisor = 100000f;
				const float basePartDepth = -0.1f;
				float gridDepthOffset = -(float)(x + gridDepthRowWeight * y) / gridDepthDivisor;
				part.transform.localPosition = new Vector3((float)x, (float)y, basePartDepth + part.m_ZOffset + gridDepthOffset);
			}
			if (part == null || part.m_enclosedInto == null)
			{
				int key = x + (y << 16);
				m_partMap[key] = part;
			}
		}

		public BasePart FindPartAt(int x, int y)
		{
			int key = x + (y << 16);
			BasePart part;
			m_partMap.TryGetValue(key, out part);
			return part;
		}

		public bool IsPartTypeAt(int x, int y, ResourceId partId, BasePart.GridRotation rotation)
		{
			int key = x + (y << 16);
			BasePart part;
			return m_partMap.TryGetValue(key, out part) && part && part.Id == partId && part.m_gridRotation == rotation;
		}

		public BasePart FindPartOfType(ResourceId partId)
		{
			foreach (BasePart part in m_parts)
			{
				if (part.Id == partId)
				{
					return part;
				}
			}
			return null;
		}

		public List<BasePart> FindNeighbours(int x, int y)
		{
			List<BasePart> neighbours = new List<BasePart>();
			BasePart neighbour = FindPartAt(x - 1, y);
			if (neighbour != null)
			{
				neighbours.Add(neighbour);
			}
			neighbour = FindPartAt(x + 1, y);
			if (neighbour != null)
			{
				neighbours.Add(neighbour);
			}
			neighbour = FindPartAt(x, y - 1);
			if (neighbour != null)
			{
				neighbours.Add(neighbour);
			}
			neighbour = FindPartAt(x, y + 1);
			if (neighbour != null)
			{
				neighbours.Add(neighbour);
			}
			return neighbours;
		}

		public void RefreshNeighbours(int x, int y)
		{
			m_isValidationRequired = true;
			BasePart leftNeighbour = FindPartAt(x - 1, y);
			if (leftNeighbour != null)
			{
				leftNeighbour.OnChangeConnections();
			}
			BasePart rightNeighbour = FindPartAt(x + 1, y);
			if (rightNeighbour != null)
			{
				rightNeighbour.OnChangeConnections();
			}
			BasePart upperNeighbour = FindPartAt(x, y + 1);
			if (upperNeighbour != null)
			{
				upperNeighbour.OnChangeConnections();
			}
			BasePart lowerNeighbour = FindPartAt(x, y - 1);
			if (lowerNeighbour != null)
			{
				lowerNeighbour.OnChangeConnections();
			}
			if (m_currentGlue != Glue.Type.None)
			{
				Glue.ShowSuperGlue(this, m_currentGlue);
			}
		}

		public void RefreshNeighboursVisual(int x, int y)
		{
			BasePart leftNeighbour = FindPartAt(x - 1, y);
			if (leftNeighbour != null)
			{
				leftNeighbour.ChangeVisualConnections();
			}
			BasePart rightNeighbour = FindPartAt(x + 1, y);
			if (rightNeighbour != null)
			{
				rightNeighbour.ChangeVisualConnections();
			}
			BasePart upperNeighbour = FindPartAt(x, y + 1);
			if (upperNeighbour != null)
			{
				upperNeighbour.ChangeVisualConnections();
			}
			BasePart lowerNeighbour = FindPartAt(x, y - 1);
			if (lowerNeighbour != null)
			{
				lowerNeighbour.ChangeVisualConnections();
			}
			if (m_currentGlue != Glue.Type.None)
			{
				Glue.ShowSuperGlue(this, m_currentGlue);
			}
		}

		public BasePart SetPartAt(int x, int y, BasePart newPart)
		{
			return SetPartAt(x, y, newPart, true);
		}

		public BasePart SetPartAt(int x, int y, BasePart newPart, bool refreshNeighbours)
		{
			BasePart previousPart = RemovePartsAt(x, y);
			newPart.transform.parent = transform;
			newPart.contraption = this;
			SetPartPos(x, y, newPart);
			m_parts.Add(newPart);
			if (newPart.Id == PartIds.Pig && m_hasSuperMagnet)
			{
				SuperMagnet superMagnet = newPart.GetComponent<SuperMagnet>();
				if (superMagnet == null)
				{
					newPart.gameObject.AddComponent<SuperMagnet>();
				}
			}
			if (newPart.IsEngine() && m_enginePowerFactor > 1f)
			{
				AddTurboChargeEffect(newPart.gameObject);
			}
			if (newPart.Id == PartIds.Pig && m_hasNightVision)
			{
				ApplyNightVisionGoggles();
			}
			if (previousPart && previousPart.CanBeEnclosed() && newPart.CanEncloseParts())
			{
				newPart.enclosedPart = previousPart;
				m_parts.Add(previousPart);
			}
			else
			{
				if (newPart.CanBeEnclosed() && previousPart && previousPart.CanEncloseParts())
				{
					BasePart enclosedPart = previousPart.enclosedPart;
					previousPart.enclosedPart = newPart;
					m_parts.Add(previousPart);
					SetPartPos(x, y, previousPart);
					if (refreshNeighbours)
					{
						previousPart.OnChangeConnections();
						RefreshNeighbours(x, y);
					}
					return enclosedPart;
				}
				if (previousPart && previousPart.enclosedPart && newPart.CanEncloseParts())
				{
					newPart.enclosedPart = previousPart.enclosedPart;
					previousPart.enclosedPart = null;
					m_parts.Add(newPart.enclosedPart);
					if (refreshNeighbours)
					{
						newPart.OnChangeConnections();
						RefreshNeighbours(x, y);
					}
					return previousPart;
				}
				if (previousPart)
				{
					if (refreshNeighbours)
					{
						newPart.OnChangeConnections();
						RefreshNeighbours(x, y);
					}
					return previousPart;
				}
			}
			if (refreshNeighbours)
			{
				newPart.OnChangeConnections();
				RefreshNeighbours(x, y);
			}
			m_isValidationRequired = true;
			return null;
		}

		public BasePart RemovePartsAt(int x, int y)
		{
			BasePart removedPart = FindPartAt(x, y);
			SetPartPos(x, y, null);
			if (removedPart)
			{
				m_parts.Remove(removedPart);
				if (removedPart.enclosedPart)
				{
					m_parts.Remove(removedPart.enclosedPart);
				}
			}
			return removedPart;
		}

		public BasePart RemovePartAt(int x, int y)
		{
			BasePart removedPart = FindPartAt(x, y);
			if (removedPart)
			{
				BasePart enclosedPart = removedPart.enclosedPart;
				if (enclosedPart)
				{
					removedPart.enclosedPart = null;
					enclosedPart.enclosedInto = null;
					SetPartPos(x, y, removedPart);
					removedPart = enclosedPart;
				}
				else
				{
					SetPartPos(x, y, null);
				}
			}
			if (removedPart)
			{
				m_parts.Remove(removedPart);
			}
			RefreshNeighbours(x, y);
			return removedPart;
		}

		public void RemovePart(BasePart part)
		{
			if (!part)
			{
				return;
			}
			if (part.enclosedPart)
			{
				part.enclosedPart.enclosedInto = null;
				part.enclosedPart = null;
			}
			m_parts.Remove(part);
		}

		public void RemoveAllDynamicParts()
		{
			List<BasePart> dynamicParts = new List<BasePart>();
			foreach (BasePart part in m_parts)
			{
				if (!part.m_static)
				{
					Destroy(part.gameObject);
					dynamicParts.Add(part);
				}
			}
			foreach (BasePart dynamicPart in dynamicParts)
			{
				RemovePartAt(dynamicPart.m_coordX, dynamicPart.m_coordY);
			}
		}

		public void AutoAlign(BasePart part)
		{
			if (part.enclosedInto != null)
			{
				return;
			}
			if (part.m_autoAlign == BasePart.AutoAlignType.None)
			{
				return;
			}
			if (part.m_autoAlign == BasePart.AutoAlignType.Rotate)
			{
				BasePart.JointConnectionDirection jointConnectionDirection = BasePart.JointConnectionDirection.Any;
				if (IsConnectionSourceTo(part.m_coordX - 1, part.m_coordY, BasePart.Direction.Right))
				{
					jointConnectionDirection = BasePart.JointConnectionDirection.Left;
				}
				else if (IsConnectionSourceTo(part.m_coordX + 1, part.m_coordY, BasePart.Direction.Left))
				{
					jointConnectionDirection = BasePart.JointConnectionDirection.Right;
				}
				else if (IsConnectionSourceTo(part.m_coordX, part.m_coordY + 1, BasePart.Direction.Down))
				{
					jointConnectionDirection = BasePart.JointConnectionDirection.Up;
				}
				else if (IsConnectionSourceTo(part.m_coordX, part.m_coordY - 1, BasePart.Direction.Up))
				{
					jointConnectionDirection = BasePart.JointConnectionDirection.Down;
				}
				if (part.GetComponent<Rope>())
				{
					if (IsPartTypeAt(part.m_coordX - 1, part.m_coordY, PartIds.Rope, BasePart.GridRotation.Deg_0))
					{
						jointConnectionDirection = BasePart.JointConnectionDirection.Left;
					}
					else if (IsPartTypeAt(part.m_coordX + 1, part.m_coordY, PartIds.Rope, BasePart.GridRotation.Deg_0))
					{
						jointConnectionDirection = BasePart.JointConnectionDirection.Right;
					}
					else if (IsPartTypeAt(part.m_coordX, part.m_coordY + 1, PartIds.Rope, BasePart.GridRotation.Deg_270))
					{
						jointConnectionDirection = BasePart.JointConnectionDirection.Up;
					}
					else if (IsPartTypeAt(part.m_coordX, part.m_coordY - 1, PartIds.Rope, BasePart.GridRotation.Deg_270))
					{
						jointConnectionDirection = BasePart.JointConnectionDirection.Down;
					}
				}
				if (jointConnectionDirection != BasePart.JointConnectionDirection.Any)
				{
					BasePart.GridRotation gridRotation = part.AutoAlignRotation(jointConnectionDirection);
					if (part.GetComponent<Rope>())
					{
						if (gridRotation == BasePart.GridRotation.Deg_180)
						{
							gridRotation = BasePart.GridRotation.Deg_0;
						}
						if (gridRotation == BasePart.GridRotation.Deg_90)
						{
							gridRotation = BasePart.GridRotation.Deg_270;
						}
					}
					part.SetRotation(gridRotation);
					part.OnChangeConnections();
					RefreshNeighboursVisual(part.m_coordX, part.m_coordY);
				}
			}
			else if (part.m_autoAlign == BasePart.AutoAlignType.FlipVertically)
			{
				if (IsChassisPart(part.m_coordX + 1, part.m_coordY))
				{
					part.SetFlipped(false);
				}
				else if (IsChassisPart(part.m_coordX - 1, part.m_coordY))
				{
					part.SetFlipped(true);
				}
			}
		}

		public bool Flip(BasePart part)
		{
			bool orientationChanged = false;
			if (part.m_autoAlign == BasePart.AutoAlignType.FlipVertically)
			{
				const int maxFlipAttempts = 3;
				for (int flipAttempt = 0; flipAttempt < maxFlipAttempts; flipAttempt++)
				{
					part.SetFlipped(!part.IsFlipped());
					orientationChanged = (flipAttempt != 1);
					if (part.m_jointConnectionDirection == BasePart.JointConnectionDirection.Any || CanConnectTo(part, BasePart.ConvertDirection(part.GetJointConnectionDirection())))
					{
						break;
					}
				}
			}
			else if (part.m_autoAlign == BasePart.AutoAlignType.Rotate)
			{
				if (part.m_jointConnectionDirection == BasePart.JointConnectionDirection.Any)
				{
					part.RotateClockwise();
					part.OnChangeConnections();
					RefreshNeighboursVisual(part.m_coordX, part.m_coordY);
					orientationChanged = true;
				}
				else
				{
					const int maxRotationAttempts = 5;
					const int originalRotationAttemptIndex = 3;
					for (int rotationAttempt = 0; rotationAttempt < maxRotationAttempts; rotationAttempt++)
					{
						part.RotateClockwise();
						orientationChanged = (rotationAttempt != originalRotationAttemptIndex);
						if (part.GetComponent<Rope>())
						{
							if (part.m_gridRotation == BasePart.GridRotation.Deg_0 || part.m_gridRotation == BasePart.GridRotation.Deg_270)
							{
								break;
							}
						}
						else if (CanConnectTo(part, part.GetJointConnectionDirection()))
						{
							break;
						}
					}
					RefreshNeighboursVisual(part.m_coordX, part.m_coordY);
				}
			}
			return orientationChanged;
		}

		private bool IsChassisPart(int coordX, int coordY)
		{
			BasePart part = FindPartAt(coordX, coordY);
			return part && part.IsPartOfChassis();
		}

		private bool IsConnectionSourceTo(int coordX, int coordY, BasePart.Direction direction)
		{
			BasePart sourcePart = FindPartAt(coordX, coordY);
			return sourcePart && sourcePart.m_jointConnectionType == BasePart.JointConnectionType.Source && (sourcePart.CanConnectTo(direction) || sourcePart.CanCustomConnectTo(direction));
		}

		public bool CanPlaceSpecificPartAt(int coordX, int coordY, BasePart newPart)
		{
			BasePart occupyingPart = FindPartAt(coordX, coordY);
			if (occupyingPart && occupyingPart.enclosedPart)
			{
				occupyingPart = occupyingPart.enclosedPart;
			}
			return !occupyingPart || ((!occupyingPart.m_static || (occupyingPart.CanEncloseParts() && newPart.CanBeEnclosed())) && (!occupyingPart.CanBeEnclosed() || !newPart.CanEncloseParts() || true));
		}

		public bool ValidateContraption()
		{
			if (!m_isValidationRequired)
			{
				return m_lastValidation;
			}
			m_isValidationRequired = false;
			bool hasPig = false;
			bool hasEgg = false;
			bool hasPumpkin = false;
			bool hasTimeBomb = false;
			List<BasePart> connectedChassisParts = new List<BasePart>();
			List<BasePart> chassisParts = new List<BasePart>();
			bool allPartsValid = true;
			foreach (BasePart part in m_parts)
			{
				if (part.Id == PartIds.Pig)
				{
					hasPig = true;
				}
				if (part.Id == PartIds.Egg)
				{
					hasEgg = true;
				}
				if (part.Id == PartIds.Pumpkin)
				{
					hasPumpkin = true;
				}
				if (part.Id == PartIds.TimeBomb)
				{
					hasTimeBomb = true;
				}
				if (part.IsPartOfChassis())
				{
					if (connectedChassisParts.Count == 0)
					{
						connectedChassisParts.Add(part);
					}
					chassisParts.Add(part);
				}
				if (!part.ValidatePart())
				{
					allPartsValid = false;
				}
			}
			bool connectedAnotherChassisPart;
			bool allChassisPartsConnected;
			do
			{
				connectedAnotherChassisPart = false;
				allChassisPartsConnected = true;
				foreach (BasePart chassisPart in chassisParts)
				{
					if (!connectedChassisParts.Contains(chassisPart))
					{
						List<BasePart> neighbours = FindNeighbours(chassisPart.m_coordX, chassisPart.m_coordY);
						foreach (BasePart neighbour in neighbours)
						{
							if (neighbour && connectedChassisParts.Contains(neighbour))
							{
								connectedAnotherChassisPart = true;
								connectedChassisParts.Add(chassisPart);
								break;
							}
						}
						allChassisPartsConnected = false;
					}
				}
			}
			while (connectedAnotherChassisPart);
			if (WPFMonoBehaviour.levelManager.RequireConnectedContraption && !allChassisPartsConnected)
			{
				return m_lastValidation = false;
			}
			if (!allPartsValid || !hasPig || (WPFMonoBehaviour.levelManager.EggRequired && !hasEgg) || (WPFMonoBehaviour.levelManager.PumpkinRequired && !hasPumpkin) || (WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode && !hasTimeBomb))
			{
				return m_lastValidation = false;
			}
			return m_lastValidation = true;
		}
	}
}
