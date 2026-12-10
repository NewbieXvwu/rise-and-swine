using System;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>A wooden or metal frame: the chassis that other parts are attached to or put inside.</summary>
	public class Frame : BasePart
	{
		public override bool CanEncloseParts()
		{
			return true;
		}

		public override bool IsPartOfChassis()
		{
			return true;
		}

		public override void Initialize()
		{
			if (m_enclosedPart)
			{
				FixedJoint fixedJoint = m_enclosedPart.gameObject.AddJoint<FixedJoint>();
				fixedJoint.connectedBody = CachedRigidbody;
				float breakForce = contraption.GetJointConnectionStrength(GetJointConnectionStrength()) + contraption.GetJointConnectionStrength(m_enclosedPart.GetJointConnectionStrength());
				fixedJoint.breakForce = breakForce;
				fixedJoint.enablePreprocessing = false;
				contraption.AddJointToMap(this, m_enclosedPart, fixedJoint);
				IgnoreCollisionRecursive(CachedCollider, m_enclosedPart.gameObject);
			}
		}

		private void IgnoreCollisionRecursive(Collider collider, GameObject part)
		{
			if (part.activeInHierarchy && part.GetComponent<Collider>())
			{
				Physics.IgnoreCollision(collider, part.GetComponent<Collider>());
			}
			for (int childIndex = 0; childIndex < part.transform.childCount; childIndex++)
			{
				IgnoreCollisionRecursive(collider, part.transform.GetChild(childIndex).gameObject);
			}
		}

		public override void OnBreak()
		{
		}

		public Frame.FrameMaterial m_material;

		public Texture2D[] m_brokenTextures;

		/// <summary>What a frame is made of. Prefabs store the number: do not reorder.</summary>
		public enum FrameMaterial
		{
			Wood,
			Metal
		}
	}
}
