using System.Collections.Generic;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	// A contraption's construction grid: which part sits in which cell, and
	// the rules that read it (which neighbours can connect, where a part can
	// go). Contraption owns one, made by its field initializer, so the
	// prototype and every Clone() have their own: Clone() is Instantiate,
	// which copies serialized fields only, and the map was never serialized,
	// so a clone starts with it empty as before.
	//
	// Who fills the map, and when: SetPartPos, the only writer besides
	// Contraption.MoveOnGrid (which clears it first). On the prototype,
	// Contraption's edits call it (SetPartAt, RemovePartsAt, RemovePartAt);
	// on a running clone, StartContraption calls it for every part to rebuild
	// the map from the parts' positions. SetPartPos also sets the part's
	// local position, which the clone carries into the run as its rigidbody's
	// starting pose.
	//
	// It holds no reference to Contraption or to any of its fields. The
	// method bodies are the ones Contraption had, statement for statement.
	// The neighbour refresh, the auto-align and flip that end in it, and the
	// validation stay on Contraption (see the composition note's X3 status).
	internal sealed class ContraptionGrid
	{
		private readonly Dictionary<int, BasePart> m_partMap = new Dictionary<int, BasePart>();

		internal Dictionary<int, BasePart> PartMap => m_partMap;

		internal void SetPartPos(int x, int y, BasePart part)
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

		internal BasePart FindPartAt(int x, int y)
		{
			int key = x + (y << 16);
			BasePart part;
			m_partMap.TryGetValue(key, out part);
			return part;
		}

		internal bool IsPartTypeAt(int x, int y, ResourceId partId, BasePart.GridRotation rotation)
		{
			int key = x + (y << 16);
			BasePart part;
			return m_partMap.TryGetValue(key, out part) && part && part.Id == partId && part.m_gridRotation == rotation;
		}

		internal BasePart GetPartAt(BasePart part, BasePart.Direction direction)
		{
			int coordX = part.m_coordX;
			int coordY = part.m_coordY;
			switch (direction)
			{
				case BasePart.Direction.Right:
					return FindPartAt(coordX + 1, coordY);
				case BasePart.Direction.Up:
					return FindPartAt(coordX, coordY + 1);
				case BasePart.Direction.Left:
					return FindPartAt(coordX - 1, coordY);
				case BasePart.Direction.Down:
					return FindPartAt(coordX, coordY - 1);
				default:
					return null;
			}
		}
		internal List<BasePart> FindNeighbours(int x, int y)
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

		internal bool IsChassisPart(int coordX, int coordY)
		{
			BasePart part = FindPartAt(coordX, coordY);
			return part && part.IsPartOfChassis();
		}

		internal bool IsConnectionSourceTo(int coordX, int coordY, BasePart.Direction direction)
		{
			BasePart sourcePart = FindPartAt(coordX, coordY);
			return sourcePart && sourcePart.m_jointConnectionType == BasePart.JointConnectionType.Source && (sourcePart.CanConnectTo(direction) || sourcePart.CanCustomConnectTo(direction));
		}

		internal bool CanConnectTo(BasePart part1, BasePart part2, BasePart.Direction direction)
		{
			if (part1 != null && part2 != null)
			{
				if (!part1.CanConnectTo(direction))
				{
					return false;
				}
				if (!part2.CanConnectTo(BasePart.InverseDirection(direction)))
				{
					return false;
				}
				if (part2.m_jointConnectionType != BasePart.JointConnectionType.None && (part2.m_jointConnectionType == BasePart.JointConnectionType.Source || part1.m_jointConnectionType == BasePart.JointConnectionType.Source))
				{
					return true;
				}
				if ((direction == BasePart.Direction.Down || direction == BasePart.Direction.Up) && (part1.Id == PartIds.Wings || part1.Id == PartIds.MetalWing) && (part2.Id == PartIds.Wings || part2.Id == PartIds.MetalWing))
				{
					return true;
				}
			}
			return false;
		}

		internal bool CanConnectTo(BasePart part, BasePart.JointConnectionDirection direction)
		{
			if (direction == BasePart.JointConnectionDirection.Any)
			{
				return true;
			}
			if (direction == BasePart.JointConnectionDirection.LeftAndRight)
			{
				return CanConnectTo(part, BasePart.Direction.Left) || CanConnectTo(part, BasePart.Direction.Right);
			}
			if (direction == BasePart.JointConnectionDirection.UpAndDown)
			{
				return CanConnectTo(part, BasePart.Direction.Up) || CanConnectTo(part, BasePart.Direction.Down);
			}
			return CanConnectTo(part, BasePart.ConvertDirection(direction));
		}

		internal bool CanConnectTo(BasePart part, BasePart.Direction direction)
		{
			int coordX = part.m_coordX;
			int coordY = part.m_coordY;
			switch (direction)
			{
				case BasePart.Direction.Right:
					{
						BasePart rightNeighbour = FindPartAt(coordX + 1, coordY);
						return CanConnectTo(part, rightNeighbour, direction);
					}
				case BasePart.Direction.Up:
					{
						BasePart upperNeighbour = FindPartAt(coordX, coordY + 1);
						return CanConnectTo(part, upperNeighbour, direction);
					}
				case BasePart.Direction.Left:
					{
						BasePart leftNeighbour = FindPartAt(coordX - 1, coordY);
						return CanConnectTo(part, leftNeighbour, direction);
					}
				case BasePart.Direction.Down:
					{
						BasePart lowerNeighbour = FindPartAt(coordX, coordY - 1);
						return CanConnectTo(part, lowerNeighbour, direction);
					}
				default:
					return false;
			}
		}

		internal bool CanPlaceSpecificPartAt(int coordX, int coordY, BasePart newPart)
		{
			BasePart occupyingPart = FindPartAt(coordX, coordY);
			if (occupyingPart && occupyingPart.enclosedPart)
			{
				occupyingPart = occupyingPart.enclosedPart;
			}
			return !occupyingPart || ((!occupyingPart.m_static || (occupyingPart.CanEncloseParts() && newPart.CanBeEnclosed())) && (!occupyingPart.CanBeEnclosed() || !newPart.CanEncloseParts() || true));
		}
	}
}
