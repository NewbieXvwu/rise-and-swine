using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Levels
{
	[RequireComponent(typeof(Rigidbody))]
	[RequireComponent(typeof(SphereCollider))]
	public class LevelBalloon : WPFMonoBehaviour
	{
		private void Start()
		{
			if (!m_useTargetAltitude)
			{
				m_targetAltitude = transform.position.y;
			}
			m_ropeVisual = GetComponent<RopeVisualization>();
			m_collected = false;
			m_rope = GetComponent<SpringJoint>();
			if (m_box.IsDisabled())
			{
				Destroy(transform.parent.gameObject);
				return;
			}
			m_partBox = (m_box as PartBox);
			m_starBox = (m_box as StarBox);
			if (m_partBox != null)
			{
				m_partBox.onCollect += PartBoxCollected;
			}
			else if (m_starBox != null)
			{
				m_starBox.onCollect += StarBoxCollected;
			}
			SaveState();
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnDestroy()
		{
			if (m_partBox != null)
			{
				m_partBox.onCollect -= PartBoxCollected;
			}
			else if (m_starBox != null)
			{
				m_starBox.onCollect -= StarBoxCollected;
			}
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void FixedUpdate()
		{
			if (m_collected || transform.position.y < m_targetAltitude)
			{
				CachedRigidbody.AddForce(Vector3.up * m_upForce);
			}
			else
			{
				float d = Mathf.Abs(transform.position.y - m_targetAltitude - 1f) / 1f;
				CachedRigidbody.AddForce(Vector3.up * m_upForce * d);
			}
		}

		private void PartBoxCollected(PartBox partbox)
		{
			m_collected = true;
			if (m_popOnCollect)
			{
				Pop();
			}
			else
			{
				Detach();
			}
		}

		private void StarBoxCollected()
		{
			PartBoxCollected(null);
		}

		private void OnCollisionEnter(Collision collision)
		{
			if (collision.relativeVelocity.magnitude > m_breakForce)
			{
				Detach();
				Pop();
			}
		}

		private void OnGameStateChanged(GameStateChanged newState)
		{
			LevelManager.GameState state = newState.state;
			if (state == LevelManager.GameState.Running || state == LevelManager.GameState.ShowingUnlockedParts || state == LevelManager.GameState.Building)
			{
				LoadState();
			}
		}

		[ContextMenu("Pop")]
		private void Pop()
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.balloonPop, transform.position);
			WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_ballonParticles, transform.position, false);
			gameObject.SetActive(false);
		}

		private void Detach()
		{
			Destroy(m_rope);
			m_ropeVisual.enabled = false;
		}

		private void SaveState()
		{
			m_originalPosition = transform.position;
			m_originalRotation = transform.rotation;
			SaveSpringJointValues();
		}

		private void LoadState()
		{
			transform.position = m_originalPosition;
			transform.rotation = m_originalRotation;
			gameObject.SetActive(true);
			m_ropeVisual.enabled = true;
			m_collected = false;
			LoadSpringJointValues();
		}

		private void SaveSpringJointValues()
		{
			m_springJointValues = new SpringJointValues();
			m_springJointValues.autoConfigureConnectedAnchor = m_rope.autoConfigureConnectedAnchor;
			m_springJointValues.anchor = m_rope.anchor;
			m_springJointValues.breakForce = m_rope.breakForce;
			m_springJointValues.breakTorque = m_rope.breakTorque;
			m_springJointValues.connectedAnchor = m_rope.connectedAnchor;
			m_springJointValues.connectedRigidbody = m_rope.connectedBody;
			m_springJointValues.enableCollision = m_rope.enableCollision;
			m_springJointValues.maxDistance = m_rope.maxDistance;
			m_springJointValues.minDistance = m_rope.minDistance;
			m_springJointValues.damper = m_rope.damper;
		}

		private void LoadSpringJointValues()
		{
			if (m_rope == null)
			{
				m_rope = gameObject.AddJoint<SpringJoint>();
			}
			m_rope.autoConfigureConnectedAnchor = m_springJointValues.autoConfigureConnectedAnchor;
			m_rope.anchor = m_springJointValues.anchor;
			m_rope.breakForce = m_springJointValues.breakForce;
			m_rope.breakTorque = m_springJointValues.breakTorque;
			m_rope.connectedAnchor = m_springJointValues.connectedAnchor;
			m_rope.connectedBody = m_springJointValues.connectedRigidbody;
			m_rope.enableCollision = m_springJointValues.enableCollision;
			m_rope.maxDistance = m_springJointValues.maxDistance;
			m_rope.minDistance = m_springJointValues.minDistance;
			m_rope.damper = m_springJointValues.damper;
		}

		[FormerlySerializedAs("popOnCollect")]
		[SerializeField]
		private bool m_popOnCollect;

		[FormerlySerializedAs("useTargetAltitude")]
		[LevelDataName("useTargetAltitude")]
		[SerializeField]
		private bool m_useTargetAltitude;

		[FormerlySerializedAs("targetAltitude")]
		[SerializeField]
		private float m_targetAltitude;

		[FormerlySerializedAs("upForce")]
		[SerializeField]
		private float m_upForce;

		[FormerlySerializedAs("breakForce")]
		[SerializeField]
		private float m_breakForce;

		[FormerlySerializedAs("box")]
		[SerializeField]
		private OneTimeCollectable m_box;

		private SpringJoint m_rope;

		private RopeVisualization m_ropeVisual;

		private bool m_collected;

		private PartBox m_partBox;

		private StarBox m_starBox;

		private SpringJointValues m_springJointValues;

		private Vector3 m_originalPosition;

		private Quaternion m_originalRotation;
	}
}
