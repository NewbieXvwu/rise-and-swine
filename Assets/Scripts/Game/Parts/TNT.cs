using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class TNT : BasePart, ICreationOrdered
	{
		// Taken at component construction so LightManager can reproduce Unity
		// 2017.4's newest-first FindObjectsOfType order for TNT owners.
		[NonSerialized]
		private CreationKey m_creationKey = CreationKey.Take();

		CreationKey ICreationOrdered.CreationKey => m_creationKey;

		void ICreationOrdered.SetLoaderRecord(int record)
		{
			m_creationKey = m_creationKey.WithRecord(record);
		}

		public override bool CanBeEnclosed()
		{
			return true;
		}

		public override void Awake()
		{
			base.Awake();
			Transform leftAttachment = base.transform.Find("LeftAttachment");
			Transform rightAttachment = base.transform.Find("RightAttachment");
			Transform topAttachment = base.transform.Find("TopAttachment");
			Transform bottomAttachment = base.transform.Find("BottomAttachment");
			if (leftAttachment)
			{
				m_leftAttachment = leftAttachment.gameObject;
				m_leftAttachment.SetActive(false);
			}
			if (rightAttachment)
			{
				m_rightAttachment = rightAttachment.gameObject;
				m_rightAttachment.SetActive(false);
			}
			if (topAttachment)
			{
				m_topAttachment = topAttachment.gameObject;
				m_topAttachment.SetActive(false);
			}
			if (bottomAttachment)
			{
				m_bottomAttachment = bottomAttachment.gameObject;
				m_bottomAttachment.SetActive(false);
			}
		}

		public override void Initialize()
		{
			contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), 1);
		}

		public override void OnCollisionEnter(Collision c)
		{
			base.OnCollisionEnter(c);
			float impactSpeed = c.relativeVelocity.magnitude;
			if (impactSpeed > m_triggerSpeed)
			{
				Explode();
			}
		}

		public override void ChangeVisualConnections()
		{
			bool canConnectUp = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Up, m_gridRotation));
			bool canConnectDown = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Down, m_gridRotation));
			bool canConnectLeft = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Left, m_gridRotation));
			bool canConnectRight = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Right, m_gridRotation));
			if (m_leftAttachment)
			{
				m_leftAttachment.SetActive(canConnectLeft);
			}
			if (m_rightAttachment)
			{
				m_rightAttachment.SetActive(canConnectRight);
			}
			if (m_topAttachment)
			{
				m_topAttachment.SetActive(canConnectUp);
			}
			if (m_bottomAttachment)
			{
				m_bottomAttachment.SetActive(canConnectDown);
			}
		}

		private void OnDrawGizmos()
		{
			Gizmos.color = Color.yellow;
			Gizmos.DrawWireSphere(transform.position, m_explosionRadius);
		}

		protected override void OnTouch()
		{
			Explode();
		}

		public virtual void Explode()
		{
			if (!m_triggered)
			{
				m_triggered = true;
				contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), -1);
				Collider[] overlaps = GamePhysics.OverlapSphere(transform.position, m_explosionRadius);
				foreach (Collider hitCollider in overlaps)
				{
					GameObject hitObject = FindParentWithRigidbody(hitCollider.gameObject);
					if (hitObject != null)
					{
						int childColliderCount = CountChildColliders(hitObject, 0);
						AddExplosionForce(hitObject, 1f / (float)childColliderCount);
					}
					TNT tnt = hitCollider.GetComponent<TNT>();
					if (tnt && !(tnt is AlienTNT))
					{
						tnt.Explode();
					}
				}
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.tntExplosion, transform.position);
				WPFMonoBehaviour.effectManager.CreateParticles(smokeCloud, transform.position - Vector3.forward * 5f, true);
				if (extraEffect)
				{
					WPFMonoBehaviour.effectManager.CreateParticles(extraEffect, transform.position - Vector3.forward * 4f, true);
				}
				contraption.RemovePart(this);
				List<Joint> fixedJoints = contraption.FindPartFixedJoints(this);
				if (fixedJoints.Count > 0)
				{
					for (int jointIndex = 0; jointIndex < fixedJoints.Count; jointIndex++)
					{
						bool attachedToThis = fixedJoints[jointIndex].gameObject == this || fixedJoints[jointIndex].connectedBody == this;
						bool unbreakable = float.IsInfinity(fixedJoints[jointIndex].breakForce);
						if (!unbreakable || attachedToThis)
						{
							Destroy(fixedJoints[jointIndex]);
						}
					}
					HandleJointBreak(float.MaxValue, true);
				}
				StartCoroutine(ShineLight());
			}
		}

		protected int CountChildColliders(GameObject obj, int count)
		{
			if (obj.GetComponent<Collider>())
			{
				count++;
			}
			for (int childIndex = 0; childIndex < obj.transform.childCount; childIndex++)
			{
				count = CountChildColliders(obj.transform.GetChild(childIndex).gameObject, count);
			}
			return count;
		}

		protected GameObject FindParentWithRigidbody(GameObject obj)
		{
			if (obj.GetComponent<Rigidbody>())
			{
				return obj;
			}
			if (obj.transform.parent)
			{
				return FindParentWithRigidbody(obj.transform.parent.gameObject);
			}
			return null;
		}

		protected void AddExplosionForce(GameObject target, float forceFactor)
		{
			Vector3 offset = target.transform.position - transform.position;
			float distance = Mathf.Max(offset.magnitude, 1f);
			float impulse = forceFactor * m_explosionImpulse / FloatMath.Pow(distance, 1.5f);
			Rigidbody targetBody = target.GetComponent<Rigidbody>();
			if (targetBody.mass < 0.1f)
			{
				impulse *= targetBody.mass;
			}
			else if (targetBody.mass < 0.4f)
			{
				impulse *= targetBody.mass / 0.4f;
			}
			Pig pig = target.GetComponent<Pig>();
			if (pig)
			{
				pig.PrepareForTnt(transform.position, impulse);
				impulse *= 1.15f;
			}
			targetBody.AddForce(impulse * offset.normalized, ForceMode.Impulse);
		}

		protected virtual IEnumerator ShineLight()
		{
			PointLightSource light = GetComponentInChildren<PointLightSource>();
			if (light)
			{
				MeshRenderer meshRenderer = transform.GetComponentInChildren<MeshRenderer>();
				if (meshRenderer)
				{
					meshRenderer.enabled = false;
				}
				PointLightSource lightSource = light;
				lightSource.onLightTurnOff += new Action(delegate ()
				{
					Destroy(gameObject);
				});
				light.IsEnabled = true;
				yield return new WaitForSeconds(light.m_turnOnCurve[light.m_turnOnCurve.length - 1].time);
				light.IsEnabled = false;
			}
			else
			{
				Destroy(gameObject);
			}
			yield break;
		}

		public float m_explosionImpulse;

		public float m_explosionRadius;

		public float m_triggerSpeed;

		[SerializeField]
		protected GameObject extraEffect;

		protected bool m_triggered;

		private GameObject m_leftAttachment;

		private GameObject m_rightAttachment;

		private GameObject m_topAttachment;

		private GameObject m_bottomAttachment;

		public GameObject smokeCloud;
	}
}
