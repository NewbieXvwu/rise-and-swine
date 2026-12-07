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
	public class Contraption : WPFMonoBehaviour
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

		public bool HasSuperMagnet
		{
			get
			{
				return m_hasSuperMagnet;
			}
			set
			{
				if (m_hasSuperMagnet != value)
				{
					m_hasSuperMagnet = value;
					if (m_hasSuperMagnet)
					{
						Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.SuperMagnetApplied);
					}
					foreach (BasePart part in m_parts)
					{
						if (part.m_partType == BasePart.PartType.Pig)
						{
							SuperMagnet superMagnet = part.GetComponent<SuperMagnet>();
							if (m_hasSuperMagnet && superMagnet == null)
							{
								part.gameObject.AddComponent<SuperMagnet>();
							}
							else if (!m_hasSuperMagnet && superMagnet != null)
							{
								Destroy(superMagnet);
							}
						}
					}
				}
			}
		}

		public bool HasNightVision
		{
			get
			{
				return m_hasNightVision;
			}
			set
			{
				if (m_hasNightVision != value)
				{
					m_hasNightVision = value;
					if (m_hasNightVision)
					{
						Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.toggleNightVision);
					}
					ApplyNightVisionGoggles();
				}
			}
		}

		public bool HasSuperGlue
		{
			get
			{
				return m_currentGlue != Glue.Type.None;
			}
		}

		public bool HasAlienGlue
		{
			get
			{
				return m_currentGlue == Glue.Type.Alien;
			}
		}

		public bool HasRegularGlue
		{
			get
			{
				return m_currentGlue == Glue.Type.Regular;
			}
		}

		public bool HasTurboCharge
		{
			get
			{
				return m_hasTurboCharge;
			}
			set
			{
				if (m_hasTurboCharge != value)
				{
					m_hasTurboCharge = value;
					if (m_hasTurboCharge)
					{
						ApplyTurboCharge();
					}
					else
					{
						ResetTurboCharge();
					}
				}
			}
		}

		public bool HasGluedParts
		{
			get
			{
				return m_currentGlue != Glue.Type.None && Glue.ContraptionHasGluedParts(this);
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

		public Glue.Type CurrentGlue
		{
			get
			{
				return m_currentGlue;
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

		public void ChangeOneShotPartAmount(BasePart.PartType type, BasePart.Direction direction, int change)
		{
			int[] countsByDirection;
			if (m_oneShotPartAmount.TryGetValue(type, out countsByDirection))
			{
				countsByDirection[(int)direction] += change;
			}
			else if (change > 0)
			{
				countsByDirection = new int[8];
				countsByDirection[(int)direction] = change;
				m_oneShotPartAmount[type] = countsByDirection;
			}
		}

		private static byte[] GetBytesFromString(string str)
		{
			byte[] utf16Bytes = new byte[str.Length * 2];
			Buffer.BlockCopy(str.ToCharArray(), 0, utf16Bytes, 0, utf16Bytes.Length);
			return utf16Bytes;
		}

		public void ChangePoweredPartAmount(BasePart.PartType type, BasePart.Direction direction, int change)
		{
			int[] countsByDirection;
			if (m_poweredPartAmount.TryGetValue(type, out countsByDirection))
			{
				countsByDirection[(int)direction] += change;
			}
			else if (change > 0)
			{
				countsByDirection = new int[8];
				countsByDirection[(int)direction] = change;
				m_poweredPartAmount[type] = countsByDirection;
			}
		}

		public void ChangePushablePartAmount(BasePart.PartType type, BasePart.Direction direction, int change)
		{
			int[] countsByDirection;
			if (m_pushablePartAmount.TryGetValue(type, out countsByDirection))
			{
				countsByDirection[(int)direction] += change;
			}
			else if (change > 0)
			{
				countsByDirection = new int[8];
				countsByDirection[(int)direction] = change;
				m_pushablePartAmount[type] = countsByDirection;
			}
		}

		public bool HasActiveParts(BasePart.PartType type, BasePart.Direction direction)
		{
			return HasOneShotParts(type, direction) || HasPoweredParts(type, direction) || HasPushableParts(type, direction);
		}

		public bool HasOneShotParts(BasePart.PartType type, BasePart.Direction direction)
		{
			int[] countsByDirection;
			return m_oneShotPartAmount.TryGetValue(type, out countsByDirection) && countsByDirection[(int)direction] > 0;
		}

		public bool HasPoweredParts(BasePart.PartType type, BasePart.Direction direction)
		{
			int[] countsByDirection;
			return m_poweredPartAmount.TryGetValue(type, out countsByDirection) && countsByDirection[(int)direction] > 0;
		}

		public bool HasPushableParts(BasePart.PartType type, BasePart.Direction direction)
		{
			int[] countsByDirection;
			return m_pushablePartAmount.TryGetValue(type, out countsByDirection) && countsByDirection[(int)direction] > 0;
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

		public bool HasPart(BasePart.PartType type)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].m_partType == type)
				{
					return true;
				}
			}
			return false;
		}

		public bool HasPart(BasePart.PartType type, BasePart.PartTier tier)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].m_partType == type && m_parts[i].m_partTier == tier)
				{
					return true;
				}
			}
			return false;
		}

		public int GetPartCount(BasePart.PartType type)
		{
			int matchingPartCount = 0;
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].m_partType == type)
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

		private void Awake()
		{
			m_contraptionDataSet = new ContraptionDataset();
			m_gameCamera = Camera.main;
			m_droppedSandbagLayer = LayerMask.NameToLayer("DroppedSandbag");
			nightVisionGogglesPrefab = Resources.Load<GameObject>("Prefabs/NightVisionGoggles");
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
			return FindPart(BasePart.PartType.Pig);
		}

		public BasePart FindPart(BasePart.PartType type)
		{
			foreach (BasePart part in m_parts)
			{
				if (part != null && part.m_partType == type)
				{
					return part;
				}
			}
			return null;
		}

		// The first part whose identity is id, as FindPart(BasePart.PartType);
		// that one stays for Contraption's own callers until I2-5b of the
		// resource IDs note.
		public BasePart FindPart(ResourceId id)
		{
			foreach (BasePart part in m_parts)
			{
				if (part != null && part.Id == id)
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
					if (part && part.m_partType != BasePart.PartType.Rope && m_componentsConnectedByRope.Contains(part.ConnectedComponent) && part.m_partType != BasePart.PartType.Spring)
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
				if ((direction == BasePart.Direction.Down || direction == BasePart.Direction.Up) && (part1.m_partType == BasePart.PartType.Wings || part1.m_partType == BasePart.PartType.MetalWing) && (part2.m_partType == BasePart.PartType.Wings || part2.m_partType == BasePart.PartType.MetalWing))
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

		internal GameplayRandom GameplayRandom { get; private set; }

		public void StartContraption()
		{
			int seed = ReplayFixture.AttemptSeed ??
#if UNITY_EDITOR || RS_PLAYER_REPLAY
				PhysicsReplay.AttemptSeed ??
#endif
				UnityEngine.Random.Range(0, int.MaxValue);
			GameplayRandom = new GameplayRandom(seed);
			m_broken = false;
			m_stopTimer = 0f;
			m_parts = new List<BasePart>(GetComponentsInChildren<BasePart>());
			m_ropes.Clear();
			m_powerConsumption = 0f;
			m_enginesAmount = 0;
			if (m_hasTurboCharge)
			{
				m_enginePowerFactor = WPFMonoBehaviour.gameData.m_turboChargePowerFactor;
			}
			foreach (BasePart part in m_parts)
			{
				Vector3 localPosition = part.transform.localPosition;
				int x = Mathf.RoundToInt(localPosition.x);
				int y = Mathf.RoundToInt(localPosition.y);
				SetPartPos(x, y, part);
				if (part.enclosedInto)
				{
					SetPartPos(x, y, part.enclosedInto);
				}
				if (part.IsIntegralPart())
				{
					m_integralParts.Add(part);
				}
				part.gameObject.tag = "Contraption";
				for (int i = 0; i < part.transform.childCount; i++)
				{
					part.transform.GetChild(i).gameObject.tag = "Contraption";
				}
				if (part.m_partType == BasePart.PartType.Pig)
				{
					m_cameraTarget = part;
					m_pig = part;
				}
				m_powerConsumption += part.m_powerConsumption;
			}
			foreach (BasePart part in m_parts)
			{
				int coordX = part.m_coordX;
				int coordY = part.m_coordY;
				m_contraptionDataSet.AddPart(coordX, coordY, (int)part.m_partType, part.customPartIndex, part.m_gridRotation, part.m_flipped);
				part.contraption = this;
				part.EnsureRigidbody();
				if (part.m_jointConnectionType != BasePart.JointConnectionType.None)
				{
					BasePart rightNeighbour = FindPartAt(coordX + 1, coordY);
					BasePart lowerNeighbour = FindPartAt(coordX, coordY - 1);
					if (rightNeighbour != null)
					{
						rightNeighbour.contraption = this;
					}
					if (lowerNeighbour != null)
					{
						lowerNeighbour.contraption = this;
					}
					if (CanConnectTo(part, rightNeighbour, BasePart.Direction.Right))
					{
						if (part.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.Right || part.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.LeftAndRight)
						{
							AddCustomConnectionBetweenParts(part, rightNeighbour);
						}
						else if (rightNeighbour.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.Left || rightNeighbour.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.LeftAndRight)
						{
							AddCustomConnectionBetweenParts(rightNeighbour, part);
						}
						else
						{
							AddFixedJoint(part, rightNeighbour);
						}
					}
					if (CanConnectTo(part, lowerNeighbour, BasePart.Direction.Down))
					{
						if (part.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.Down || part.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.UpAndDown)
						{
							AddCustomConnectionBetweenParts(part, lowerNeighbour);
						}
						else if (lowerNeighbour.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.Up || lowerNeighbour.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.UpAndDown)
						{
							AddCustomConnectionBetweenParts(lowerNeighbour, part);
						}
						else
						{
							AddFixedJoint(part, lowerNeighbour);
						}
					}
					if (part.m_partType == BasePart.PartType.Rope)
					{
						BasePart.JointConnectionDirection customJointConnectionDirection = part.GetCustomJointConnectionDirection();
						BasePart leftRopeAttachment;
						BasePart rightRopeAttachment;
						if (customJointConnectionDirection == BasePart.JointConnectionDirection.LeftAndRight)
						{
							leftRopeAttachment = FindPartAt(coordX - 1, coordY);
							rightRopeAttachment = FindPartAt(coordX + 1, coordY);
						}
						else
						{
							leftRopeAttachment = FindPartAt(coordX, coordY + 1);
							rightRopeAttachment = FindPartAt(coordX, coordY - 1);
						}
						if (leftRopeAttachment && leftRopeAttachment.GetComponent<Rope>() && leftRopeAttachment.GetComponent<Rope>().m_gridRotation != part.m_gridRotation)
						{
							leftRopeAttachment = null;
						}
						if (rightRopeAttachment && rightRopeAttachment.GetComponent<Rope>() && rightRopeAttachment.GetComponent<Rope>().m_gridRotation != part.m_gridRotation)
						{
							rightRopeAttachment = null;
						}
						if (leftRopeAttachment && !leftRopeAttachment.GetComponent<Rope>() && !leftRopeAttachment.GetComponent<Frame>() && !leftRopeAttachment.GetComponent<Kicker>())
						{
							leftRopeAttachment = null;
						}
						if (rightRopeAttachment && !rightRopeAttachment.GetComponent<Rope>() && !rightRopeAttachment.GetComponent<Frame>() && !rightRopeAttachment.GetComponent<Kicker>())
						{
							rightRopeAttachment = null;
						}
						if (leftRopeAttachment)
						{
							leftRopeAttachment.EnsureRigidbody();
						}
						if (rightRopeAttachment)
						{
							rightRopeAttachment.EnsureRigidbody();
						}
						part.GetComponent<Rope>().Create(leftRopeAttachment, rightRopeAttachment);
						m_ropes.Add(part.GetComponent<Rope>());
					}
				}
				if (part.m_partType == BasePart.PartType.Spring)
				{
					BasePart.Direction direction = BasePart.ConvertDirection(part.GetCustomJointConnectionDirection());
					BasePart springNeighbour = GetPartAt(part, direction);
					if (!springNeighbour || !CanConnectTo(part, springNeighbour, direction))
					{
						part.GetComponent<Spring>().CreateSpringBody(direction);
					}
				}
				if (part.m_partType == BasePart.PartType.Pig && WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.DisablePigCollisions && part.m_enclosedInto != null)
				{
					part.gameObject.layer = LayerMask.NameToLayer("NonCollidingPart");
				}
				if (part.m_partType == BasePart.PartType.KingPig || part.m_partType == BasePart.PartType.GoldenPig)
				{
					const int wingColumnDistance = 2;
					const int wingColumnStride = 4;
					for (int rowOffset = 0; rowOffset <= 1; rowOffset++)
					{
						for (int wingColumnOffset = -wingColumnDistance; wingColumnOffset <= wingColumnDistance; wingColumnOffset += wingColumnStride)
						{
							BasePart wingNeighbour = FindPartAt(coordX + wingColumnOffset, coordY + rowOffset);
							if (wingNeighbour && (wingNeighbour.m_partType == BasePart.PartType.Wings || wingNeighbour.m_partType == BasePart.PartType.MetalWing))
							{
								wingNeighbour.EnsureRigidbody();
								if (wingNeighbour.CachedCollider)
								{
									Physics.IgnoreCollision(part.CachedCollider, wingNeighbour.CachedCollider);
								}
							}
						}
						for (int columnOffset = -1; columnOffset <= 1; columnOffset++)
						{
							if (columnOffset != 0 || rowOffset != 0)
							{
								BasePart neighbouringPart = FindPartAt(coordX + columnOffset, coordY + rowOffset);
								if (neighbouringPart)
								{
									if (neighbouringPart.m_partType == BasePart.PartType.WoodenFrame || neighbouringPart.m_partType == BasePart.PartType.MetalFrame)
									{
										neighbouringPart.EnsureRigidbody();
										if (rowOffset == 0)
										{
											AddFixedJoint(part, neighbouringPart);
										}
										else
										{
											Physics.IgnoreCollision(part.CachedCollider, neighbouringPart.CachedCollider);
										}
									}
									else if (neighbouringPart.m_partType == BasePart.PartType.Spring)
									{
										neighbouringPart.EnsureRigidbody();
										if (neighbouringPart.CachedCollider)
										{
											Physics.IgnoreCollision(part.CachedCollider, neighbouringPart.CachedCollider);
										}
									}
								}
							}
						}
					}
				}
			}
			for (int partIndex = 0; partIndex < m_parts.Count; partIndex++)
			{
				BasePart part = m_parts[partIndex];
				part.contraption = this;
				part.enabled = true;
				part.Initialize();
			}
			FindConnectedComponents();
			FindComponentsConnectedByRope();
			CalculatePartPlacement();
			InitializeEngines();
			CountActiveParts();
			if (m_currentGlue != Glue.Type.None)
			{
				MakeUnbreakable();
			}
			for (int partIndex = 0; partIndex < m_parts.Count; partIndex++)
			{
				BasePart part = m_parts[partIndex];
				part.PostInitialize();
			}
			int[] balloonCountsByDirection;
			if (m_oneShotPartAmount.TryGetValue(BasePart.PartType.Balloon, out balloonCountsByDirection))
			{
				int balloonCount = balloonCountsByDirection[0];
				if (balloonCount > 0)
				{
					for (int partIndex = 0; partIndex < m_parts.Count; partIndex++)
					{
						BasePart balloonPart = m_parts[partIndex];
						if (balloonPart.m_partType == BasePart.PartType.Balloon)
						{
							balloonPart.GetComponent<Balloon>().ConfigureExtraBalanceJoint(1f / (float)balloonCount);
						}
					}
				}
			}
			m_running = true;
		}

		public void SaveContraption(string currentContraptionName)
		{
			WPFPrefs.SaveContraptionDataset(currentContraptionName, m_contraptionDataSet);
			GameProgress.Save();
		}

		private void AddCustomConnectionBetweenParts(BasePart part1, BasePart part2)
		{
			part2.EnsureRigidbody();
			Joint joint = part1.CustomConnectToPart(part2);
			AddJointToMap(part1, part2, joint);
		}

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
			BasePart.PartType partType = InGameFlightMenu.CombinedTypeForGadgetButtonOrdering(part.m_partType);
			foreach (PartPlacementInfo partPlacementInfo in m_partPlacements)
			{
				if (partPlacementInfo.partType == partType && partPlacementInfo.direction == part.EffectDirection())
				{
					partPlacementInfo.averagePosition += part.transform.position;
					partPlacementInfo.count++;
					return;
				}
			}
			m_partPlacements.Add(new PartPlacementInfo(partType, part.EffectDirection(), part.transform.position, 1));
		}

		public int EnginePoweredPartTypeCount()
		{
			int poweredTypeDirectionCount = 0;
			foreach (KeyValuePair<BasePart.PartType, int[]> poweredPartCounts in m_poweredPartAmount)
			{
				if (poweredPartCounts.Key != BasePart.PartType.Bellows)
				{
					if (poweredPartCounts.Value[0] > 0)
					{
						poweredTypeDirectionCount++;
					}
					if (poweredPartCounts.Value[1] > 0)
					{
						poweredTypeDirectionCount++;
					}
					if (poweredPartCounts.Value[2] > 0)
					{
						poweredTypeDirectionCount++;
					}
					if (poweredPartCounts.Value[3] > 0)
					{
						poweredTypeDirectionCount++;
					}
				}
			}
			return poweredTypeDirectionCount;
		}

		public void CountActiveParts()
		{
			foreach (KeyValuePair<BasePart.PartType, int[]> poweredPartCounts in m_poweredPartAmount)
			{
				Array.Clear(poweredPartCounts.Value, 0, poweredPartCounts.Value.Length);
			}
			foreach (KeyValuePair<BasePart.PartType, int[]> pushablePartCounts in m_pushablePartAmount)
			{
				Array.Clear(pushablePartCounts.Value, 0, pushablePartCounts.Value.Length);
			}
			foreach (BasePart part in m_parts)
			{
				if (part.CanBeEnabled() && !part.IsEngine())
				{
					if (part.IsPowered())
					{
						ChangePoweredPartAmount(part.m_partType, part.EffectDirection(), 1);
					}
					else
					{
						ChangePushablePartAmount(part.m_partType, part.EffectDirection(), 1);
					}
				}
			}
		}

		public bool SomePoweredPartsEnabled()
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].m_powerConsumption > 0f && m_parts[i].IsEnabled())
				{
					return true;
				}
			}
			return false;
		}

		public bool AllPoweredPartsEnabled()
		{
			bool hasPoweredPart = false;
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].m_powerConsumption > 0f)
				{
					if (!m_parts[i].IsEnabled() && m_parts[i].CanBeEnabled())
					{
						return false;
					}
					hasPoweredPart = true;
				}
			}
			return hasPoweredPart;
		}

		public bool AnyPartsEnabled(BasePart.PartType type, BasePart.Direction direction)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].m_partType == type && m_parts[i].EffectDirection() == direction && m_parts[i].IsEnabled())
				{
					return true;
				}
			}
			return false;
		}

		public bool AnyPartsEnabled(BasePart.PartType type, BasePart.PartTier tier, BasePart.Direction direction)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].m_partType == type && m_parts[i].m_partTier == tier && m_parts[i].EffectDirection() == direction && m_parts[i].IsEnabled())
				{
					return true;
				}
			}
			return false;
		}

		public void ActivatePartType(BasePart.PartType type, BasePart.Direction direction)
		{
			if (type == BasePart.PartType.Engine)
			{
				ActivateAllPoweredParts();
			}
			else if (type == BasePart.PartType.Balloon || type == BasePart.PartType.Sandbag)
			{
				ActivateOnePartOfType(type);
			}
			else
			{
				int disabledToggleCount = 0;
				foreach (BasePart part in m_parts)
				{
					if (part.m_partType == type && part.EffectDirection() == direction && !part.IsEnabled() && part.CanBeEnabled() && part.HasOnOffToggle())
					{
						disabledToggleCount++;
					}
				}
				bool startAll = disabledToggleCount > 0;
				ActivateParts((BasePart part) => part.m_partType == type && part.EffectDirection() == direction && (startAll != part.IsEnabled() || !part.HasOnOffToggle()));
			}
		}

		public void ActivateParts(Func<BasePart, bool> predicate)
		{
			foreach (BasePart part in new List<BasePart>(m_parts))
			{
				if (part && predicate(part))
				{
					part.ProcessTouch();
				}
			}
		}

		private void ActivateOnePartOfType(BasePart.PartType type)
		{
			Vector3 pigComponentCenter = Vector3.zero;
			float pigComponentPartCount = 0f;
			foreach (BasePart part in m_parts)
			{
				if (part != null && part.ConnectedComponent == m_pig.ConnectedComponent)
				{
					pigComponentCenter += part.transform.position;
					pigComponentPartCount += 1f;
				}
			}
			if (pigComponentPartCount > 0f)
			{
				pigComponentCenter /= pigComponentPartCount;
			}
			float farthestDistance = 0f;
			BasePart farthestMatchingPart = null;
			foreach (BasePart candidatePart in m_parts)
			{
				if (candidatePart && candidatePart.m_partType == type)
				{
					if (candidatePart.m_partType != BasePart.PartType.Sandbag || candidatePart.GetComponent<Sandbag>().IsAttached())
					{
						float distanceFromCenter = Vector3.Distance(candidatePart.transform.position, pigComponentCenter);
						if (distanceFromCenter > farthestDistance)
						{
							farthestDistance = distanceFromCenter;
							farthestMatchingPart = candidatePart;
						}
					}
				}
			}
			if (farthestMatchingPart)
			{
				farthestMatchingPart.ProcessTouch();
			}
		}

		public void ActivateAllPoweredParts()
		{
			int disabledPoweredPartCount = 0;
			foreach (BasePart part in m_parts)
			{
				if (part.CanBeEnabled() && !part.IsEnabled() && part.IsPowered())
				{
					disabledPoweredPartCount++;
				}
			}
			bool enablePoweredParts = disabledPoweredPartCount > 0;
			foreach (BasePart part in m_parts)
			{
				if (part.CanBeEnabled() && part.IsPowered())
				{
					if (enablePoweredParts)
					{
						if (!part.IsEnabled())
						{
							part.SetEnabled(true);
						}
					}
					else if (part.IsEnabled())
					{
						part.SetEnabled(false);
					}
				}
			}
		}

		public void TurnOffAllPoweredParts()
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (!(m_parts[i] == null))
				{
					if ((m_parts[i].IsPowered() || m_parts[i].IsEngine()) && m_parts[i].IsEnabled())
					{
						m_parts[i].SetEnabled(false);
					}
				}
			}
		}

		public int ActivateAllPoweredParts(int connectedComponent)
		{
			int toggleablePoweredPartCount = 0;
			int disabledPoweredPartCount = 0;
			for (int i = 0; i < m_parts.Count; i++)
			{
				if (m_parts[i].ConnectedComponent == connectedComponent && m_parts[i].CanBeEnabled() && !m_parts[i].IsEnabled() && m_parts[i].IsPowered())
				{
					disabledPoweredPartCount++;
				}
			}
			bool enablePoweredParts = disabledPoweredPartCount > 0;
			for (int partIndex = 0; partIndex < m_parts.Count; partIndex++)
			{
				if (m_parts[partIndex].ConnectedComponent == connectedComponent && m_parts[partIndex].CanBeEnabled() && m_parts[partIndex].IsPowered())
				{
					toggleablePoweredPartCount++;
					if (enablePoweredParts)
					{
						if (!m_parts[partIndex].IsEnabled())
						{
							m_parts[partIndex].SetEnabled(true);
						}
					}
					else if (m_parts[partIndex].IsEnabled())
					{
						m_parts[partIndex].SetEnabled(false);
					}
				}
			}
			return toggleablePoweredPartCount;
		}

		public void UpdateEngineStates(int connectedComponent)
		{
			int enabledPoweredPartCount = 0;
			for (int i = 0; i < m_parts.Count; i++)
			{
				BasePart part = m_parts[i];
				if (part.ConnectedComponent == connectedComponent && part.CanBeEnabled() && part.IsEnabled() && part.IsPowered())
				{
					enabledPoweredPartCount++;
				}
			}
			EnableComponentEngines(connectedComponent, enabledPoweredPartCount > 0);
		}

		private void EnableComponentEngines(int connectedComponent, bool enable)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				BasePart engineCandidate = m_parts[i];
				if (engineCandidate.IsEngine() && engineCandidate.ConnectedComponent == connectedComponent)
				{
					engineCandidate.SetEnabled(enable);
				}
			}
		}

		public void FindComponentsConnectedByRope()
		{
			m_componentsConnectedByRope.Clear();
			if (m_ropes.Count == 0 && !m_pig)
			{
				return;
			}
			Queue<int> components = m_connectionSearchState.components;
			HashSet<int> visited = m_connectionSearchState.visited;
			components.Clear();
			visited.Clear();
			components.Enqueue(m_pig.ConnectedComponent);
			while (components.Count > 0)
			{
				int componentIndex = components.Dequeue();
				m_componentsConnectedByRope.Add(componentIndex);
				visited.Add(componentIndex);
				FindRopeConnections(componentIndex, ref components, visited);
			}
		}

		public bool IsConnectedTo(BasePart part1, Collider collider1, BasePart part2)
		{
			if (!part1 || !part2)
			{
				return false;
			}
			if (part1.m_partType != BasePart.PartType.Rope)
			{
				return IsConnectedTo(part1, part2);
			}
			Rope rope = part1.GetComponent<Rope>();
			if (rope.IsCut())
			{
				if (rope.IsLeftPart(CachedCollider))
				{
					if (rope.LeftPart)
					{
						return IsConnectedTo(rope.LeftPart, part2);
					}
				}
				else if (rope.RightPart)
				{
					return IsConnectedTo(rope.RightPart, part2);
				}
				return false;
			}
			if (rope.LeftPart)
			{
				return IsConnectedTo(rope.LeftPart, part2);
			}
			return rope.RightPart && IsConnectedTo(rope.RightPart, part2);
		}

		public bool IsConnectedTo(BasePart part1, BasePart part2)
		{
			Queue<int> components = m_connectionSearchState.components;
			HashSet<int> visited = m_connectionSearchState.visited;
			components.Clear();
			visited.Clear();
			components.Enqueue(part1.ConnectedComponent);
			while (components.Count > 0)
			{
				int componentIndex = components.Dequeue();
				if (componentIndex == part2.ConnectedComponent)
				{
					return true;
				}
				visited.Add(componentIndex);
				FindRopeConnections(componentIndex, ref components, visited);
			}
			return false;
		}

		public bool IsConnectedToPig(BasePart part, Collider collider = null)
		{
			if (!part)
			{
				return false;
			}
			if (part.m_partType != BasePart.PartType.Rope)
			{
				return m_componentsConnectedByRope.Contains(part.ConnectedComponent);
			}
			Rope rope = part.GetComponent<Rope>();
			if (rope.IsCut())
			{
				if (rope.IsLeftPart(collider))
				{
					if (rope.LeftPart)
					{
						return m_componentsConnectedByRope.Contains(rope.LeftPart.ConnectedComponent);
					}
				}
				else if (rope.RightPart)
				{
					return m_componentsConnectedByRope.Contains(rope.RightPart.ConnectedComponent);
				}
				return false;
			}
			if (rope.LeftPart)
			{
				return m_componentsConnectedByRope.Contains(rope.LeftPart.ConnectedComponent);
			}
			return rope.RightPart && m_componentsConnectedByRope.Contains(rope.RightPart.ConnectedComponent);
		}

		private void FindRopeConnections(int component, ref Queue<int> components, HashSet<int> ignoreList)
		{
			for (int i = 0; i < m_ropes.Count; i++)
			{
				Rope rope = m_ropes[i];
				if (rope != null && !rope.IsCut())
				{
					if (rope.LeftPart != null && rope.RightPart != null)
					{
						int leftComponentIndex = rope.LeftPart.ConnectedComponent;
						int rightComponentIndex = rope.RightPart.ConnectedComponent;
						int ropeComponentIndex = rope.ConnectedComponent;
						if (leftComponentIndex == component)
						{
							if (!ignoreList.Contains(rightComponentIndex))
							{
								components.Enqueue(rightComponentIndex);
							}
						}
						else if (rightComponentIndex == component)
						{
							if (!ignoreList.Contains(leftComponentIndex))
							{
								components.Enqueue(leftComponentIndex);
							}
						}
						else if (ropeComponentIndex == component)
						{
							if (!ignoreList.Contains(leftComponentIndex))
							{
								components.Enqueue(leftComponentIndex);
							}
							if (!ignoreList.Contains(rightComponentIndex))
							{
								components.Enqueue(rightComponentIndex);
							}
						}
					}
					else if ((rope.LeftPart || rope.RightPart) && rope.ConnectedComponent == component)
					{
						if (rope.RightPart && !ignoreList.Contains(rope.RightPart.ConnectedComponent))
						{
							components.Enqueue(rope.RightPart.ConnectedComponent);
						}
						if (rope.LeftPart && !ignoreList.Contains(rope.LeftPart.ConnectedComponent))
						{
							components.Enqueue(rope.LeftPart.ConnectedComponent);
						}
					}
				}
			}
		}

		public void FinishConnectedComponentSearch()
		{
			if ((m_jointDetached & 1) != 0)
			{
				FindConnectedComponents();
				InitializeEngines();
				CountActiveParts();
				FindComponentsConnectedByRope();
			}
			m_jointDetached >>= 1;
		}

		private void FindConnectedComponents()
		{
			int count = m_parts.Count;
			DisjointSet disjointSet = new DisjointSet(count);
			Dictionary<BasePart, int> partIndices = new Dictionary<BasePart, int>(count);
			for (int i = 0; i < count; i++)
			{
				partIndices[m_parts[i]] = i;
			}
			foreach (Contraption.JointConnection jointConnection in m_jointMap)
			{
				int partAIndex;
				int partBIndex;
				if (jointConnection.partA != null && jointConnection.partB != null && partIndices.TryGetValue(jointConnection.partA, out partAIndex) && partIndices.TryGetValue(jointConnection.partB, out partBIndex))
				{
					disjointSet.Union(partAIndex, partBIndex);
				}
			}
			int[] componentIndexByRoot = new int[count];
			for (int rootIndex = 0; rootIndex < count; rootIndex++)
			{
				componentIndexByRoot[rootIndex] = -1;
			}
			m_connectedComponents = new List<Contraption.ConnectedComponent>();
			for (int partIndex = 0; partIndex < count; partIndex++)
			{
				int rootIndex = disjointSet.FindSet(partIndex);
				int componentIndex = componentIndexByRoot[rootIndex];
				BasePart part = m_parts[partIndex];
				Contraption.ConnectedComponent connectedComponent = (componentIndex == -1) ? new Contraption.ConnectedComponent
				{
					motorWheels = new List<MotorWheel>()
				} : m_connectedComponents[componentIndex];
				connectedComponent.partCount++;
				connectedComponent.powerConsumption += part.m_powerConsumption;
				connectedComponent.enginePower += part.m_enginePower * m_enginePowerFactor;
				if (part.m_enginePower > 0f && part.m_partType != BasePart.PartType.Pig)
				{
					connectedComponent.hasEngine = true;
				}
				if (part.m_partType == BasePart.PartType.Gearbox)
				{
					connectedComponent.hasGearbox = true;
					connectedComponent.gearbox = (part as Gearbox);
				}
				if (part.m_partType == BasePart.PartType.MotorWheel)
				{
					connectedComponent.motorWheels.Add(part as MotorWheel);
				}
				if (componentIndex == -1)
				{
					componentIndex = m_connectedComponents.Count;
					m_connectedComponents.Add(connectedComponent);
				}
				else
				{
					m_connectedComponents[componentIndex] = connectedComponent;
				}
				part.ConnectedComponent = componentIndex;
				componentIndexByRoot[rootIndex] = componentIndex;
			}
		}

		public bool PartIsConnected(BasePart part)
		{
			for (int i = 0; i < m_jointMap.Count; i++)
			{
				if (m_jointMap[i].partA == part)
				{
					return true;
				}
				if (m_jointMap[i].partB == part)
				{
					return true;
				}
			}
			return false;
		}

		private void InitializeEngines()
		{
			foreach (BasePart part in m_parts)
			{
				part.InitializeEngine();
			}
		}

		public void StopContraption()
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				BasePart part = m_parts[i];
				if (part != null)
				{
					Destroy(part.gameObject);
				}
			}
			m_running = false;
		}

		public float GetJointConnectionStrength(BasePart.JointConnectionStrength strength)
		{
			switch (strength)
			{
				case BasePart.JointConnectionStrength.Weak:
					return WPFMonoBehaviour.gameData.m_jointConnectionStrengthWeak;
				case BasePart.JointConnectionStrength.Normal:
					return WPFMonoBehaviour.gameData.m_jointConnectionStrengthNormal;
				case BasePart.JointConnectionStrength.High:
					return WPFMonoBehaviour.gameData.m_jointConnectionStrengthHigh;
				case BasePart.JointConnectionStrength.Extreme:
					return WPFMonoBehaviour.gameData.m_jointConnectionStrengthExtreme;
				case BasePart.JointConnectionStrength.HighlyExtreme:
					return WPFMonoBehaviour.gameData.m_jointConnectionStrengthHighlyExtreme;
				default:
					return 0f;
			}
		}

		private void AddFixedJoint(BasePart part, BasePart other)
		{
			other.EnsureRigidbody();
			Joint joint;
			if (part.m_jointType == BasePart.JointType.HingeJoint || other.m_jointType == BasePart.JointType.HingeJoint)
			{
				HingeJoint hingeJoint = part.gameObject.AddJoint<HingeJoint>();
				hingeJoint.autoConfigureConnectedAnchor = false;
				hingeJoint.anchor = part.transform.InverseTransformPoint(other.transform.position) * 0.5f;
				hingeJoint.connectedAnchor = other.transform.InverseTransformPoint(part.transform.position) * 0.5f;
				JointLimits limits = hingeJoint.limits;
				const float hingeAngleLimitDegrees = 0.1f;
				limits.min = -hingeAngleLimitDegrees;
				limits.max = hingeAngleLimitDegrees;
				hingeJoint.limits = limits;
				hingeJoint.axis = Vector3.forward;
				hingeJoint.useLimits = true;
				joint = hingeJoint;
			}
			else
			{
				joint = part.gameObject.AddJoint<FixedJoint>();
			}
			joint.connectedBody = other.CachedRigidbody;
			joint.enablePreprocessing = (part.JointPreprocessing && other.JointPreprocessing);
			float partStrength = GetJointConnectionStrength(part.GetJointConnectionStrength());
			float otherPartStrength = GetJointConnectionStrength(other.GetJointConnectionStrength());
			float breakForce = partStrength + otherPartStrength;
			joint.breakForce = breakForce;
			AddJointToMap(part, other, joint);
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

		public bool IsPartTypeAt(int x, int y, BasePart.PartType type, BasePart.GridRotation rotation)
		{
			int key = x + (y << 16);
			BasePart part;
			return m_partMap.TryGetValue(key, out part) && part && part.m_partType == type && part.m_gridRotation == rotation;
		}

		public BasePart FindPartOfType(BasePart.PartType type)
		{
			foreach (BasePart part in m_parts)
			{
				if (part.m_partType == type)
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
			if (newPart.m_partType == BasePart.PartType.Pig && m_hasSuperMagnet)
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
			if (newPart.m_partType == BasePart.PartType.Pig && m_hasNightVision)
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
					if (IsPartTypeAt(part.m_coordX - 1, part.m_coordY, BasePart.PartType.Rope, BasePart.GridRotation.Deg_0))
					{
						jointConnectionDirection = BasePart.JointConnectionDirection.Left;
					}
					else if (IsPartTypeAt(part.m_coordX + 1, part.m_coordY, BasePart.PartType.Rope, BasePart.GridRotation.Deg_0))
					{
						jointConnectionDirection = BasePart.JointConnectionDirection.Right;
					}
					else if (IsPartTypeAt(part.m_coordX, part.m_coordY + 1, BasePart.PartType.Rope, BasePart.GridRotation.Deg_270))
					{
						jointConnectionDirection = BasePart.JointConnectionDirection.Up;
					}
					else if (IsPartTypeAt(part.m_coordX, part.m_coordY - 1, BasePart.PartType.Rope, BasePart.GridRotation.Deg_270))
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

		public void Update()
		{
			if (!m_running)
			{
				return;
			}
			if ((m_jointDetached & 1) != 0)
			{
				m_broken = true;
				for (int jointIndex = m_jointMap.Count - 1; jointIndex >= 0; jointIndex--)
				{
					JointConnection connection = m_jointMap[jointIndex];
					if (connection.joint == null || connection.partA == null || connection.partB == null)
					{
						if (connection.partA != null && connection.partA.enclosedInto != null && connection.partA.enclosedInto == connection.partB)
						{
							connection.partA.enclosedInto.enclosedPart = null;
							connection.partA.enclosedInto.OnEnclosedPartDetached();
							connection.partA.m_enclosedInto = null;
							connection.partA.OnDetach();
						}
						if (connection.partB != null && connection.partB.enclosedInto != null && connection.partB.enclosedInto == connection.partA)
						{
							connection.partB.enclosedInto.enclosedPart = null;
							connection.partB.enclosedInto.OnEnclosedPartDetached();
							connection.partB.m_enclosedInto = null;
							connection.partB.OnDetach();
						}
						m_jointMap.RemoveAt(jointIndex);
					}
				}
				FindConnectedComponents();
				InitializeEngines();
				CountActiveParts();
				FindComponentsConnectedByRope();
			}
			m_jointDetached >>= 1;
			if (m_pig != null)
			{
				const float stoppedPigSpeedThreshold = 0.2f;
				if (m_pig.CachedRigidbody.linearVelocity.magnitude < stoppedPigSpeedThreshold)
				{
					m_stopTimer += Time.deltaTime;
				}
				else
				{
					m_stopTimer = 0f;
				}
			}
			if (ReplayFixture.HudInput == null)
			{
				for (int pointerIndex = 0; pointerIndex < GuiManager.PointerCount; pointerIndex++)
				{
					GuiManager.Pointer pointer = GuiManager.GetPointer(pointerIndex);
					if (pointer.down && !pointer.onWidget)
					{
						Vector3 screenPosition = pointer.position;
						screenPosition.z = m_gameCamera.farClipPlane;
						Vector3 worldTouchPosition = WPFMonoBehaviour.ScreenToZ0(screenPosition);
						foreach (BasePart part in m_parts)
						{
							if (part && part.IsInInteractiveRadius(worldTouchPosition) && !part.enclosedPart && part.gameObject.layer != m_droppedSandbagLayer)
							{
								part.ProcessTouch(worldTouchPosition);
								EventManager.Send(default(UserInputEvent));
								break;
							}
						}
					}
				}
			}
			// The SimHost's touches go through the same step, after the pointers.
			if (ReplayFixture.ContraptionInput != null)
			{
				ReplayFixture.ContraptionInput(this);
			}
		}

		// The part a tap at this point of the game plane reaches: the first one in
		// m_parts whose interactive radius holds the point.
		public BasePart PartUnderTouch(Vector3 point)
		{
			foreach (BasePart basePart in m_parts)
			{
				if (basePart && basePart.IsInInteractiveRadius(point) && !basePart.enclosedPart && basePart.gameObject.layer != m_droppedSandbagLayer)
				{
					return basePart;
				}
			}
			return null;
		}

		public void SetVisible(bool visible)
		{
			gameObject.SetActive(visible);
		}

		private void InternalSetVisible(Transform t, bool enable)
		{
			if (enable)
			{
				t.gameObject.SetActive(true);
			}
			for (int i = 0; i < t.childCount; i++)
			{
				InternalSetVisible(t.GetChild(i), enable);
			}
			if (!enable)
			{
				t.gameObject.SetActive(false);
			}
		}

		public void RefreshConnections()
		{
			foreach (BasePart part in m_parts)
			{
				part.OnChangeConnections();
			}
		}

		private void CopyActiveStates(GameObject original, GameObject clone)
		{
			clone.SetActive(original.activeSelf);
			for (int i = 0; i < original.transform.childCount; i++)
			{
				CopyActiveStates(original.transform.GetChild(i).gameObject, clone.transform.GetChild(i).gameObject);
			}
		}

		public void SetTouchingGround(bool touching)
		{
			m_contraptionTouchingGround = touching;
		}

		public bool GetTouchingGround()
		{
			return m_contraptionTouchingGround;
		}

		public void SetHangingFromHook(bool hanging, EntityId id)
		{
			m_contraptionHangingFromHook[id] = hanging;
		}

		public bool GetHangingFromHook()
		{
			return m_contraptionHangingFromHook.ContainsValue(true);
		}

		public void SetSwings(int swing)
		{
			m_numberOfSwings = swing;
		}

		public int GetSwings()
		{
			return m_numberOfSwings;
		}

		public Contraption Clone()
		{
			GameObject clonedObject = Instantiate<GameObject>(base.gameObject);
			CopyActiveStates(base.gameObject, clonedObject);
			return clonedObject.GetComponent<Contraption>();
		}

		public bool ConsiderCollided()
		{
			const float recentCollisionWindow = 0.3f;
			return Time.time - m_timeLastCollided < recentCollisionWindow;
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
				if (part.m_partType == BasePart.PartType.Pig)
				{
					hasPig = true;
				}
				if (part.m_partType == BasePart.PartType.Egg)
				{
					hasEgg = true;
				}
				if (part.m_partType == BasePart.PartType.Pumpkin)
				{
					hasPumpkin = true;
				}
				if (part.m_partType == BasePart.PartType.TimeBomb)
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

		public void MakeUnbreakable()
		{
			foreach (JointConnection connection in m_jointMap)
			{
				if (connection.joint != null)
				{
					connection.joint.breakForce = float.PositiveInfinity;
				}
			}
		}

		public List<Joint> FindPartFixedJoints(BasePart part)
		{
			List<Joint> fixedAndHingeJoints = new List<Joint>();
			BasePart enclosurePartner = (part.enclosedInto == null) ? ((part.enclosedPart == null) ? null : part.enclosedPart) : part.enclosedInto;
			for (int i = 0; i < m_jointMap.Count; i++)
			{
				JointConnection connection = m_jointMap[i];
				if (connection.joint != null && (connection.joint is FixedJoint || connection.joint is HingeJoint))
				{
					if (connection.partA == part || connection.partB == part || (enclosurePartner != null && (connection.partA == enclosurePartner || connection.partB == enclosurePartner)))
					{
						fixedAndHingeJoints.Add(connection.joint);
					}
				}
			}
			return fixedAndHingeJoints;
		}

		public void DestroyAllJoints()
		{
			foreach (JointConnection connection in m_jointMap)
			{
				if (connection.joint != null)
				{
					Destroy(connection.joint);
				}
			}
			m_jointMap.Clear();
		}

		public void AddJointToMap(BasePart endJointA, BasePart endJointB, Joint joint)
		{
			JointConnection connection;
			connection.partA = endJointA;
			connection.partB = endJointB;
			connection.joint = joint;
			m_jointMap.Add(connection);
		}

		public bool HasComponentEngine(int componentIndex)
		{
			return componentIndex >= 0 && componentIndex < m_connectedComponents.Count && m_connectedComponents[componentIndex].hasEngine;
		}

		public int ComponentPartCount(int componentIndex)
		{
			if (componentIndex >= 0 && componentIndex < m_connectedComponents.Count)
			{
				return m_connectedComponents[componentIndex].partCount;
			}
			return 0;
		}

		public bool HasPoweredPartsRunning(int componentIndex)
		{
			for (int i = 0; i < m_parts.Count; i++)
			{
				BasePart part = m_parts[i];
				if (part.ConnectedComponent == componentIndex && part.IsEnabled() && part.IsPowered())
				{
					return true;
				}
			}
			return false;
		}

		public void ApplySuperGlue(Glue.Type type)
		{
			if (m_currentGlue == Glue.Type.None)
			{
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.SuperGlueApplied);
			}
			m_currentGlue = type;
			Glue.ShowSuperGlue(this, type);
		}

		public void RemoveSuperGlue()
		{
			m_currentGlue = Glue.Type.None;
			Glue.RemoveSuperGlue(this);
		}

		private void AddTurboChargeEffect(GameObject part)
		{
			Transform existingEffect = part.transform.Find(WPFMonoBehaviour.gameData.m_turboChargeEffect.name);
			if (existingEffect == null)
			{
				GameObject effectObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_turboChargeEffect, part.transform.position, Quaternion.identity);
				effectObject.name = WPFMonoBehaviour.gameData.m_turboChargeEffect.name;
				effectObject.transform.parent = part.transform;
			}
		}

		private void ResetTurboCharge()
		{
			m_enginePowerFactor = 1f;
			foreach (BasePart part in m_parts)
			{
				if (part.IsEngine())
				{
					Transform effectTransform = part.transform.Find(WPFMonoBehaviour.gameData.m_turboChargeEffect.name);
					if (effectTransform)
					{
						Destroy(effectTransform.gameObject);
					}
				}
			}
		}

		private void ApplyTurboCharge()
		{
			if (m_enginePowerFactor != WPFMonoBehaviour.gameData.m_turboChargePowerFactor)
			{
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.TurboChargeApplied);
			}
			m_enginePowerFactor = WPFMonoBehaviour.gameData.m_turboChargePowerFactor;
			foreach (BasePart part in m_parts)
			{
				if (part.IsEngine())
				{
					AddTurboChargeEffect(part.gameObject);
				}
			}
		}

		private void ApplyNightVisionGoggles()
		{
			foreach (BasePart part in m_parts)
			{
				if (part.m_partType == BasePart.PartType.Pig)
				{
					if (nightVisionGogglesPrefab == null)
					{
						nightVisionGogglesPrefab = Resources.Load<GameObject>("Prefabs/NightVisionGoggles");
					}
					if (m_hasNightVision && nightVisionGoggles == null)
					{
						nightVisionGoggles = Instantiate<GameObject>(nightVisionGogglesPrefab);
						nightVisionGoggles.transform.parent = part.transform.Find("PigVisualization/Face/MaskHolder");
						nightVisionGoggles.transform.localPosition = Vector3.up * 0.02f;
						nightVisionGoggles.transform.localScale = Vector3.one;
						PigHat pigHat = part.transform.GetComponentInChildren<PigHat>(true);
						if (pigHat)
						{
							pigHat.Show(false);
						}
					}
					else if (!m_hasNightVision && nightVisionGoggles != null)
					{
						Destroy(nightVisionGoggles);
						PigHat pigHat = part.transform.GetComponentInChildren<PigHat>(true);
						if (pigHat)
						{
							pigHat.Show(true);
						}
					}
				}
			}
		}

		public BasePart m_cameraTarget;

		public BasePart m_pig;

		public int m_enginesAmount;

		public int m_jointDetached;

		protected List<BasePart> m_parts = new List<BasePart>();

		protected Dictionary<int, BasePart> m_partMap = new Dictionary<int, BasePart>();

		protected List<BasePart> m_integralParts = new List<BasePart>();

		protected Camera m_gameCamera;

		protected bool m_running;

		protected List<JointConnection> m_jointMap = new List<JointConnection>();

		private float m_enginePowerFactor = 1f;

		private ContraptionDataset m_contraptionDataSet;

		private List<Rope> m_ropes = new List<Rope>();

		private float m_powerConsumption;

		private float m_stopTimer;

		private List<ConnectedComponent> m_connectedComponents = new List<ConnectedComponent>();

		private List<int> m_componentsConnectedByRope = new List<int>();

		private Dictionary<BasePart.PartType, int[]> m_oneShotPartAmount = new Dictionary<BasePart.PartType, int[]>();

		private Dictionary<BasePart.PartType, int[]> m_poweredPartAmount = new Dictionary<BasePart.PartType, int[]>();

		private Dictionary<BasePart.PartType, int[]> m_pushablePartAmount = new Dictionary<BasePart.PartType, int[]>();

		private int m_droppedSandbagLayer;

		private bool m_broken;

		private List<PartPlacementInfo> m_partPlacements = new List<PartPlacementInfo>();

		private int m_staticPartCount;

		private ConnectionSearchState m_connectionSearchState = new ConnectionSearchState();

		[SerializeField]
		[HideInInspector]
		private Glue.Type m_currentGlue;

		[SerializeField]
		[HideInInspector]
		private bool m_hasSuperMagnet;

		[SerializeField]
		[HideInInspector]
		private bool m_hasTurboCharge;

		[SerializeField]
		[HideInInspector]
		private bool m_hasNightVision;

		private GameObject nightVisionGogglesPrefab;

		private GameObject nightVisionGoggles;

		private bool m_contraptionTouchingGround;

		private Dictionary<EntityId, bool> m_contraptionHangingFromHook = new Dictionary<EntityId, bool>();

		private int m_numberOfSwings;

		protected float m_timeLastCollided;

		private bool m_lastValidation;

		private bool m_isValidationRequired = true;

		protected struct JointConnection
		{
			public BasePart partA;

			public BasePart partB;

			public Joint joint;
		}

		private struct ConnectedComponent
		{
			public bool hasEngine;

			public bool hasGearbox;

			public Gearbox gearbox;

			public float enginePower;

			public float powerConsumption;

			public List<MotorWheel> motorWheels;

			public int partCount;

			public float groundTouchTime;
		}

		public class PartPlacementInfo
		{
			public PartPlacementInfo(BasePart.PartType partType, BasePart.Direction direction, Vector3 averagePosition, int count)
			{
				this.partType = partType;
				this.direction = direction;
				this.averagePosition = averagePosition;
				this.count = count;
			}

			public BasePart.PartType partType;

			public BasePart.Direction direction;

			public Vector3 averagePosition = Vector3.zero;

			public int count;
		}

		private class PartOrder : IComparer<PartPlacementInfo>
		{
			public int Compare(PartPlacementInfo obj1, PartPlacementInfo obj2)
			{
				if (InGameFlightMenu.CombinedTypeForGadgetButtonOrdering(obj1.partType) == BasePart.PartType.Balloon || InGameFlightMenu.CombinedTypeForGadgetButtonOrdering(obj2.partType) == BasePart.PartType.Balloon)
				{
					return 0;
				}
				if (obj1.averagePosition.x < obj2.averagePosition.x)
				{
					return -1;
				}
				if (obj1.averagePosition.x > obj2.averagePosition.x)
				{
					return 1;
				}
				return 0;
			}
		}

		private class ConnectionSearchState
		{
			public Queue<int> components = new Queue<int>();

			public HashSet<int> visited = new HashSet<int>();
		}
	}
}
