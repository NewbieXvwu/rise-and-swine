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
		public void FindComponentsConnectedByRope() => m_joints.FindComponentsConnectedByRope(m_pig);

		// collider1 is not used: which end of a cut rope counts is decided by
		// Contraption's own CachedCollider, as in the original (Goal's trigger
		// callback is the caller). It stays here, not in ContraptionJoints,
		// because passing the collider in would call GetComponent on every
		// call instead of only for a cut rope.
		public bool IsConnectedTo(BasePart part1, Collider collider1, BasePart part2)
		{
			if (!part1 || !part2)
			{
				return false;
			}
			if (part1.Id != PartIds.Rope)
			{
				return m_joints.IsConnectedTo(part1, part2);
			}
			Rope rope = part1.GetComponent<Rope>();
			if (rope.IsCut())
			{
				if (rope.IsLeftPart(CachedCollider))
				{
					if (rope.LeftPart)
					{
						return m_joints.IsConnectedTo(rope.LeftPart, part2);
					}
				}
				else if (rope.RightPart)
				{
					return m_joints.IsConnectedTo(rope.RightPart, part2);
				}
				return false;
			}
			if (rope.LeftPart)
			{
				return m_joints.IsConnectedTo(rope.LeftPart, part2);
			}
			return rope.RightPart && m_joints.IsConnectedTo(rope.RightPart, part2);
		}

		public bool IsConnectedTo(BasePart part1, BasePart part2) => m_joints.IsConnectedTo(part1, part2);

		public bool IsConnectedToPig(BasePart part, Collider collider = null) => m_joints.IsConnectedToPig(part, collider);

		public void FinishConnectedComponentSearch()
		{
			if ((m_jointDetached & 1) != 0)
			{
				m_joints.FindConnectedComponents(m_parts, m_enginePowerFactor);
				m_power.InitializeEngines(m_parts);
				m_power.CountActiveParts(m_parts);
				m_joints.FindComponentsConnectedByRope(m_pig);
			}
			m_jointDetached >>= 1;
		}

		public bool PartIsConnected(BasePart part) => m_joints.PartIsConnected(part);

		public float GetJointConnectionStrength(BasePart.JointConnectionStrength strength) => m_joints.GetJointConnectionStrength(strength);

		public void RefreshConnections()
		{
			foreach (BasePart part in m_parts)
			{
				part.OnChangeConnections();
			}
		}

		public void MakeUnbreakable() => m_joints.MakeUnbreakable();

		public List<Joint> FindPartFixedJoints(BasePart part) => m_joints.FindPartFixedJoints(part);

		public void DestroyAllJoints() => m_joints.DestroyAllJoints();

		public void AddJointToMap(BasePart endJointA, BasePart endJointB, Joint joint) => m_joints.AddJointToMap(endJointA, endJointB, joint);
	}
}
