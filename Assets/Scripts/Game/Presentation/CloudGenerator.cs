using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class CloudGenerator : WPFMonoBehaviour
	{
		// Opacity of the filled box that shows the cloud area in the Scene view.
		private const float GizmoFillAlpha = 0.2f;

		// Defaults for a new generator: how many clouds it spawns and how fast they drift.
		private const int DefaultMaxClouds = 10;

		private const float DefaultCloudVelocity = 10f;

		// Defaults for the cloud area: half its width, its depth and half its height.
		private const float DefaultCloudLimits = 1000f;

		private const float DefaultFarPlane = 100f;

		private const float DefaultHeight = 100f;

		private void Start()
		{
			if (m_useCustomParallax)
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
			component.Velocity = m_cloudVelocity;
			component.Limits = m_cloudLimits;
			m_currentClouds.Add(transform);
			transform.parent = base.transform;
		}

		public void OnDrawGizmosSelected()
		{
			Color blue = Color.blue;
			blue.a = GizmoFillAlpha;
			Gizmos.color = blue;
			Vector3 center = transform.position + Vector3.forward * m_farPlane * 0.5f;
			Vector3 size = new Vector3(m_cloudLimits * 2f, m_height * 2f, m_farPlane);
			Gizmos.DrawCube(center, size);
			Gizmos.color = Color.white;
			Gizmos.DrawWireCube(center, size);
		}

		[SerializeField]
		private List<Transform> m_cloudSet = new List<Transform>();
		public List<Transform> CloudSet => m_cloudSet;

		[SerializeField]
		private int m_maxClouds = DefaultMaxClouds;
		public int MaxClouds => m_maxClouds;

		[SerializeField]
		private float m_cloudVelocity = DefaultCloudVelocity;
		public float CloudVelocity => m_cloudVelocity;

		[SerializeField]
		private float m_cloudLimits = DefaultCloudLimits;
		public float CloudLimits => m_cloudLimits;

		[SerializeField]
		private float m_farPlane = DefaultFarPlane;
		public float FarPlane => m_farPlane;

		[SerializeField]
		private float m_height = DefaultHeight;
		public float Height => m_height;

		[FormerlySerializedAs("useCustomParallax")]
		[SerializeField]
		private bool m_useCustomParallax = true;
		public bool UseCustomParallax => m_useCustomParallax;

		protected List<Transform> m_currentClouds = new List<Transform>();
	}
}
