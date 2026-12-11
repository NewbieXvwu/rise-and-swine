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

		public void MoveOnGrid(int dx, int dy) => m_grid.MoveOnGrid(dx, dy, m_parts);

		public bool CanMoveOnGrid(int dx, int dy) => m_grid.CanMoveOnGrid(dx, dy, m_parts);

		public BasePart FindPartAt(int x, int y) => m_grid.FindPartAt(x, y);

		public bool IsPartTypeAt(int x, int y, ResourceId partId, BasePart.GridRotation rotation) => m_grid.IsPartTypeAt(x, y, partId, rotation);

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

		public List<BasePart> FindNeighbours(int x, int y) => m_grid.FindNeighbours(x, y);

		public void RefreshNeighbours(int x, int y) => m_grid.RefreshNeighbours(x, y, this);

		public void RefreshNeighboursVisual(int x, int y) => m_grid.RefreshNeighboursVisual(x, y, this);

		public BasePart SetPartAt(int x, int y, BasePart newPart)
		{
			return SetPartAt(x, y, newPart, true);
		}

		public BasePart SetPartAt(int x, int y, BasePart newPart, bool refreshNeighbours)
		{
			BasePart previousPart = RemovePartsAt(x, y);
			newPart.transform.parent = transform;
			newPart.contraption = this;
			m_grid.SetPartPos(x, y, newPart);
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
					m_grid.SetPartPos(x, y, previousPart);
					if (refreshNeighbours)
					{
						previousPart.OnChangeConnections();
						m_grid.RefreshNeighbours(x, y, this);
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
						m_grid.RefreshNeighbours(x, y, this);
					}
					return previousPart;
				}
				if (previousPart)
				{
					if (refreshNeighbours)
					{
						newPart.OnChangeConnections();
						m_grid.RefreshNeighbours(x, y, this);
					}
					return previousPart;
				}
			}
			if (refreshNeighbours)
			{
				newPart.OnChangeConnections();
				m_grid.RefreshNeighbours(x, y, this);
			}
			m_grid.IsValidationRequired = true;
			return null;
		}

		public BasePart RemovePartsAt(int x, int y)
		{
			BasePart removedPart = m_grid.FindPartAt(x, y);
			m_grid.SetPartPos(x, y, null);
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
			BasePart removedPart = m_grid.FindPartAt(x, y);
			if (removedPart)
			{
				BasePart enclosedPart = removedPart.enclosedPart;
				if (enclosedPart)
				{
					removedPart.enclosedPart = null;
					enclosedPart.enclosedInto = null;
					m_grid.SetPartPos(x, y, removedPart);
					removedPart = enclosedPart;
				}
				else
				{
					m_grid.SetPartPos(x, y, null);
				}
			}
			if (removedPart)
			{
				m_parts.Remove(removedPart);
			}
			m_grid.RefreshNeighbours(x, y, this);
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

		public void AutoAlign(BasePart part) => m_grid.AutoAlign(part, this);

		public bool Flip(BasePart part) => m_grid.Flip(part, this);

		public bool CanPlaceSpecificPartAt(int coordX, int coordY, BasePart newPart) => m_grid.CanPlaceSpecificPartAt(coordX, coordY, newPart);

		public bool ValidateContraption() => m_grid.ValidateContraption(m_parts);
	}
}
