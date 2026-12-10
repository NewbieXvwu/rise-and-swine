using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using RiseAndSwine.Parts;
using UnityEngine;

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
			if (isDataLoaded)
			{
				return;
			}
			isDataLoaded = true;
			if (lockPosition)
			{
				gameObject.layer = LayerMask.NameToLayer("FixedRigidbody");
			}
			SaveState();
			LoadState();
			CachedRigidbody.isKinematic = freezeOnEnd;
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnGameStateChanged(GameStateChanged newState)
		{
			if (newState.state == LevelManager.GameState.Running && lastTrackedState == LevelManager.GameState.Building)
			{
				ResetRigidbody();
				if (WPFMonoBehaviour.levelManager.HasGroundIce)
				{
					UpdateIceCollider();
				}
			}
			else if ((newState.state == LevelManager.GameState.Building || newState.state == LevelManager.GameState.ShowingUnlockedParts) && (lastTrackedState == LevelManager.GameState.Running || lastTrackedState == LevelManager.GameState.PausedWhileRunning))
			{
				EndLevel();
			}
			lastTrackedState = newState.state;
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
				m_originalHingeJointValues.connectedBody = m_hingeJoint.connectedBody;
				m_originalHingeJointValues.anchor = m_hingeJoint.anchor;
				m_originalHingeJointValues.axis = m_hingeJoint.axis;
				m_originalHingeJointValues.connectedAnchor = m_hingeJoint.connectedAnchor;
				m_originalHingeJointValues.autoConfigureConnectedAnchor = m_hingeJoint.autoConfigureConnectedAnchor;
				m_originalHingeJointValues.useMotor = m_hingeJoint.useMotor;
				m_originalHingeJointValues.motor = m_hingeJoint.motor;
				m_originalHingeJointValues.useSpring = m_hingeJoint.useSpring;
				m_originalHingeJointValues.spring = m_hingeJoint.spring;
				m_originalHingeJointValues.useLimits = m_hingeJoint.useLimits;
				m_originalHingeJointValues.limits = m_hingeJoint.limits;
				m_originalHingeJointValues.breakForce = m_hingeJoint.breakForce;
				m_originalHingeJointValues.breakTorque = m_hingeJoint.breakTorque;
				m_originalHingeJointValues.enableCollision = m_hingeJoint.enableCollision;
				m_originalHingeJointValues.enablePreprocessing = m_hingeJoint.enablePreprocessing;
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
			CachedRigidbody.isKinematic = freezeOnEnd;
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
			if (lockPosition)
			{
				if (m_fixedJoint == null)
				{
					m_fixedJoint = gameObject.AddJoint<FixedJoint>();
				}
				m_fixedJoint.breakForce = breakForce;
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
			m_hingeJoint.autoConfigureConnectedAnchor = m_originalHingeJointValues.autoConfigureConnectedAnchor;
			m_hingeJoint.connectedBody = m_originalHingeJointValues.connectedBody;
			m_hingeJoint.anchor = m_originalHingeJointValues.anchor;
			m_hingeJoint.axis = m_originalHingeJointValues.axis;
			m_hingeJoint.connectedAnchor = m_originalHingeJointValues.connectedAnchor;
			m_hingeJoint.motor = m_originalHingeJointValues.motor;
			m_hingeJoint.useMotor = m_originalHingeJointValues.useMotor;
			m_hingeJoint.spring = m_originalHingeJointValues.spring;
			m_hingeJoint.useSpring = m_originalHingeJointValues.useSpring;
			m_hingeJoint.limits = m_originalHingeJointValues.limits;
			m_hingeJoint.useLimits = m_originalHingeJointValues.useLimits;
			m_hingeJoint.breakForce = m_originalHingeJointValues.breakForce;
			m_hingeJoint.breakTorque = m_originalHingeJointValues.breakTorque;
			m_hingeJoint.enableCollision = m_originalHingeJointValues.enableCollision;
			m_hingeJoint.enablePreprocessing = m_originalHingeJointValues.enablePreprocessing;
		}

		private void ResetEffects()
		{
			if (breakEffect == null)
			{
				return;
			}
			breakEffect.transform.parent = transform;
			breakEffect.transform.localPosition = Vector3.zero;
			breakEffect.Stop();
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
			if (!breakOnlyByGoldenPig && !breakOnlyByBird)
			{
				Break(maxImpactSpeed);
			}
			if (!lockPosition && Time.time - m_lastTimePlayedSFX > CollisionSoundCooldownSeconds)
			{
				PlayCollisionSFX(c);
			}
		}

		public void OnTriggerEnter(Collider other)
		{
			GoldenPig goldenPig = other.GetComponent<GoldenPig>();
			Bird bird = other.GetComponent<Bird>();
			if ((breakOnlyByGoldenPig && goldenPig) || (breakOnlyByBird && bird))
			{
				Break(1f);
			}
		}

		public void Break(float collisionSpeed)
		{
			if ((!m_broken && !lockPosition && collisionSpeed > breakForce) || (lockPosition && m_fixedJoint == null))
			{
				m_broken = true;
				if (breakEffect != null)
				{
					breakEffect.transform.parent = null;
					breakEffect.Play();
				}
				PlayBreakSFX();
				// It is about to be teleported away; without this an interpolated body
				// would be drawn sweeping across the screen for a frame.
				CachedRigidbody.interpolation = RigidbodyInterpolation.None;
				CachedRigidbody.isKinematic = true;
				if (chainReactionBreaking)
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
			if (isRock)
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
			AudioManager.AudioMaterial audioMaterialType = this.audioMaterial;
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

		public float breakForce = float.PositiveInfinity;

		public bool breakOnlyByGoldenPig;

		public bool breakOnlyByBird;

		public bool chainReactionBreaking;

		public ParticleSystem breakEffect;

		public bool lockPosition;

		public bool freezeOnEnd = true;

		public AudioManager.AudioMaterial audioMaterial;

		public bool isRock;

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

		private LevelManager.GameState lastTrackedState;

		private bool isDataLoaded;

		protected class HingeJointValues
		{
			public Rigidbody connectedBody;

			public Vector3 anchor;

			public Vector3 axis;

			public Vector3 connectedAnchor;

			public bool autoConfigureConnectedAnchor;

			public bool useMotor;

			public JointMotor motor;

			public bool useSpring;

			public JointSpring spring;

			public bool useLimits;

			public JointLimits limits;

			public float breakForce;

			public float breakTorque;

			public bool enableCollision;

			public bool enablePreprocessing;
		}
	}
}
