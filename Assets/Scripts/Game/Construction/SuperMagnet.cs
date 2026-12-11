using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	public class SuperMagnet : WPFMonoBehaviour
	{
		private void Start()
		{
			m_lastTimeCheckCollisions = 0f;
			m_collisions = new List<GameObject>(16);
			// The effect is added once; a magnet that has it keeps it.
			if (transform.Find(WPFMonoBehaviour.gameData.m_superMagnetEffect.name) == null)
			{
				GameObject gameObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_superMagnetEffect, transform.position, transform.rotation);
				gameObject.name = WPFMonoBehaviour.gameData.m_superMagnetEffect.name;
				gameObject.transform.parent = transform;
			}
		}

		private void OnDestroy()
		{
			Transform transform = base.transform.Find(WPFMonoBehaviour.gameData.m_superMagnetEffect.name);
			// Only a magnet that got the effect has one to destroy.
			if (transform)
			{
				Destroy(transform.gameObject);
			}
		}

		private void Update()
		{
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Running && Time.time - m_lastTimeCheckCollisions > 0.5f)
			{
				Collider[] array = GamePhysics.OverlapSphere(transform.position, m_radius);
				foreach (Collider collider in array)
				{
					if ((collider.GetComponent<OneTimeCollectable>() || collider.GetComponent<Collectable>()) && collider.GetComponent<SecretPlace>() == null && collider.GetComponent<SecretStatue>() == null && !m_collisions.Contains(collider.gameObject))
					{
						m_collisions.Add(collider.gameObject);
					}
				}
				m_lastTimeCheckCollisions = Time.time;
			}
		}

		private void FixedUpdate()
		{
			if (WPFMonoBehaviour.levelManager == null)
			{
				return;
			}
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Running && m_collisions != null)
			{
				for (int i = 0; i < m_collisions.Count; i++)
				{
					GameObject gameObject = m_collisions[i];
					if (!(gameObject == null))
					{
						Vector3 vector = transform.position - gameObject.transform.position;
						float distance = Vector3.Distance(transform.position, gameObject.transform.position);
						float speed = Mathf.Lerp(m_speedMax, m_speedMin, distance / m_radius);
						gameObject.transform.position += Time.fixedDeltaTime * speed * vector.normalized;
					}
				}
			}
		}

		private void OnDrawGizmos()
		{
			Gizmos.color = Color.red;
			Gizmos.DrawWireSphere(transform.position, m_radius);
		}

		public float m_radius = 5f;

		public float m_speedMin = 3f;

		public float m_speedMax = 8f;

		private List<GameObject> m_collisions;

		private float m_lastTimeCheckCollisions;
	}
}
