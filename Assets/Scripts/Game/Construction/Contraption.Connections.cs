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
		private void AddCustomConnectionBetweenParts(BasePart part1, BasePart part2)
		{
			part2.EnsureRigidbody();
			Joint joint = part1.CustomConnectToPart(part2);
			AddJointToMap(part1, part2, joint);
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
			if (part1.Id != PartIds.Rope)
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

		public void RefreshConnections()
		{
			foreach (BasePart part in m_parts)
			{
				part.OnChangeConnections();
			}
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
	}
}
