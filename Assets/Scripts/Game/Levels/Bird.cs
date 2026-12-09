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
		// A sleeping bird wakes up when its disturbance reaches this; the wake-up
		// progress eases towards it.
		private const float WakeUpThreshold = 2.5f;

		private const float WakeUpEasing = 0.75f;

		// Noise above LoudNoise wakes the bird this much faster per unit of noise;
		// noise above QuietNoise wakes it at half that rate.
		private const float LoudWakeRate = 1.5f;

		private const float QuietNoise = 0.3f;

		// Without a level manager the bird acts as if the level had long been running.
		private const float ElapsedWithoutLevel = 124.56f;

		private const float ZPosition = -0.2f;

		// The bird aims from this far above the slingshot's origin.
		private const float RestHeightAboveSlingshot = 2.25f;

		// The sling's spring constant is given for a bird of this mass.
		private const float ReferenceMass = 4f;

		private const float DefaultSpringConstant = 300f;

		// Once the sling is free the bird waits this long, plus a little per unit of
		// distance to the slingshot, before it jumps on.
		private const float ShotDelay = 0.4f;

		private const float ShotDelayPerDistance = 0.03f;

		private const float AngryAnimationDelay = 0.6f;

		// Where the JumpToSlingshot animation starts and ends. Its sampled position
		// is remapped from this span onto the path from the bird to the slingshot.
		private const float JumpStartX = -29.46859f;

		private const float JumpStartY = -0.6941621f;

		private const float JumpEndX = -30.86662f;

		private const float JumpEndY = 2.937689f;

		// The shot search simulates the sling and the flight in steps of the physics
		// time step, with the bird drawn back this far.
		private const float SimulationStep = 0.02f;

		private const float SimulatedDrawDistance = 3.2f;

		private const float Gravity = 9.81f;

		private const int MaxSpringSteps = 1000;

		// The search tries a shot 2.5 degrees either side of the direct line, then
		// walks with a step of 10 degrees that halves whenever it overshoots.
		private const float ProbeAngle = 0.04363323f;

		private const float InitialSearchStep = 0.17453292f;

		private const int SearchSteps = 6;

		// Only the cosine of the probe after a halving gets this factor: that is how
		// the original wrote it.
		private const float ProbeFraction = 0.1f;

		private const float DegreesToRadians = 0.0174532924f;

		// The bird is drawn back with the square root of the time spent aiming, up to
		// DrawDistance; it shoots once the draw reaches FullDrawDistance.
		private const float DrawRate = 17f;

		private const float DrawDistance = 3.5f;

		private const float FullDrawDistance = 3.499f;

		// The target's acceleration is smoothed over frames.
		private const float AccelerationKeep = 0.95f;

		private const float AccelerationBlend = 0.05f;

		// Assumed shot speed, to lead the target by its velocity.
		private const float LeadSpeed = 35f;

		// The aim is smoothed over frames.
		private const float AimBlend = 0.2f;

		private const float AimKeep = 0.8f;

		// The slingshot's pad sits this far behind the bird.
		private const float PadOffset = 0.45f;

		// A drop in speed larger than this in one frame plays the hit animation.
		private const float HitSpeedDrop = 5f;

		// The flying bird's speed is smoothed over frames; below KnockedOutSpeed it is
		// knocked out.
		private const float SpeedKeep = 0.8f;

		private const float SpeedBlend = 0.2f;

		private const float KnockedOutSpeed = 0.75f;

		// A fast bird's collider grows to this share of the distance it flies in one step.
		private const float ColliderPerStepDistance = 0.75f;

		// A splitting bird sends its two copies off this many degrees either side.
		private const float SplitAngle = 7.5f;

		// Keeps the noise of a source at the bird's own position finite.
		private const float NoiseDistanceOffset = 0.1f;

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
			return FloatMath.Pow(m_disturbance / WakeUpThreshold, WakeUpEasing);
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
				m_slingshotRestPosition.y = m_slingshotRestPosition.y + RestHeightAboveSlingshot;
				m_distanceToSlingShot = num;
			}
			m_springConstant = m_relativeSlingForce * m_springConstant * CachedRigidbody.mass / ReferenceMass;
			CachedRigidbody.isKinematic = true;
			Vector3 position = transform.position;
			position.z = ZPosition;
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
			float num = (!WPFMonoBehaviour.levelManager) ? ElapsedWithoutLevel : WPFMonoBehaviour.levelManager.TimeElapsed;
			if (num > 1f)
			{
				if (noiseAtPosition > 0.5f)
				{
					m_disturbance += LoudWakeRate * noiseAtPosition * Time.deltaTime;
				}
				else if (noiseAtPosition > QuietNoise)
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
			else if (m_disturbance < WakeUpThreshold)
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
				if (m_timer > ShotDelay + ShotDelayPerDistance * m_distanceToSlingShot)
				{
					m_slingshot.StartShot();
					m_faceRotation.SetTargetDirection(Vector3.zero);
					SetState(Bird.State.JumpToSlingshot);
					StartCoroutine(PlayAnimation("Angry", AngryAnimationDelay));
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
			Vector3 vector = new Vector3(JumpStartX, JumpStartY, 0f);
			Vector3 vector2 = new Vector3(JumpEndX, JumpEndY, 0f);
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
			transform.position = new Vector3(x, y, ZPosition);
			if (m_timer >= animationState.Length)
			{
				SetState(Bird.State.Aim);
			}
		}

		private float SimulateShot(Vector3 birdStartPosition, Vector3 targetPosition, Vector3 targetVelocity, Vector3 targetAcceleration)
		{
			birdStartPosition = SimulatedDrawDistance * birdStartPosition.normalized;
			Vector3 a = birdStartPosition;
			Vector3 lhs = -birdStartPosition;
			Vector3 a2 = Vector3.zero;
			float mass = CachedRigidbody.mass;
			for (int i = 0; i < MaxSpringSteps; i++)
			{
				Vector3 a3 = -a;
				Vector3 normalized = a3.normalized;
				float num = Vector3.Dot(lhs, normalized);
				Vector3 a4 = m_springConstant * a3;
				a4.y += -Gravity * mass;
				a2 += a4 / mass * SimulationStep;
				a += a2 * SimulationStep;
				targetVelocity += targetAcceleration * SimulationStep;
				targetPosition += targetVelocity * SimulationStep;
				if (num <= 0f)
				{
					break;
				}
			}
			float num2 = (a - targetPosition).sqrMagnitude;
			bool flag = false;
			for (; ; )
			{
				Vector3 a5 = new Vector3(0f, -Gravity * mass, 0f);
				Vector3 b = -a2 * CachedRigidbody.linearDamping;
				a5 += b;
				a2 += a5 / mass * SimulationStep;
				a += a2 * SimulationStep;
				targetVelocity += targetAcceleration * SimulationStep;
				targetPosition += targetVelocity * SimulationStep;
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
			float num = FloatMath.Atan2(vector.y, vector.x);
			Vector3 vector2 = SimulatedDrawDistance * new Vector3(FloatMath.Cos(num), FloatMath.Sin(num), 0f);
			float f = num + ProbeAngle;
			float num2 = num - ProbeAngle;
			Vector3 vector3 = SimulatedDrawDistance * new Vector3(FloatMath.Cos(f), FloatMath.Sin(f), 0f);
			Vector3 vector4 = SimulatedDrawDistance * new Vector3(FloatMath.Cos(num2), FloatMath.Sin(num2), 0f);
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
			float num7 = InitialSearchStep;
			for (int i = 0; i < SearchSteps; i++)
			{
				float num8 = num;
				num += num6 * num7;
				vector2 = SimulatedDrawDistance * new Vector3(FloatMath.Cos(num), FloatMath.Sin(num), 0f);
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
					if (i < SearchSteps - 1)
					{
						vector4 = SimulatedDrawDistance * new Vector3(FloatMath.Cos(num + ProbeFraction * num7 * num6 * DegreesToRadians), FloatMath.Sin(num + num6 * num7 * DegreesToRadians), 0f);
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
			float num = Mathf.Min(Mathf.Sqrt(m_timer * DrawRate), DrawDistance);
			float num2 = Vector3.Distance(m_target.transform.position, transform.position);
			Vector3 position = m_target.transform.position;
			position.z = 0f;
			Vector3 velocity = m_target.CachedRigidbody.linearVelocity;
			Vector3 a = (velocity - m_previousTargetVelocity) / Time.deltaTime;
			m_targetAcceleration = AccelerationKeep * m_targetAcceleration + AccelerationBlend * a;
			m_previousTargetVelocity = velocity;
			float d = num2 / LeadSpeed;
			Vector3 a2 = m_target.transform.position + d * velocity;
			Vector3 vector = (a2 - transform.position).normalized;
			if (a2.x > transform.position.x && !m_flyingRight)
			{
				transform.localScale = new Vector3(transform.localScale.x * -1f, transform.localScale.y, transform.localScale.z);
				m_flyingRight = true;
			}
			vector = -FindShot(position - m_slingshotRestPosition, velocity, 0.5f * m_targetAcceleration);
			vector = AimBlend * vector + AimKeep * m_lastAim;
			m_lastAim = vector;
			vector.Normalize();
			Vector3 position2 = m_slingshotRestPosition - num * vector;
			position2.z = ZPosition;
			transform.position = position2;
			if (num >= FullDrawDistance)
			{
				m_shootDirection = vector;
				CachedRigidbody.isKinematic = false;
				SetState(Bird.State.Shoot);
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.birdShot);
			}
			m_slingshot.SetDrawPosition(transform.position - m_slingshotRestPosition - PadOffset * vector);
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
			m_slingshot.SetDrawPosition(transform.position - m_slingshotRestPosition - PadOffset * normalized);
		}

		private void Fly()
		{
			float magnitude = CachedRigidbody.linearVelocity.magnitude;
			if (m_previousSpeed - magnitude > HitSpeedDrop)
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
			float num = SimulationStep * CachedRigidbody.linearVelocity.magnitude;
			m_speed = SpeedKeep * m_speed + SpeedBlend * CachedRigidbody.linearVelocity.magnitude;
			if (m_speed < KnockedOutSpeed && !m_collisionsRemoved)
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
				float radius = Mathf.Max(ColliderPerStepDistance * num, m_colliderRadius);
				sphereCollider.radius = radius;
			}
		}

		private void Split()
		{
			m_splitDone = true;
			GameObject gameObject = Instantiate<GameObject>(base.gameObject);
			Vector3 vector = CachedRigidbody.linearVelocity;
			Quaternion rotation = Quaternion.AngleAxis(SplitAngle, Vector3.forward);
			vector = rotation * vector;
			gameObject.GetComponent<Rigidbody>().linearVelocity = vector;
			IgnoreCollisions(gameObject.GetComponent<Collider>());
			gameObject.GetComponent<Bird>().StartAfterSplit(this);
			gameObject.GetComponent<Bird>().SetAlarmOn(false);
			WPFMonoBehaviour.levelManager.AddTemporaryDynamicObject(gameObject);
			GameObject gameObject2 = Instantiate<GameObject>(base.gameObject);
			vector = CachedRigidbody.linearVelocity;
			rotation = Quaternion.AngleAxis(-SplitAngle, Vector3.forward);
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
				float result = component.Level / (num + NoiseDistanceOffset);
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

		private float m_springConstant = DefaultSpringConstant;

		private bool m_waking;

		private float m_disturbance;

		private FaceRotation m_faceRotation;

		private float m_speed;

		private bool m_collisionsRemoved;

		private float m_previousSpeed;

		private bool m_boosted;

		private bool m_splitDone;

		private float m_colliderRadius = 1f;

		private float m_distanceToSlingShot;

		private List<Collider> m_ignoredCollisions = new List<Collider>();

		private bool m_contraptionHit;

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
