using System;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>The hook at the end of a grappling hook's rope: it sticks to what it hits, with a fixed joint on a rigidbody (Dynamic) or held in place on static ground (Static).</summary>
	public class Hook : MonoBehaviour
	{
		// The hook only checks for a surface when it moves at least this far in a step.
		private const float MinTravelDistance = 0.1f;

		// Position Z and rotation X and Y frozen: the hook moves in the level's plane.
		private const RigidbodyConstraints PlanarConstraints = (RigidbodyConstraints)56;

		public bool activeInHierarchy
		{
			get
			{
				return activeInHierarchy;
			}
		}

		public void Awake()
		{
			m_rigidbody = GetComponent<Rigidbody>();
			attachType = Hook.AttachType.None;
		}

		private void FixedUpdate()
		{
			float travelDistance = m_rigidbody.linearVelocity.magnitude * Time.fixedDeltaTime;
			if (travelDistance > MinTravelDistance)
			{
				Ray ray = new Ray(transform.position, transform.right);
				LayerMask layerMask = 1 << LayerMask.NameToLayer("Light");
				RaycastHit raycastHit;
				if (GamePhysics.Raycast(ray, out raycastHit, travelDistance, ~layerMask.value) && (raycastHit.collider.tag == "Dynamic" || raycastHit.collider.tag == "Contraption"))
				{
					transform.parent = null;
					attachType = Hook.AttachType.Dynamic;
					m_rigidbody.linearVelocity = Vector3.zero;
					m_rigidbody.angularVelocity = Vector3.zero;
					transform.position = raycastHit.point;
					if (raycastHit.rigidbody != null)
					{
						AttachToRigidbody(raycastHit.rigidbody);
					}
				}
			}
		}

		private void AttachToRigidbody(Rigidbody rb)
		{
			if (m_dynamicJoint != null)
			{
				Destroy(m_dynamicJoint);
			}
			m_dynamicJoint = rb.gameObject.AddJoint<FixedJoint>();
			m_dynamicJoint.connectedBody = m_rigidbody;
			m_dynamicJoint.breakForce = GetJointConnectionStrength(m_dynamicAttachJointStrength);
			m_dynamicJoint.enablePreprocessing = false;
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

		public void OnCollisionEnter(Collision coll)
		{
			if (coll.collider.tag == "Collectable" || coll.collider.tag == "DynamicCollectable")
			{
				return;
			}
			if (coll != null && attachType == Hook.AttachType.None && m_stickingAllowed)
			{
				transform.parent = null;
				if (coll.rigidbody != null)
				{
					AttachToRigidbody(coll.rigidbody);
					attachType = Hook.AttachType.Dynamic;
				}
				else
				{
					m_rigidbody.constraints = RigidbodyConstraints.FreezeAll;
					attachType = Hook.AttachType.Static;
				}
				m_rigidbody.linearVelocity = Vector3.zero;
				m_rigidbody.angularVelocity = Vector3.zero;
				if (coll.contactCount > 0)
				{
					transform.position = coll.GetContact(0).point;
				}
			}
			if (coll.transform.tag == "Goal")
			{
				Physics.IgnoreCollision(coll.collider, GetComponent<Collider>());
			}
		}

		public void OnEnable()
		{
			attachType = Hook.AttachType.None;
			allowSticking(true);
			if (transform.parent != null)
			{
				transform.position = transform.parent.position;
			}
		}

		public Hook.AttachType GetAttachType()
		{
			return attachType;
		}

		public void SetActive(bool active)
		{
			gameObject.SetActive(active);
		}

		public void Reset()
		{
			m_rigidbody.constraints = PlanarConstraints;
			if (m_dynamicJoint != null)
			{
				Destroy(m_dynamicJoint);
			}
			allowSticking(false);
			attachType = Hook.AttachType.None;
		}

		public void allowSticking(bool allow)
		{
			m_stickingAllowed = allow;
			GetComponent<Collider>().isTrigger = !allow;
		}

		private Vector3 m_lockedPosition;

		private Quaternion m_lockedRotation;

		private bool m_stickingAllowed = true;

		private Rigidbody m_rigidbody;

		private FixedJoint m_dynamicJoint;

		private Hook.AttachType attachType;

		[SerializeField]
		private BasePart.JointConnectionStrength m_dynamicAttachJointStrength;

		/// <summary>What the hook is stuck to.</summary>
		public enum AttachType
		{
			None,
			Static,
			Dynamic
		}
	}
}
