using System;
using System.Collections;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	[Serializable]
	public class PointLightSource : MonoBehaviour, ICreationOrdered
	{
		// CreationRecord of a light made after the level loaded: newer than any
		// light the level made while it loaded.
		public const int CreatedAfterLoad = CreationKey.CreatedAfterLoad;

		// The level record LevelLoader is making, from the start of the record
		// until the next one or the end of the level; CreatedAfterLoad
		// otherwise.
		internal static int RecordBeingLoaded
		{
			get => CreationKey.RecordBeingLoaded;
			set => CreationKey.RecordBeingLoaded = value;
		}

		// When this light was made, for the order of the light pool
		// (PointLightContainer.SortInCreationOrder): the level record being
		// loaded at the time, or CreatedAfterLoad, and a number that grows with
		// every ordered object made. The original game's pool was newest light
		// first, by the instance ID Unity gave the object when it was made,
		// also when it was made inactive (docs/research/retail-light-order.md).
		// Awake and OnEnable only run once the object is active, so both are
		// taken when the component is constructed, which Unity does when it
		// makes the object. They describe this instance, so they are not
		// serialized and a copy gets its own.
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

		public bool isEnabled
		{
			get
			{
				return _isEnabled;
			}
			set
			{
				_isEnabled = value;
				if (_isEnabled)
				{
					ResetLayer();
				}
				Toggle();
			}
		}

		public void Init()
		{
			lightTransform.localPosition = ((!isEnabled) ? new Vector3(lightTransform.localPosition.x, lightTransform.localPosition.y, -100f) : new Vector3(lightTransform.localPosition.x, lightTransform.localPosition.y, 0f));
			if (baseLightTransform)
			{
				baseLightTransform.localPosition = ((!isEnabled) ? new Vector3(baseLightTransform.localPosition.x, baseLightTransform.localPosition.y, -100f) : new Vector3(baseLightTransform.localPosition.x, baseLightTransform.localPosition.y, 0f));
			}
			if (!canCollide)
			{
				return;
			}
			lt = GetComponentInChildren<LightTrigger>();
			if (lt == null)
			{
				GameObject gameObject = new GameObject(transform.name + "_LightCollider");
				gameObject.transform.parent = transform;
				gameObject.transform.localPosition = Vector3.zero;
				gameObject.transform.localRotation = Quaternion.identity;
				gameObject.layer = LayerMask.NameToLayer("Light");
				if (gameObject.GetComponent<Rigidbody>() == null && base.gameObject.isStatic && canCollide)
				{
					gameObject.AddComponent<Rigidbody>();
					gameObject.GetComponent<Rigidbody>().isKinematic = true;
					gameObject.GetComponent<Rigidbody>().useGravity = false;
				}
				if (lightType == PointLightMask.LightType.PointLight)
				{
					sphereCollider = gameObject.AddComponent<SphereCollider>();
					sphereCollider.radius = ((!isEnabled) ? minColliderSize : colliderSize);
					sphereCollider.isTrigger = true;
				}
				else if (lightType == PointLightMask.LightType.BeamLight)
				{
					sphereCollider = gameObject.AddComponent<SphereCollider>();
					sphereCollider.radius = ((!isEnabled) ? minColliderSize : colliderSize);
					sphereCollider.isTrigger = true;
					sphereCollider.center = Vector3.up * beamArcCenter.y;
					sphereCollider2 = gameObject.AddComponent<SphereCollider>();
					sphereCollider2.radius = ((!isEnabled) ? minColliderSize : (size / 2f));
					sphereCollider2.isTrigger = true;
					sphereCollider2.center = Vector3.up * (size / 2f);
					baseLightCollider = gameObject.AddComponent<SphereCollider>();
					baseLightCollider.radius = ((!isEnabled) ? minColliderSize : (baseLightSize + 0.5f));
					baseLightCollider.isTrigger = true;
					baseLightCollider.center = Vector3.zero;
				}
				lt = gameObject.AddComponent<LightTrigger>();
				lt.Init(this);
			}
			else
			{
				if (lightType == PointLightMask.LightType.PointLight)
				{
					sphereCollider = lt.gameObject.GetComponent<SphereCollider>();
					sphereCollider.radius = ((!isEnabled) ? minColliderSize : colliderSize);
					sphereCollider.isTrigger = true;
					sphereCollider.gameObject.layer = LayerMask.NameToLayer("Light");
				}
				else if (lightType == PointLightMask.LightType.BeamLight)
				{
					SphereCollider[] components = lt.gameObject.GetComponents<SphereCollider>();
					sphereCollider = components[0];
					sphereCollider2 = components[1];
					baseLightCollider = components[2];
					sphereCollider.radius = ((!isEnabled) ? minColliderSize : colliderSize);
					sphereCollider.isTrigger = true;
					sphereCollider.center = beamArcCenter;
					sphereCollider2.radius = ((!isEnabled) ? minColliderSize : (size / 2f));
					sphereCollider2.isTrigger = true;
					sphereCollider2.center = Vector3.up * (size / 2f);
					baseLightCollider.radius = ((!isEnabled) ? minColliderSize : (baseLightSize + 0.5f));
					baseLightCollider.isTrigger = true;
					baseLightCollider.center = Vector3.zero;
				}
				lt.Init(this);
			}
			RefreshColliderSizes(isEnabled);
		}

		private void RefreshColliderSizes(bool _enabled)
		{
			if (!canCollide)
			{
				return;
			}
			if (lightType == PointLightMask.LightType.PointLight)
			{
				if (sphereCollider != null)
				{
					sphereCollider.radius = ((!_enabled) ? minColliderSize : colliderSize);
				}
			}
			else if (lightType == PointLightMask.LightType.BeamLight)
			{
				if (sphereCollider != null)
				{
					sphereCollider.radius = ((!_enabled) ? minColliderSize : colliderSize);
				}
				if (sphereCollider2 != null)
				{
					sphereCollider2.radius = ((!_enabled) ? minColliderSize : (size / 2f));
				}
				if (baseLightCollider != null)
				{
					baseLightCollider.radius = ((!_enabled) ? minColliderSize : (baseLightSize + 0.5f));
				}
				if (!canBeLit)
				{
					if (sphereCollider != null)
					{
						sphereCollider.enabled = _enabled;
					}
					if (sphereCollider2 != null)
					{
						sphereCollider2.enabled = _enabled;
					}
					if (baseLightCollider != null)
					{
						baseLightCollider.enabled = _enabled;
					}
				}
			}
		}

		private void ResetLayer()
		{
			if (sphereCollider != null)
			{
				sphereCollider.gameObject.layer = LayerMask.NameToLayer("Light");
			}
		}

		private void Toggle()
		{
			if (lightTransform != null)
			{
				StartCoroutine(LitSequence());
			}
		}

		private IEnumerator LitSequence()
		{
			float duration = 0f;
			if (isEnabled)
			{
				duration = turnOnCurve[turnOnCurve.length - 1].time;
				lightTransform.localPosition = new Vector3(lightTransform.localPosition.x, lightTransform.localPosition.y, 0f);
				if (baseLightTransform)
				{
					baseLightTransform.localPosition = new Vector3(baseLightTransform.localPosition.x, baseLightTransform.localPosition.y, 0f);
				}
			}
			else
			{
				duration = turnOffCurve[turnOffCurve.length - 1].time;
			}
			RefreshColliderSizes(!isEnabled);
			float timer = 0f;
			if (canCollide && sphereCollider == null)
			{
				UnityEngine.Debug.LogWarning(transform.name + " collider is NULL");
			}
			while (usesCurves && timer < duration)
			{
				float fade = 1f;
				if (_isEnabled)
				{
					fade = turnOnCurve.Evaluate(timer);
				}
				else
				{
					fade = turnOffCurve.Evaluate(timer);
				}
				if (lightType == PointLightMask.LightType.PointLight)
				{
					lightTransform.localScale = Vector3.up * fade * size + Vector3.right * fade * size;
					if (sphereCollider != null)
					{
						sphereCollider.radius = fade * colliderSize;
					}
				}
				else
				{
					lightTransform.localScale = Vector3.up * fade + Vector3.right * fade;
					baseLightTransform.localScale = Vector3.up * fade * baseLightSize + Vector3.right * fade * baseLightSize;
					if (sphereCollider != null)
					{
						sphereCollider.radius = fade * colliderSize;
					}
					if (sphereCollider2 != null)
					{
						sphereCollider2.radius = fade * (size / 2f);
					}
					if (baseLightCollider != null)
					{
						baseLightCollider.radius = fade * (baseLightSize + 0.5f);
					}
				}
				if (lt)
				{
					lt.transform.position += Vector3.zero;
				}
				timer += Time.deltaTime;
				yield return null;
			}
			if (lightType == PointLightMask.LightType.PointLight)
			{
				lightTransform.localScale = Vector3.up * size + Vector3.right * size;
			}
			else
			{
				lightTransform.localScale = Vector3.up + Vector3.right;
				baseLightTransform.localScale = Vector3.up * baseLightSize + Vector3.right * baseLightSize;
			}
			RefreshColliderSizes(isEnabled);
			if (!isEnabled)
			{
				lightTransform.localPosition = new Vector3(lightTransform.localPosition.x, lightTransform.localPosition.y, -100f);
				if (baseLightTransform)
				{
					baseLightTransform.localPosition = new Vector3(baseLightTransform.localPosition.x, baseLightTransform.localPosition.y, 100f);
				}
				if (onLightTurnOff != null)
				{
					onLightTurnOff();
				}
			}
			else if (isEnabled && onLightTurnOn != null)
			{
				onLightTurnOn();
			}
			yield break;
		}

		private void OnDrawGizmos()
		{
			if (lightType == PointLightMask.LightType.PointLight)
			{
				Gizmos.color = Color.yellow;
				Gizmos.DrawWireSphere(transform.position, size + borderWidth);
				Gizmos.color = Color.red;
				Gizmos.DrawWireSphere(transform.position, minColliderSize);
			}
			else if (lightType == PointLightMask.LightType.BeamLight)
			{
				Gizmos.color = Color.white;
				Vector3 a = Quaternion.AngleAxis(0f - beamAngle / 2f, transform.forward) * transform.up;
				Vector3 a2 = Quaternion.AngleAxis(beamAngle - beamAngle / 2f, transform.forward) * transform.up;
				Gizmos.DrawLine(transform.position, transform.position + a * size);
				Gizmos.DrawLine(transform.position, transform.position + a2 * size);
				Gizmos.color = Color.green;
				float num = beamAngle * 0.6f;
				a = Quaternion.AngleAxis(0f - num, transform.forward) * transform.up;
				a2 = Quaternion.AngleAxis(num * 2f - num, transform.forward) * transform.up;
				Gizmos.DrawLine(transform.position, transform.position + a * size);
				Gizmos.DrawLine(transform.position, transform.position + a2 * size);
			}
		}

		public PointLightMask.LightType lightType;

		public float size = 1f;

		public float borderWidth = 0.3f;

		[HideInInspector]
		public float beamAngle = 45f;

		[HideInInspector]
		public float beamCut = 0.5f;

		public int vertexCount = 100;

		[HideInInspector]
		public float colliderSize;

		[HideInInspector]
		public Vector3 beamArcCenter;

		public Transform lightTransform;

		[HideInInspector]
		public Transform baseLightTransform;

		[HideInInspector]
		public float baseLightSize = 0.5f;

		public AnimationCurve turnOnCurve = AnimationCurve.Linear(0f, 0f, 0.3f, 1f);

		public AnimationCurve turnOffCurve = AnimationCurve.Linear(0f, 1f, 0.3f, 0f);

		public Action onLightTurnOff;

		public Action onLightTurnOn;

		[HideInInspector]
		[SerializeField]
		private bool _isEnabled;

		[SerializeField]
		private float minColliderSize = 0.2f;

		public bool canLitObjects;

		public bool canCollide;

		public bool canBeLit;

		public bool usesCurves = true;

		private SphereCollider sphereCollider;

		private SphereCollider sphereCollider2;

		private SphereCollider baseLightCollider;

		private LightTrigger lt;
	}
}
