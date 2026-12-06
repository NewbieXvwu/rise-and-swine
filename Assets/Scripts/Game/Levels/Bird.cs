using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class Bird : WPFMonoBehaviour
	{
		public BirdType GetBirdType()
		{
			return m_birdType;
		}

		public bool IsSleeping()
		{
			return m_state == Bird.State.Sleeping;
		}

		public float ColliderRadius
		{
			get
			{
				return m_colliderRadius;
			}
		}

		public bool IsDisturbed()
		{
			return m_state != Bird.State.KnockedOut && (m_state != Bird.State.Sleeping || m_disturbance >= 1f);
		}

		public float WakeUpProgress()
		{
			return RiseAndSwine.Core.FloatMath.Pow(m_disturbance / 2.5f, 0.75f);
		}

		public bool IsAwake()
		{
			return m_state != Bird.State.Sleeping && m_state != Bird.State.KnockedOut;
		}

		public bool IsCollided()
		{
			return m_isCollided;
		}

		public bool IsAttacking()
		{
			return m_state == Bird.State.JumpToSlingshot || m_state == Bird.State.Aim || m_state == Bird.State.Shoot || m_state == Bird.State.Fly;
		}

		public void IgnoreCollisions(Collider targetCollider)
		{
			Physics.IgnoreCollision(CachedCollider, targetCollider);
			m_ignoredCollisions.Add(targetCollider);
		}

		private void OnCollisionEnter(Collision col)
		{
			bool flag = false;
			for (int i = 0; i < col.contactCount; i++)
			{
				ContactPoint contactPoint = col.GetContact(i);
				if (contactPoint.otherCollider.tag == "Contraption")
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				m_contraptionHit = true;
			}
		}

		private void Start()
		{
			if (m_state != Bird.State.Sleeping)
			{
				return;
			}
			m_animation = GetComponent<AnimationHandler>();
			m_animation.Play("Sleep");
			GameObject[] array = GameObject.FindGameObjectsWithTag("Slingshot");
			m_slingshot = null;
			float num = float.MaxValue;
			foreach (GameObject gameObject in array)
			{
				float num2 = Vector3.Distance(gameObject.transform.position, transform.position);
				if (num2 < num)
				{
					num = num2;
					m_slingshot = gameObject.GetComponent<Slingshot>();
				}
			}
			if (m_slingshot)
			{
				m_slingshotRestPosition = m_slingshot.transform.position;
				m_slingshotRestPosition.y = m_slingshotRestPosition.y + 2.25f;
				m_distanceToSlingShot = num;
			}
			m_springConstant = m_relativeSlingForce * m_springConstant * CachedRigidbody.mass / 4f;
			CachedRigidbody.isKinematic = true;
			Vector3 position = transform.position;
			position.z = -0.2f;
			transform.position = position;
			m_faceRotation = transform.Find("Visualization").Find("Face").GetComponent<FaceRotation>();
			SphereCollider sphereCollider = CachedCollider as SphereCollider;
			if (sphereCollider)
			{
				m_colliderRadius = sphereCollider.radius;
			}
			m_alarm = transform.Find("Visualization/Alarm").gameObject;
			SetAlarmOn(false);
		}

		public void StartAfterSplit(Bird from)
		{
			SetState(Bird.State.Fly);
			CachedRigidbody.isKinematic = false;
			m_animation = GetComponent<AnimationHandler>();
			m_animation.Play("Normal");
			m_splitDone = true;
			m_colliderRadius = from.ColliderRadius;
		}

		public void SetAlarmOn(bool on)
		{
			if (m_alarm == null)
			{
				m_alarm = transform.Find("Visualization/Alarm").gameObject;
			}
			m_alarm.SetActive(on);
			if (on)
			{
				m_alarmTimer = 0.5f;
			}
			else
			{
				m_alarmTimer = 0f;
			}
		}

		private void SetState(State state)
		{
			m_state = state;
			m_timer = 0f;
			State state2 = m_state;
			if (state2 != Bird.State.JumpToSlingshot)
			{
				if (state2 != Bird.State.Aim)
				{
					if (state2 == Bird.State.Fly)
					{
						m_speed = CachedRigidbody.linearVelocity.magnitude;
					}
				}
				else
				{
					m_previousTargetVelocity = m_target.CachedRigidbody.linearVelocity;
				}
			}
			else
			{
				JumpToSlingshotStart();
			}
		}

		private void FixedUpdate()
		{
			if (!WPFMonoBehaviour.levelManager || !WPFMonoBehaviour.levelManager.ContraptionRunning)
			{
				return;
			}
			if (!m_target)
			{
				m_target = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPig();
			}
			switch (m_state)
			{
				case Bird.State.Sleeping:
					Sleeping();
					break;
				case Bird.State.Ready:
					Ready();
					break;
				case Bird.State.JumpToSlingshot:
					JumpToSlingshot();
					break;
				case Bird.State.Aim:
					Aim();
					break;
				case Bird.State.Shoot:
					Shoot();
					break;
				case Bird.State.Fly:
					Fly();
					break;
			}
		}

		private void Sleeping()
		{
			float noiseAtPosition = GetNoiseAtPosition(transform.position);
			float num = (!WPFMonoBehaviour.levelManager) ? 124.56f : WPFMonoBehaviour.levelManager.TimeElapsed;
			if (num > 1f)
			{
				if (noiseAtPosition > 0.5f)
				{
					m_disturbance += 1.5f * noiseAtPosition * Time.deltaTime;
				}
				else if (noiseAtPosition > 0.3f)
				{
					m_disturbance += 0.5f * noiseAtPosition * Time.deltaTime;
				}
				else
				{
					m_disturbance -= 2f * Time.deltaTime;
					m_disturbance = Mathf.Max(m_disturbance, 0f);
				}
			}
			if (m_disturbance < 1f)
			{
				if (m_waking)
				{
					m_animation.Play("Sleep");
					m_disturbance *= 0.5f;
				}
				m_waking = false;
			}
			else if (m_disturbance < 2.5f)
			{
				if (!m_waking)
				{
					m_animation.Play("Waking");
					EventManager.Send(new BirdWakeUpEvent(this));
				}
				m_waking = true;
			}
			else
			{
				SetState(Bird.State.Ready);
				m_animation.Play("Blink");
				SetAlarmOn(true);
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.birdWakeUp);
			}
		}

		private void Ready()
		{
			Vector3 vector = m_target.transform.position - m_slingshotRestPosition;
			m_faceRotation.SetTargetDirection(vector.normalized);
			if (m_alarmTimer > 0f)
			{
				m_alarmTimer -= Time.deltaTime;
				if (m_alarmTimer <= 0f)
				{
					SetAlarmOn(false);
				}
			}
			if (m_slingshot && m_slingshot.IsFree())
			{
				int layerMask = 1 << LayerMask.NameToLayer("Ground");
				RaycastHit raycastHit;
				if (!GamePhysics.Raycast(m_slingshotRestPosition, vector.normalized, out raycastHit, vector.magnitude, layerMask))
				{
					m_timer += Time.deltaTime;
				}
				if (m_timer > 0.4f + 0.03f * m_distanceToSlingShot)
				{
					m_slingshot.StartShot();
					m_faceRotation.SetTargetDirection(Vector3.zero);
					SetState(Bird.State.JumpToSlingshot);
					StartCoroutine(PlayAnimation("Angry", 0.6f));
					SetAlarmOn(false);
				}
			}
		}

		private void JumpToSlingshotStart()
		{
			m_startPosition = transform.position;
		}

		private void JumpToSlingshot()
		{
			m_timer += Time.deltaTime;
			Vector3 vector = new Vector3(-29.46859f, -0.6941621f, 0f);
			Vector3 vector2 = new Vector3(-30.86662f, 2.937689f, 0f);
			PlaybackState animationState = GetComponent<AnimationPlayback>()["JumpToSlingshot"];
			animationState.Enabled = true;
			animationState.Time = m_timer;
			animationState.Weight = 1f;
			GetComponent<AnimationPlayback>().Sample();
			animationState.Enabled = false;
			float num = (transform.position.x - vector.x) / (vector2.x - vector.x);
			float num2 = (transform.position.y - vector.y) / (vector2.y - vector.y);
			float x = m_startPosition.x + num * m_slingshotRestPosition.x - num * m_startPosition.x;
			float y = m_startPosition.y + num2 * m_slingshotRestPosition.y - num2 * m_startPosition.y;
			transform.position = new Vector3(x, y, -0.2f);
			if (m_timer >= animationState.Length)
			{
				SetState(Bird.State.Aim);
			}
		}

		private float SimulateShot(Vector3 birdStartPosition, Vector3 targetPosition, Vector3 targetVelocity, Vector3 targetAcceleration)
		{
			birdStartPosition = 3.2f * birdStartPosition.normalized;
			Vector3 a = birdStartPosition;
			Vector3 lhs = -birdStartPosition;
			Vector3 a2 = Vector3.zero;
			float mass = CachedRigidbody.mass;
			for (int i = 0; i < 1000; i++)
			{
				Vector3 a3 = -a;
				Vector3 normalized = a3.normalized;
				float num = Vector3.Dot(lhs, normalized);
				Vector3 a4 = m_springConstant * a3;
				a4.y += -9.81f * mass;
				a2 += a4 / mass * 0.02f;
				a += a2 * 0.02f;
				targetVelocity += targetAcceleration * 0.02f;
				targetPosition += targetVelocity * 0.02f;
				if (num <= 0f)
				{
					break;
				}
			}
			float num2 = (a - targetPosition).sqrMagnitude;
			bool flag = false;
			for (; ; )
			{
				Vector3 a5 = new Vector3(0f, -9.81f * mass, 0f);
				Vector3 b = -a2 * CachedRigidbody.linearDamping;
				a5 += b;
				a2 += a5 / mass * 0.02f;
				a += a2 * 0.02f;
				targetVelocity += targetAcceleration * 0.02f;
				targetPosition += targetVelocity * 0.02f;
				float sqrMagnitude = (a - targetPosition).sqrMagnitude;
				if (m_speedBoost > 0f && !flag && sqrMagnitude < 0.5f * targetPosition.sqrMagnitude)
				{
					flag = true;
					a2 = m_speedBoost * a2;
				}
				if (sqrMagnitude > num2)
				{
					break;
				}
				num2 = sqrMagnitude;
			}
			return Mathf.Sqrt(num2);
		}

		private Vector3 FindShot(Vector3 relativeTargetPosition, Vector3 targetVelocity, Vector3 targetAcceleration)
		{
			Vector3 result = Vector3.zero;
			Vector3 vector = -relativeTargetPosition.normalized;
			float num = RiseAndSwine.Core.FloatMath.Atan2(vector.y, vector.x);
			Vector3 vector2 = 3.2f * new Vector3(RiseAndSwine.Core.FloatMath.Cos(num), RiseAndSwine.Core.FloatMath.Sin(num), 0f);
			float f = num + 0.04363323f;
			float num2 = num - 0.04363323f;
			Vector3 vector3 = 3.2f * new Vector3(RiseAndSwine.Core.FloatMath.Cos(f), RiseAndSwine.Core.FloatMath.Sin(f), 0f);
			Vector3 vector4 = 3.2f * new Vector3(RiseAndSwine.Core.FloatMath.Cos(num2), RiseAndSwine.Core.FloatMath.Sin(num2), 0f);
			float num3 = SimulateShot(vector3, relativeTargetPosition, targetVelocity, targetAcceleration);
			float num4 = SimulateShot(vector4, relativeTargetPosition, targetVelocity, targetAcceleration);
			float num5;
			float num6;
			if (num3 < num4)
			{
				num5 = num4;
				result = vector3;
				num = num2;
				num6 = 1f;
			}
			else
			{
				num5 = num3;
				result = vector4;
				num6 = -1f;
			}
			float num7 = 0.17453292f;
			for (int i = 0; i < 6; i++)
			{
				float num8 = num;
				num += num6 * num7;
				vector2 = 3.2f * new Vector3(RiseAndSwine.Core.FloatMath.Cos(num), RiseAndSwine.Core.FloatMath.Sin(num), 0f);
				float num9 = SimulateShot(vector2, relativeTargetPosition, targetVelocity, targetAcceleration);
				if (num9 < num5)
				{
					num5 = num9;
					result = vector2;
				}
				else
				{
					num = num8;
					num7 *= 0.5f;
					if (i < 5)
					{
						vector4 = 3.2f * new Vector3(RiseAndSwine.Core.FloatMath.Cos(num + 0.1f * num7 * num6 * 0.0174532924f), RiseAndSwine.Core.FloatMath.Sin(num + num6 * num7 * 0.0174532924f), 0f);
						float num10 = SimulateShot(vector4, relativeTargetPosition, targetVelocity, targetAcceleration);
						if (num10 > num5)
						{
							num6 = -num6;
						}
					}
				}
			}
			return result;
		}

		private void Aim()
		{
			m_timer += Time.deltaTime;
			float num = Mathf.Min(RiseAndSwine.Core.FloatMath.Pow(m_timer * 17f, 0.5f), 3.5f);
			float num2 = Vector3.Distance(m_target.transform.position, transform.position);
			Vector3 position = m_target.transform.position;
			position.z = 0f;
			Vector3 velocity = m_target.CachedRigidbody.linearVelocity;
			Vector3 a = (velocity - m_previousTargetVelocity) / Time.deltaTime;
			m_targetAcceleration = 0.95f * m_targetAcceleration + 0.05f * a;
			m_previousTargetVelocity = velocity;
			float d = num2 / 35f;
			Vector3 a2 = m_target.transform.position + d * velocity;
			Vector3 vector = (a2 - transform.position).normalized;
			if (a2.x > transform.position.x && !m_flyingRight)
			{
				transform.localScale = new Vector3(transform.localScale.x * -1f, transform.localScale.y, transform.localScale.z);
				m_flyingRight = true;
			}
			vector = -FindShot(position - m_slingshotRestPosition, velocity, 0.5f * m_targetAcceleration);
			vector = 0.2f * vector + 0.8f * m_lastAim;
			m_lastAim = vector;
			vector.Normalize();
			Vector3 position2 = m_slingshotRestPosition - num * vector;
			position2.z = -0.2f;
			transform.position = position2;
			if (num >= 3.499f)
			{
				m_shootDirection = vector;
				CachedRigidbody.isKinematic = false;
				SetState(Bird.State.Shoot);
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.birdShot);
			}
			m_slingshot.SetDrawPosition(transform.position - m_slingshotRestPosition - 0.45f * vector);
		}

		private void Shoot()
		{
			Vector3 b = new Vector3(transform.position.x, transform.position.y, 0f);
			Vector3 a = m_slingshotRestPosition - b;
			Vector3 normalized = a.normalized;
			float num = Vector3.Dot(m_shootDirection, normalized);
			CachedRigidbody.AddForce(m_springConstant * a, ForceMode.Force);
			if (num <= 0f)
			{
				SetState(Bird.State.Fly);
				m_slingshot.EndShot();
			}
			m_slingshot.SetDrawPosition(transform.position - m_slingshotRestPosition - 0.45f * normalized);
		}

		private void Fly()
		{
			float magnitude = CachedRigidbody.linearVelocity.magnitude;
			if (m_previousSpeed - magnitude > 5f)
			{
				m_animation.Play("Hit");
				m_isCollided = true;
			}
			m_previousSpeed = magnitude;
			if (m_speedBoost > 0f && !m_boosted)
			{
				Vector3 position = m_target.transform.position;
				if (Vector3.SqrMagnitude(transform.position - position) < 0.5f * Vector3.SqrMagnitude(m_slingshotRestPosition - position))
				{
					m_boosted = true;
					CachedRigidbody.linearVelocity = m_speedBoost * CachedRigidbody.linearVelocity;
				}
			}
			if (m_split > 0 && !m_splitDone)
			{
				Vector3 position2 = m_target.transform.position;
				if (Vector3.SqrMagnitude(transform.position - position2) < 0.5f * Vector3.SqrMagnitude(m_slingshotRestPosition - position2))
				{
					Split();
				}
			}
			SphereCollider sphereCollider = CachedCollider as SphereCollider;
			float num = 0.02f * CachedRigidbody.linearVelocity.magnitude;
			m_speed = 0.8f * m_speed + 0.2f * CachedRigidbody.linearVelocity.magnitude;
			if (m_speed < 0.75f && !m_collisionsRemoved)
			{
				gameObject.layer = LayerMask.NameToLayer("Bird");
				m_collisionsRemoved = true;
				SetState(Bird.State.KnockedOut);
				num = 0f;
				if (sphereCollider)
				{
					sphereCollider.radius = ColliderRadius;
				}
				foreach (Collider collider in m_ignoredCollisions)
				{
					Physics.IgnoreCollision(base.CachedCollider, collider, false);
				}
			}
			if (sphereCollider && m_state == Bird.State.Fly)
			{
				float radius = Mathf.Max(0.75f * num, m_colliderRadius);
				sphereCollider.radius = radius;
			}
		}

		private void Split()
		{
			m_splitDone = true;
			GameObject gameObject = Instantiate<GameObject>(base.gameObject);
			Vector3 vector = CachedRigidbody.linearVelocity;
			Quaternion rotation = Quaternion.AngleAxis(7.5f, Vector3.forward);
			vector = rotation * vector;
			gameObject.GetComponent<Rigidbody>().linearVelocity = vector;
			IgnoreCollisions(gameObject.GetComponent<Collider>());
			gameObject.GetComponent<Bird>().StartAfterSplit(this);
			gameObject.GetComponent<Bird>().SetAlarmOn(false);
			WPFMonoBehaviour.levelManager.AddTemporaryDynamicObject(gameObject);
			GameObject gameObject2 = Instantiate<GameObject>(base.gameObject);
			vector = CachedRigidbody.linearVelocity;
			rotation = Quaternion.AngleAxis(-7.5f, Vector3.forward);
			vector = rotation * vector;
			gameObject2.GetComponent<Rigidbody>().linearVelocity = vector;
			IgnoreCollisions(gameObject2.GetComponent<Collider>());
			gameObject2.GetComponent<Bird>().StartAfterSplit(this);
			gameObject2.GetComponent<Bird>().SetAlarmOn(false);
			WPFMonoBehaviour.levelManager.AddTemporaryDynamicObject(gameObject2);
			gameObject.GetComponent<Bird>().IgnoreCollisions(gameObject2.GetComponent<Collider>());
		}

		private IEnumerator PlayAnimation(string name, float delay)
		{
			yield return new WaitForSeconds(delay);
			m_animation.Play(name);
			yield break;
		}

		public float GetNoiseAtPosition(Vector3 position)
		{
			AudioManager instance = Singleton<AudioManager>.Instance;
			float num = 0f;
			foreach (AudioSource audioSource in instance.GetActiveLoopingSounds())
			{
				if (audioSource)
				{
					num += ComputeNoiseLevel(audioSource, position);
				}
			}
			foreach (AudioSource audioSource2 in instance.GetActive3dOneShotSounds())
			{
				if (audioSource2)
				{
					num += ComputeNoiseLevel(audioSource2, position);
				}
			}
			return num;
		}

		private float ComputeNoiseLevel(AudioSource source, Vector3 position)
		{
			NoiseLevel component = source.GetComponent<NoiseLevel>();
			if (component && component.Level > 0f)
			{
				float num = Vector3.Distance(position, source.transform.position);
				float result = component.Level / (num + 0.1f);
				Vector3 position2 = source.transform.position;
				return result;
			}
			return 0f;
		}

		[SerializeField]
		private BirdType m_birdType;

		[SerializeField]
		private float m_relativeSlingForce = 1f;

		[SerializeField]
		private float m_speedBoost = 1f;

		[SerializeField]
		private int m_split;

		private AnimationHandler m_animation;

		private BasePart m_target;

		private State m_state;

		private float m_timer;

		private Vector3 m_lastAim;

		private Vector3 m_startPosition;

		private Slingshot m_slingshot;

		private Vector3 m_slingshotRestPosition;

		private Vector3 m_shootDirection;

		private Vector3 m_previousTargetVelocity;

		private Vector3 m_targetAcceleration;

		private float m_springConstant = 300f;

		private bool m_waking;

		private float m_disturbance;

		private FaceRotation m_faceRotation;

		private float m_speed;

		private bool m_collisionsRemoved;

		private float m_previousSpeed;

		private bool m_boosted;

		private bool m_splitDone;

		private const float ZPosition = -0.2f;

		private float m_colliderRadius = 1f;

		private float m_distanceToSlingShot;

		private List<Collider> m_ignoredCollisions = new List<Collider>();

		private bool m_contraptionHit;

		private const float WakeUpThreshold = 2.5f;

		private bool m_flyingRight;

		private GameObject m_alarm;

		private float m_alarmTimer;

		private bool m_isCollided;

		public enum BirdType
		{
			Red,
			Yellow,
			Blue
		}

		private enum State
		{
			Sleeping,
			Ready,
			JumpToSlingshot,
			Aim,
			Shoot,
			Fly,
			KnockedOut
		}
	}
}
