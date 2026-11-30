using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TimeBomb : BasePart
{
	public override bool CanBeEnclosed()
	{
		return true;
	}

	public override bool ValidatePart()
	{
		return true;
	}

	public override void Awake()
	{
		base.Awake();
		m_Visualization = transform.Find("Visualization").gameObject;
	}

	private void OnDestroy()
	{
		EventManager.Disconnect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
	}

	public override void Initialize()
	{
		contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), 1);
		EventManager.Connect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		CheckRotations();
	}

	private void OnGameStateChanged(GameStateChanged data)
	{
		if (data.state == LevelManager.GameState.CakeRaceCompleted)
		{
			EventManager.Disconnect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
			Explode();
		}
	}

	public override void ChangeVisualConnections()
	{
	}

	protected override void OnTouch()
	{
		Explode();
	}

	public void Explode()
	{
		if (!m_triggered)
		{
			m_triggered = true;
			contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), -1);
			Collider[] array = GamePhysics.OverlapSphere(transform.position, m_explosionRadius);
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
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.tntExplosion, transform.position);
			WPFMonoBehaviour.effectManager.CreateParticles(smokeCloudPrefab, transform.position - Vector3.forward * 12f, true);
			contraption.RemovePart(this);
			List<Joint> list = contraption.FindPartFixedJoints(this);
			if (list.Count > 0)
			{
				for (int j = 0; j < list.Count; j++)
				{
					bool flag = list[j].gameObject == this || list[j].connectedBody == this;
					bool flag2 = float.IsInfinity(list[j].breakForce);
					if (!flag2 || flag)
					{
						Destroy(list[j]);
					}
				}
				HandleJointBreak(float.MaxValue, true);
			}
			StartCoroutine(ShineLight());
			EventManager.Disconnect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
			EventManager.Send<TimeBombExplodeEvent>(new TimeBombExplodeEvent());
		}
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

	private void AddExplosionForce(GameObject target, float forceFactor)
	{
		Vector3 vector = target.transform.position - transform.position;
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
		Pig component2 = target.GetComponent<Pig>();
		if (component2)
		{
			component2.PrepareForTNT(transform.position, num);
			num *= 1.15f;
		}
		component.AddForce(num * vector.normalized, ForceMode.Impulse);
	}

	private void Update()
	{
		Vector3 position = transform.position;
		LevelManager.CameraLimits currentCameraLimits = WPFMonoBehaviour.levelManager.CurrentCameraLimits;
		if (position.x > currentCameraLimits.topLeft.x + currentCameraLimits.size.x * 1.1f || position.x < currentCameraLimits.topLeft.x - currentCameraLimits.size.x * 0.1f)
		{
			EventManager.Send<TimeBomb.BombOutOfBounds>(new TimeBomb.BombOutOfBounds());
		}
	}

	private IEnumerator ShineLight()
	{
		PointLightSource pls = GetComponentInChildren<PointLightSource>();
		if (pls)
		{
			MeshRenderer renderer = transform.GetComponentInChildren<MeshRenderer>();
			if (renderer)
			{
				renderer.enabled = false;
			}
			PointLightSource pointLightSource = pls;
			pointLightSource.onLightTurnOff = (Action)Delegate.Combine(pointLightSource.onLightTurnOff, new Action(delegate ()
			{
				Destroy(gameObject);
			}));
			pls.isEnabled = true;
			yield return new WaitForSeconds(pls.turnOnCurve[pls.turnOnCurve.length - 1].time);
			pls.isEnabled = false;
		}
		else
		{
			Destroy(gameObject);
		}
		yield break;
	}

	public override void SetRotation(BasePart.GridRotation rotation)
	{
		m_gridRotation = rotation;
		m_Visualization.transform.localRotation = Quaternion.AngleAxis(GetRotationAngle(rotation), Vector3.forward);
		CheckRotations();
	}

	private void FlipRotation(Transform target, bool flipX, bool flipY)
	{
		Vector3 localScale = target.localScale;
		if (flipX)
		{
			localScale.x = -Mathf.Abs(localScale.x);
		}
		else
		{
			localScale.x = Mathf.Abs(localScale.x);
		}
		if (flipY)
		{
			localScale.y = -Mathf.Abs(localScale.y);
		}
		else
		{
			localScale.y = Mathf.Abs(localScale.y);
		}
		target.localScale = localScale;
	}

	private void CheckRotations()
	{
		if (m_checkRotation && m_gridRotation == BasePart.GridRotation.Deg_90)
		{
			FlipRotation(m_Visualization.transform, true, false);
		}
		else if (m_checkRotation)
		{
			FlipRotation(m_Visualization.transform, false, false);
		}
	}

	[SerializeField]
	private float m_explosionImpulse;

	[SerializeField]
	private float m_explosionRadius;

	[SerializeField]
	private float m_triggerSpeed;

	[SerializeField]
	private GameObject smokeCloudPrefab;

	private GameObject m_Visualization;

	[SerializeField]
	private bool m_checkRotation;

	private bool m_triggered;

	public class BombOutOfBounds : EventManager.Event
	{
	}
}
