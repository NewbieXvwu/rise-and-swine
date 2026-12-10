using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>A balloon part, single or in a bunch of two or three, that lifts what it is attached to until it pops.</summary>
	public class Balloon : BasePart
	{
		// Defaults of the serialized tuning; the prefab's values take precedence.
		private const float DefaultForce = 10f;

		private const float DefaultMaximumSpeed = 10f;

		public override void Awake()
		{
			base.Awake();
			enabled = false;
			if (m_actualVisualizationNode && m_gridVisualizationNode)
			{
				SetRenderersInChildren(m_actualVisualizationNode, false);
				SetRenderersInChildren(m_gridVisualizationNode, true);
			}
		}

		private void SetRenderersInChildren(GameObject target, bool enable)
		{
			if (target == null)
			{
				return;
			}
			Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
			if (renderers == null || renderers.Length == 0)
			{
				return;
			}
			for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
			{
				renderers[rendererIndex].enabled = enable;
			}
		}

		public override bool IsIntegralPart()
		{
			return false;
		}

		public override void PrePlaced()
		{
		}

		public override void Initialize()
		{
			if (m_actualVisualizationNode && m_gridVisualizationNode)
			{
				SetRenderersInChildren(m_gridVisualizationNode, false);
				SetRenderersInChildren(m_actualVisualizationNode, true);
			}
			const int attachmentSearchRowLimit = 6;
			int rowOffset = 1;
			while (rowOffset < attachmentSearchRowLimit && !m_connectedPart)
			{
				m_connectedPart = contraption.FindPartAt(m_coordX, m_coordY - rowOffset);
				if (m_connectedPart && !m_connectedPart.IsPartOfChassis() && m_connectedPart.Id != PartIds.Pig && m_connectedPart.Id != PartIds.Kicker)
				{
					m_connectedPart = null;
				}
				rowOffset++;
			}
			// Balloons2 and Balloons3 become Balloon here, before they are counted
			// and before the copies below are made from this part, so the copies
			// start as Balloon too (resource IDs note, invariant 2).
			Id = PartIds.Balloon;
			contraption.ChangeOneShotPartAmount(BasePart.BaseType(Id), EffectDirection(), 1);
			if (m_numberOfBalloons > 1)
			{
				GameObject duplicate = Instantiate<GameObject>(base.gameObject);
				duplicate.transform.position = transform.position;
				Balloon duplicateBalloon = duplicate.GetComponent<Balloon>();
				duplicateBalloon.m_numberOfBalloons = m_numberOfBalloons - 1;
				contraption.AddRuntimePart(duplicateBalloon);
				duplicate.transform.parent = contraption.transform;
			}
			if (!gameObject.GetComponent<SphereCollider>())
			{
				SphereCollider sphereCollider = gameObject.AddComponent<SphereCollider>();
				const float balloonColliderRadius = 0.5f;
				sphereCollider.radius = balloonColliderRadius;
			}
			if (!CachedRigidbody)
			{
				gameObject.AddComponent<Rigidbody>();
			}
			const float balloonMass = 0.1f;
			const float balloonLinearDamping = 2f;
			const float balloonAngularDamping = 0.5f;
			const RigidbodyConstraints balloonConstraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
			CachedRigidbody.mass = balloonMass;
			CachedRigidbody.linearDamping = balloonLinearDamping;
			CachedRigidbody.angularDamping = balloonAngularDamping;
			CachedRigidbody.constraints = balloonConstraints;
			if (m_connectedPart)
			{
				m_connectedPart.EnsureRigidbody();
				Vector3 originalPosition = base.transform.position;
				const float tetherLengthReduction = 0.5f;
				float connectionDistance = Vector3.Distance(m_connectedPart.transform.position, originalPosition) - tetherLengthReduction;
				float extraDistance = 0f;
				Vector3 offset;
				if (m_connectedPart.Id == PartIds.Pig)
				{
					offset = Vector3.zero;
					const float extraPigTetherLength = 0.3f;
					extraDistance = extraPigTetherLength;
				}
				else
				{
					const float attachmentHeightAbovePart = 0.5f;
					offset = Vector3.up * attachmentHeightAbovePart;
				}
				base.transform.position = m_connectedPart.transform.position + offset;
				m_springJoint = gameObject.AddJoint<SpringJoint>();
				m_springJoint.connectedBody = m_connectedPart.CachedRigidbody;
				contraption.AddJointToMap(this, m_connectedPart, m_springJoint);
				const float minTetherLengthScale = 0.8f;
				const float maxTetherLengthScale = 1.2f;
				const float tetherAnchorHeight = -0.5f;
				const float tetherStiffness = 100f;
				const float tetherDamping = 10f;
				float maxDistance = contraption.GameplayRandom.Range(minTetherLengthScale, maxTetherLengthScale) * connectionDistance + extraDistance;
				m_springJoint.minDistance = 0f;
				m_springJoint.maxDistance = maxDistance;
				m_springJoint.anchor = Vector3.up * tetherAnchorHeight;
				m_springJoint.spring = tetherStiffness;
				m_springJoint.damper = tetherDamping;
				m_springJoint.enablePreprocessing = false;
				m_balancer = m_connectedPart.gameObject.GetComponent<BalloonBalancer>();
				if (!m_balancer)
				{
					m_balancer = m_connectedPart.gameObject.AddComponent<BalloonBalancer>();
				}
				m_balancer.AddBalloon();
				Transform ropeAnchor = base.transform;
				if (m_actualVisualizationNode)
				{
					ropeAnchor = m_actualVisualizationNode.transform;
				}
				m_rope = ropeAnchor.gameObject.AddComponent<RopeVisualization>();
				m_attachmentLocalPosition = m_connectedPart.transform.InverseTransformPoint(base.transform.position);
				m_springJoint.autoConfigureConnectedAnchor = false;
				m_springJoint.connectedAnchor = m_attachmentLocalPosition;
				m_rope.m_stringMaterial = m_stringMaterial;
				const float ropeVisualDepthOffset = 1.1f;
				m_rope.m_pos1Anchor = Vector3.up * tetherAnchorHeight + ropeVisualDepthOffset * Vector3.forward;
				m_rope.m_pos2Transform = m_connectedPart.transform;
				m_rope.m_pos2Anchor = m_attachmentLocalPosition + ropeVisualDepthOffset * Vector3.forward;
				const float initialHorizontalJitter = 0.5f;
				base.transform.position = originalPosition + contraption.GameplayRandom.Range(-1f, 1f) * Vector3.forward + contraption.GameplayRandom.Range(-1f, 1f) * Vector3.right * initialHorizontalJitter;
			}
		}

		public void ConfigureExtraBalanceJoint(float powerFactor)
		{
			if (m_balancer)
			{
				m_balancer.Configure(powerFactor);
			}
		}

		private float LimitForceForSpeed(float forceMagnitude, Vector3 forceDir)
		{
			Vector3 velocity = CachedRigidbody.linearVelocity;
			float forwardSpeed = Vector3.Dot(velocity.normalized, forceDir);
			if (forwardSpeed > 0f)
			{
				Vector3 forwardVelocity = velocity * forwardSpeed;
				if (forwardVelocity.magnitude > m_maximumSpeed)
				{
					return forceMagnitude / (1f + forwardVelocity.magnitude - m_maximumSpeed);
				}
			}
			return forceMagnitude;
		}

		public void FixedUpdate()
		{
			float force = LimitForceForSpeed(m_force, m_direction);
			CachedRigidbody.AddForce(force * m_direction, ForceMode.Force);
			if (m_springJoint && !m_springJoint.connectedBody)
			{
				Destroy(m_rope.GetComponent<LineRenderer>());
				Destroy(m_rope);
				Destroy(m_springJoint);
				contraption.ChangeOneShotPartAmount(BasePart.BaseType(Id), EffectDirection(), -1);
			}
		}

		protected override void OnTouch()
		{
			Pop();
		}

		public override void OnCollisionEnter(Collision coll)
		{
			for (int contactIndex = 0; contactIndex < coll.contactCount; contactIndex++)
			{
				ContactPoint contactPoint = coll.GetContact(contactIndex);
				if (contactPoint.otherCollider.gameObject.layer == BasePart.m_groundLayer || contactPoint.otherCollider.gameObject.layer == BasePart.m_iceGroundLayer || contactPoint.otherCollider.CompareTag("Sharp"))
				{
					Pop();
					break;
				}
			}
		}

		public void Pop()
		{
			if (!m_popped)
			{
				m_popped = true;
				AudioSource effectSource;
				if (m_ghostBalloon)
				{
					effectSource = WPFMonoBehaviour.gameData.commonAudioCollection.ghostBalloonPop[UnityEngine.Random.Range(0, WPFMonoBehaviour.gameData.commonAudioCollection.ghostBalloonPop.Length)];
				}
				else
				{
					effectSource = WPFMonoBehaviour.gameData.commonAudioCollection.balloonPop;
				}
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(effectSource, transform.position);
				WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_ballonParticles, transform.position, false);
				contraption.ChangeOneShotPartAmount(BasePart.BaseType(Id), EffectDirection(), -1);
				if (m_balancer)
				{
					m_balancer.RemoveBalloon();
				}
				contraption.RemovePart(this);
				Destroy(gameObject);
			}
		}

		public override void EnsureRigidbody()
		{
			if (CachedRigidbody == null)
			{
				CachedRigidbody = gameObject.AddComponent<Rigidbody>();
			}
			CachedRigidbody.interpolation = GraphicsOptions.ContraptionInterpolation;
		}

		public float m_force = DefaultForce;

		public float m_maximumSpeed = DefaultMaximumSpeed;

		public bool m_inWorldCoordinates = true;

		public Vector3 m_direction = Vector3.up;

		public int m_numberOfBalloons = 1;

		public bool m_popped;

		public bool m_ghostBalloon;

		public GameObject m_actualVisualizationNode;

		public GameObject m_gridVisualizationNode;

		public Material m_stringMaterial;

		protected BasePart m_connectedPart;

		protected Vector3 m_attachmentLocalPosition;

		protected BalloonBalancer m_balancer;

		protected SpringJoint m_springJoint;

		protected RopeVisualization m_rope;
	}
}
