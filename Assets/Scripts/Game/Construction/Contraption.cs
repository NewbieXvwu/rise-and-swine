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
	public partial class Contraption : WPFMonoBehaviour
	{
		private void Awake()
		{
			m_contraptionDataSet = new ContraptionDataset();
			m_gameCamera = Camera.main;
			m_droppedSandbagLayer = LayerMask.NameToLayer("DroppedSandbag");
			nightVisionGogglesPrefab = Resources.Load<GameObject>("Prefabs/NightVisionGoggles");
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
			m_joints.Ropes.Clear();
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
				m_grid.SetPartPos(x, y, part);
				if (part.enclosedInto)
				{
					m_grid.SetPartPos(x, y, part.enclosedInto);
				}
				part.gameObject.tag = "Contraption";
				for (int i = 0; i < part.transform.childCount; i++)
				{
					part.transform.GetChild(i).gameObject.tag = "Contraption";
				}
				if (part.Id == PartIds.Pig)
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
				m_contraptionDataSet.AddPart(coordX, coordY, LegacyPartIds.ToInteger(part.Id), part.customPartIndex, part.m_gridRotation, part.m_flipped);
				part.contraption = this;
				part.EnsureRigidbody();
				if (part.m_jointConnectionType != BasePart.JointConnectionType.None)
				{
					BasePart rightNeighbour = m_grid.FindPartAt(coordX + 1, coordY);
					BasePart lowerNeighbour = m_grid.FindPartAt(coordX, coordY - 1);
					if (rightNeighbour != null)
					{
						rightNeighbour.contraption = this;
					}
					if (lowerNeighbour != null)
					{
						lowerNeighbour.contraption = this;
					}
					if (m_grid.CanConnectTo(part, rightNeighbour, BasePart.Direction.Right))
					{
						if (part.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.Right || part.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.LeftAndRight)
						{
							m_joints.AddCustomConnectionBetweenParts(part, rightNeighbour);
						}
						else if (rightNeighbour.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.Left || rightNeighbour.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.LeftAndRight)
						{
							m_joints.AddCustomConnectionBetweenParts(rightNeighbour, part);
						}
						else
						{
							m_joints.AddFixedJoint(part, rightNeighbour);
						}
					}
					if (m_grid.CanConnectTo(part, lowerNeighbour, BasePart.Direction.Down))
					{
						if (part.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.Down || part.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.UpAndDown)
						{
							m_joints.AddCustomConnectionBetweenParts(part, lowerNeighbour);
						}
						else if (lowerNeighbour.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.Up || lowerNeighbour.GetCustomJointConnectionDirection() == BasePart.JointConnectionDirection.UpAndDown)
						{
							m_joints.AddCustomConnectionBetweenParts(lowerNeighbour, part);
						}
						else
						{
							m_joints.AddFixedJoint(part, lowerNeighbour);
						}
					}
					if (part.Id == PartIds.Rope)
					{
						BasePart.JointConnectionDirection customJointConnectionDirection = part.GetCustomJointConnectionDirection();
						BasePart leftRopeAttachment;
						BasePart rightRopeAttachment;
						if (customJointConnectionDirection == BasePart.JointConnectionDirection.LeftAndRight)
						{
							leftRopeAttachment = m_grid.FindPartAt(coordX - 1, coordY);
							rightRopeAttachment = m_grid.FindPartAt(coordX + 1, coordY);
						}
						else
						{
							leftRopeAttachment = m_grid.FindPartAt(coordX, coordY + 1);
							rightRopeAttachment = m_grid.FindPartAt(coordX, coordY - 1);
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
						m_joints.Ropes.Add(part.GetComponent<Rope>());
					}
				}
				if (part.Id == PartIds.Spring)
				{
					BasePart.Direction direction = BasePart.ConvertDirection(part.GetCustomJointConnectionDirection());
					BasePart springNeighbour = m_grid.GetPartAt(part, direction);
					if (!springNeighbour || !m_grid.CanConnectTo(part, springNeighbour, direction))
					{
						part.GetComponent<Spring>().CreateSpringBody(direction);
					}
				}
				if (part.Id == PartIds.Pig && WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.DisablePigCollisions && part.m_enclosedInto != null)
				{
					part.gameObject.layer = LayerMask.NameToLayer("NonCollidingPart");
				}
				if (part.Id == PartIds.KingPig || part.Id == PartIds.GoldenPig)
				{
					const int wingColumnDistance = 2;
					const int wingColumnStride = 4;
					for (int rowOffset = 0; rowOffset <= 1; rowOffset++)
					{
						for (int wingColumnOffset = -wingColumnDistance; wingColumnOffset <= wingColumnDistance; wingColumnOffset += wingColumnStride)
						{
							BasePart wingNeighbour = m_grid.FindPartAt(coordX + wingColumnOffset, coordY + rowOffset);
							if (wingNeighbour && (wingNeighbour.Id == PartIds.Wings || wingNeighbour.Id == PartIds.MetalWing))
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
								BasePart neighbouringPart = m_grid.FindPartAt(coordX + columnOffset, coordY + rowOffset);
								if (neighbouringPart)
								{
									if (neighbouringPart.Id == PartIds.WoodenFrame || neighbouringPart.Id == PartIds.MetalFrame)
									{
										neighbouringPart.EnsureRigidbody();
										if (rowOffset == 0)
										{
											m_joints.AddFixedJoint(part, neighbouringPart);
										}
										else
										{
											Physics.IgnoreCollision(part.CachedCollider, neighbouringPart.CachedCollider);
										}
									}
									else if (neighbouringPart.Id == PartIds.Spring)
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
			m_joints.FindConnectedComponents(this);
			m_joints.FindComponentsConnectedByRope(this);
			CalculatePartPlacement();
			m_power.InitializeEngines(m_parts);
			m_power.CountActiveParts(this);
			if (m_currentGlue != Glue.Type.None)
			{
				m_joints.MakeUnbreakable();
			}
			for (int partIndex = 0; partIndex < m_parts.Count; partIndex++)
			{
				BasePart part = m_parts[partIndex];
				part.PostInitialize();
			}
			int[] balloonCountsByDirection;
			if (m_power.OneShotPartAmount.TryGetValue(PartIds.Balloon, out balloonCountsByDirection))
			{
				int balloonCount = balloonCountsByDirection[0];
				if (balloonCount > 0)
				{
					for (int partIndex = 0; partIndex < m_parts.Count; partIndex++)
					{
						BasePart balloonPart = m_parts[partIndex];
						if (balloonPart.Id == PartIds.Balloon)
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

		public void Update()
		{
			if (!m_running)
			{
				return;
			}
			if ((m_jointDetached & 1) != 0)
			{
				m_broken = true;
				for (int jointIndex = m_joints.Connections.Count - 1; jointIndex >= 0; jointIndex--)
				{
					ContraptionJoints.JointConnection connection = m_joints.Connections[jointIndex];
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
						m_joints.Connections.RemoveAt(jointIndex);
					}
				}
				// Not StartContraption's order: here the engines are initialized
				// before the rope search, so they read the rope components of the
				// previous search. Keep the two sequences apart.
				m_joints.FindConnectedComponents(this);
				m_power.InitializeEngines(m_parts);
				m_power.CountActiveParts(this);
				m_joints.FindComponentsConnectedByRope(this);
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

		public Contraption Clone()
		{
			GameObject clonedObject = Instantiate<GameObject>(base.gameObject);
			CopyActiveStates(base.gameObject, clonedObject);
			return clonedObject.GetComponent<Contraption>();
		}

		public BasePart m_cameraTarget;

		public BasePart m_pig;

		public int m_enginesAmount;

		public int m_jointDetached;

		// Also internal, so that the helpers' methods that read it after other
		// calls (ContraptionJoints.FindConnectedComponents, ContraptionPower's
		// part queries and switching, ContraptionGrid's moves and validation)
		// read it at every step, as these bodies did before they moved.
		protected internal List<BasePart> m_parts = new List<BasePart>();

		private readonly ContraptionGrid m_grid = new ContraptionGrid();

		protected Camera m_gameCamera;

		protected bool m_running;

		private readonly ContraptionJoints m_joints = new ContraptionJoints();

		// Also internal, so that ContraptionJoints.FindConnectedComponents can read it
		// where the body did before it moved.
		protected internal float m_enginePowerFactor = 1f;

		private ContraptionDataset m_contraptionDataSet;

		private float m_powerConsumption;

		private float m_stopTimer;

		private readonly ContraptionPower m_power = new ContraptionPower();

		private int m_droppedSandbagLayer;

		private bool m_broken;

		private List<PartPlacementInfo> m_partPlacements = new List<PartPlacementInfo>();

		private int m_staticPartCount;

		// Also internal, so that ContraptionGrid's neighbour refresh reads it
		// where these bodies did, after the neighbours' connection callbacks.
		[SerializeField]
		[HideInInspector]
		protected internal Glue.Type m_currentGlue;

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

		public class PartPlacementInfo
		{
			public PartPlacementInfo(ResourceId partId, BasePart.Direction direction, Vector3 averagePosition, int count)
			{
				this.partId = partId;
				this.direction = direction;
				this.averagePosition = averagePosition;
				this.count = count;
			}

			public ResourceId partId;

			public BasePart.Direction direction;

			public Vector3 averagePosition = Vector3.zero;

			public int count;
		}

		private class PartOrder : IComparer<PartPlacementInfo>
		{
			public int Compare(PartPlacementInfo obj1, PartPlacementInfo obj2)
			{
				if (InGameFlightMenu.CombinedTypeForGadgetButtonOrdering(obj1.partId) == PartIds.Balloon || InGameFlightMenu.CombinedTypeForGadgetButtonOrdering(obj2.partId) == PartIds.Balloon)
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
	}
}
