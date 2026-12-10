using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	[RequireComponent(typeof(Rigidbody))]
	[RequireComponent(typeof(SphereCollider))]
	public class LevelBalloon : WPFMonoBehaviour
	{
		private void Start()
		{
			if (!useTargetAltitude)
			{
				targetAltitude = transform.position.y;
			}
			ropeVisual = GetComponent<RopeVisualization>();
			collected = false;
			rope = GetComponent<SpringJoint>();
			if (box.IsDisabled())
			{
				Destroy(transform.parent.gameObject);
				return;
			}
			partBox = (box as PartBox);
			starBox = (box as StarBox);
			if (partBox != null)
			{
				partBox.onCollect += PartBoxCollected;
			}
			else if (starBox != null)
			{
				starBox.onCollect += StarBoxCollected;
			}
			SaveState();
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnDestroy()
		{
			if (partBox != null)
			{
				partBox.onCollect -= PartBoxCollected;
			}
			else if (starBox != null)
			{
				starBox.onCollect -= StarBoxCollected;
			}
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void FixedUpdate()
		{
			if (collected || transform.position.y < targetAltitude)
			{
				CachedRigidbody.AddForce(Vector3.up * upForce);
			}
			else
			{
				float d = Mathf.Abs(transform.position.y - targetAltitude - 1f) / 1f;
				CachedRigidbody.AddForce(Vector3.up * upForce * d);
			}
		}

		private void PartBoxCollected(PartBox partbox)
		{
			collected = true;
			if (popOnCollect)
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
			if (collision.relativeVelocity.magnitude > breakForce)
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
			Destroy(rope);
			ropeVisual.enabled = false;
		}

		private void SaveState()
		{
			origPosition = transform.position;
			origRotation = transform.rotation;
			SaveSpringJointValues();
		}

		private void LoadState()
		{
			transform.position = origPosition;
			transform.rotation = origRotation;
			gameObject.SetActive(true);
			ropeVisual.enabled = true;
			collected = false;
			LoadSpringJointValues();
		}

		private void SaveSpringJointValues()
		{
			springJointValues = new SpringJointValues();
			springJointValues.autoConfigureConnectedAnchor = rope.autoConfigureConnectedAnchor;
			springJointValues.anchor = rope.anchor;
			springJointValues.breakForce = rope.breakForce;
			springJointValues.breakTorque = rope.breakTorque;
			springJointValues.connectedAnchor = rope.connectedAnchor;
			springJointValues.connectedRigidbody = rope.connectedBody;
			springJointValues.enableCollision = rope.enableCollision;
			springJointValues.maxDistance = rope.maxDistance;
			springJointValues.minDistance = rope.minDistance;
			springJointValues.damper = rope.damper;
		}

		private void LoadSpringJointValues()
		{
			if (rope == null)
			{
				rope = gameObject.AddJoint<SpringJoint>();
			}
			rope.autoConfigureConnectedAnchor = springJointValues.autoConfigureConnectedAnchor;
			rope.anchor = springJointValues.anchor;
			rope.breakForce = springJointValues.breakForce;
			rope.breakTorque = springJointValues.breakTorque;
			rope.connectedAnchor = springJointValues.connectedAnchor;
			rope.connectedBody = springJointValues.connectedRigidbody;
			rope.enableCollision = springJointValues.enableCollision;
			rope.maxDistance = springJointValues.maxDistance;
			rope.minDistance = springJointValues.minDistance;
			rope.damper = springJointValues.damper;
		}

		public bool popOnCollect;

		public bool useTargetAltitude;

		public float targetAltitude;

		public float upForce;

		public float breakForce;

		public OneTimeCollectable box;

		private SpringJoint rope;

		private RopeVisualization ropeVisual;

		private bool collected;

		private PartBox partBox;

		private StarBox starBox;

		private SpringJointValues springJointValues;

		private Vector3 origPosition;

		private Quaternion origRotation;
	}
}
