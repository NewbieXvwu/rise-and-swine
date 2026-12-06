using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class TimeBomb : BasePart
	{
		public override bool CanBeEnclosed()
		{
			return true;
		}

		public override bool ValidatePart()
		{
			return true;
		}

		public override void Awake()
		{
			base.Awake();
			m_visualization = transform.Find("Visualization").gameObject;
		}

		private void OnDestroy()
		{
			EventManager.Disconnect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		public override void Initialize()
		{
			contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), 1);
			EventManager.Connect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
			CheckRotations();
		}

		private void OnGameStateChanged(GameStateChanged data)
		{
			if (data.state == LevelManager.GameState.CakeRaceCompleted)
			{
				EventManager.Disconnect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
				Explode();
			}
		}

		public override void ChangeVisualConnections()
		{
		}

		protected override void OnTouch()
		{
			Explode();
		}

		public void Explode()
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
					if (tnt)
					{
						tnt.Explode();
					}
				}
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.tntExplosion, transform.position);
				WPFMonoBehaviour.effectManager.CreateParticles(smokeCloudPrefab, transform.position - Vector3.forward * 12f, true);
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
				EventManager.Disconnect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
				EventManager.Send<TimeBombExplodeEvent>(new TimeBombExplodeEvent());
			}
		}

		private int CountChildColliders(GameObject obj, int count)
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

		private GameObject FindParentWithRigidbody(GameObject obj)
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

		private void AddExplosionForce(GameObject target, float forceFactor)
		{
			Vector3 offset = target.transform.position - transform.position;
			float distance = Mathf.Max(offset.magnitude, 1f);
			float impulse = forceFactor * m_explosionImpulse / RiseAndSwine.Core.FloatMath.Pow(distance, 1.5f);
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

		private void Update()
		{
			Vector3 bombPosition = transform.position;
			LevelManager.CameraLimits currentCameraLimits = WPFMonoBehaviour.levelManager.CurrentCameraLimits;
			if (bombPosition.x > currentCameraLimits.topLeft.x + currentCameraLimits.size.x * 1.1f || bombPosition.x < currentCameraLimits.topLeft.x - currentCameraLimits.size.x * 0.1f)
			{
				EventManager.Send<TimeBomb.BombOutOfBounds>(new TimeBomb.BombOutOfBounds());
			}
		}

		private IEnumerator ShineLight()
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
				light.isEnabled = true;
				yield return new WaitForSeconds(light.turnOnCurve[light.turnOnCurve.length - 1].time);
				light.isEnabled = false;
			}
			else
			{
				Destroy(gameObject);
			}
			yield break;
		}

		public override void SetRotation(BasePart.GridRotation rotation)
		{
			m_gridRotation = rotation;
			m_visualization.transform.localRotation = Quaternion.AngleAxis(GetRotationAngle(rotation), Vector3.forward);
			CheckRotations();
		}

		private void FlipRotation(Transform target, bool flipX, bool flipY)
		{
			Vector3 scale = target.localScale;
			if (flipX)
			{
				scale.x = -Mathf.Abs(scale.x);
			}
			else
			{
				scale.x = Mathf.Abs(scale.x);
			}
			if (flipY)
			{
				scale.y = -Mathf.Abs(scale.y);
			}
			else
			{
				scale.y = Mathf.Abs(scale.y);
			}
			target.localScale = scale;
		}

		private void CheckRotations()
		{
			if (m_checkRotation && m_gridRotation == BasePart.GridRotation.Deg_90)
			{
				FlipRotation(m_visualization.transform, true, false);
			}
			else if (m_checkRotation)
			{
				FlipRotation(m_visualization.transform, false, false);
			}
		}

		[SerializeField]
		private float m_explosionImpulse;

		[SerializeField]
		private float m_explosionRadius;

		[SerializeField]
		private float m_triggerSpeed;

		[SerializeField]
		private GameObject smokeCloudPrefab;

		private GameObject m_visualization;

		[SerializeField]
		private bool m_checkRotation;

		private bool m_triggered;

		public class BombOutOfBounds : EventManager.Event
		{
		}
	}
}
