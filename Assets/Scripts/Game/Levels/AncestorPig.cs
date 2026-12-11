using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Levels
{
	public class AncestorPig : WPFMonoBehaviour
	{
		private void Start()
		{
			m_cachedTransform = transform;
			m_disappearEffect = transform.Find("DisappearEffect").GetComponent<ParticleSystem>();
			m_childPos = transform.Find("ChildPos").gameObject;
			graphics = transform.Find("Graphics").gameObject;
			m_eyes = graphics.transform.Find("Eyes").gameObject;
			m_pupilMover = graphics.transform.Find("PupilMover").gameObject;
			m_eyeAnimation = m_eyes.GetComponent<SpriteAnimation>();
			m_blinkTimer = UnityEngine.Random.Range(3f, 6f);
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
			if (!GetComponent<Collider>())
			{
				return;
			}
			float x = GetComponent<Collider>().bounds.extents.x;
			float y = GetComponent<Collider>().bounds.extents.y;
			m_collisionPoints = new List<Vector3>();
			m_collisionPoints.Add(transform.position);
			m_collisionPoints.Add(transform.TransformPoint(Vector3.right * x));
			m_collisionPoints.Add(transform.TransformPoint(Vector3.right * -x));
			m_collisionPoints.Add(transform.TransformPoint(Vector3.up * y));
			m_collisionPoints.Add(transform.TransformPoint(Vector3.up * -y));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void Update()
		{
			if (!m_isSeen)
			{
				m_cachedTransform.position += Vector3.zero;
				graphics.SetActive(true);
				GetComponent<Collider>().enabled = true;
				if (m_eyeAnimation)
				{
					m_blinkTimer -= Time.deltaTime;
					if (m_blinkTimer <= 0f)
					{
						switch (m_blinkTimes[m_currentBlinkTime])
						{
							case 1:
								m_eyeAnimation.Play("FastBlink");
								m_blinkTimer = 0.4f;
								break;
							case 2:
								m_eyeAnimation.Play("SlowBlink");
								m_blinkTimer = 0.9f;
								break;
							default:
								// The only random draw: the shared sequence feeds physics too.
								m_eyeAnimation.Play("Normal");
								m_blinkTimer = UnityEngine.Random.Range(3f, 6f);
								break;
						}
						m_currentBlinkTime++;
						if (m_currentBlinkTime == m_blinkTimes.Length)
						{
							m_currentBlinkTime = 0;
						}
					}
					else
					{
						m_eyeAnimation.Play("Normal");
					}
					if (m_pig != null)
					{
						Vector3 a = m_pig.transform.position - transform.position;
						if (a.sqrMagnitude > 1f)
						{
							a.Normalize();
						}
						m_pupilMover.transform.localPosition = 0.035f * a;
					}
				}
			}
		}

		private void OnGameStateChanged(GameStateChanged newState)
		{
			if (newState.state == LevelManager.GameState.Building)
			{
				Recreate();
			}
			if (newState.state == LevelManager.GameState.Running)
			{
				Recreate();
				m_pig = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPart(PartIds.Pig).gameObject;
			}
		}

		private void Recreate()
		{
			CreateChild();
			graphics.SetActive(false);
			GetComponent<Collider>().enabled = false;
			if (m_disappearEffect != null)
			{
				m_disappearEffect.Stop();
			}
			m_isSeen = false;
			m_blinkTimer = UnityEngine.Random.Range(3f, 6f);
		}

		private void OnTriggerEnter(Collider c)
		{
			CheckIfSeen(c);
		}

		private void OnTriggerStay(Collider c)
		{
			CheckIfSeen(c);
		}

		private void CheckIfSeen(Collider c)
		{
			LightTrigger component = c.GetComponent<LightTrigger>();
			if (component)
			{
				PointLightSource lightSource = component.LightSource;
				if (!lightSource.isEnabled)
				{
					return;
				}
				if (lightSource && lightSource.lightType == PointLightMask.LightType.PointLight)
				{
					Disappear();
				}
				else if (lightSource.lightType == PointLightMask.LightType.BeamLight)
				{
					if (Vector3.Distance(transform.position, lightSource.beamArcCenter) < lightSource.colliderSize)
					{
						Disappear();
					}
					else
					{
						float beamAngle = lightSource.beamAngle;
						Vector3 b = Vector3.up * c.transform.position.y + Vector3.right * c.transform.position.x;
						if (m_collisionPoints != null && m_collisionPoints.Count > 0)
						{
							foreach (Vector3 a in m_collisionPoints)
							{
								Vector3 from = a - b;
								float pointAngle = Vector3.Angle(from, lightSource.transform.up);
								float pointDistance = Vector3.Distance(a, b);
								if (pointDistance <= lightSource.baseLightSize + lightSource.borderWidth || pointAngle < beamAngle * 0.5f)
								{
									Disappear();
								}
							}
						}
						else
						{
							Vector3 a2 = Vector3.up * transform.position.y + Vector3.right * transform.position.x;
							Vector3 from2 = a2 - b;
							float pigAngle = Vector3.Angle(from2, lightSource.transform.up);
							float pigDistance = Vector3.Distance(a2, b);
							if (pigDistance <= lightSource.baseLightSize + lightSource.borderWidth || pigAngle < beamAngle * 0.5f)
							{
								Disappear();
							}
						}
					}
				}
			}
		}

		private void Disappear()
		{
			if (m_childObject && m_childObject.GetComponent<Rigidbody>())
			{
				m_childObject.GetComponent<Rigidbody>().isKinematic = false;
				m_childObject.GetComponent<Rigidbody>().WakeUp();
			}
			if (graphics.activeInHierarchy)
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.ancientPigDisappear, transform.position);
			}
			graphics.SetActive(false);
			GetComponent<Collider>().enabled = false;
			m_disappearEffect.Play();
			m_isSeen = true;
		}

		public void DestroyChildren()
		{
			if (m_childObject && m_childObject.GetComponent<Goal>())
			{
				return;
			}
			if (m_childObject != null)
			{
				m_childObject.transform.parent = null;
				Destroy(m_childObject);
			}
			if (m_childPos == null)
			{
				m_childPos = transform.Find("ChildPos").gameObject;
			}
			if (m_childPos.transform.childCount > 0)
			{
				for (int i = 0; i < m_childPos.transform.childCount; i++)
				{
					Transform child = m_childPos.transform.GetChild(i);
					child.parent = null;
					Destroy(child.gameObject);
				}
			}
		}

		private void CreateChild()
		{
			DestroyChildren();
			if (m_childPrefab == null)
			{
				SphereCollider sphereCollider = (SphereCollider)GetComponent<Collider>();
				float radius = sphereCollider.radius;
				LayerMask layerMask = 1 << LayerMask.NameToLayer("Light");
				RaycastHit raycastHit;
				if (GamePhysics.SphereCast(transform.position - Vector3.forward * 2f, radius, Vector3.forward * 3f, out raycastHit, 3.40282347E+38f, ~layerMask.value))
				{
					Challenge componentInParent = raycastHit.collider.GetComponentInParent<Challenge>();
					if (componentInParent)
					{
						m_childObject = componentInParent.gameObject;
						if (m_childObject.GetComponent<Rigidbody>())
						{
							m_childObject.GetComponent<Rigidbody>().isKinematic = true;
						}
						m_childObject.transform.rotation = Quaternion.identity;
					}
				}
			}
			else
			{
				if (m_childPos == null)
				{
					m_childPos = transform.Find("ChildPos").gameObject;
				}
				m_childObject = Instantiate<GameObject>(m_childPrefab);
				m_childObject.name = m_childPrefab.name;
				m_childObject.transform.parent = m_childPos.transform;
				m_childObject.transform.localScale = Vector3.one;
				m_childObject.transform.localRotation = Quaternion.identity;
				if (m_childObject.GetComponent<Rigidbody>())
				{
					m_childObject.GetComponent<Rigidbody>().isKinematic = true;
				}
			}
			if (m_childObject)
			{
				m_childObject.transform.position = transform.position + Vector3.up * -m_childObject.GetComponent<Collider>().bounds.extents.y;
			}
		}

		private void OnDrawGizmos()
		{
		}

		[FormerlySerializedAs("childPrefab")]
		[LevelDataName("childPrefab")]
		[SerializeField]
		private GameObject m_childPrefab;

		[FormerlySerializedAs("childObject")]
		[LevelDataName("childObject")]
		[SerializeField]
		private GameObject m_childObject;

		[FormerlySerializedAs("childPos")]
		[SerializeField]
		private GameObject m_childPos;

		private int[] m_blinkTimes = new int[]
		{
			2,
			2,
			0,
			1,
			2,
			0,
			1,
			2,
			1,
			0,
			2,
			1,
			2,
			0,
			2,
			2,
			2,
			3,
			2,
			1,
			2,
			0,
			1,
			2,
			1,
			0,
			2,
			2,
			2,
			0,
			2,
			1,
			2,
			0,
			2,
			1,
			2,
			0,
			1,
			1,
			3
		};

		private int m_currentBlinkTime;

		private GameObject graphics;

		private GameObject m_eyes;

		private GameObject m_pupilMover;

		private GameObject m_pig;

		private ParticleSystem m_disappearEffect;

		private bool m_isSeen;

		private SpriteAnimation m_eyeAnimation;

		private float m_blinkTimer;

		private List<Vector3> m_collisionPoints;

		private Transform m_cachedTransform;
	}
}
