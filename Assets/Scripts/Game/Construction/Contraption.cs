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
					if (part.Id == PartIds.Rope)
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
				if (part.Id == PartIds.Spring)
				{
					BasePart.Direction direction = BasePart.ConvertDirection(part.GetCustomJointConnectionDirection());
					BasePart springNeighbour = GetPartAt(part, direction);
					if (!springNeighbour || !CanConnectTo(part, springNeighbour, direction))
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
							BasePart wingNeighbour = FindPartAt(coordX + wingColumnOffset, coordY + rowOffset);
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
								BasePart neighbouringPart = FindPartAt(coordX + columnOffset, coordY + rowOffset);
								if (neighbouringPart)
								{
									if (neighbouringPart.Id == PartIds.WoodenFrame || neighbouringPart.Id == PartIds.MetalFrame)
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
			if (m_oneShotPartAmount.TryGetValue(PartIds.Balloon, out balloonCountsByDirection))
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

		private Dictionary<ResourceId, int[]> m_oneShotPartAmount = new Dictionary<ResourceId, int[]>();

		private Dictionary<ResourceId, int[]> m_poweredPartAmount = new Dictionary<ResourceId, int[]>();

		private Dictionary<ResourceId, int[]> m_pushablePartAmount = new Dictionary<ResourceId, int[]>();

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

		private class ConnectionSearchState
		{
			public Queue<int> components = new Queue<int>();

			public HashSet<int> visited = new HashSet<int>();
		}
	}
}
