using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	// The joints between a contraption's parts, its ropes, and the connected
	// components the joints make. Contraption owns one, made by its field
	// initializer, so the prototype and every Clone() have their own: Clone()
	// is Instantiate, which copies serialized fields only, and these tables
	// were never serialized, so a clone starts with them empty as before.
	//
	// Who fills what, and when:
	// - The joint table: StartContraption, through AddFixedJoint and
	//   AddCustomConnectionBetweenParts, and parts through AddJointToMap
	//   (Frame, Balloon). Contraption.Update removes broken joints, in
	//   reverse; DestroyAllJoints empties it.
	// - The ropes: StartContraption clears the list and adds every rope it
	//   creates.
	// - The connected components: FindConnectedComponents replaces the list,
	//   at start and after a joint breaks (Contraption.Update and
	//   FinishConnectedComponentSearch, in their own orders, which must stay
	//   apart); SetGroundTouchTime writes one row.
	// - The components a rope path joins to the pig: FindComponentsConnectedByRope,
	//   at the same moments.
	//
	// It holds no reference to Contraption or to any of its fields. The two
	// searches that read the parts, the pig or the engine power factor after
	// other calls (FindConnectedComponents, FindComponentsConnectedByRope) are
	// given the contraption and read them where Contraption's own bodies did:
	// the IL proof only accepts a value passed in when nothing can run before
	// the read. The method bodies are the ones Contraption had, statement for
	// statement.
	internal sealed class ContraptionJoints
	{
		private List<JointConnection> m_jointMap = new List<JointConnection>();

		private List<Rope> m_ropes = new List<Rope>();

		private List<ConnectedComponent> m_connectedComponents = new List<ConnectedComponent>();

		private List<int> m_componentsConnectedByRope = new List<int>();

		private ConnectionSearchState m_connectionSearchState = new ConnectionSearchState();

		internal List<JointConnection> Connections => m_jointMap;

		internal List<Rope> Ropes => m_ropes;

		internal List<int> ComponentsConnectedByRope => m_componentsConnectedByRope;

		internal void AddCustomConnectionBetweenParts(BasePart part1, BasePart part2)
		{
			part2.EnsureRigidbody();
			Joint joint = part1.CustomConnectToPart(part2);
			AddJointToMap(part1, part2, joint);
		}

		internal void FindComponentsConnectedByRope(Contraption owner)
		{
			m_componentsConnectedByRope.Clear();
			if (m_ropes.Count == 0 && !owner.m_pig)
			{
				return;
			}
			Queue<int> components = m_connectionSearchState.components;
			HashSet<int> visited = m_connectionSearchState.visited;
			components.Clear();
			visited.Clear();
			components.Enqueue(owner.m_pig.ConnectedComponent);
			while (components.Count > 0)
			{
				int componentIndex = components.Dequeue();
				m_componentsConnectedByRope.Add(componentIndex);
				visited.Add(componentIndex);
				FindRopeConnections(componentIndex, ref components, visited);
			}
		}

		internal bool IsConnectedTo(BasePart part1, BasePart part2)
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

		internal bool IsConnectedToPig(BasePart part, Collider collider = null)
		{
			if (!part)
			{
				return false;
			}
			if (part.Id != PartIds.Rope)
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

		// The engine power is summed in the same loop that numbers the
		// components, part by part in the parts' order, so the float additions
		// keep their order; splitting it into a joint pass and a power pass
		// would be a rewrite, not a move.
		internal void FindConnectedComponents(Contraption owner)
		{
			int count = owner.m_parts.Count;
			DisjointSet disjointSet = new DisjointSet(count);
			Dictionary<BasePart, int> partIndices = new Dictionary<BasePart, int>(count);
			for (int i = 0; i < count; i++)
			{
				partIndices[owner.m_parts[i]] = i;
			}
			foreach (JointConnection jointConnection in m_jointMap)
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
			m_connectedComponents = new List<ConnectedComponent>();
			for (int partIndex = 0; partIndex < count; partIndex++)
			{
				int rootIndex = disjointSet.FindSet(partIndex);
				int componentIndex = componentIndexByRoot[rootIndex];
				BasePart part = owner.m_parts[partIndex];
				ConnectedComponent connectedComponent = (componentIndex == -1) ? new ConnectedComponent
				{
					motorWheels = new List<MotorWheel>()
				} : m_connectedComponents[componentIndex];
				connectedComponent.partCount++;
				connectedComponent.powerConsumption += part.m_powerConsumption;
				connectedComponent.enginePower += part.m_enginePower * owner.m_enginePowerFactor;
				if (part.m_enginePower > 0f && part.Id != PartIds.Pig)
				{
					connectedComponent.hasEngine = true;
				}
				if (part.Id == PartIds.Gearbox)
				{
					connectedComponent.hasGearbox = true;
					connectedComponent.gearbox = (part as Gearbox);
				}
				if (part.Id == PartIds.MotorWheel)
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

		internal bool PartIsConnected(BasePart part)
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

		internal float GetJointConnectionStrength(BasePart.JointConnectionStrength strength)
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

		internal void AddFixedJoint(BasePart part, BasePart other)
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

		internal void MakeUnbreakable()
		{
			foreach (JointConnection connection in m_jointMap)
			{
				if (connection.joint != null)
				{
					connection.joint.breakForce = float.PositiveInfinity;
				}
			}
		}

		internal List<Joint> FindPartFixedJoints(BasePart part)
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

		internal void DestroyAllJoints()
		{
			foreach (JointConnection connection in m_jointMap)
			{
				if (connection.joint != null)
				{
					Object.Destroy(connection.joint);
				}
			}
			m_jointMap.Clear();
		}

		internal void AddJointToMap(BasePart endJointA, BasePart endJointB, Joint joint)
		{
			JointConnection connection;
			connection.partA = endJointA;
			connection.partB = endJointB;
			connection.joint = joint;
			m_jointMap.Add(connection);
		}

		// No bounds check, as the original: a part outside every component
		// throws.
		internal bool ConnectedToGearbox(BasePart part)
		{
			int componentIndex = part.ConnectedComponent;
			return m_connectedComponents[componentIndex].hasGearbox;
		}

		internal Gearbox GetGearbox(BasePart part)
		{
			int componentIndex = part.ConnectedComponent;
			return m_connectedComponents[componentIndex].gearbox;
		}

		internal bool HasComponentEngine(int componentIndex)
		{
			return componentIndex >= 0 && componentIndex < m_connectedComponents.Count && m_connectedComponents[componentIndex].hasEngine;
		}

		internal int ComponentPartCount(int componentIndex)
		{
			if (componentIndex >= 0 && componentIndex < m_connectedComponents.Count)
			{
				return m_connectedComponents[componentIndex].partCount;
			}
			return 0;
		}

		internal void SetGroundTouchTime(BasePart part)
		{
			int componentIndex = part.ConnectedComponent;
			if (componentIndex >= 0 && componentIndex < m_connectedComponents.Count)
			{
				ConnectedComponent component = m_connectedComponents[componentIndex];
				component.groundTouchTime = Time.time;
				m_connectedComponents[componentIndex] = component;
			}
		}

		internal float GetGroundTouchTime(int componentIndex)
		{
			if (componentIndex >= 0 && componentIndex < m_connectedComponents.Count)
			{
				return m_connectedComponents[componentIndex].groundTouchTime;
			}
			return 0f;
		}

		internal float GetEnginePowerFactor(BasePart part)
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

		internal struct JointConnection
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

		private class ConnectionSearchState
		{
			public Queue<int> components = new Queue<int>();

			public HashSet<int> visited = new HashSet<int>();
		}
	}
}
