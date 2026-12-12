using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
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
	// MoveOnGrid (which clears it first). On the prototype, Contraption's
	// edits call it (SetPartAt, RemovePartsAt, RemovePartAt); on a running
	// clone, StartContraption calls it for every part to rebuild the map from
	// the parts' positions. SetPartPos also sets the part's local position,
	// which the clone carries into the run as its rigidbody's starting pose.
	//
	// It also keeps the validation cache: ValidateContraption reuses its last
	// answer until an edit (the end of Contraption.SetPartAt, through
	// IsValidationRequired) or a neighbour refresh marks it stale. A clone
	// starts with it stale, as before.
	//
	// It holds no reference to Contraption or to any of its fields. Its
	// methods take the owner where they read its state after other calls,
	// and read it there as these bodies did: MoveOnGrid, CanMoveOnGrid and
	// ValidateContraption read the part list after clearing the map,
	// counting the list or making their own lists, and the neighbour
	// refresh, auto-align and flip end in Glue.ShowSuperGlue(owner, ...) and
	// read the owner's glue type there, after the neighbours' connection
	// callbacks. The IL proof only accepts a value passed in when nothing
	// can run before the read. The method bodies are the ones Contraption
	// had, statement for statement.
	internal sealed class ContraptionGrid
	{
		private readonly Dictionary<int, BasePart> m_partMap = new Dictionary<int, BasePart>();

		private bool m_lastValidation;

		private bool m_isValidationRequired = true;

		internal bool IsValidationRequired { get => m_isValidationRequired; set => m_isValidationRequired = value; }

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

		internal void MoveOnGrid(int dx, int dy, Contraption owner)
		{
			m_partMap.Clear();
			foreach (BasePart part in owner.m_parts)
			{
				int targetX = part.m_coordX + dx;
				int targetY = part.m_coordY + dy;
				if (targetX >= WPFMonoBehaviour.levelManager.GridXMin && targetX <= WPFMonoBehaviour.levelManager.GridXMax && targetY >= 0 && targetY < WPFMonoBehaviour.levelManager.GridHeight)
				{
					SetPartPos(targetX, targetY, part);
				}
			}
		}

		internal bool CanMoveOnGrid(int dx, int dy, Contraption owner)
		{
			if (owner.m_parts.Count == 0)
			{
				return false;
			}
			foreach (BasePart part in owner.m_parts)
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

		internal void RefreshNeighbours(int x, int y, Contraption owner)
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
			if (owner.m_currentGlue != Glue.Type.None)
			{
				Glue.ShowSuperGlue(owner, owner.m_currentGlue);
			}
		}

		internal void RefreshNeighboursVisual(int x, int y, Contraption owner)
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
			if (owner.m_currentGlue != Glue.Type.None)
			{
				Glue.ShowSuperGlue(owner, owner.m_currentGlue);
			}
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

		internal void AutoAlign(BasePart part, Contraption owner)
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
					RefreshNeighboursVisual(part.m_coordX, part.m_coordY, owner);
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

		internal bool Flip(BasePart part, Contraption owner)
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
					RefreshNeighboursVisual(part.m_coordX, part.m_coordY, owner);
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
					RefreshNeighboursVisual(part.m_coordX, part.m_coordY, owner);
				}
			}
			return orientationChanged;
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

		internal bool ValidateContraption(Contraption owner)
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
			foreach (BasePart part in owner.m_parts)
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
