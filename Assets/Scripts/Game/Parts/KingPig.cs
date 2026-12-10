using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Parts
{
	public class KingPig : BasePart
	{
		private const float LaughDelay = 2.5f;

		// A hit this hard stuns the king with stars for StunSeconds; a softer one
		// above SparkSpeed only throws a burst of stars.
		private const float StunSpeed = 6f;

		private const float StunSeconds = 4f;

		private const float SparkSpeed = 4f;

		// The idle gaze wanders along Perlin noise rows; how fast it wanders pulses
		// along another row.
		private const float WanderPulseRate = 0.6f;

		private const float WanderPulseRow = -1.5234f;

		private const float WanderPulseEasing = 1.5f;

		private const float WanderRowX = 0.123f;

		private const float WanderRowY = 5.9123f;

		private const float GazeEasing = 1.2f;

		// A blink moves the pupils by up to this much and comes every
		// MinBlinkSeconds to MaxBlinkSeconds.
		private const float PupilJitter = 0.05f;

		private const float MinBlinkSeconds = 2.5f;

		private const float MaxBlinkSeconds = 5f;

		// Once the king is free of joints his face is flattened to this depth.
		private const float FlatFaceDepth = 0.01f;

		// Falling counts towards fear more than moving sideways.
		private const float FearVerticalWeight = 0.3f;

		public bool FollowMouse
		{
			get => m_followMouse;
			set => m_followMouse = value;
		}

		public Pig.Expressions CurrentExpression => m_currentExpression;

		public override void Awake()
		{
			base.Awake();
			m_currentExpression = Pig.Expressions.Normal;
			m_faceRotation = transform.Find("KingPig").Find("Face").GetComponent<FaceRotation>();
			m_pupilMover = m_faceRotation.transform.Find("PupilMover");
			m_faceAnimation = m_faceRotation.transform.Find("Face").GetComponent<SpriteAnimation>();
		}

		private void OnEnable()
		{
			EventManager.Connect<ObjectiveAchieved>(this, new EventManager.OnEvent<ObjectiveAchieved>(ReceiveObjectiveAchieved));
		}

		private void OnDisable()
		{
			EventManager.Disconnect<ObjectiveAchieved>(new EventManager.OnEvent<ObjectiveAchieved>(ReceiveObjectiveAchieved));
		}

		private void ReceiveObjectiveAchieved(ObjectiveAchieved data)
		{
			StartCoroutine(PlayAnimation(Pig.Expressions.Laugh, LaughDelay));
		}

		public override bool CanBeEnclosed()
		{
			return true;
		}

		public override void Initialize()
		{
			CachedRigidbody.linearDamping = 0.5f;
			CachedRigidbody.angularDamping = 1f;
		}

		public override void OnCollisionEnter(Collision collision)
		{
			base.OnCollisionEnter(collision);
			if (collision.relativeVelocity.magnitude >= StunSpeed)
			{
				StartCoroutine(PlayAnimation(Pig.Expressions.Hit, 1f));
				m_starsLoop.Play();
				m_starsTimer = StunSeconds;
			}
			if (collision.relativeVelocity.magnitude > SparkSpeed)
			{
				m_collisionStars.Play();
			}
			if (m_currentExpression == Pig.Expressions.Fear)
			{
				m_collisionSweat.Play();
			}
		}

		public IEnumerator PlayAnimation(Pig.Expressions exp, float time)
		{
			m_isPlayingAnimation = true;
			SetExpression(exp);
			yield return new WaitForSeconds(time);
			m_isPlayingAnimation = false;
			yield break;
		}

		public IEnumerator PlayAnimation(Pig.Expressions exp)
		{
			string animName = ExpressionToAnimationName(exp);
			if (!string.IsNullOrEmpty(animName))
			{
				SpriteAnimation.Animation animation = m_faceAnimation.GetAnimation(animName);
				float animationTime = animation.Frames[animation.Frames.Count - 1].EndTime;
				m_isPlayingAnimation = true;
				SetExpression(exp);
				yield return new WaitForSeconds(animationTime);
				m_isPlayingAnimation = false;
			}
			yield break;
		}

		private void Update()
		{
			if (m_faceRotation)
			{
				Vector3 targetDirection = Vector3.zero;
				if (m_followMouse)
				{
					Camera guiCamera = GuiManager.MainOrHudCamera();
					if (guiCamera == null)
					{
						return;
					}
					Vector3 mouseWorldPosition = guiCamera.ScreenToWorldPoint(InputManager.MousePosition);
					targetDirection = mouseWorldPosition - transform.position;
					targetDirection.z = 0f;
				}
				else
				{
					float wanderPulse = FloatMath.Pow(Mathf.Clamp(Mathf.PerlinNoise(WanderPulseRate * Time.time, WanderPulseRow), 0f, 1f), WanderPulseEasing);
					m_wanderPhase += wanderPulse * Time.deltaTime;
					float noiseX = Mathf.PerlinNoise(m_wanderPhase, WanderRowX);
					float noiseY = Mathf.PerlinNoise(m_wanderPhase, WanderRowY);
					targetDirection = new Vector3(2f * noiseX - 1f, 2f * noiseY - 1f, 0f);
					targetDirection = FloatMath.Pow(targetDirection.magnitude, GazeEasing) * targetDirection.normalized;
				}
				m_faceRotation.SetTargetDirection(targetDirection);
			}
			if (!m_isPlayingAnimation)
			{
				m_blinkTimer -= Time.deltaTime;
				bool blinked = false;
				if (m_blinkTimer <= 0f && m_currentExpression == Pig.Expressions.Normal)
				{
					m_faceAnimation.Play("Blink");
					m_pupilMover.transform.localPosition = PupilJitter * UnityEngine.Random.insideUnitCircle;
					m_blinkTimer = UnityEngine.Random.Range(MinBlinkSeconds, MaxBlinkSeconds);
					blinked = true;
				}
				if (!contraption || !contraption.IsRunning)
				{
					return;
				}
				Pig.Expressions nextExpression = SelectExpression();
				if (!blinked)
				{
					SetExpression(nextExpression);
				}
			}
			if (m_starsLoop.isPlaying)
			{
				if (m_starsTimer > 0f)
				{
					float starsTime = m_starsTimer;
					if (m_starsTimer > 2f)
					{
						starsTime *= 2f;
					}
					m_starsTimer -= Time.deltaTime;
				}
				else
				{
					m_starsLoop.Stop();
				}
			}
			if (!m_faceZFlattened && !GetComponent<Joint>())
			{
				m_faceRotation.ScaleFaceZ(FlatFaceDepth);
				m_faceZFlattened = true;
			}
		}

		private Pig.Expressions SelectExpression()
		{
			Vector3 velocity = CachedRigidbody.linearVelocity;
			Pig.Expressions expression = Pig.Expressions.Normal;
			if (Time.time > m_expressionSetTime + 1f)
			{
				float fearSpeed = velocity.magnitude + FearVerticalWeight * Mathf.Abs(velocity.y);
				if (fearSpeed > m_speedFearThreshold)
				{
					expression = Pig.Expressions.Fear;
				}
				float fallSpeed = -velocity.y;
				if (fallSpeed > m_fallFearThreshold)
				{
					expression = Pig.Expressions.Fear;
				}
			}
			else
			{
				expression = m_currentExpression;
			}
			return expression;
		}

		private string ExpressionToAnimationName(Pig.Expressions exp)
		{
			switch (exp)
			{
				case Pig.Expressions.Normal:
					return "Normal";
				case Pig.Expressions.Laugh:
					return "Laugh";
				case Pig.Expressions.Fear:
					return "Fear_1";
				case Pig.Expressions.Hit:
					return "Hit";
				case Pig.Expressions.Blink:
					return "Blink";
				case Pig.Expressions.Chew:
					return "Chew";
				case Pig.Expressions.WaitForFood:
					return "WaitForFood";
				case Pig.Expressions.Burp:
					return "Burp";
				case Pig.Expressions.Snooze:
					return "Snooze";
				case Pig.Expressions.Panting:
					return "Panting";
			}
			return null;
		}

		public void SetExpression(Pig.Expressions exp)
		{
			if (m_currentExpression != exp)
			{
				AudioSource[] expressionAudio = null;
				switch (exp)
				{
					case Pig.Expressions.Fear:
						expressionAudio = m_fearAudio;
						break;
					case Pig.Expressions.Hit:
						expressionAudio = m_hitAudio;
						break;
				}
				string animationName = ExpressionToAnimationName(exp);
				if (!string.IsNullOrEmpty(animationName))
				{
					m_faceAnimation.Play(animationName);
				}
				if (expressionAudio != null && expressionAudio.Length > 0)
				{
					if (m_currentSound)
					{
						AudioOutput.Stop(m_currentSound);
					}
					m_currentSound = Singleton<AudioManager>.Instance.SpawnOneShotEffect(expressionAudio, transform);
				}
				m_expressionSetTime = Time.time;
				m_currentExpression = exp;
			}
		}

		private IEnumerator PlayEatingAnimationCoroutine(Pig.Expressions exp, float time, Pig.Expressions normalExpression)
		{
			m_isPlayingAnimation = true;
			SetExpression(exp);
			yield return new WaitForSeconds(time);
			m_isPlayingAnimation = false;
			SetExpression(normalExpression);
			yield break;
		}

		public void PlayEatingAnimation(Pig.Expressions expr, float time, Pig.Expressions normalExpression)
		{
			StartCoroutine(PlayEatingAnimationCoroutine(expr, 1f, normalExpression));
		}

		[FormerlySerializedAs("collisionStars")]
		[SerializeField]
		private ParticleSystem m_collisionStars;

		[FormerlySerializedAs("collisionSweat")]
		[SerializeField]
		private ParticleSystem m_collisionSweat;

		[FormerlySerializedAs("sweatLoop")]
		[SerializeField]
		private ParticleSystem m_sweatLoop;

		[FormerlySerializedAs("starsLoop")]
		[SerializeField]
		private ParticleSystem m_starsLoop;

		[FormerlySerializedAs("speedFearThreshold")]
		[SerializeField]
		private float m_speedFearThreshold;

		[FormerlySerializedAs("fallFearThreshold")]
		[SerializeField]
		private float m_fallFearThreshold;

		[FormerlySerializedAs("followMouse")]
		[SerializeField]
		private bool m_followMouse;

		private float m_starsTimer;

		private float m_sweatTimer;

		private FaceRotation m_faceRotation;

		private Transform m_pupilMover;

		private float m_wanderPhase;

		[FormerlySerializedAs("FearAudio")]
		[SerializeField]
		private AudioSource[] m_fearAudio;

		[FormerlySerializedAs("HitAudio")]
		[SerializeField]
		private AudioSource[] m_hitAudio;

		[HideInInspector]
		[SerializeField]
		private Pig.Expressions m_currentExpression;

		[SerializeField]
		private float m_expressionSetTime;

		private SpriteAnimation m_faceAnimation;

		private float m_blinkTimer;

		private bool m_isPlayingAnimation;

		private AudioSource m_currentSound;

		private bool m_faceZFlattened;
	}
}
