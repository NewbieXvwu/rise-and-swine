using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Presentation;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class BasePart : WPFMonoBehaviour
	{
		public bool VisibleOnPartListBeforeUnlocking
		{
			get
			{
				return CustomizationManager.IsPartUnlocked(this) || (craftable && lootCrateReward);
			}
		}

		public bool JointPreprocessing
		{
			get
			{
				return m_jointPreprocessing;
			}
		}

		public virtual Vector3 Position
		{
			get
			{
				return transform.position;
			}
		}

		/// <summary>
		/// This part's resource ID, read from its part type each time. Balloon
		/// and Sandbag rewrite the identity of a placed part in Initialize
		/// (Balloons2 becomes Balloon), so this is the placed part's identity
		/// at run time, not the ID of the prefab it came from.
		/// </summary>
		/// <remarks>
		/// The setter writes the part type, the serialized field Instantiate
		/// copies, so a copy made after the rewrite starts with the rewritten
		/// identity. An ID without a part type cannot be stored before I2-7 of
		/// the resource IDs note: it logs an error and leaves the part as it was.
		/// </remarks>
		public ResourceId Id
		{
			get
			{
				return LegacyPartIds.ToId(m_partType);
			}
			protected set
			{
				if (!LegacyPartIds.TryToLegacy(value, out BasePart.PartType partType))
				{
					Debug.LogError($"{name}: '{value}' has no part type to store; the part stays {m_partType}.");
					return;
				}
				m_partType = partType;
			}
		}

		public virtual BasePart.JointConnectionStrength GetJointConnectionStrength()
		{
			return m_jointConnectionStrength;
		}

		public static ResourceId BaseType(ResourceId id)
		{
			if (id == PartIds.Balloons2)
			{
				return PartIds.Balloon;
			}
			if (id == PartIds.Balloons3)
			{
				return PartIds.Balloon;
			}
			if (id == PartIds.Sandbag2)
			{
				return PartIds.Sandbag;
			}
			if (id != PartIds.Sandbag3)
			{
				return id;
			}
			return PartIds.Sandbag;
		}

		/// <summary>
		/// <see cref="BaseType(ResourceId)" /> for the callers that still hold a
		/// part type until their I2-5 step of the resource IDs note: the menu
		/// contraption, and the I2-1b per-value sample (PartSampleTestSupport).
		/// </summary>
		public static BasePart.PartType BaseType(BasePart.PartType type)
		{
			ResourceId id = LegacyPartIds.ToId(type);
			// Unknown, and MAX after the error ToId logs, have no ID. Neither is a
			// balloon or a sandbag, so each stays its own base type, as before.
			if (id == ResourceId.None)
			{
				return type;
			}
			LegacyPartIds.TryToLegacy(BaseType(id), out BasePart.PartType baseType);
			return baseType;
		}

		public AudioManager.AudioMaterial AudioMaterial
		{
			get
			{
				return audioMaterial;
			}
		}

		public Contraption contraption
		{
			get
			{
				return m_contraption;
			}
			set
			{
				m_contraption = value;
			}
		}

		public int ConnectedComponent
		{
			get
			{
				return m_connectedComponent;
			}
			set
			{
				m_connectedComponent = value;
			}
		}

		public int SearchConnectedComponent
		{
			get
			{
				return m_searchConnectedComponent;
			}
			set
			{
				m_searchConnectedComponent = value;
			}
		}

		public BasePart enclosedPart
		{
			get
			{
				return m_enclosedPart;
			}
			set
			{
				m_enclosedPart = value;
				if (value)
				{
					value.enclosedInto = this;
				}
			}
		}

		public BasePart enclosedInto
		{
			get
			{
				return m_enclosedInto;
			}
			set
			{
				m_enclosedInto = value;
			}
		}

		public Vector3 WindVelocity
		{
			get
			{
				return m_windVelocity;
			}
			set
			{
				m_windVelocity = value;
			}
		}

		public bool valid
		{
			get
			{
				return m_valid;
			}
			set
			{
				m_valid = value;
			}
		}

		public virtual void Awake()
		{
			m_valid = true;
			m_spriteManager = GetComponent<SpriteManager>();
			BasePart.m_groundLayer = LayerMask.NameToLayer("Ground");
			BasePart.m_iceGroundLayer = LayerMask.NameToLayer("IceGround");
		}

		public virtual void Initialize()
		{
		}

		public virtual void InitializeEngine()
		{
		}

		public virtual bool CanBeEnabled()
		{
			return false;
		}

		public virtual bool HasOnOffToggle()
		{
			return false;
		}

		public virtual bool IsEnabled()
		{
			return false;
		}

		public virtual void SetEnabled(bool enabled)
		{
		}

		public virtual bool IsPowered()
		{
			return m_powerConsumption > 0f;
		}

		public bool IsEngine()
		{
			return m_enginePower > 0f;
		}

		public virtual BasePart.Direction EffectDirection()
		{
			return BasePart.Direction.Right;
		}

		public virtual BasePart.GridRotation AutoAlignRotation(BasePart.JointConnectionDirection target)
		{
			if (m_jointConnectionDirection == BasePart.JointConnectionDirection.None)
			{
				return BasePart.RotationTo(m_customJointConnectionDirection, target);
			}
			return BasePart.RotationTo(m_jointConnectionDirection, target);
		}

		public bool HasTag(string tag)
		{
			return tags != null && tags.Contains(tag);
		}

		public bool IsFlipped()
		{
			return m_flipped;
		}

		public void SetFlipped(bool flipped)
		{
			m_flipped = flipped;
			if (m_flipped)
			{
				transform.localRotation = Quaternion.AngleAxis(180f, Vector3.up);
			}
			else
			{
				transform.localRotation = Quaternion.identity;
			}
			OnFlipped();
		}

		public static BasePart.Direction ConvertDirection(BasePart.JointConnectionDirection direction)
		{
			return (BasePart.Direction)(direction - 1);
		}

		public static bool IsDirection(BasePart.JointConnectionDirection direction)
		{
			return direction == BasePart.JointConnectionDirection.Left || direction == BasePart.JointConnectionDirection.Right || direction == BasePart.JointConnectionDirection.Up || direction == BasePart.JointConnectionDirection.Down;
		}

		public BasePart.JointConnectionDirection GetJointConnectionDirection()
		{
			return GlobalJointConnectionDirection(m_jointConnectionDirection);
		}

		public BasePart.JointConnectionDirection GetCustomJointConnectionDirection()
		{
			return GlobalJointConnectionDirection(m_customJointConnectionDirection);
		}

		public JointConnectionDirection GlobalJointConnectionDirection(JointConnectionDirection localDirection)
		{
			if (localDirection == BasePart.JointConnectionDirection.Any || localDirection == BasePart.JointConnectionDirection.None)
			{
				return localDirection;
			}
			JointConnectionDirection jointConnectionDirection = localDirection;
			if (localDirection == BasePart.JointConnectionDirection.LeftAndRight)
			{
				if (m_gridRotation == BasePart.GridRotation.Deg_90 || m_gridRotation == BasePart.GridRotation.Deg_270)
				{
					jointConnectionDirection = BasePart.JointConnectionDirection.UpAndDown;
				}
			}
			else if (localDirection == BasePart.JointConnectionDirection.UpAndDown)
			{
				if (m_gridRotation == BasePart.GridRotation.Deg_90 || m_gridRotation == BasePart.GridRotation.Deg_270)
				{
					jointConnectionDirection = BasePart.JointConnectionDirection.LeftAndRight;
				}
			}
			else
			{
				const int cardinalDirectionCount = 4;
				jointConnectionDirection = (JointConnectionDirection)(((int)(localDirection - 1) + (int)m_gridRotation) % cardinalDirectionCount + 1);
			}
			if (m_flipped)
			{
				if (jointConnectionDirection == BasePart.JointConnectionDirection.Left)
				{
					return BasePart.JointConnectionDirection.Right;
				}
				if (jointConnectionDirection == BasePart.JointConnectionDirection.Right)
				{
					return BasePart.JointConnectionDirection.Left;
				}
			}
			return jointConnectionDirection;
		}

		public static BasePart.Direction InverseDirection(BasePart.Direction direction)
		{
			switch (direction)
			{
				case BasePart.Direction.Right:
					return BasePart.Direction.Left;
				case BasePart.Direction.Up:
					return BasePart.Direction.Down;
				case BasePart.Direction.Left:
					return BasePart.Direction.Right;
				case BasePart.Direction.Down:
					return BasePart.Direction.Up;
				default:
					return BasePart.Direction.Right;
			}
		}

		public bool CanConnectTo(BasePart.Direction direction)
		{
			switch (GetJointConnectionDirection())
			{
				case BasePart.JointConnectionDirection.Any:
					return true;
				case BasePart.JointConnectionDirection.Right:
					return direction == BasePart.Direction.Right;
				case BasePart.JointConnectionDirection.Up:
					return direction == BasePart.Direction.Up;
				case BasePart.JointConnectionDirection.Left:
					return direction == BasePart.Direction.Left;
				case BasePart.JointConnectionDirection.Down:
					return direction == BasePart.Direction.Down;
				case BasePart.JointConnectionDirection.LeftAndRight:
					return direction == BasePart.Direction.Left || direction == BasePart.Direction.Right;
				case BasePart.JointConnectionDirection.UpAndDown:
					return direction == BasePart.Direction.Up || direction == BasePart.Direction.Down;
				case BasePart.JointConnectionDirection.None:
					return false;
				default:
					return false;
			}
		}

		public bool CanCustomConnectTo(BasePart.Direction direction)
		{
			switch (GetCustomJointConnectionDirection())
			{
				case BasePart.JointConnectionDirection.Any:
					return true;
				case BasePart.JointConnectionDirection.Right:
					return direction == BasePart.Direction.Right;
				case BasePart.JointConnectionDirection.Up:
					return direction == BasePart.Direction.Up;
				case BasePart.JointConnectionDirection.Left:
					return direction == BasePart.Direction.Left;
				case BasePart.JointConnectionDirection.Down:
					return direction == BasePart.Direction.Down;
				case BasePart.JointConnectionDirection.LeftAndRight:
					return direction == BasePart.Direction.Left || direction == BasePart.Direction.Right;
				case BasePart.JointConnectionDirection.UpAndDown:
					return direction == BasePart.Direction.Up || direction == BasePart.Direction.Down;
				case BasePart.JointConnectionDirection.None:
					return false;
				default:
					return false;
			}
		}

		public static Direction Rotate(Direction direction, GridRotation rotation)
		{
			const int cardinalDirectionCount = 4;
			return (Direction)(((int)direction + (int)rotation) % cardinalDirectionCount);
		}

		public static Direction RotateWithEightDirections(Direction direction, GridRotation rotation)
		{
			const int directionCountWithDiagonals = 8;
			return (Direction)(((int)direction + (int)rotation) % directionCountWithDiagonals);
		}

		public static GridRotation RotationTo(JointConnectionDirection source, JointConnectionDirection target)
		{
			if (source == BasePart.JointConnectionDirection.Any || target == BasePart.JointConnectionDirection.Any || source == BasePart.JointConnectionDirection.None || target == BasePart.JointConnectionDirection.None)
			{
				return BasePart.GridRotation.Deg_0;
			}
			if (source == BasePart.JointConnectionDirection.LeftAndRight)
			{
				if (target == BasePart.JointConnectionDirection.UpAndDown || target == BasePart.JointConnectionDirection.Up || target == BasePart.JointConnectionDirection.Down)
				{
					return BasePart.GridRotation.Deg_90;
				}
				return BasePart.GridRotation.Deg_0;
			}
			else
			{
				if (source != BasePart.JointConnectionDirection.UpAndDown)
				{
					const int cardinalDirectionCount = 4;
					int num = target - source;
					return (GridRotation)((num + cardinalDirectionCount) % cardinalDirectionCount);
				}
				if (target == BasePart.JointConnectionDirection.LeftAndRight || target == BasePart.JointConnectionDirection.Left || target == BasePart.JointConnectionDirection.Right)
				{
					return BasePart.GridRotation.Deg_90;
				}
				return BasePart.GridRotation.Deg_0;
			}
		}

		public float GetRotationAngle(BasePart.GridRotation rotation)
		{
			switch (rotation)
			{
				case BasePart.GridRotation.Deg_0:
					return 0f;
				case BasePart.GridRotation.Deg_90:
					return 90f;
				case BasePart.GridRotation.Deg_180:
					return 180f;
				case BasePart.GridRotation.Deg_270:
					return 270f;
				case BasePart.GridRotation.Deg_45:
					return 45f;
				case BasePart.GridRotation.Deg_135:
					return 135f;
				case BasePart.GridRotation.Deg_225:
					return 225f;
				case BasePart.GridRotation.Deg_315:
					return 315f;
				default:
					return 0f;
			}
		}

		public virtual void SetRotation(BasePart.GridRotation rotation)
		{
			m_gridRotation = rotation;
			transform.localRotation = Quaternion.AngleAxis(GetRotationAngle(rotation), Vector3.forward);
		}

		public void RotateClockwise()
		{
			switch (m_gridRotation)
			{
				case BasePart.GridRotation.Deg_0:
					if (!m_eightWay)
					{
						SetRotation(BasePart.GridRotation.Deg_270);
					}
					else
					{
						SetRotation(BasePart.GridRotation.Deg_315);
					}
					break;
				case BasePart.GridRotation.Deg_90:
					if (!m_eightWay)
					{
						SetRotation(BasePart.GridRotation.Deg_0);
					}
					else
					{
						SetRotation(BasePart.GridRotation.Deg_45);
					}
					break;
				case BasePart.GridRotation.Deg_180:
					if (!m_eightWay)
					{
						SetRotation(BasePart.GridRotation.Deg_90);
					}
					else
					{
						SetRotation(BasePart.GridRotation.Deg_135);
					}
					break;
				case BasePart.GridRotation.Deg_270:
					if (!m_eightWay)
					{
						SetRotation(BasePart.GridRotation.Deg_180);
					}
					else
					{
						SetRotation(BasePart.GridRotation.Deg_225);
					}
					break;
				case BasePart.GridRotation.Deg_45:
					SetRotation(BasePart.GridRotation.Deg_0);
					break;
				case BasePart.GridRotation.Deg_135:
					SetRotation(BasePart.GridRotation.Deg_90);
					break;
				case BasePart.GridRotation.Deg_225:
					SetRotation(BasePart.GridRotation.Deg_180);
					break;
				case BasePart.GridRotation.Deg_315:
					SetRotation(BasePart.GridRotation.Deg_270);
					break;
			}
		}

		public virtual bool IsInInteractiveRadius(Vector3 position)
		{
			Vector3 position2 = transform.position - CachedRigidbody.linearVelocity * Time.deltaTime;
			position2.z = 0f;
			return Vector3.Distance(position2, position) <= m_interactiveRadius;
		}

		public void ProcessTouch()
		{
			if (!WPFMonoBehaviour.levelManager || WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Running)
			{
				OnTouch();
				OnTouch(false, Vector3.zero);
			}
		}

		public void ProcessTouch(Vector3 touchPosition)
		{
			if (!WPFMonoBehaviour.levelManager || WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Running)
			{
				OnTouch();
				OnTouch(true, touchPosition);
			}
		}

		protected virtual void OnTouch()
		{
		}

		protected virtual void OnTouch(bool hasPosition, Vector3 touchPosition)
		{
		}

		public virtual void OnCollisionEnter(Collision c)
		{
			BasePart component = c.collider.GetComponent<BasePart>();
			if ((c.gameObject.layer == BasePart.m_groundLayer || c.gameObject.CompareTag("Ground")) && contraption.IsConnectedToPig(this, CachedCollider))
			{
				m_lastTimeTouchedGround = Time.time;
				contraption.SetTouchingGround(true);
			}
			if (c.gameObject.layer == BasePart.m_groundLayer || c.gameObject.CompareTag("Ground"))
			{
				m_isOnGround = true;
			}
			if (component && component.ConnectedComponent == ConnectedComponent)
			{
				return;
			}
			m_isOnIce = c.gameObject.CompareTag("IceSurface");
			PlayCollisionAudio(this, c);
			const float collisionParticleCooldown = 0.25f;
			if (Time.time - BasePart.m_lastCollisionParticleTime > collisionParticleCooldown)
			{
				int num = c.contactCount;
				for (int i = 0; i < num; i++)
				{
					ContactPoint contactPoint = c.GetContact(i);
					if (contactPoint.otherCollider.CompareTag("Untagged") && CachedRigidbody)
					{
						BasePart.m_lastCollisionParticleTime = Time.time;
						WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_dustParticles, transform.position - Vector3.forward, false);
						float num2 = Vector3.Dot(CachedRigidbody.GetPointVelocity(contactPoint.point), contactPoint.normal);
						if (m_breakVelocity > 0f && num2 > m_breakVelocity && !m_broken)
						{
							OnBreak();
							m_broken = true;
						}
						break;
					}
				}
			}
		}

		public virtual void OnCollisionStay(Collision c)
		{
			if (c.gameObject.layer == BasePart.m_groundLayer || c.gameObject.layer == BasePart.m_iceGroundLayer)
			{
				m_lastTimeTouchedGround = Time.time;
				m_contraption.SetGroundTouchTime(this);
			}
		}

		public virtual void OnCollisionExit(Collision c)
		{
			if (c.gameObject.layer == BasePart.m_iceGroundLayer)
			{
				m_isOnIce = false;
			}
			if (c.gameObject.layer == BasePart.m_groundLayer || c.gameObject.CompareTag("Ground"))
			{
				m_isOnGround = false;
			}
		}

		protected void LateUpdate()
		{
			UpdateSoundEffect();
		}

		public void PlayCollisionAudio(BasePart collisionPart, Collision collisionData)
		{
			const float minRelativeSpeedForAudio = 2.5f;
			if (collisionData.relativeVelocity.magnitude < minRelativeSpeedForAudio)
			{
				return;
			}
			AudioSource[] array = null;
			AudioSource[] array2 = null;
			AudioManager.AudioMaterial audioMaterial = collisionPart.AudioMaterial;
			if (audioMaterial != AudioManager.AudioMaterial.Metal)
			{
				if (audioMaterial != AudioManager.AudioMaterial.Wood)
				{
					array = null;
					array2 = null;
				}
				else
				{
					array = WPFMonoBehaviour.gameData.commonAudioCollection.collisionWoodHit;
					array2 = WPFMonoBehaviour.gameData.commonAudioCollection.collisionWoodDamage;
				}
			}
			else
			{
				array = WPFMonoBehaviour.gameData.commonAudioCollection.collisionMetalHit;
				array2 = WPFMonoBehaviour.gameData.commonAudioCollection.collisionMetalDamage;
			}
			float num = 1f;
			if (this is GoldenPig)
			{
				array = WPFMonoBehaviour.gameData.commonAudioCollection.goldenPigHit;
				array2 = array;
				const float goldenPigImpactSpeedMultiplier = 1.5f;
				num = goldenPigImpactSpeedMultiplier;
			}
			if (array != null && array2 != null)
			{
				float num2 = 0f;
				Vector3 soundPosition = Vector3.zero;
				for (int i = 0; i < collisionData.contactCount; i++)
				{
					ContactPoint contactPoint = collisionData.GetContact(i);
					float num3 = Vector3.Dot(collisionData.relativeVelocity, contactPoint.normal);
					if (num3 > num2)
					{
						num2 = num3 * num;
						soundPosition = contactPoint.point;
					}
				}
				const float damageSoundImpactSpeed = 8f;
				const float hitSoundImpactSpeed = 2.5f;
				if (num2 > damageSoundImpactSpeed)
				{
					Singleton<AudioManager>.Instance.SpawnOneShotEffect(array2, soundPosition);
				}
				else if (num2 > hitSoundImpactSpeed)
				{
					AudioSource audioSource = Singleton<AudioManager>.Instance.SpawnOneShotEffect(array, soundPosition);
					if (audioSource)
					{
						const float hitVolumeSpeedOffset = 2f;
						const float hitVolumeSpeedRange = 8f;
						audioSource.volume = (num2 - hitVolumeSpeedOffset) / hitVolumeSpeedRange;
					}
				}
			}
		}

		public void PlayBreakAudio(BasePart breakingPart)
		{
			AudioManager.AudioMaterial audioMaterial = breakingPart.AudioMaterial;
			AudioSource[] array;
			if (audioMaterial != AudioManager.AudioMaterial.Metal)
			{
				if (audioMaterial != AudioManager.AudioMaterial.Wood)
				{
					array = null;
				}
				else
				{
					array = WPFMonoBehaviour.gameData.commonAudioCollection.collisionWoodDestroy;
				}
			}
			else
			{
				array = WPFMonoBehaviour.gameData.commonAudioCollection.collisionMetalBreak;
			}
			if (array != null)
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(array, breakingPart.transform.position);
			}
		}

		public virtual void PostInitialize()
		{
			AddShineEffect();
		}

		public virtual void PrePlaced()
		{
			for (int i = 0; i < tags.Count; i++)
			{
				if (tags[i] == "Alien_part")
				{
					GameObject gameObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_alienPartParticles);
					gameObject.transform.parent = transform;
					gameObject.transform.localPosition = Vector3.back * 0.1f;
					gameObject.transform.localRotation = Quaternion.identity;
					ParticleSystem.MainModule main = gameObject.GetComponent<ParticleSystem>().main;
					main.startDelayMultiplier = UnityEngine.Random.Range(0f, 2f);
				}
			}
			if (WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode && Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite.Id == Id && Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite.m_partTier == m_partTier)
			{
				GameObject gameObject2 = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_heartParticles);
				gameObject2.transform.parent = transform;
				gameObject2.transform.localPosition = Vector3.back;
				gameObject2.transform.localRotation = Quaternion.identity;
			}
		}

		private void AddShineEffect()
		{
			if (WPFMonoBehaviour.levelManager != null && HasTag("Gold"))
			{
				SpriteShineEffect.AddOneTimeShine(gameObject);
			}
		}

		public static Vector3 GetDirectionVector(BasePart.Direction direction)
		{
			switch (direction)
			{
				case BasePart.Direction.Right:
					return Vector3.right;
				case BasePart.Direction.Up:
					return Vector3.up;
				case BasePart.Direction.Left:
					return -Vector3.right;
				case BasePart.Direction.Down:
					return -Vector3.up;
				default:
					return Vector3.up;
			}
		}

		public virtual bool IsIntegralPart()
		{
			return true;
		}

		public virtual bool CanEncloseParts()
		{
			return false;
		}

		public virtual bool CanBeEnclosed()
		{
			return false;
		}

		public virtual bool IsPartOfChassis()
		{
			return false;
		}

		public virtual BasePart.JointConnectionType GetJointConnectionType()
		{
			return m_jointConnectionType;
		}

		public virtual bool ValidatePart()
		{
			return true;
		}

		public virtual void EnsureRigidbody()
		{
			if (CachedRigidbody == null)
			{
				CachedRigidbody = gameObject.AddComponent<Rigidbody>();
			}
			const RigidbodyConstraints planarConstraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
			const float defaultLinearDamping = 0.2f;
			const float defaultAngularDamping = 0.05f;
			CachedRigidbody.constraints = planarConstraints;
			CachedRigidbody.mass = m_mass;
			CachedRigidbody.linearDamping = defaultLinearDamping;
			CachedRigidbody.angularDamping = defaultAngularDamping;
			CachedRigidbody.useGravity = true;
			CachedRigidbody.interpolation = GraphicsOptions.ContraptionInterpolation;
			if (gameObject.layer == LayerMask.NameToLayer("Default") || gameObject.layer == LayerMask.NameToLayer("Contraption"))
			{
				gameObject.layer = LayerMask.NameToLayer("Contraption");
				for (int i = 0; i < transform.childCount; i++)
				{
					transform.GetChild(i).gameObject.layer = LayerMask.NameToLayer("Contraption");
				}
			}
		}

		public virtual Joint CustomConnectToPart(BasePart part)
		{
			return null;
		}

		public virtual void OnChangeConnections()
		{
			if (m_jointConnectionDirection != BasePart.JointConnectionDirection.Any && m_jointConnectionDirection != BasePart.JointConnectionDirection.None && !contraption.CanConnectTo(this, GetJointConnectionDirection()))
			{
				contraption.AutoAlign(this);
			}
			ChangeVisualConnections();
		}

		public virtual void ChangeVisualConnections()
		{
		}

		public void OnEnclosedPartDetached()
		{
		}

		public virtual void OnDetach()
		{
		}

		protected virtual void OnJointBreak(float breakForce)
		{
			HandleJointBreak(breakForce, true);
		}

		protected virtual void OnFlipped()
		{
		}

		public void HandleJointBreak(float breakForce, bool playEffects = true)
		{
			// Contraption shifts the flags before processing this detach on its next pass.
			const int deferredJointDetachFlag = 2;
			contraption.m_jointDetached |= deferredJointDetachFlag;
			if (playEffects)
			{
				PlayBreakAudio(this);
				Vector3 position = transform.position;
				Vector3 normalized = CachedRigidbody.linearVelocity.normalized;
				GameObject sprite = (Id != PartIds.WoodenFrame && Id != PartIds.Pig) ? WPFMonoBehaviour.gameData.m_snapSprite : WPFMonoBehaviour.gameData.m_krakSprite;
				WPFMonoBehaviour.effectManager.ShowBreakEffect(sprite, position - 2f * normalized + new Vector3(0f, 0f, -10f), Quaternion.AngleAxis(UnityEngine.Random.Range(-30f, 30f), Vector3.forward));
			}
		}

		public virtual void OnBreak()
		{
		}

		protected virtual void UpdateSoundEffect()
		{
			if (!CachedRigidbody)
			{
				return;
			}
			float num = Mathf.Abs(CachedRigidbody.linearVelocity.magnitude);
			float num2 = 1f;
			float num3 = 10f;
			const float maxSlideVolume = 0.25f;
			if (m_isOnIce && num > num2)
			{
				if (!m_slidingSound)
				{
					SpawnSlidingSound();
				}
				if (m_slidingSound)
				{
					m_slidingSound.volume = maxSlideVolume * (Mathf.Clamp(num, num2, num3) / num3);
				}
			}
			else if (m_slidingSound)
			{
				const float slideSoundGroundContactWindow = 0.4f;
				const float slideSoundFadeDuration = 0.3f;
				if (Time.time - m_lastTimeTouchedGround < slideSoundGroundContactWindow)
				{
					m_slidingSound.volume = maxSlideVolume * Mathf.Clamp01(1f - (Time.time - m_lastTimeTouchedGround) / slideSoundFadeDuration);
				}
				else
				{
					m_slidingSound.volume = 0f;
				}
			}
		}

		private void SpawnSlidingSound()
		{
			if (m_slidingSound)
			{
				AudioOutput.Stop(m_slidingSound);
			}
			m_slidingSound = Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.partSlideOnIceLoop, transform);
			if (m_slidingSound)
			{
				m_slidingSound.volume = 0f;
			}
		}

		public string GetAnalyticsName()
		{
			return name;
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			BasePart.m_lastCollisionParticleTime = 0f;
			BasePart.m_groundLayer = -1;
			BasePart.m_iceGroundLayer = -1;
		}

		private static float m_lastCollisionParticleTime;

		protected static int m_groundLayer = -1;

		protected static int m_iceGroundLayer = -1;

		protected bool m_isOnGround;

		[SerializeField]
		private bool m_jointPreprocessing;

		public bool m_eightWay;

		public int m_coordX;

		public int m_coordY;

		public float m_mass = 1f;

		public float m_interactiveRadius = 0.5f;

		public float m_breakVelocity;

		public float m_powerConsumption;

		public float m_enginePower;

		public float m_ZOffset;

		public int customPartIndex;

		public bool craftable = true;

		public bool lootCrateReward = true;

		public List<string> tags;

		private float m_lastTimeTouchedGround;

		private bool m_isOnIce;

		private AudioSource m_slidingSound;

		[SerializeField]
		private AudioManager.AudioMaterial audioMaterial;

		public BasePart.JointType m_jointType;

		public BasePart.PartTier m_partTier;

		public BasePart.PartType m_partType;

		// The part's resource ID (I2-7a of the resource IDs note). Filled from
		// m_partType by PartIdMigration; the next commit removes m_partType.
		[SerializeField]
		private ResourceId m_partId;

		public BasePart.AutoAlignType m_autoAlign;

		public bool m_flipped;

		public BasePart.GridRotation m_gridRotation;

		public int m_gridXmin;

		public int m_gridXmax;

		public int m_gridYmin;

		public int m_gridYmax;

		public bool m_static;

		public BasePart.JointConnectionStrength m_jointConnectionStrength;

		public BasePart.JointConnectionType m_jointConnectionType = BasePart.JointConnectionType.Target;

		public BasePart.JointConnectionDirection m_jointConnectionDirection;

		public BasePart.JointConnectionDirection m_customJointConnectionDirection = BasePart.JointConnectionDirection.None;

		private Contraption m_contraption;

		private bool m_broken;

		private int m_connectedComponent = -1;

		private int m_searchConnectedComponent = -1;

		public BasePart m_enclosedPart;

		public BasePart m_enclosedInto;

		public global::RiseAndSwine.Ui.Sprite m_constructionIconSprite;

		protected bool m_valid;

		protected SpriteManager m_spriteManager;

		private Vector3 m_windVelocity;

		public enum JointType
		{
			FixedJoint,
			HingeJoint
		}

		public enum PartTier
		{
			Regular,
			Common,
			Rare,
			Epic,
			Legendary
		}

		public enum PartType
		{
			Unknown = 0,
			Balloon = 1,
			Balloons2 = 2,
			Balloons3 = 3,
			Fan = 4,
			WoodenFrame = 5,
			Bellows = 6,
			CartWheel = 7,
			Basket = 8,
			Sandbag = 9,
			Pig = 10,
			Sandbag2 = 11,
			Sandbag3 = 12,
			Propeller = 13,
			Wings = 14,
			Tailplane = 15,
			Engine = 16,
			Rocket = 17,
			MetalFrame = 18,
			SmallWheel = 19,
			MetalWing = 20,
			MetalTail = 21,
			Rotor = 22,
			MotorWheel = 23,
			TNT = 24,
			EngineSmall = 25,
			EngineBig = 26,
			NormalWheel = 27,
			Spring = 28,
			Umbrella = 29,
			Rope = 30,
			CokeBottle = 31,
			KingPig = 32,
			RedRocket = 33,
			SodaBottle = 34,
			PoweredUmbrella = 35,
			Egg = 36,
			JetEngine = 37,
			ObsoleteWheel = 38,
			SpringBoxingGlove = 39,
			StickyWheel = 40,
			GrapplingHook = 41,
			Pumpkin = 42,
			Kicker = 43,
			Gearbox = 44,
			GoldenPig = 45,
			PointLight = 46,
			SpotLight = 47,
			TimeBomb = 48,
			MAX = 49
		}

		public enum AutoAlignType
		{
			None,
			Rotate,
			FlipVertically
		}

		public enum Direction
		{
			Right,
			Up,
			Left,
			Down,
			UpRight,
			UpLeft,
			DownLeft,
			DownRight
		}

		public enum GridRotation
		{
			Deg_0,
			Deg_90,
			Deg_180,
			Deg_270,
			Deg_45,
			Deg_135,
			Deg_225,
			Deg_315,
			Deg_Max
		}

		public enum JointConnectionType
		{
			None,
			Source,
			Target
		}

		public enum JointConnectionDirection
		{
			Any,
			Right,
			Up,
			Left,
			Down,
			LeftAndRight,
			UpAndDown,
			None
		}

		public enum JointConnectionStrength
		{
			Weak,
			Normal,
			High,
			Extreme,
			HighlyExtreme
		}
	}
}
