using System;
using System.Collections;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	[Serializable]
	public class PointLightSource : MonoBehaviour, ICreationOrdered
	{
		// When this light was made, for the order of the light pool
		// (PointLightContainer.SortInCreationOrder): the level record being
		// loaded at the time, or CreationKey.CreatedAfterLoad, and a number
		// that grows with every ordered object made. The original game's pool
		// was newest light first, by the instance ID Unity gave the object when
		// it was made, also when it was made inactive
		// (docs/research/retail-light-order.md). Awake and OnEnable only run
		// once the object is active, so both are taken when the component is
		// constructed, which Unity does when it makes the object. They describe
		// this instance, so they are not serialized and a copy gets its own.
		[NonSerialized]
		private CreationKey m_creationKey = CreationKey.Take();

		public int CreationRecord => m_creationKey.Record;

		public long CreationSequence => m_creationKey.Sequence;

		CreationKey ICreationOrdered.CreationKey => m_creationKey;

		// A light that came with a level record: LevelLoader gives it the
		// record itself, so its place in the pool does not depend on when a
		// data source makes the record's objects.
		internal void SetLoaderRecord(int record)
		{
			m_creationKey = m_creationKey.WithRecord(record);
		}

		void ICreationOrdered.SetLoaderRecord(int record) => SetLoaderRecord(record);

		public bool IsEnabled
		{
			get
			{
				return m_isEnabled;
			}
			set
			{
				m_isEnabled = value;
				if (m_isEnabled)
				{
					ResetLayer();
				}
				Toggle();
			}
		}

		public void Init()
		{
			m_lightTransform.localPosition = ((!IsEnabled) ? new Vector3(m_lightTransform.localPosition.x, m_lightTransform.localPosition.y, -100f) : new Vector3(m_lightTransform.localPosition.x, m_lightTransform.localPosition.y, 0f));
			if (m_baseLightTransform)
			{
				m_baseLightTransform.localPosition = ((!IsEnabled) ? new Vector3(m_baseLightTransform.localPosition.x, m_baseLightTransform.localPosition.y, -100f) : new Vector3(m_baseLightTransform.localPosition.x, m_baseLightTransform.localPosition.y, 0f));
			}
			if (!m_canCollide)
			{
				return;
			}
			m_lightTrigger = GetComponentInChildren<LightTrigger>();
			if (m_lightTrigger == null)
			{
				GameObject gameObject = new GameObject(transform.name + "_LightCollider");
				gameObject.transform.parent = transform;
				gameObject.transform.localPosition = Vector3.zero;
				gameObject.transform.localRotation = Quaternion.identity;
				gameObject.layer = LayerMask.NameToLayer("Light");
				if (gameObject.GetComponent<Rigidbody>() == null && base.gameObject.isStatic && m_canCollide)
				{
					gameObject.AddComponent<Rigidbody>();
					gameObject.GetComponent<Rigidbody>().isKinematic = true;
					gameObject.GetComponent<Rigidbody>().useGravity = false;
				}
				if (m_lightType == PointLightMask.LightType.PointLight)
				{
					m_lightCollider = gameObject.AddComponent<SphereCollider>();
					m_lightCollider.radius = ((!IsEnabled) ? m_minColliderSize : m_colliderSize);
					m_lightCollider.isTrigger = true;
				}
				else if (m_lightType == PointLightMask.LightType.BeamLight)
				{
					m_lightCollider = gameObject.AddComponent<SphereCollider>();
					m_lightCollider.radius = ((!IsEnabled) ? m_minColliderSize : m_colliderSize);
					m_lightCollider.isTrigger = true;
					m_lightCollider.center = Vector3.up * m_beamArcCenter.y;
					m_beamCollider = gameObject.AddComponent<SphereCollider>();
					m_beamCollider.radius = ((!IsEnabled) ? m_minColliderSize : (m_size / 2f));
					m_beamCollider.isTrigger = true;
					m_beamCollider.center = Vector3.up * (m_size / 2f);
					m_baseLightCollider = gameObject.AddComponent<SphereCollider>();
					m_baseLightCollider.radius = ((!IsEnabled) ? m_minColliderSize : (m_baseLightSize + 0.5f));
					m_baseLightCollider.isTrigger = true;
					m_baseLightCollider.center = Vector3.zero;
				}
				m_lightTrigger = gameObject.AddComponent<LightTrigger>();
				m_lightTrigger.Init(this);
			}
			else
			{
				if (m_lightType == PointLightMask.LightType.PointLight)
				{
					m_lightCollider = m_lightTrigger.gameObject.GetComponent<SphereCollider>();
					m_lightCollider.radius = ((!IsEnabled) ? m_minColliderSize : m_colliderSize);
					m_lightCollider.isTrigger = true;
					m_lightCollider.gameObject.layer = LayerMask.NameToLayer("Light");
				}
				else if (m_lightType == PointLightMask.LightType.BeamLight)
				{
					SphereCollider[] components = m_lightTrigger.gameObject.GetComponents<SphereCollider>();
					m_lightCollider = components[0];
					m_beamCollider = components[1];
					m_baseLightCollider = components[2];
					m_lightCollider.radius = ((!IsEnabled) ? m_minColliderSize : m_colliderSize);
					m_lightCollider.isTrigger = true;
					m_lightCollider.center = m_beamArcCenter;
					m_beamCollider.radius = ((!IsEnabled) ? m_minColliderSize : (m_size / 2f));
					m_beamCollider.isTrigger = true;
					m_beamCollider.center = Vector3.up * (m_size / 2f);
					m_baseLightCollider.radius = ((!IsEnabled) ? m_minColliderSize : (m_baseLightSize + 0.5f));
					m_baseLightCollider.isTrigger = true;
					m_baseLightCollider.center = Vector3.zero;
				}
				m_lightTrigger.Init(this);
			}
			RefreshColliderSizes(IsEnabled);
		}

		private void RefreshColliderSizes(bool _enabled)
		{
			if (!m_canCollide)
			{
				return;
			}
			if (m_lightType == PointLightMask.LightType.PointLight)
			{
				if (m_lightCollider != null)
				{
					m_lightCollider.radius = ((!_enabled) ? m_minColliderSize : m_colliderSize);
				}
			}
			else if (m_lightType == PointLightMask.LightType.BeamLight)
			{
				if (m_lightCollider != null)
				{
					m_lightCollider.radius = ((!_enabled) ? m_minColliderSize : m_colliderSize);
				}
				if (m_beamCollider != null)
				{
					m_beamCollider.radius = ((!_enabled) ? m_minColliderSize : (m_size / 2f));
				}
				if (m_baseLightCollider != null)
				{
					m_baseLightCollider.radius = ((!_enabled) ? m_minColliderSize : (m_baseLightSize + 0.5f));
				}
				if (!m_canBeLit)
				{
					if (m_lightCollider != null)
					{
						m_lightCollider.enabled = _enabled;
					}
					if (m_beamCollider != null)
					{
						m_beamCollider.enabled = _enabled;
					}
					if (m_baseLightCollider != null)
					{
						m_baseLightCollider.enabled = _enabled;
					}
				}
			}
		}

		private void ResetLayer()
		{
			if (m_lightCollider != null)
			{
				m_lightCollider.gameObject.layer = LayerMask.NameToLayer("Light");
			}
		}

		private void Toggle()
		{
			if (m_lightTransform != null)
			{
				StartCoroutine(LitSequence());
			}
		}

		private IEnumerator LitSequence()
		{
			float duration = 0f;
			if (IsEnabled)
			{
				duration = m_turnOnCurve[m_turnOnCurve.length - 1].time;
				m_lightTransform.localPosition = new Vector3(m_lightTransform.localPosition.x, m_lightTransform.localPosition.y, 0f);
				if (m_baseLightTransform)
				{
					m_baseLightTransform.localPosition = new Vector3(m_baseLightTransform.localPosition.x, m_baseLightTransform.localPosition.y, 0f);
				}
			}
			else
			{
				duration = m_turnOffCurve[m_turnOffCurve.length - 1].time;
			}
			RefreshColliderSizes(!IsEnabled);
			float timer = 0f;
			if (m_canCollide && m_lightCollider == null)
			{
				UnityEngine.Debug.LogWarning(transform.name + " collider is NULL");
			}
			while (m_usesCurves && timer < duration)
			{
				float fade = 1f;
				if (m_isEnabled)
				{
					fade = m_turnOnCurve.Evaluate(timer);
				}
				else
				{
					fade = m_turnOffCurve.Evaluate(timer);
				}
				if (m_lightType == PointLightMask.LightType.PointLight)
				{
					m_lightTransform.localScale = Vector3.up * fade * m_size + Vector3.right * fade * m_size;
					if (m_lightCollider != null)
					{
						m_lightCollider.radius = fade * m_colliderSize;
					}
				}
				else
				{
					m_lightTransform.localScale = Vector3.up * fade + Vector3.right * fade;
					m_baseLightTransform.localScale = Vector3.up * fade * m_baseLightSize + Vector3.right * fade * m_baseLightSize;
					if (m_lightCollider != null)
					{
						m_lightCollider.radius = fade * m_colliderSize;
					}
					if (m_beamCollider != null)
					{
						m_beamCollider.radius = fade * (m_size / 2f);
					}
					if (m_baseLightCollider != null)
					{
						m_baseLightCollider.radius = fade * (m_baseLightSize + 0.5f);
					}
				}
				if (m_lightTrigger)
				{
					m_lightTrigger.transform.position += Vector3.zero;
				}
				timer += Time.deltaTime;
				yield return null;
			}
			if (m_lightType == PointLightMask.LightType.PointLight)
			{
				m_lightTransform.localScale = Vector3.up * m_size + Vector3.right * m_size;
			}
			else
			{
				m_lightTransform.localScale = Vector3.up + Vector3.right;
				m_baseLightTransform.localScale = Vector3.up * m_baseLightSize + Vector3.right * m_baseLightSize;
			}
			RefreshColliderSizes(IsEnabled);
			if (!IsEnabled)
			{
				m_lightTransform.localPosition = new Vector3(m_lightTransform.localPosition.x, m_lightTransform.localPosition.y, -100f);
				if (m_baseLightTransform)
				{
					m_baseLightTransform.localPosition = new Vector3(m_baseLightTransform.localPosition.x, m_baseLightTransform.localPosition.y, 100f);
				}
				if (LightTurnedOff != null)
				{
					LightTurnedOff();
				}
			}
			else if (IsEnabled && LightTurnedOn != null)
			{
				LightTurnedOn();
			}
			yield break;
		}

		private void OnDrawGizmos()
		{
			if (m_lightType == PointLightMask.LightType.PointLight)
			{
				Gizmos.color = Color.yellow;
				Gizmos.DrawWireSphere(transform.position, m_size + m_borderWidth);
				Gizmos.color = Color.red;
				Gizmos.DrawWireSphere(transform.position, m_minColliderSize);
			}
			else if (m_lightType == PointLightMask.LightType.BeamLight)
			{
				Gizmos.color = Color.white;
				Vector3 a = Quaternion.AngleAxis(0f - m_beamAngle / 2f, transform.forward) * transform.up;
				Vector3 a2 = Quaternion.AngleAxis(m_beamAngle - m_beamAngle / 2f, transform.forward) * transform.up;
				Gizmos.DrawLine(transform.position, transform.position + a * m_size);
				Gizmos.DrawLine(transform.position, transform.position + a2 * m_size);
				Gizmos.color = Color.green;
				float innerBeamAngle = m_beamAngle * 0.6f;
				a = Quaternion.AngleAxis(0f - innerBeamAngle, transform.forward) * transform.up;
				a2 = Quaternion.AngleAxis(innerBeamAngle * 2f - innerBeamAngle, transform.forward) * transform.up;
				Gizmos.DrawLine(transform.position, transform.position + a * m_size);
				Gizmos.DrawLine(transform.position, transform.position + a2 * m_size);
			}
		}

		public PointLightMask.LightType LightType => m_lightType;

		public float Size
		{
			get => m_size;
			set => m_size = value;
		}

		public float BorderWidth => m_borderWidth;

		public float BeamAngle => m_beamAngle;

		public float BeamCut => m_beamCut;

		public int VertexCount => m_vertexCount;

		// The radius of the light's trigger, which PointLightContainer measures
		// from the mask it builds for the light.
		public float ColliderSize
		{
			get => m_colliderSize;
			set => m_colliderSize = value;
		}

		public Vector3 BeamArcCenter
		{
			get => m_beamArcCenter;
			set => m_beamArcCenter = value;
		}

		public Transform LightTransform
		{
			get => m_lightTransform;
			set => m_lightTransform = value;
		}

		public Transform BaseLightTransform
		{
			get => m_baseLightTransform;
			set => m_baseLightTransform = value;
		}

		public float BaseLightSize => m_baseLightSize;

		public AnimationCurve TurnOnCurve => m_turnOnCurve;

		public bool CanLightObjects
		{
			get => m_canLightObjects;
			set => m_canLightObjects = value;
		}

		public bool CanCollide
		{
			get => m_canCollide;
			set => m_canCollide = value;
		}

		public bool CanBeLit => m_canBeLit;

		public bool UsesCurves
		{
			get => m_usesCurves;
			set => m_usesCurves = value;
		}

		public event Action LightTurnedOff;

		public event Action LightTurnedOn;

		[FormerlySerializedAs("lightType")]
		[SerializeField]
		private PointLightMask.LightType m_lightType;

		[FormerlySerializedAs("size")]
		[LevelDataName("size")]
		[SerializeField]
		private float m_size = 1f;

		[FormerlySerializedAs("borderWidth")]
		[SerializeField]
		private float m_borderWidth = 0.3f;

		[FormerlySerializedAs("beamAngle")]
		[HideInInspector]
		[SerializeField]
		private float m_beamAngle = 45f;

		[FormerlySerializedAs("beamCut")]
		[HideInInspector]
		[SerializeField]
		private float m_beamCut = 0.5f;

		[FormerlySerializedAs("vertexCount")]
		[SerializeField]
		private int m_vertexCount = 100;

		[FormerlySerializedAs("colliderSize")]
		[HideInInspector]
		[SerializeField]
		private float m_colliderSize;

		[FormerlySerializedAs("beamArcCenter")]
		[HideInInspector]
		[SerializeField]
		private Vector3 m_beamArcCenter;

		[FormerlySerializedAs("lightTransform")]
		[SerializeField]
		private Transform m_lightTransform;

		[FormerlySerializedAs("baseLightTransform")]
		[HideInInspector]
		[SerializeField]
		private Transform m_baseLightTransform;

		[FormerlySerializedAs("baseLightSize")]
		[HideInInspector]
		[SerializeField]
		private float m_baseLightSize = 0.5f;

		[FormerlySerializedAs("turnOnCurve")]
		[SerializeField]
		private AnimationCurve m_turnOnCurve = AnimationCurve.Linear(0f, 0f, 0.3f, 1f);

		[FormerlySerializedAs("turnOffCurve")]
		[SerializeField]
		private AnimationCurve m_turnOffCurve = AnimationCurve.Linear(0f, 1f, 0.3f, 0f);

		[FormerlySerializedAs("_isEnabled")]
		[HideInInspector]
		[SerializeField]
		private bool m_isEnabled;

		[FormerlySerializedAs("minColliderSize")]
		[LevelDataName("minColliderSize")]
		[SerializeField]
		private float m_minColliderSize = 0.2f;

		[FormerlySerializedAs("canLitObjects")]
		[SerializeField]
		private bool m_canLightObjects;

		[FormerlySerializedAs("canCollide")]
		[SerializeField]
		private bool m_canCollide;

		[FormerlySerializedAs("canBeLit")]
		[SerializeField]
		private bool m_canBeLit;

		[FormerlySerializedAs("usesCurves")]
		[SerializeField]
		private bool m_usesCurves = true;

		private SphereCollider m_lightCollider;

		private SphereCollider m_beamCollider;

		private SphereCollider m_baseLightCollider;

		private LightTrigger m_lightTrigger;
	}
}
