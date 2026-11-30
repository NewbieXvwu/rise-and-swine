using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Rocket : BasePropulsion
{
	public override bool IsEnabled()
	{
		float num = Time.time - m_timeBoostStarted;
		return num < m_ignitionTime + m_boostDuration + m_boostEndDuration;
	}

	public override BasePart.Direction EffectDirection()
	{
		return BasePart.Rotate(BasePart.Direction.Right, m_gridRotation);
	}

	public override void Awake()
	{
		base.Awake();
		m_leftAttachment = base.transform.Find("LeftAttachment").gameObject;
		m_rightAttachment = base.transform.Find("RightAttachment").gameObject;
		m_topAttachment = base.transform.Find("TopAttachment").gameObject;
		m_bottomAttachment = base.transform.Find("BottomAttachment").gameObject;
		m_leftAttachment.SetActive(false);
		m_rightAttachment.SetActive(false);
		m_topAttachment.SetActive(false);
		m_bottomAttachment.SetActive(false);
		Transform transform = base.transform.Find("BottleVisualization");
		if (transform)
		{
			m_visualization = transform.gameObject;
		}
		m_origScale = base.transform.localScale;
		m_timeBoostStarted = -1000f;
		m_boostUsed = false;
		m_currentAlpha = 1f;
		m_currentAlpha2 = 1f;
		m_enabled = false;
		if (m_content2)
		{
			m_content2.material.color = new Color(0f, 0f, 0f, 0f);
		}
	}

	private void OnDestroy()
	{
		if (m_loopAudioObject)
		{
			Singleton<AudioManager>.Instance.StopLoopingEffect(m_loopAudioObject.GetComponent<AudioSource>());
			UnityEngine.Object.Destroy(m_loopAudioObject);
		}
	}

	public override void ChangeVisualConnections()
	{
		bool flag = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Up, m_gridRotation));
		bool flag2 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Down, m_gridRotation));
		bool flag3 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Left, m_gridRotation));
		bool flag4 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Right, m_gridRotation));
		m_leftAttachment.SetActive(flag3);
		m_rightAttachment.SetActive(flag4);
		m_topAttachment.SetActive(flag);
		m_bottomAttachment.SetActive(flag2 || (!flag && !flag3 && !flag4));
		m_leftAttachment.GetComponent<BoxCollider>().isTrigger = !m_leftAttachment.activeInHierarchy;
		m_rightAttachment.GetComponent<BoxCollider>().isTrigger = !m_rightAttachment.activeInHierarchy;
		m_topAttachment.GetComponent<BoxCollider>().isTrigger = !m_topAttachment.activeInHierarchy;
		m_bottomAttachment.GetComponent<BoxCollider>().isTrigger = !m_bottomAttachment.activeInHierarchy;
	}

	public override BasePart.GridRotation AutoAlignRotation(BasePart.JointConnectionDirection target)
	{
		switch (target)
		{
			case BasePart.JointConnectionDirection.Right:
				return BasePart.GridRotation.Deg_90;
			case BasePart.JointConnectionDirection.Up:
				return BasePart.GridRotation.Deg_0;
			case BasePart.JointConnectionDirection.Left:
				return BasePart.GridRotation.Deg_90;
			case BasePart.JointConnectionDirection.Down:
				return BasePart.GridRotation.Deg_0;
			default:
				return BasePart.GridRotation.Deg_0;
		}
	}

	public override void Initialize()
	{
		base.contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), 1);
	}

	public void Update()
	{
		float num = Time.time - m_timeBoostStarted;
		if (m_boostUsed && m_content && m_currentAlpha > 0f)
		{
			m_currentAlpha -= Time.deltaTime;
			if (m_currentAlpha < 0f)
			{
				m_currentAlpha = 0f;
			}
			m_content.material.color = new Color(m_currentAlpha, m_currentAlpha, m_currentAlpha, m_currentAlpha);
			if (m_content2)
			{
				m_content2.material.color = new Color(1f - m_currentAlpha, 1f - m_currentAlpha, 1f - m_currentAlpha, 1f - m_currentAlpha);
			}
		}
		if (num < m_ignitionTime)
		{
			return;
		}
		if (m_boostUsed && m_content2 && m_currentAlpha2 > 0f)
		{
			m_currentAlpha2 -= Time.deltaTime;
			if (m_currentAlpha2 < 0f)
			{
				m_currentAlpha2 = 0f;
			}
			Color color = new Color(m_currentAlpha2, m_currentAlpha2, m_currentAlpha2, m_currentAlpha2);
			m_content2.material.color = color;
		}
	}

	public void FixedUpdate()
	{
		if (!m_enabled)
		{
			return;
		}
		float num = Time.time - m_timeBoostStarted;
		if (num < m_ignitionTime)
		{
			if (m_visualization)
			{
				m_visualization.transform.localPosition = UnityEngine.Random.insideUnitCircle * 0.1f;
			}
			return;
		}
		float num2 = 1f;
		if (num > m_ignitionTime)
		{
			if (m_boostUsed)
			{
				if (m_particlesIgnitionInstance && m_particlesIgnitionInstance.isPlaying)
				{
					m_particlesIgnitionInstance.Stop();
				}
				if (m_visualization)
				{
					Transform transform = m_visualization.transform.Find("Cork");
					if (transform)
					{
						transform.parent = base.transform.parent;
						transform.GetComponent<Cork>().Fly(-20f * base.transform.right, 200f, 0.75f);
					}
				}
			}
			if (num < m_ignitionTime + m_boostDuration + m_boostEndDuration)
			{
				if (!m_particlesFiringInstance.isPlaying)
				{
					m_particlesFiringInstance.Play();
				}
			}
			else if (m_particlesFiringInstance)
			{
				m_particlesFiringInstance.Stop();
			}
		}
		if (num > m_ignitionTime + m_boostDuration + m_boostEndDuration)
		{
			if (m_explodes)
			{
				Explode();
			}
			UnityEngine.Object.Destroy(m_particlesIgnitionInstance.gameObject);
			UnityEngine.Object.Destroy(m_particlesFiringInstance.gameObject);
			m_enabled = false;
		}
		if (num > m_ignitionTime + m_boostDuration)
		{
			num2 = 1f - (num - m_boostDuration - m_ignitionTime) / m_boostEndDuration;
		}
		float num3 = num2 * m_boostForce;
		Vector3 zero = Vector3.zero;
		Vector3 position = base.transform.position + zero * 0.5f;
		Vector3 vector = base.transform.TransformDirection(m_direction);
		num3 = LimitForceForSpeed(num3, vector);
		base.rigidbody.AddForceAtPosition(num3 * vector, position, ForceMode.Force);
	}

	private float LimitForceForSpeed(float forceMagnitude, Vector3 forceDir)
	{
		Vector3 velocity = base.rigidbody.linearVelocity;
		float num = Vector3.Dot(velocity.normalized, forceDir);
		if (num > 0f)
		{
			Vector3 vector = velocity * num;
			if (vector.magnitude > m_maximumSpeed)
			{
				return forceMagnitude / (1f + vector.magnitude - m_maximumSpeed);
			}
		}
		return forceMagnitude;
	}

	protected override void OnTouch()
	{
		if (m_boostUsed)
		{
			return;
		}
		m_enabled = !m_enabled;
		m_particlesIgnitionInstance.Play();
		m_timeBoostStarted = Time.time;
		m_boostUsed = true;
		base.contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), -1);
		if (m_loopAudio != null)
		{
			float length;
			if (m_shakeAudio != null)
			{
				length = m_shakeAudio.clip.length;
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(m_shakeAudio, base.transform);
			}
			else
			{
				length = m_launchAudio.clip.length;
			}
			base.StartCoroutine(CoroutineRunner.DelayActionSequence(delegate
			{
				m_loopAudioObject = Singleton<AudioManager>.Instance.SpawnLoopingEffect(m_loopAudio, base.transform);
				AudioSource loopAudioSource = m_loopAudioObject.GetComponent<AudioSource>();
				float originalVolume = loopAudioSource.volume;
				if (m_loopAudioTimeLimit > 0f)
				{
					base.StartCoroutine(CoroutineRunner.DeltaAction(m_loopAudioTimeLimit, false, delegate (float t)
					{
						loopAudioSource.volume = originalVolume * t;
					}));
				}
			}, length, false));
		}
		else
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(m_launchAudio, base.transform);
		}
		base.StartCoroutine(ShineRocketLight());
	}

	private IEnumerator ShineRocketLight()
	{
		pls = base.GetComponentInChildren<PointLightSource>();
		if (pls)
		{
			yield return new WaitForSeconds(m_ignitionTime);
			pls.isEnabled = true;
			yield return new WaitForSeconds(m_boostDuration + m_boostEndDuration);
			pls.isEnabled = false;
		}
		yield break;
	}

	public void Explode()
	{
		Collider[] array = GamePhysics.OverlapSphere(base.transform.position, m_explosionRadius);
		foreach (Collider collider in array)
		{
			GameObject gameObject = FindParentWithRigidBody(collider.gameObject);
			if (gameObject != null)
			{
				int num = CountChildColliders(gameObject, 0);
				AddExplosionForce(gameObject, 1f / (float)num);
			}
			TNT component = collider.GetComponent<TNT>();
			if (component)
			{
				component.Explode();
			}
		}
		WPFMonoBehaviour.effectManager.CreateParticles(m_smokeCloud, base.transform.position - Vector3.forward * 12f, true);
		Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.tntExplosion, base.transform.position);
		base.renderer.enabled = false;
		base.StartCoroutine(ShineExplosionLight());
	}

	private GameObject FindParentWithRigidBody(GameObject obj)
	{
		if (obj.GetComponent<Rigidbody>())
		{
			return obj;
		}
		if (obj.transform.parent)
		{
			return FindParentWithRigidBody(obj.transform.parent.gameObject);
		}
		return null;
	}

	private int CountChildColliders(GameObject obj, int count)
	{
		if (obj.GetComponent<Collider>())
		{
			count++;
		}
		for (int i = 0; i < obj.transform.childCount; i++)
		{
			count = CountChildColliders(obj.transform.GetChild(i).gameObject, count);
		}
		return count;
	}

	private void AddExplosionForce(GameObject target, float forceFactor)
	{
		Vector3 vector = target.transform.position - base.transform.position;
		float f = Mathf.Max(vector.magnitude, 1f);
		float num = forceFactor * m_explosionImpulse / Mathf.Pow(f, 1.5f);
		Rigidbody component = target.GetComponent<Rigidbody>();
		if (component.mass < 0.1f)
		{
			num *= component.mass;
		}
		else if (component.mass < 0.4f)
		{
			num *= component.mass / 0.4f;
		}
		component.AddForce(num * vector.normalized, ForceMode.Impulse);
	}

	private IEnumerator ShineExplosionLight()
	{
		PointLightSource pls = base.GetComponentInChildren<PointLightSource>();
		if (pls)
		{
			pls.size = 4f;
			if (base.renderer)
			{
				base.renderer.enabled = false;
			}
			PointLightSource pointLightSource = pls;
			pointLightSource.onLightTurnOff = (Action)Delegate.Combine(pointLightSource.onLightTurnOff, new Action(delegate ()
			{
				UnityEngine.Object.Destroy(base.gameObject);
			}));
			pls.isEnabled = true;
			yield return new WaitForSeconds(pls.turnOnCurve[pls.turnOnCurve.length - 1].time);
			pls.isEnabled = false;
		}
		else
		{
			UnityEngine.Object.Destroy(base.gameObject);
		}
		yield break;
	}

	public Vector3 m_direction = Vector3.up;

	public bool m_enabled;

	public bool m_explodes;

	public float m_boostForce = 10f;

	public float m_ignitionTime = 1f;

	public float m_boostDuration = 2f;

	public float m_boostEndDuration = 0.5f;

	public float m_maximumSpeed;

	public float m_explosionImpulse;

	public float m_explosionRadius;

	public float m_loopAudioTimeLimit;

	public Transform m_particlesIgnition;

	public Transform m_particlesFiring;

	public Transform m_particlesSmoke;

	public AudioSource m_loopAudio;

	public AudioSource m_launchAudio;

	public AudioSource m_shakeAudio;

	public GameObject m_smokeCloud;

	protected bool m_boostUsed;

	protected Vector3 m_origScale;

	protected float m_timeBoostStarted;

	protected float m_currentScale;

	protected bool m_firedRocket;

	public ParticleSystem m_particlesIgnitionInstance;

	public ParticleSystem m_particlesFiringInstance;

	private GameObject m_leftAttachment;

	private GameObject m_rightAttachment;

	private GameObject m_topAttachment;

	private GameObject m_bottomAttachment;

	private GameObject m_visualization;

	private GameObject m_loopAudioObject;

	public Renderer m_content;

	public Renderer m_content2;

	private float m_currentAlpha;

	private float m_currentAlpha2;

	private PointLightSource pls;
}
