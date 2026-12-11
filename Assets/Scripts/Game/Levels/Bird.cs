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
			return m_state == State.Sleeping;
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
			return m_state != State.KnockedOut && (m_state != State.Sleeping || m_disturbance >= 1f);
		}

		public float WakeUpProgress()
		{
			return FloatMath.Pow(m_disturbance / WakeUpThreshold, WakeUpEasing);
		}

		public bool IsAwake()
		{
			return m_state != State.Sleeping && m_state != State.KnockedOut;
		}

		public bool IsCollided()
		{
			return m_isCollided;
		}

		public bool IsAttacking()
		{
			return m_state == State.JumpToSlingshot || m_state == State.Aim || m_state == State.Shoot || m_state == State.Fly;
		}

		public void IgnoreCollisions(Collider targetCollider)
		{
			Physics.IgnoreCollision(CachedCollider, targetCollider);
			m_ignoredCollisions.Add(targetCollider);
		}

		private void OnCollisionEnter(Collision col)
		{
			bool hitContraption = false;
			for (int i = 0; i < col.contactCount; i++)
			{
				ContactPoint contactPoint = col.GetContact(i);
				if (contactPoint.otherCollider.tag == "Contraption")
				{
					hitContraption = true;
					break;
				}
			}
			if (hitContraption)
			{
				m_contraptionHit = true;
			}
		}

		private void Start()
		{
			if (m_state != State.Sleeping)
			{
				return;
			}
			m_animation = GetComponent<AnimationHandler>();
			m_animation.Play("Sleep");
			GameObject[] slingshots = GameObject.FindGameObjectsWithTag("Slingshot");
			m_slingshot = null;
			float nearestDistance = float.MaxValue;
			foreach (GameObject gameObject in slingshots)
			{
				float distance = Vector3.Distance(gameObject.transform.position, transform.position);
				if (distance < nearestDistance)
				{
					nearestDistance = distance;
					m_slingshot = gameObject.GetComponent<Slingshot>();
				}
			}
			if (m_slingshot)
			{
				m_slingshotRestPosition = m_slingshot.transform.position;
				m_slingshotRestPosition.y = m_slingshotRestPosition.y + RestHeightAboveSlingshot;
				m_distanceToSlingShot = nearestDistance;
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
			SetState(State.Fly);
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
			State enteredState = m_state;
			if (enteredState != State.JumpToSlingshot)
			{
				if (enteredState != State.Aim)
				{
					if (enteredState == State.Fly)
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
				case State.Sleeping:
					Sleeping();
					break;
				case State.Ready:
					Ready();
					break;
				case State.JumpToSlingshot:
					JumpToSlingshot();
					break;
				case State.Aim:
					Aim();
					break;
				case State.Shoot:
					Shoot();
					break;
				case State.Fly:
					Fly();
					break;
			}
		}

		private void Sleeping()
		{
			float noiseAtPosition = GetNoiseAtPosition(transform.position);
			float elapsed = (!WPFMonoBehaviour.levelManager) ? ElapsedWithoutLevel : WPFMonoBehaviour.levelManager.TimeElapsed;
			if (elapsed > 1f)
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
				SetState(State.Ready);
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
					SetState(State.JumpToSlingshot);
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
			Vector3 jumpStart = new Vector3(JumpStartX, JumpStartY, 0f);
			Vector3 jumpEnd = new Vector3(JumpEndX, JumpEndY, 0f);
			PlaybackState animationState = GetComponent<AnimationPlayback>()["JumpToSlingshot"];
			animationState.Enabled = true;
			animationState.Time = m_timer;
			animationState.Weight = 1f;
			GetComponent<AnimationPlayback>().Sample();
			animationState.Enabled = false;
			float progressX = (transform.position.x - jumpStart.x) / (jumpEnd.x - jumpStart.x);
			float progressY = (transform.position.y - jumpStart.y) / (jumpEnd.y - jumpStart.y);
			float x = m_startPosition.x + progressX * m_slingshotRestPosition.x - progressX * m_startPosition.x;
			float y = m_startPosition.y + progressY * m_slingshotRestPosition.y - progressY * m_startPosition.y;
			transform.position = new Vector3(x, y, ZPosition);
			if (m_timer >= animationState.Length)
			{
				SetState(State.Aim);
			}
		}

		private float SimulateShot(Vector3 birdStartPosition, Vector3 targetPosition, Vector3 targetVelocity, Vector3 targetAcceleration)
		{
			birdStartPosition = SimulatedDrawDistance * birdStartPosition.normalized;
			Vector3 birdPosition = birdStartPosition;
			Vector3 releaseDirection = -birdStartPosition;
			Vector3 birdVelocity = Vector3.zero;
			float mass = CachedRigidbody.mass;
			for (int i = 0; i < MaxSpringSteps; i++)
			{
				Vector3 springStretch = -birdPosition;
				Vector3 springDirection = springStretch.normalized;
				float releaseAlignment = Vector3.Dot(releaseDirection, springDirection);
				Vector3 springForce = m_springConstant * springStretch;
				springForce.y += -Gravity * mass;
				birdVelocity += springForce / mass * SimulationStep;
				birdPosition += birdVelocity * SimulationStep;
				targetVelocity += targetAcceleration * SimulationStep;
				targetPosition += targetVelocity * SimulationStep;
				if (releaseAlignment <= 0f)
				{
					break;
				}
			}
			float closestSqrDistance = (birdPosition - targetPosition).sqrMagnitude;
			bool boosted = false;
			for (; ; )
			{
				Vector3 flightForce = new Vector3(0f, -Gravity * mass, 0f);
				Vector3 drag = -birdVelocity * CachedRigidbody.linearDamping;
				flightForce += drag;
				birdVelocity += flightForce / mass * SimulationStep;
				birdPosition += birdVelocity * SimulationStep;
				targetVelocity += targetAcceleration * SimulationStep;
				targetPosition += targetVelocity * SimulationStep;
				float sqrDistance = (birdPosition - targetPosition).sqrMagnitude;
				if (m_speedBoost > 0f && !boosted && sqrDistance < 0.5f * targetPosition.sqrMagnitude)
				{
					boosted = true;
					birdVelocity = m_speedBoost * birdVelocity;
				}
				if (sqrDistance > closestSqrDistance)
				{
					break;
				}
				closestSqrDistance = sqrDistance;
			}
			return Mathf.Sqrt(closestSqrDistance);
		}

		private Vector3 FindShot(Vector3 relativeTargetPosition, Vector3 targetVelocity, Vector3 targetAcceleration)
		{
			Vector3 result = Vector3.zero;
			Vector3 targetDirection = -relativeTargetPosition.normalized;
			float angle = FloatMath.Atan2(targetDirection.y, targetDirection.x);
			Vector3 shot = SimulatedDrawDistance * new Vector3(FloatMath.Cos(angle), FloatMath.Sin(angle), 0f);
			float upperAngle = angle + ProbeAngle;
			float lowerAngle = angle - ProbeAngle;
			Vector3 upperShot = SimulatedDrawDistance * new Vector3(FloatMath.Cos(upperAngle), FloatMath.Sin(upperAngle), 0f);
			Vector3 lowerShot = SimulatedDrawDistance * new Vector3(FloatMath.Cos(lowerAngle), FloatMath.Sin(lowerAngle), 0f);
			float upperMiss = SimulateShot(upperShot, relativeTargetPosition, targetVelocity, targetAcceleration);
			float lowerMiss = SimulateShot(lowerShot, relativeTargetPosition, targetVelocity, targetAcceleration);
			float bestMiss;
			float searchSign;
			if (upperMiss < lowerMiss)
			{
				bestMiss = lowerMiss;
				result = upperShot;
				angle = lowerAngle;
				searchSign = 1f;
			}
			else
			{
				bestMiss = upperMiss;
				result = lowerShot;
				searchSign = -1f;
			}
			float searchStep = InitialSearchStep;
			for (int i = 0; i < SearchSteps; i++)
			{
				float previousAngle = angle;
				angle += searchSign * searchStep;
				shot = SimulatedDrawDistance * new Vector3(FloatMath.Cos(angle), FloatMath.Sin(angle), 0f);
				float miss = SimulateShot(shot, relativeTargetPosition, targetVelocity, targetAcceleration);
				if (miss < bestMiss)
				{
					bestMiss = miss;
					result = shot;
				}
				else
				{
					angle = previousAngle;
					searchStep *= 0.5f;
					if (i < SearchSteps - 1)
					{
						lowerShot = SimulatedDrawDistance * new Vector3(FloatMath.Cos(angle + ProbeFraction * searchStep * searchSign * DegreesToRadians), FloatMath.Sin(angle + searchSign * searchStep * DegreesToRadians), 0f);
						float probeMiss = SimulateShot(lowerShot, relativeTargetPosition, targetVelocity, targetAcceleration);
						if (probeMiss > bestMiss)
						{
							searchSign = -searchSign;
						}
					}
				}
			}
			return result;
		}

		private void Aim()
		{
			m_timer += Time.deltaTime;
			float draw = Mathf.Min(Mathf.Sqrt(m_timer * DrawRate), DrawDistance);
			float targetDistance = Vector3.Distance(m_target.transform.position, transform.position);
			Vector3 targetPosition = m_target.transform.position;
			targetPosition.z = 0f;
			Vector3 velocity = m_target.CachedRigidbody.linearVelocity;
			Vector3 acceleration = (velocity - m_previousTargetVelocity) / Time.deltaTime;
			m_targetAcceleration = AccelerationKeep * m_targetAcceleration + AccelerationBlend * acceleration;
			m_previousTargetVelocity = velocity;
			float leadTime = targetDistance / LeadSpeed;
			Vector3 leadPosition = m_target.transform.position + leadTime * velocity;
			Vector3 aim = (leadPosition - transform.position).normalized;
			if (leadPosition.x > transform.position.x && !m_flyingRight)
			{
				transform.localScale = new Vector3(transform.localScale.x * -1f, transform.localScale.y, transform.localScale.z);
				m_flyingRight = true;
			}
			aim = -FindShot(targetPosition - m_slingshotRestPosition, velocity, 0.5f * m_targetAcceleration);
			aim = AimBlend * aim + AimKeep * m_lastAim;
			m_lastAim = aim;
			aim.Normalize();
			Vector3 drawnPosition = m_slingshotRestPosition - draw * aim;
			drawnPosition.z = ZPosition;
			transform.position = drawnPosition;
			if (draw >= FullDrawDistance)
			{
				m_shootDirection = aim;
				CachedRigidbody.isKinematic = false;
				SetState(State.Shoot);
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.birdShot);
			}
			m_slingshot.SetDrawPosition(transform.position - m_slingshotRestPosition - PadOffset * aim);
		}

		private void Shoot()
		{
			Vector3 flatPosition = new Vector3(transform.position.x, transform.position.y, 0f);
			Vector3 springStretch = m_slingshotRestPosition - flatPosition;
			Vector3 springDirection = springStretch.normalized;
			float releaseAlignment = Vector3.Dot(m_shootDirection, springDirection);
			CachedRigidbody.AddForce(m_springConstant * springStretch, ForceMode.Force);
			if (releaseAlignment <= 0f)
			{
				SetState(State.Fly);
				m_slingshot.EndShot();
			}
			m_slingshot.SetDrawPosition(transform.position - m_slingshotRestPosition - PadOffset * springDirection);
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
				Vector3 boostTargetPosition = m_target.transform.position;
				if (Vector3.SqrMagnitude(transform.position - boostTargetPosition) < 0.5f * Vector3.SqrMagnitude(m_slingshotRestPosition - boostTargetPosition))
				{
					m_boosted = true;
					CachedRigidbody.linearVelocity = m_speedBoost * CachedRigidbody.linearVelocity;
				}
			}
			if (m_split > 0 && !m_splitDone)
			{
				Vector3 splitTargetPosition = m_target.transform.position;
				if (Vector3.SqrMagnitude(transform.position - splitTargetPosition) < 0.5f * Vector3.SqrMagnitude(m_slingshotRestPosition - splitTargetPosition))
				{
					Split();
				}
			}
			SphereCollider sphereCollider = CachedCollider as SphereCollider;
			float stepDistance = SimulationStep * CachedRigidbody.linearVelocity.magnitude;
			m_speed = SpeedKeep * m_speed + SpeedBlend * CachedRigidbody.linearVelocity.magnitude;
			if (m_speed < KnockedOutSpeed && !m_collisionsRemoved)
			{
				gameObject.layer = LayerMask.NameToLayer("Bird");
				m_collisionsRemoved = true;
				SetState(State.KnockedOut);
				stepDistance = 0f;
				if (sphereCollider)
				{
					sphereCollider.radius = ColliderRadius;
				}
				foreach (Collider collider in m_ignoredCollisions)
				{
					Physics.IgnoreCollision(base.CachedCollider, collider, false);
				}
			}
			if (sphereCollider && m_state == State.Fly)
			{
				float radius = Mathf.Max(ColliderPerStepDistance * stepDistance, m_colliderRadius);
				sphereCollider.radius = radius;
			}
		}

		private void Split()
		{
			m_splitDone = true;
			GameObject firstBird = Instantiate<GameObject>(base.gameObject);
			Vector3 splitVelocity = CachedRigidbody.linearVelocity;
			Quaternion rotation = Quaternion.AngleAxis(SplitAngle, Vector3.forward);
			splitVelocity = rotation * splitVelocity;
			firstBird.GetComponent<Rigidbody>().linearVelocity = splitVelocity;
			IgnoreCollisions(firstBird.GetComponent<Collider>());
			firstBird.GetComponent<Bird>().StartAfterSplit(this);
			firstBird.GetComponent<Bird>().SetAlarmOn(false);
			WPFMonoBehaviour.levelManager.AddTemporaryDynamicObject(firstBird);
			GameObject secondBird = Instantiate<GameObject>(base.gameObject);
			splitVelocity = CachedRigidbody.linearVelocity;
			rotation = Quaternion.AngleAxis(-SplitAngle, Vector3.forward);
			splitVelocity = rotation * splitVelocity;
			secondBird.GetComponent<Rigidbody>().linearVelocity = splitVelocity;
			IgnoreCollisions(secondBird.GetComponent<Collider>());
			secondBird.GetComponent<Bird>().StartAfterSplit(this);
			secondBird.GetComponent<Bird>().SetAlarmOn(false);
			WPFMonoBehaviour.levelManager.AddTemporaryDynamicObject(secondBird);
			firstBird.GetComponent<Bird>().IgnoreCollisions(secondBird.GetComponent<Collider>());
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
			float noise = 0f;
			foreach (AudioSource loopingSource in instance.GetActiveLoopingSounds())
			{
				if (loopingSource)
				{
					noise += ComputeNoiseLevel(loopingSource, position);
				}
			}
			foreach (AudioSource oneShotSource in instance.GetActive3dOneShotSounds())
			{
				if (oneShotSource)
				{
					noise += ComputeNoiseLevel(oneShotSource, position);
				}
			}
			return noise;
		}

		private float ComputeNoiseLevel(AudioSource source, Vector3 position)
		{
			NoiseLevel noiseLevel = source.GetComponent<NoiseLevel>();
			if (noiseLevel && noiseLevel.Level > 0f)
			{
				float distance = Vector3.Distance(position, source.transform.position);
				float result = noiseLevel.Level / (distance + NoiseDistanceOffset);
				Vector3 sourcePosition = source.transform.position;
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
