using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class CloudGenerator : WPFMonoBehaviour
	{
		private void Start()
		{
			if (useCustomParallax)
			{
				ParallaxManager.ParallaxCustomLayer pcl = default(ParallaxManager.ParallaxCustomLayer);
				pcl.layer = gameObject;
				pcl.speedX = 1f;
				ParallaxManager parallaxManager = FindAnyObjectByType(typeof(ParallaxManager)) as ParallaxManager;
				parallaxManager.RegisterParallaxLayer(pcl);
			}
			for (int i = 0; i < m_maxClouds; i++)
			{
				SpawnCloud();
			}
		}

		private void SpawnCloud()
		{
			Vector3 vector = new Vector3(UnityEngine.Random.Range(-m_cloudLimits, m_cloudLimits), UnityEngine.Random.Range(-m_height, m_height), UnityEngine.Random.Range(0f, m_farPlane));
			vector += base.transform.position;
			Transform original = m_cloudSet[UnityEngine.Random.Range(0, m_cloudSet.Count)];
			Transform transform = Instantiate<Transform>(original, vector, Quaternion.identity);
			CloudMover component = transform.GetComponent<CloudMover>();
			component.m_velocity = m_cloudVelocity;
			component.m_limits = m_cloudLimits;
			m_currentClouds.Add(transform);
			transform.parent = base.transform;
		}

		public void OnDrawGizmosSelected()
		{
			Color blue = Color.blue;
			blue.a = 0.2f;
			Gizmos.color = blue;
			Vector3 center = transform.position + Vector3.forward * m_farPlane * 0.5f;
			Vector3 size = new Vector3(m_cloudLimits * 2f, m_height * 2f, m_farPlane);
			Gizmos.DrawCube(center, size);
			Gizmos.color = Color.white;
			Gizmos.DrawWireCube(center, size);
		}

		public List<Transform> m_cloudSet = new List<Transform>();

		public int m_maxClouds = 10;

		public float m_cloudVelocity = 10f;

		public float m_cloudLimits = 1000f;

		public float m_farPlane = 100f;

		public float m_height = 100f;

		public bool useCustomParallax = true;

		protected List<Transform> m_currentClouds = new List<Transform>();
	}
}
