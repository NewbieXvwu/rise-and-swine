using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using RiseAndSwine.Parts;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Levels
{
	[RequireComponent(typeof(Rigidbody))]
	public class LevelRigidbody : WPFMonoBehaviour, IDataLoadedReceiver
	{
		// Shortest time between two collision sounds of the same body.
		private const float CollisionSoundCooldownSeconds = 0.25f;

		// A broken body is moved this far below the level, out of sight and out of reach.
		private const float BrokenBodyDrop = 1000f;

		// Impact speeds above this play the damage sound instead of the hit sound.
		private const float DamageSoundImpactSpeed = 8f;

		// Impact speeds above this play the hit sound.
		private const float HitSoundImpactSpeed = 2.5f;

		// The hit sound's volume grows with the impact speed above 2 and reaches
		// full volume this much higher.
		private const float HitVolumeSpeedRange = 8f;

		private void Awake()
		{
			m_transform = transform;
			m_hingeJoint = GetComponent<HingeJoint>();
			m_fixedJoint = GetComponent<FixedJoint>();
			m_iceMaterial = Resources.Load<PhysicsMaterial>("Ground_PhysMat_Ice");
			m_icePartLayer = LayerMask.NameToLayer("IcePart");
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		public virtual void OnDataLoaded()
		{
			if (m_isDataLoaded)
			{
				return;
			}
			m_isDataLoaded = true;
			if (m_lockPosition)
			{
				gameObject.layer = LayerMask.NameToLayer("FixedRigidbody");
			}
			SaveState();
			LoadState();
			CachedRigidbody.isKinematic = m_freezeOnEnd;
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnGameStateChanged(GameStateChanged newState)
		{
			if (newState.state == LevelManager.GameState.Running && m_lastTrackedState == LevelManager.GameState.Building)
			{
				ResetRigidbody();
				if (WPFMonoBehaviour.levelManager.HasGroundIce)
				{
					UpdateIceCollider();
				}
			}
			else if ((newState.state == LevelManager.GameState.Building || newState.state == LevelManager.GameState.ShowingUnlockedParts) && (m_lastTrackedState == LevelManager.GameState.Running || m_lastTrackedState == LevelManager.GameState.PausedWhileRunning))
			{
				EndLevel();
			}
			m_lastTrackedState = newState.state;
		}

		private void SaveState()
		{
			m_originalPosition = transform.localPosition;
			m_originalRotation = transform.localRotation;
			m_originalIsKinematic = CachedRigidbody.isKinematic;
			if (m_hingeJoint)
			{
				if (m_originalHingeJointValues == null)
				{
					m_originalHingeJointValues = new HingeJointValues();
				}
				m_originalHingeJointValues.ConnectedBody = m_hingeJoint.connectedBody;
				m_originalHingeJointValues.Anchor = m_hingeJoint.anchor;
				m_originalHingeJointValues.Axis = m_hingeJoint.axis;
				m_originalHingeJointValues.ConnectedAnchor = m_hingeJoint.connectedAnchor;
				m_originalHingeJointValues.AutoConfigureConnectedAnchor = m_hingeJoint.autoConfigureConnectedAnchor;
				m_originalHingeJointValues.UseMotor = m_hingeJoint.useMotor;
				m_originalHingeJointValues.Motor = m_hingeJoint.motor;
				m_originalHingeJointValues.UseSpring = m_hingeJoint.useSpring;
				m_originalHingeJointValues.Spring = m_hingeJoint.spring;
				m_originalHingeJointValues.UseLimits = m_hingeJoint.useLimits;
				m_originalHingeJointValues.Limits = m_hingeJoint.limits;
				m_originalHingeJointValues.BreakForce = m_hingeJoint.breakForce;
				m_originalHingeJointValues.BreakTorque = m_hingeJoint.breakTorque;
				m_originalHingeJointValues.EnableCollision = m_hingeJoint.enableCollision;
				m_originalHingeJointValues.EnablePreprocessing = m_hingeJoint.enablePreprocessing;
			}
		}

		private void LoadState()
		{
			if (gameObject != null && gameObject.activeInHierarchy)
			{
				StartCoroutine(LoadStateRoutine());
			}
		}

		private IEnumerator LoadStateRoutine()
		{
			ResetRigidbody();
			ResetTransform();
			yield return new WaitForFixedUpdate();
			ResetJoints();
			ResetEffects();
			yield break;
		}

		private void EndLevel()
		{
			LoadState();
			CachedRigidbody.isKinematic = m_freezeOnEnd;
		}

		private void ResetRigidbody()
		{
			if (this == null)
			{
				return;
			}
			CachedRigidbody.Sleep();
			CachedRigidbody.isKinematic = m_originalIsKinematic;
			if (!m_originalIsKinematic)
			{
				CachedRigidbody.WakeUp();
			}
			m_broken = false;
		}

		private void ResetTransform()
		{
			if (m_transform == null)
			{
				m_transform = transform;
			}
			bool wasKinematic = CachedRigidbody.isKinematic;
			CachedRigidbody.isKinematic = true;
			m_transform.localPosition = m_originalPosition;
			m_transform.localRotation = m_originalRotation;
			CachedRigidbody.isKinematic = wasKinematic;
		}

		private void ResetJoints()
		{
			if (m_lockPosition)
			{
				if (m_fixedJoint == null)
				{
					m_fixedJoint = gameObject.AddJoint<FixedJoint>();
				}
				m_fixedJoint.breakForce = m_breakForce;
				m_fixedJoint.enablePreprocessing = false;
			}
			if (m_hingeJoint == null && m_originalHingeJointValues != null)
			{
				m_hingeJoint = gameObject.AddJoint<HingeJoint>();
			}
			if (m_originalHingeJointValues == null || m_hingeJoint == null)
			{
				return;
			}
			m_hingeJoint.autoConfigureConnectedAnchor = m_originalHingeJointValues.AutoConfigureConnectedAnchor;
			m_hingeJoint.connectedBody = m_originalHingeJointValues.ConnectedBody;
			m_hingeJoint.anchor = m_originalHingeJointValues.Anchor;
			m_hingeJoint.axis = m_originalHingeJointValues.Axis;
			m_hingeJoint.connectedAnchor = m_originalHingeJointValues.ConnectedAnchor;
			m_hingeJoint.motor = m_originalHingeJointValues.Motor;
			m_hingeJoint.useMotor = m_originalHingeJointValues.UseMotor;
			m_hingeJoint.spring = m_originalHingeJointValues.Spring;
			m_hingeJoint.useSpring = m_originalHingeJointValues.UseSpring;
			m_hingeJoint.limits = m_originalHingeJointValues.Limits;
			m_hingeJoint.useLimits = m_originalHingeJointValues.UseLimits;
			m_hingeJoint.breakForce = m_originalHingeJointValues.BreakForce;
			m_hingeJoint.breakTorque = m_originalHingeJointValues.BreakTorque;
			m_hingeJoint.enableCollision = m_originalHingeJointValues.EnableCollision;
			m_hingeJoint.enablePreprocessing = m_originalHingeJointValues.EnablePreprocessing;
		}

		private void ResetEffects()
		{
			if (m_breakEffect == null)
			{
				return;
			}
			m_breakEffect.transform.parent = transform;
			m_breakEffect.transform.localPosition = Vector3.zero;
			m_breakEffect.Stop();
		}

		private void UpdateIceCollider()
		{
			if (!m_createIceColliders)
			{
				return;
			}
			if (m_iceColliders == null)
			{
				m_normalColliders = new List<Collider>(gameObject.GetComponentsInChildren<Collider>(true));
				m_iceColliders = new List<Transform>();
				for (int colliderIndex = 0; colliderIndex < m_normalColliders.Count; colliderIndex++)
				{
					if (m_normalColliders[colliderIndex].gameObject.layer == LayerMask.NameToLayer("Light") || m_normalColliders[colliderIndex].gameObject.layer == LayerMask.NameToLayer("Mouth") || m_normalColliders[colliderIndex].isTrigger)
					{
						m_normalColliders.RemoveAt(colliderIndex--);
					}
					else
					{
						Collider iceCollider = new GameObject("IceCollider_" + colliderIndex)
						{
							transform =
							{
								parent = m_normalColliders[colliderIndex].transform,
								localScale = Vector3.one,
								localPosition = Vector3.zero,
								localRotation = Quaternion.identity
							},
							layer = m_icePartLayer
						}.AddComponent(m_normalColliders[colliderIndex].GetType()) as Collider;
						if (iceCollider != null)
						{
							m_iceColliders.Add(iceCollider.transform);
						}
					}
				}
			}
			bool collidersDestroyed = false;
			foreach (Transform iceColliderTransform in m_iceColliders)
			{
				if (iceColliderTransform.GetComponent<Collider>() != null)
				{
					Destroy(iceColliderTransform.GetComponent<Collider>());
					collidersDestroyed = true;
				}
			}
			for (int iceColliderIndex = 0; iceColliderIndex < m_iceColliders.Count; iceColliderIndex++)
			{
				if (m_normalColliders[iceColliderIndex] is SphereCollider)
				{
					SphereCollider sphereCollider = m_iceColliders[iceColliderIndex].GetComponent<Collider>() as SphereCollider;
					if (sphereCollider == null || collidersDestroyed)
					{
						sphereCollider = m_iceColliders[iceColliderIndex].gameObject.AddComponent<SphereCollider>();
						sphereCollider.radius = ((!(m_normalColliders[iceColliderIndex] as SphereCollider == null)) ? (m_normalColliders[iceColliderIndex] as SphereCollider).radius : 0.5f);
						sphereCollider.center = ((!(m_normalColliders[iceColliderIndex] as SphereCollider == null)) ? (m_normalColliders[iceColliderIndex] as SphereCollider).center : Vector3.zero);
					}
					if (sphereCollider != null)
					{
						sphereCollider.sharedMaterial = m_iceMaterial;
					}
				}
				else if (m_normalColliders[iceColliderIndex] is BoxCollider)
				{
					BoxCollider boxCollider = m_iceColliders[iceColliderIndex].GetComponent<Collider>() as BoxCollider;
					if (boxCollider == null || collidersDestroyed)
					{
						boxCollider = m_iceColliders[iceColliderIndex].gameObject.AddComponent<BoxCollider>();
						boxCollider.size = (m_normalColliders[iceColliderIndex] as BoxCollider).size;
						boxCollider.center = (m_normalColliders[iceColliderIndex] as BoxCollider).center;
					}
					if (boxCollider != null)
					{
						boxCollider.sharedMaterial = m_iceMaterial;
					}
				}
				else if (m_normalColliders[iceColliderIndex] is CapsuleCollider)
				{
					CapsuleCollider capsuleCollider = m_iceColliders[iceColliderIndex].GetComponent<Collider>() as CapsuleCollider;
					if (capsuleCollider == null || collidersDestroyed)
					{
						capsuleCollider = m_iceColliders[iceColliderIndex].gameObject.AddComponent<CapsuleCollider>();
						capsuleCollider.center = (m_normalColliders[iceColliderIndex] as CapsuleCollider).center;
						capsuleCollider.radius = (m_normalColliders[iceColliderIndex] as CapsuleCollider).radius;
						capsuleCollider.height = (m_normalColliders[iceColliderIndex] as CapsuleCollider).height;
						capsuleCollider.direction = (m_normalColliders[iceColliderIndex] as CapsuleCollider).direction;
					}
					if (capsuleCollider != null)
					{
						capsuleCollider.sharedMaterial = m_iceMaterial;
					}
				}
			}
		}

		protected void OnCollisionEnter(Collision c)
		{
			float maxImpactSpeed = 0f;
			for (int contactIndex = 0; contactIndex < c.contactCount; contactIndex++)
			{
				ContactPoint contactPoint = c.GetContact(contactIndex);
				float impactSpeed = Vector3.Dot(c.relativeVelocity, contactPoint.normal);
				if (impactSpeed > maxImpactSpeed)
				{
					maxImpactSpeed = impactSpeed;
				}
			}
			if (!m_breakOnlyByGoldenPig && !m_breakOnlyByBird)
			{
				Break(maxImpactSpeed);
			}
			if (!m_lockPosition && Time.time - m_lastTimePlayedSFX > CollisionSoundCooldownSeconds)
			{
				PlayCollisionSFX(c);
			}
		}

		public void OnTriggerEnter(Collider other)
		{
			GoldenPig goldenPig = other.GetComponent<GoldenPig>();
			Bird bird = other.GetComponent<Bird>();
			if ((m_breakOnlyByGoldenPig && goldenPig) || (m_breakOnlyByBird && bird))
			{
				Break(1f);
			}
		}

		public void Break(float collisionSpeed)
		{
			if ((!m_broken && !m_lockPosition && collisionSpeed > m_breakForce) || (m_lockPosition && m_fixedJoint == null))
			{
				m_broken = true;
				if (m_breakEffect != null)
				{
					m_breakEffect.transform.parent = null;
					m_breakEffect.Play();
				}
				PlayBreakSFX();
				// It is about to be teleported away; without this an interpolated body
				// would be drawn sweeping across the screen for a frame.
				CachedRigidbody.interpolation = RigidbodyInterpolation.None;
				CachedRigidbody.isKinematic = true;
				if (m_chainReactionBreaking)
				{
					Collider[] nearbyColliders = GamePhysics.OverlapSphere(transform.position, 2f);
					foreach (Collider nearbyCollider in nearbyColliders)
					{
						LevelRigidbody levelRigidbody = nearbyCollider.GetComponent<LevelRigidbody>();
						if (levelRigidbody)
						{
							levelRigidbody.Break(collisionSpeed);
						}
					}
				}
				transform.position = -Vector3.up * BrokenBodyDrop;
			}
		}

		protected void PlayBreakSFX()
		{
			AudioSource[] breakSounds = null;
			if (m_isRock)
			{
				breakSounds = WPFMonoBehaviour.gameData.commonAudioCollection.collisionRockBreak;
			}
			if (breakSounds != null)
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(breakSounds, transform.position);
			}
		}

		protected void PlayCollisionSFX(Collision collisionData)
		{
			AudioSource[] hitSounds = null;
			AudioSource[] damageSounds = null;
			AudioManager.AudioMaterial audioMaterialType = this.m_audioMaterial;
			if (audioMaterialType != AudioManager.AudioMaterial.Metal)
			{
				if (audioMaterialType != AudioManager.AudioMaterial.Wood)
				{
					hitSounds = null;
					damageSounds = null;
				}
				else
				{
					hitSounds = WPFMonoBehaviour.gameData.commonAudioCollection.collisionWoodHit;
					damageSounds = WPFMonoBehaviour.gameData.commonAudioCollection.collisionWoodDamage;
				}
			}
			else
			{
				hitSounds = WPFMonoBehaviour.gameData.commonAudioCollection.collisionMetalHit;
				damageSounds = WPFMonoBehaviour.gameData.commonAudioCollection.collisionMetalDamage;
			}
			if (hitSounds != null && damageSounds != null)
			{
				float maxImpactSpeed = 0f;
				Vector3 soundPosition = Vector3.zero;
				for (int contactIndex = 0; contactIndex < collisionData.contactCount; contactIndex++)
				{
					ContactPoint contactPoint = collisionData.GetContact(contactIndex);
					float impactSpeed = Vector3.Dot(collisionData.relativeVelocity, contactPoint.normal);
					if (impactSpeed > maxImpactSpeed)
					{
						maxImpactSpeed = impactSpeed;
						soundPosition = contactPoint.point;
					}
				}
				if (maxImpactSpeed > DamageSoundImpactSpeed)
				{
					Singleton<AudioManager>.Instance.SpawnOneShotEffect(damageSounds, soundPosition);
					m_lastTimePlayedSFX = Time.time;
				}
				else if (maxImpactSpeed > HitSoundImpactSpeed)
				{
					AudioSource soundSource = Singleton<AudioManager>.Instance.SpawnOneShotEffect(hitSounds, soundPosition);
					m_lastTimePlayedSFX = Time.time;
					if (soundSource)
					{
						soundSource.volume = (maxImpactSpeed - 2f) / HitVolumeSpeedRange;
					}
				}
			}
		}

		// Protected, not private: BridgeStep derives from this class and reads some of
		// them, and ObjectDeserializer looks level data names up on a record's own
		// type, where GetField does not return a base class's private fields.
		[FormerlySerializedAs("breakForce")]
		[SerializeField]
		protected float m_breakForce = float.PositiveInfinity;

		[FormerlySerializedAs("breakOnlyByGoldenPig")]
		[LevelDataName("breakOnlyByGoldenPig")]
		[SerializeField]
		protected bool m_breakOnlyByGoldenPig;

		[FormerlySerializedAs("breakOnlyByBird")]
		[LevelDataName("breakOnlyByBird")]
		[SerializeField]
		protected bool m_breakOnlyByBird;

		[FormerlySerializedAs("chainReactionBreaking")]
		[SerializeField]
		protected bool m_chainReactionBreaking;

		[FormerlySerializedAs("breakEffect")]
		[SerializeField]
		protected ParticleSystem m_breakEffect;

		[FormerlySerializedAs("lockPosition")]
		[LevelDataName("lockPosition")]
		[SerializeField]
		protected bool m_lockPosition;

		[FormerlySerializedAs("freezeOnEnd")]
		[SerializeField]
		protected bool m_freezeOnEnd = true;

		[FormerlySerializedAs("audioMaterial")]
		[SerializeField]
		protected AudioManager.AudioMaterial m_audioMaterial;

		[FormerlySerializedAs("isRock")]
		[SerializeField]
		protected bool m_isRock;

		private bool m_originalIsKinematic;

		protected Vector3 m_originalPosition = Vector3.zero;

		protected Quaternion m_originalRotation = Quaternion.identity;

		private float m_lastTimePlayedSFX;

		private FixedJoint m_fixedJoint;

		protected HingeJointValues m_originalHingeJointValues;

		protected HingeJoint m_hingeJoint;

		protected Transform m_transform;

		private List<Collider> m_normalColliders;

		private List<Transform> m_iceColliders;

		private int m_icePartLayer;

		private PhysicsMaterial m_iceMaterial;

		[SerializeField]
		private bool m_broken;

		[SerializeField]
		private bool m_createIceColliders;

		private LevelManager.GameState m_lastTrackedState;

		private bool m_isDataLoaded;

		protected class HingeJointValues
		{
			public Rigidbody ConnectedBody;

			public Vector3 Anchor;

			public Vector3 Axis;

			public Vector3 ConnectedAnchor;

			public bool AutoConfigureConnectedAnchor;

			public bool UseMotor;

			public JointMotor Motor;

			public bool UseSpring;

			public JointSpring Spring;

			public bool UseLimits;

			public JointLimits Limits;

			public float BreakForce;

			public float BreakTorque;

			public bool EnableCollision;

			public bool EnablePreprocessing;
		}
	}
}
