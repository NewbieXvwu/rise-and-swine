using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Parts
{
	public class Pig : BasePart
	{
		public bool CheckCameraLimits
		{
			get
			{
				return m_checkCameraLimits;
			}
			set
			{
				m_checkCameraLimits = value;
			}
		}

		public IReadOnlyList<Pig.Expression> ExpressionEntries => m_expressions;

		public float rolledDistance
		{
			get
			{
				return m_rolledDistance;
			}
		}

		public float traveledDistance
		{
			get
			{
				return m_traveledDistance;
			}
		}

		public override bool IsIntegralPart()
		{
			return enclosedInto;
		}

		public override bool CanBeEnclosed()
		{
			return true;
		}

		public override void OnDetach()
		{
			CachedRigidbody.collisionDetectionMode = CollisionDetectionMode.Continuous;
			m_detached = true;
			base.OnDetach();
		}

		public override void PostInitialize()
		{
			CachedRigidbody.collisionDetectionMode = ((!(enclosedInto == null)) ? CollisionDetectionMode.Discrete : CollisionDetectionMode.Continuous);
			base.PostInitialize();
		}

		public override void Awake()
		{
			base.Awake();
			m_visualizationPart = transform.Find("PigVisualization").transform;
			m_faceRotation = m_visualizationPart.Find("Face").GetComponent<FaceRotation>();
			m_faceAnimation = GetComponentInChildren<SpriteAnimation>();
			m_pupilMover = m_visualizationPart.transform.Find("Face").Find("PupilMover");
			m_lookDirectionChangeTime = Time.time + UnityEngine.Random.Range(2f, 4f);
			m_lookAtDraggedPartDistance = UnityEngine.Random.Range(0f, 10f);
			m_stationaryTimer = 0f;
			m_replayPulseDone = false;
			m_chorusFilter = GetComponent<AudioChorusFilter>();
			m_distortionFilter = GetComponent<AudioDistortionFilter>();
			m_echoFilter = GetComponent<AudioEchoFilter>();
			m_highPassFilter = GetComponent<AudioHighPassFilter>();
			m_lowPassFilter = GetComponent<AudioLowPassFilter>();
			m_reverbFilter = GetComponent<AudioReverbFilter>();
		}

		private void OnEnable()
		{
			EventManager.Connect<DraggingPartEvent>(new EventManager.OnEvent<DraggingPartEvent>(ReceiveDraggingPartEvent));
			EventManager.Connect<DragStartedEvent>(new EventManager.OnEvent<DragStartedEvent>(ReceiveDragStartedEvent));
			EventManager.Connect<PartPlacedEvent>(new EventManager.OnEvent<PartPlacedEvent>(ReceivePartPlacedEvent));
			EventManager.Connect<PartRemovedEvent>(new EventManager.OnEvent<PartRemovedEvent>(ReceivePartRemovedEvent));
			EventManager.Connect<ObjectiveAchieved>(new EventManager.OnEvent<ObjectiveAchieved>(ReceiveObjectiveAchieved));
			EventManager.Connect<UserInputEvent>(new EventManager.OnEvent<UserInputEvent>(ReceiveUserInputEvent));
			m_randomBehaviorActive = false;
		}

		private void OnDisable()
		{
			EventManager.Disconnect<DraggingPartEvent>(new EventManager.OnEvent<DraggingPartEvent>(ReceiveDraggingPartEvent));
			EventManager.Disconnect<DragStartedEvent>(new EventManager.OnEvent<DragStartedEvent>(ReceiveDragStartedEvent));
			EventManager.Disconnect<PartPlacedEvent>(new EventManager.OnEvent<PartPlacedEvent>(ReceivePartPlacedEvent));
			EventManager.Disconnect<PartRemovedEvent>(new EventManager.OnEvent<PartRemovedEvent>(ReceivePartRemovedEvent));
			EventManager.Disconnect<ObjectiveAchieved>(new EventManager.OnEvent<ObjectiveAchieved>(ReceiveObjectiveAchieved));
			EventManager.Disconnect<UserInputEvent>(new EventManager.OnEvent<UserInputEvent>(ReceiveUserInputEvent));
		}

		public override void EnsureRigidbody()
		{
			if (CachedRigidbody == null)
			{
				CachedRigidbody = gameObject.AddComponent<Rigidbody>();
			}
			CachedRigidbody.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
			CachedRigidbody.mass = m_mass;
			CachedRigidbody.linearDamping = 0.2f;
			CachedRigidbody.angularDamping = 0.05f;
			CachedRigidbody.collisionDetectionMode = CollisionDetectionMode.Discrete;
			CachedRigidbody.interpolation = GraphicsOptions.ContraptionInterpolation;
		}

		private void OnDestroy()
		{
		}

		private void FixedUpdate()
		{
			if (!contraption || !contraption.IsRunning)
			{
				return;
			}
			float speed = CachedRigidbody.linearVelocity.magnitude;
			const float lowSpeedDampingCutoff = 1f;
			const float defaultLinearDamping = 0.2f;
			if (speed < lowSpeedDampingCutoff)
			{
				const float lowSpeedDampingGain = 2.5f;
				CachedRigidbody.linearDamping = defaultLinearDamping + lowSpeedDampingGain * (lowSpeedDampingCutoff - speed);
				CachedRigidbody.angularDamping = defaultLinearDamping + lowSpeedDampingGain * (lowSpeedDampingCutoff - speed);
			}
			else
			{
				const float defaultAngularDamping = 0.05f;
				CachedRigidbody.linearDamping = defaultLinearDamping;
				CachedRigidbody.angularDamping = defaultAngularDamping;
			}
		}

		public void PrepareForTnt(Vector3 tntPosition, float force)
		{
			if (Vector3.Distance(tntPosition, transform.position) > 1.5f)
			{
				return;
			}
			Joint joint = GetComponent<Joint>();
			if (joint && !contraption.HasSuperGlue)
			{
				Destroy(joint);
				HandleJointBreak(force, true);
			}
			CachedRigidbody.collisionDetectionMode = CollisionDetectionMode.Continuous;
		}

		private void Start()
		{
			m_traveledDistance = GameProgress.GetFloat("traveledDistance", 0f, GameProgress.Location.Local, null);
			m_rolledDistance = GameProgress.GetFloat("rolledDistance", 0f, GameProgress.Location.Local, null);
		}

		private void Update()
		{
			UpdateBuildModeAnimations();
			float noiseX = 0.2f * Mathf.PerlinNoise(0.75f * Time.time, 0f) - 0.1f;
			float noiseY = 0.2f * Mathf.PerlinNoise(0f, 0.75f * Time.time) - 0.1f;
			m_faceRotation.SetTargetDirection(m_lookDirection + new Vector2(noiseX, noiseY));
			m_blinkTimer -= Time.deltaTime;
			bool blinked = false;
			if (m_blinkTimer <= 0f && m_currentExpression == Pig.Expressions.Normal)
			{
				m_faceAnimation.Play("Blink");
				if (m_playerIsDraggingPart)
				{
					m_pupilMover.transform.localPosition = 0.035f * m_lookTargetDirection;
				}
				else
				{
					m_pupilMover.transform.localPosition = 0.04f * UnityEngine.Random.insideUnitCircle;
				}
				m_blinkTimer = UnityEngine.Random.Range(1.5f, 4f);
				blinked = true;
			}
			m_playerIsDraggingPart = false;
			if (!contraption || !contraption.IsRunning)
			{
				return;
			}
			if (enclosedInto == null)
			{
				m_rolledDistance += CachedRigidbody.linearVelocity.magnitude * Time.deltaTime;
			}
			else
			{
				m_traveledDistance += CachedRigidbody.linearVelocity.magnitude * Time.deltaTime;
			}
			m_currentSpeed = CachedRigidbody.linearVelocity.magnitude;
			if (Mathf.Abs(m_currentSpeed - m_previousSpeed) > 5f && !m_isPlayingAnimation)
			{
				PlayAnimation(Pig.Expressions.Hit, 1f);
				m_starsLoop.Play();
				m_starsTimer = 4f;
				m_previousSpeed = m_currentSpeed;
				return;
			}
			m_previousSpeed = m_currentSpeed;
			if (!m_isPlayingAnimation)
			{
				Pig.Expressions selectedExpression = SelectExpression();
				if (!blinked)
				{
					SetExpression(selectedExpression);
				}
			}
			if (!contraption.HasComponentEngine(ConnectedComponent) && contraption.HasPoweredPartsRunning(ConnectedComponent))
			{
				PlayWorkingAnimation();
				if (!m_sweatLoop.isPlaying)
				{
					m_sweatLoop.Play();
				}
			}
			else
			{
				if (m_sweatLoop.isPlaying)
				{
					m_sweatLoop.Stop();
				}
				if (m_visualizationPart.localScale.x > 1.001f || m_visualizationPart.localScale.y > 1.001f || m_visualizationPart.localPosition.y > 0.001f)
				{
					m_visualizationPart.localScale = 0.9f * m_visualizationPart.localScale + 0.1f * Vector3.one;
					m_visualizationPart.localPosition = 0.9f * m_visualizationPart.localPosition + 0.1f * Vector3.zero;
					m_workAnimationTime = 0.5f;
				}
			}
			if (m_starsLoop.isPlaying)
			{
				if (m_starsTimer > 0f)
				{
					float starsRemaining = m_starsTimer;
					if (m_starsTimer > 2f)
					{
						starsRemaining *= 2f;
					}
					m_starsTimer -= Time.deltaTime;
				}
				else
				{
					m_starsLoop.Stop();
				}
			}
			if (!m_replayPulseDone && Singleton<GameManager>.Instance.IsInGame())
			{
				CheckStopped();
			}
			if (!m_faceZFlattened && !GetComponent<Joint>())
			{
				m_faceRotation.ScaleFaceZ(0.01f);
				m_faceZFlattened = true;
			}
		}

		private void CheckStopped()
		{
			if (WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Running)
			{
				return;
			}
			Vector3 pigPosition = transform.position;
			if (Vector3.Distance(pigPosition, m_stationaryCheckPosition) > 0.1f)
			{
				m_stationaryCheckPosition = pigPosition;
				m_stationaryTimer = 0f;
			}
			else
			{
				m_stationaryTimer += Time.deltaTime;
				if (m_stationaryTimer > 5f)
				{
					EventManager.Send<PulseButtonEvent>(new PulseButtonEvent(UIEvent.Type.Building, true));
					m_replayPulseDone = true;
				}
			}
			if (m_checkCameraLimits)
			{
				LevelManager.CameraLimits currentCameraLimits = WPFMonoBehaviour.levelManager.CurrentCameraLimits;
				if (pigPosition.y < currentCameraLimits.TopLeft.y - currentCameraLimits.Size.y || pigPosition.x > currentCameraLimits.TopLeft.x + currentCameraLimits.Size.x * 1.1f || pigPosition.x < currentCameraLimits.TopLeft.x - currentCameraLimits.Size.x * 0.1f)
				{
					EventManager.Send<Pig.PigOutOfBounds>(new Pig.PigOutOfBounds());
				}
			}
		}

		private Pig.Expressions SelectExpression()
		{
			Vector3 velocity = CachedRigidbody.linearVelocity;
			Pig.Expressions expression = Pig.Expressions.Normal;
			if (Time.time > m_expressionSetTime + 1f)
			{
				float funSpeed = velocity.magnitude + 0.3f * Mathf.Abs(velocity.y);
				if (funSpeed > m_speedFunThreshold)
				{
					expression = Pig.Expressions.Grin;
				}
				if (funSpeed > 0.5f * (m_speedFunThreshold + m_speedFearThreshold))
				{
					expression = Pig.Expressions.FearfulGrin;
				}
				if (funSpeed > m_speedFearThreshold)
				{
					expression = Pig.Expressions.Fear;
				}
				if (Time.time - contraption.GetGroundTouchTime(ConnectedComponent) > 0.25f)
				{
					float fallSpeed = -velocity.y;
					if (fallSpeed > m_fallFearThreshold)
					{
						expression = Pig.Expressions.Fear2;
					}
				}
			}
			else
			{
				expression = m_currentExpression;
			}
			return expression;
		}

		private void UpdateBuildModeAnimations()
		{
			if ((!Singleton<GameManager>.Instance.IsInGame() || WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Building) && Singleton<GameManager>.Instance.GetGameState() != GameManager.GameState.KingPigFeeding)
			{
				m_randomBehaviorActive = false;
				return;
			}
			FollowPartDragging();
			m_funLevel *= FloatMath.Pow(0.997f, Time.deltaTime / 0.0166666675f);
			m_fearLevel *= FloatMath.Pow(0.999f, Time.deltaTime / 0.0166666675f);
			if (m_partRemoved)
			{
				m_partRemoved = false;
				GameData.PartReaction partReaction = WPFMonoBehaviour.gameData.GetPartReaction(m_removedPartType);
				if (partReaction != null)
				{
					m_funLevel -= partReaction.fun;
					m_fearLevel -= partReaction.fear;
					m_funLevel = Mathf.Clamp(m_funLevel, 0f, 100f);
					m_fearLevel = Mathf.Clamp(m_fearLevel, 0f, 100f);
				}
			}
			if (m_lookAtDraggedPart)
			{
				m_randomBehaviorActive = false;
				if (m_partPlaced)
				{
					m_partPlaced = false;
					GameData.PartReaction placedPartReaction = WPFMonoBehaviour.gameData.GetPartReaction(m_placedPartType);
					if (placedPartReaction != null)
					{
						m_funLevel += placedPartReaction.fun;
						m_fearLevel += placedPartReaction.fear;
						m_funLevel = Mathf.Clamp(m_funLevel, 0f, 100f);
						m_fearLevel = Mathf.Clamp(m_fearLevel, 0f, 100f);
					}
					if (m_fearLevel < 50f || placedPartReaction.fear == 0f)
					{
						if (UnityEngine.Random.Range(0f, 100f) < m_funLevel && m_expressionSetTime < Time.time - 3f)
						{
							PlayAnimation(Pig.Expressions.Laugh, 1.5f);
						}
					}
					else if (UnityEngine.Random.Range(0f, 100f) < m_fearLevel && m_expressionSetTime < Time.time - 3f)
					{
						PlayAnimation(Pig.Expressions.Fear, 1.5f);
					}
				}
			}
			else
			{
				if (!m_randomBehaviorActive)
				{
					m_randomBehaviorActive = true;
					m_randomLaughTime = Time.time + UnityEngine.Random.Range(5f, 9f);
				}
				if (Time.time >= m_randomLaughTime)
				{
					m_randomLaughTime = Time.time + UnityEngine.Random.Range(5f, 9f);
					if (m_expressionSetTime < Time.time - 3f)
					{
						PlayAnimation(Pig.Expressions.Laugh, 1.5f);
					}
				}
			}
		}

		private void FollowPartDragging()
		{
			if (!m_playerIsDraggingPart && m_partPlacementTime > Time.time - 1.5f)
			{
				m_playerIsDraggingPart = true;
				m_draggingPartPosition = m_partPlacementPosition;
			}
			if (m_playerIsDraggingPart)
			{
				if (!m_lookAtDraggedPart && m_lookAtDraggedPartTimer < 1f && Vector2.Distance(transform.position, m_draggingPartPosition) < m_lookAtDraggedPartDistance)
				{
					m_lookAtDraggedPart = true;
				}
			}
			else
			{
				m_lookAtDraggedPart = false;
			}
			if (m_lookAtDraggedPart)
			{
				m_lookAtDraggedPartTimer += Time.deltaTime;
				if (m_lookAtDraggedPartTimer > 8f)
				{
					m_faceAnimation.Play("Hit");
					m_blinkTimer = 0.2f;
					m_lookAtDraggedPart = false;
				}
				m_lookTargetDirection = m_draggingPartPosition - transform.position;
				if (m_lookTargetDirection.sqrMagnitude > 1f)
				{
					m_lookTargetDirection.Normalize();
				}
				Vector2 lookDelta = m_lookTargetDirection - m_lookDirection;
				m_lookDirection += 8f * Time.deltaTime * lookDelta;
			}
			else
			{
				if (m_lookAtDraggedPartTimer > 0f)
				{
					m_lookAtDraggedPartTimer -= Time.deltaTime;
				}
				if (Time.time > m_lookDirectionChangeTime)
				{
					m_lookDirectionChangeTime = Time.time + UnityEngine.Random.Range(2f, 4f);
					Vector2 randomDirection = UnityEngine.Random.insideUnitCircle;
					if (Vector2.Distance(m_lookTargetDirection, randomDirection) < 0.3f)
					{
						randomDirection = UnityEngine.Random.insideUnitCircle;
					}
					m_lookTargetDirection = FloatMath.Pow(randomDirection.magnitude, 0.2f) * randomDirection.normalized;
				}
				Vector2 lookDelta = m_lookTargetDirection - m_lookDirection;
				m_lookDirection += 2f * Time.deltaTime * lookDelta;
			}
			if (m_playerIsDraggingPart)
			{
				Vector3 pupilTarget = 0.035f * m_lookTargetDirection;
				if (Vector3.Distance(m_pupilMover.transform.localPosition, pupilTarget) > 0.0105000008f)
				{
					Vector3 pupilDelta = pupilTarget - m_pupilMover.transform.localPosition;
					m_pupilMover.transform.localPosition += 4f * Time.deltaTime * pupilDelta;
				}
			}
		}

		private void ReceiveUserInputEvent(UserInputEvent data)
		{
			EventManager.Send<PulseButtonEvent>(new PulseButtonEvent(UIEvent.Type.Building, false));
			m_stationaryTimer = 0f;
		}

		private void ReceiveDraggingPartEvent(DraggingPartEvent data)
		{
			m_playerIsDraggingPart = true;
			m_draggingPartPosition = data.position;
		}

		private void ReceiveDragStartedEvent(DragStartedEvent data)
		{
			m_lookAtDraggedPartDistance = UnityEngine.Random.Range(0f, 10f);
		}

		private void ReceivePartPlacedEvent(PartPlacedEvent data)
		{
			m_partPlacementTime = Time.time;
			m_partPlacementPosition = data.position;
			m_partPlaced = true;
			// The reactions are still looked up by part type until I2-5a of the
			// resource IDs note; an ID without one (a mod's part) is Unknown.
			LegacyPartIds.TryToLegacy(data.partId, out m_placedPartType);
		}

		private void ReceivePartRemovedEvent(PartRemovedEvent data)
		{
			m_partRemoved = true;
			LegacyPartIds.TryToLegacy(data.partId, out m_removedPartType);
		}

		private void ReceiveObjectiveAchieved(ObjectiveAchieved data)
		{
			PlayAnimation(Pig.Expressions.Laugh, 3f);
		}

		public override void OnCollisionEnter(Collision collision)
		{
			base.OnCollisionEnter(collision);
			if (collision.relativeVelocity.magnitude > 2f)
			{
				m_collisionStars.Play();
			}
		}

		public void SetExpression(Pig.Expressions exp)
		{
			if (m_currentExpression != exp)
			{
				switch (exp)
				{
					case Pig.Expressions.Normal:
						m_faceAnimation.Play("Normal");
						break;
					case Pig.Expressions.Laugh:
						m_faceAnimation.Play("Laugh");
						break;
					case Pig.Expressions.Grin:
						m_faceAnimation.Play("Grin");
						break;
					case Pig.Expressions.Fear:
						m_faceAnimation.Play("Fear_1");
						break;
					case Pig.Expressions.Fear2:
						m_faceAnimation.Play("Fear_2");
						break;
					case Pig.Expressions.Hit:
						m_faceAnimation.Play("Hit");
						break;
					case Pig.Expressions.Blink:
						m_faceAnimation.Play("Blink");
						break;
					case Pig.Expressions.FearfulGrin:
						m_faceAnimation.Play("FearfulGrin");
						break;
				}
				if (Singleton<GameManager>.Instance.IsInGame() && WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Building)
				{
					AudioSource[] expressionSounds = m_expressions[(int)exp].Sound;
					if (expressionSounds != null && expressionSounds.Length > 0)
					{
						for (int clipIndex = 0; clipIndex < expressionSounds.Length; clipIndex++)
						{
							expressionSounds[clipIndex].pitch = m_pitch;
						}
						if (m_currentSound)
						{
							AudioOutput.Stop(m_currentSound);
						}
						m_currentSound = ((!m_isSilent) ? Singleton<AudioManager>.Instance.SpawnOneShotEffect(expressionSounds, transform) : null);
						if (m_chorusFilter)
						{
							AudioChorusFilter audioChorusFilter = m_currentSound.gameObject.AddComponent<AudioChorusFilter>();
							audioChorusFilter.dryMix = m_chorusFilter.dryMix;
							audioChorusFilter.wetMix1 = m_chorusFilter.wetMix1;
							audioChorusFilter.wetMix2 = m_chorusFilter.wetMix2;
							audioChorusFilter.wetMix3 = m_chorusFilter.wetMix3;
							audioChorusFilter.delay = m_chorusFilter.delay;
							audioChorusFilter.rate = m_chorusFilter.rate;
							audioChorusFilter.depth = m_chorusFilter.depth;
						}
						if (m_distortionFilter)
						{
							AudioDistortionFilter audioDistortionFilter = m_currentSound.gameObject.AddComponent<AudioDistortionFilter>();
							audioDistortionFilter.distortionLevel = m_distortionFilter.distortionLevel;
						}
						if (m_echoFilter)
						{
							AudioEchoFilter audioEchoFilter = m_currentSound.gameObject.AddComponent<AudioEchoFilter>();
							audioEchoFilter.delay = m_echoFilter.delay;
							audioEchoFilter.decayRatio = m_echoFilter.decayRatio;
							audioEchoFilter.wetMix = m_echoFilter.wetMix;
							audioEchoFilter.dryMix = m_echoFilter.dryMix;
						}
						if (m_highPassFilter)
						{
							AudioHighPassFilter audioHighPassFilter = m_currentSound.gameObject.AddComponent<AudioHighPassFilter>();
							audioHighPassFilter.cutoffFrequency = m_highPassFilter.cutoffFrequency;
							audioHighPassFilter.highpassResonanceQ = m_highPassFilter.highpassResonanceQ;
						}
						if (m_lowPassFilter)
						{
							AudioLowPassFilter audioLowPassFilter = m_currentSound.gameObject.AddComponent<AudioLowPassFilter>();
							audioLowPassFilter.cutoffFrequency = m_lowPassFilter.cutoffFrequency;
							audioLowPassFilter.lowpassResonanceQ = m_lowPassFilter.lowpassResonanceQ;
						}
						if (m_reverbFilter)
						{
							AudioReverbFilter audioReverbFilter = m_currentSound.gameObject.AddComponent<AudioReverbFilter>();
							if (m_reverbFilter.reverbPreset == AudioReverbPreset.User)
							{
								audioReverbFilter.dryLevel = m_reverbFilter.dryLevel;
								audioReverbFilter.room = m_reverbFilter.room;
								audioReverbFilter.roomHF = m_reverbFilter.roomHF;
								audioReverbFilter.roomLF = m_reverbFilter.roomLF;
								audioReverbFilter.decayTime = m_reverbFilter.decayTime;
								audioReverbFilter.decayHFRatio = m_reverbFilter.decayHFRatio;
								audioReverbFilter.reflectionsLevel = m_reverbFilter.reflectionsLevel;
								audioReverbFilter.reflectionsDelay = m_reverbFilter.reflectionsDelay;
								audioReverbFilter.hfReference = m_reverbFilter.hfReference;
								audioReverbFilter.lfReference = m_reverbFilter.lfReference;
								audioReverbFilter.diffusion = m_reverbFilter.diffusion;
								audioReverbFilter.density = m_reverbFilter.density;
							}
							else
							{
								audioReverbFilter.reverbPreset = m_reverbFilter.reverbPreset;
							}
						}
					}
				}
				m_expressionSetTime = Time.time;
				m_currentExpression = exp;
			}
		}

		public void PlayAnimation(Pig.Expressions exp, float time)
		{
			StartCoroutine(AnimationCoroutine(exp, time));
		}

		private IEnumerator AnimationCoroutine(Pig.Expressions exp, float time)
		{
			m_isPlayingAnimation = true;
			SetExpression(exp);
			yield return new WaitForSeconds(time);
			SetExpression(Pig.Expressions.Normal);
			m_isPlayingAnimation = false;
			yield break;
		}

		private void PlayWorkingAnimation()
		{
			if (!m_detached)
			{
				m_workAnimationTime += Time.deltaTime;
				m_visualizationPart.localScale = new Vector3(Mathf.PingPong(m_workAnimationTime * 0.2f + 0.1f, 0.1f) + 1f, Mathf.PingPong(m_workAnimationTime * 0.2f, 0.1f) + 0.9f, 1f);
				m_visualizationPart.localPosition = new Vector3(0f, -Mathf.PingPong(m_workAnimationTime * 0.2f + 0.1f, 0.1f), 0f);
			}
		}

		protected override void OnTouch()
		{
			contraption.ActivateAllPoweredParts(ConnectedComponent);
		}

		[SerializeField]
		private Pig.Expression[] m_expressions;

		[FormerlySerializedAs("fallFearThreshold")]
		[SerializeField]
		private float m_fallFearThreshold;

		[FormerlySerializedAs("speedFunThreshold")]
		[SerializeField]
		private float m_speedFunThreshold;

		[FormerlySerializedAs("speedFearThreshold")]
		[SerializeField]
		private float m_speedFearThreshold;

		[HideInInspector]
		[SerializeField]
		private Pig.Expressions m_currentExpression;

		[SerializeField]
		private float m_expressionSetTime;

		private AudioSource m_currentSound;

		private float m_blinkTimer;

		private bool m_isPlayingAnimation;

		private Transform m_visualizationPart;

		private SpriteAnimation m_faceAnimation;

		private Transform m_pupilMover;

		[FormerlySerializedAs("collisionStars")]
		[SerializeField]
		private ParticleSystem m_collisionStars;

		[FormerlySerializedAs("sweatLoop")]
		[SerializeField]
		private ParticleSystem m_sweatLoop;

		[FormerlySerializedAs("starsLoop")]
		[SerializeField]
		private ParticleSystem m_starsLoop;

		[SerializeField]
		private bool m_isSilent;

		[Range(0f, 2f)]
		[SerializeField]
		private float m_pitch = 1f;

		private float m_starsTimer;

		private float m_rolledDistance;

		private float m_traveledDistance;

		private FaceRotation m_faceRotation;

		private Vector2 m_lookDirection;

		private Vector2 m_lookTargetDirection;

		private float m_lookDirectionChangeTime;

		private bool m_playerIsDraggingPart;

		private Vector3 m_draggingPartPosition;

		private bool m_lookAtDraggedPart;

		private float m_lookAtDraggedPartDistance;

		private float m_lookAtDraggedPartTimer;

		private Vector3 m_partPlacementPosition;

		private float m_partPlacementTime;

		private bool m_partPlaced;

		private BasePart.PartType m_placedPartType;

		private bool m_partRemoved;

		private BasePart.PartType m_removedPartType;

		private float m_funLevel;

		private float m_fearLevel;

		private bool m_randomBehaviorActive;

		private float m_randomLaughTime;

		private Vector3 m_stationaryCheckPosition;

		private float m_stationaryTimer;

		private bool m_replayPulseDone;

		private bool m_faceZFlattened;

		private float m_workAnimationTime = 0.5f;

		private bool m_detached;

		private bool m_checkCameraLimits = true;

		private AudioChorusFilter m_chorusFilter;

		private AudioDistortionFilter m_distortionFilter;

		private AudioEchoFilter m_echoFilter;

		private AudioHighPassFilter m_highPassFilter;

		private AudioLowPassFilter m_lowPassFilter;

		private AudioReverbFilter m_reverbFilter;

		private float m_currentSpeed;

		private float m_previousSpeed;

		public enum Expressions
		{
			Normal,
			Laugh,
			Grin,
			Fear,
			Fear2,
			Hit,
			Blink,
			FearfulGrin,
			Chew,
			WaitForFood,
			Burp,
			Snooze,
			Panting,
			MAX
		}

		[Serializable]
		public class Expression
		{
			public Pig.Expressions type;

			public Texture texture;

			[FormerlySerializedAs("sound")]
			public AudioSource[] Sound;
		}

		public class PigOutOfBounds : EventManager.Event
		{
		}
	}
}
