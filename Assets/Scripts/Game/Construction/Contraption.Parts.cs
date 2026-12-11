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
		public ContraptionDataset DataSet
		{
			get
			{
				return m_contraptionDataSet;
			}
		}

		public List<BasePart> Parts
		{
			get
			{
				return m_parts;
			}
		}

		public bool IsRunning
		{
			get
			{
				return m_running;
			}
		}

		public bool HasEngine
		{
			get
			{
				return m_enginesAmount > 0;
			}
		}

		public bool ConnectedToGearbox(BasePart part)
		{
			int componentIndex = part.ConnectedComponent;
			return m_connectedComponents[componentIndex].hasGearbox;
		}

		public Gearbox GetGearbox(BasePart part)
		{
			int componentIndex = part.ConnectedComponent;
			return m_connectedComponents[componentIndex].gearbox;
		}

		public void SetCameraTarget(BasePart target)
		{
			m_cameraTarget = target;
		}

		public void SetBroken()
		{
			m_broken = true;
		}

		public void ChangeOneShotPartAmount(ResourceId partId, BasePart.Direction direction, int change)
		{
			int[] countsByDirection;
			if (m_oneShotPartAmount.TryGetValue(partId, out countsByDirection))
			{
				countsByDirection[(int)direction] += change;
			}
			else if (change > 0)
			{
				countsByDirection = new int[8];
				countsByDirection[(int)direction] = change;
				m_oneShotPartAmount[partId] = countsByDirection;
			}
		}

		private static byte[] GetBytesFromString(string str)
		{
			byte[] utf16Bytes = new byte[str.Length * 2];
			Buffer.BlockCopy(str.ToCharArray(), 0, utf16Bytes, 0, utf16Bytes.Length);
			return utf16Bytes;
		}

		public void ChangePoweredPartAmount(ResourceId partId, BasePart.Direction direction, int change)
		{
			int[] countsByDirection;
			if (m_poweredPartAmount.TryGetValue(partId, out countsByDirection))
			{
				countsByDirection[(int)direction] += change;
			}
			else if (change > 0)
			{
				countsByDirection = new int[8];
				countsByDirection[(int)direction] = change;
				m_poweredPartAmount[partId] = countsByDirection;
			}
		}

		public void ChangePushablePartAmount(ResourceId partId, BasePart.Direction direction, int change)
		{
			int[] countsByDirection;
			if (m_pushablePartAmount.TryGetValue(partId, out countsByDirection))
			{
				countsByDirection[(int)direction] += change;
			}
			else if (change > 0)
			{
				countsByDirection = new int[8];
				countsByDirection[(int)direction] = change;
				m_pushablePartAmount[partId] = countsByDirection;
			}
		}

		public bool HasActiveParts(ResourceId partId, BasePart.Direction direction)
		{
			return HasOneShotParts(partId, direction) || HasPoweredParts(partId, direction) || HasPushableParts(partId, direction);
		}

		public bool HasOneShotParts(ResourceId partId, BasePart.Direction direction)
		{
			int[] countsByDirection;
			return m_oneShotPartAmount.TryGetValue(partId, out countsByDirection) && countsByDirection[(int)direction] > 0;
		}

		public bool HasPoweredParts(ResourceId partId, BasePart.Direction direction)
		{
			int[] countsByDirection;
			return m_poweredPartAmount.TryGetValue(partId, out countsByDirection) && countsByDirection[(int)direction] > 0;
		}

		public bool HasPushableParts(ResourceId partId, BasePart.Direction direction)
		{
			int[] countsByDirection;
			return m_pushablePartAmount.TryGetValue(partId, out countsByDirection) && countsByDirection[(int)direction] > 0;
		}

		public List<PartPlacementInfo> PartPlacements
		{
			get
			{
				return m_partPlacements;
			}
		}

		public bool IsMovementStopped()
		{
			const float stoppedSpeedHoldTime = 0.5f;
			return m_stopTimer > stoppedSpeedHoldTime;
		}

		public float PowerConsumption
		{
			get
			{
				return m_powerConsumption;
			}
		}

		public bool HasPart(ResourceId partId)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].Id == partId)
				{
					return true;
				}
			}
			return false;
		}

		public bool HasPart(ResourceId partId, BasePart.PartTier tier)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].Id == partId && m_parts[i].m_partTier == tier)
				{
					return true;
				}
			}
			return false;
		}

		public int GetPartCount(ResourceId partId)
		{
			int matchingPartCount = 0;
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].Id == partId)
				{
					matchingPartCount++;
				}
			}
			return matchingPartCount;
		}

		public bool IsBroken()
		{
			return m_broken;
		}

		public void SetGroundTouchTime(BasePart part)
		{
			int componentIndex = part.ConnectedComponent;
			if (componentIndex >= 0 && componentIndex < m_connectedComponents.Count)
			{
				ConnectedComponent component = m_connectedComponents[componentIndex];
				component.groundTouchTime = Time.time;
				m_connectedComponents[componentIndex] = component;
			}
		}

		public float GetGroundTouchTime(int componentIndex)
		{
			if (componentIndex >= 0 && componentIndex < m_connectedComponents.Count)
			{
				return m_connectedComponents[componentIndex].groundTouchTime;
			}
			return 0f;
		}

		public float GetEnginePowerFactor(BasePart part)
		{
			int componentIndex = part.ConnectedComponent;
			if (componentIndex >= 0 && componentIndex < m_connectedComponents.Count)
			{
				ConnectedComponent component = m_connectedComponents[componentIndex];
				float powerRatio = 0f;
				float effectivePowerConsumption = component.powerConsumption;
				for (int i = 0; i < component.motorWheels.Count; i++)
				{
					MotorWheel motorWheel = component.motorWheels[i];
					if (!motorWheel.HasContact)
					{
						const float airborneWheelPowerDiscount = 0.9f;
						effectivePowerConsumption -= airborneWheelPowerDiscount * motorWheel.m_powerConsumption;
					}
				}
				if (effectivePowerConsumption > 1f)
				{
					const float maxEnginePowerRatio = 10f;
					powerRatio = Mathf.Min(component.enginePower / effectivePowerConsumption, maxEnginePowerRatio);
				}
				else if (component.enginePower > 0f)
				{
					powerRatio = 1f;
				}
				if (powerRatio > 1f)
				{
					const float surplusPowerExponent = 0.585f;
					return FloatMath.Pow(powerRatio, surplusPowerExponent);
				}
				else
				{
					const float limitedPowerExponent = 0.75f;
					return FloatMath.Pow(powerRatio, limitedPowerExponent);
				}
			}
			return 0f;
		}

		public void AddRuntimePart(BasePart part)
		{
			m_parts.Add(part);
		}

		public int NumOfIntegralParts()
		{
			return m_integralParts.Count;
		}

		public int DynamicPartCount()
		{
			return m_parts.Count - m_staticPartCount;
		}

		public void IncreaseStaticPartCount()
		{
			m_staticPartCount++;
		}

		public BasePart FindPig()
		{
			return FindPart(PartIds.Pig);
		}

		public BasePart FindPart(ResourceId partId)
		{
			foreach (BasePart part in m_parts)
			{
				if (part != null && part.Id == partId)
				{
					return part;
				}
			}
			return null;
		}

		public static void AddToBoundingBox(ref Rect box, Vector2 min, Vector2 max)
		{
			if (min.x < box.xMin)
			{
				box.xMin = min.x;
			}
			if (min.y < box.yMin)
			{
				box.yMin = min.y;
			}
			if (max.x > box.xMax)
			{
				box.xMax = max.x;
			}
			if (max.y > box.yMax)
			{
				box.yMax = max.y;
			}
		}

		public Rect BoundingBox()
		{
			if (m_pig && m_cameraTarget == m_pig)
			{
				Vector3 pigPosition = m_pig.transform.position;
				Rect connectedPartsBounds = new Rect(pigPosition.x, pigPosition.y, 0f, 0f);
				for (int i = 0; i < m_parts.Count; i++)
				{
					BasePart part = m_parts[i];
					if (part && part.Id != PartIds.Rope && m_componentsConnectedByRope.Contains(part.ConnectedComponent) && part.Id != PartIds.Spring)
					{
						Vector3 partPosition = part.transform.position;
						Vector2 min = new Vector2(partPosition.x - 0.5f, partPosition.y - 0.5f);
						Vector2 max = new Vector2(partPosition.x + 0.5f, partPosition.y + 0.5f);
						Contraption.AddToBoundingBox(ref connectedPartsBounds, min, max);
					}
				}
				return connectedPartsBounds;
			}
			if (m_cameraTarget)
			{
				Rect cameraTargetBounds = new Rect(m_cameraTarget.transform.position.x - 0.5f, m_cameraTarget.transform.position.y - 0.5f, 1f, 1f);
				return cameraTargetBounds;
			}
			return default(Rect);
		}

		public bool CanConnectTo(BasePart part1, BasePart part2, BasePart.Direction direction)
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

		public bool CanConnectTo(BasePart part, BasePart.JointConnectionDirection direction)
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

		public bool CanConnectTo(BasePart part, BasePart.Direction direction)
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

		public BasePart GetPartAt(BasePart part, BasePart.Direction direction)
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
	}
}
