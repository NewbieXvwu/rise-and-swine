using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class ParallaxManager : MonoBehaviour
	{
		private void Start()
		{
			m_backgroundLayerFurther = GameObject.FindGameObjectsWithTag("ParallaxLayerFurther");
			m_backgroundLayerFar = GameObject.FindGameObjectsWithTag("ParallaxLayerFar");
			m_backgroundLayerNear = GameObject.FindGameObjectsWithTag("ParallaxLayerNear");
			m_backgroundLayerSky = GameObject.FindGameObjectsWithTag("ParallaxLayerSky");
			m_backgroundLayerFixedFollowCamera = GameObject.FindGameObjectsWithTag("ParallaxLayerFixedFollowCamera");
			int num = GameObject.FindGameObjectsWithTag("ParallaxLayerForeground").Length;
			m_backgroundLayerForeground = GameObject.FindGameObjectsWithTag("ParallaxLayerForeground");
			foreach (GameObject gameObject in m_backgroundLayerForeground)
			{
				gameObject.AddComponent<BaseTransform>();
			}
			foreach (GameObject gameObject2 in m_backgroundLayerFar)
			{
				gameObject2.AddComponent<BaseTransform>();
			}
			foreach (GameObject gameObject3 in m_backgroundLayerNear)
			{
				gameObject3.AddComponent<BaseTransform>();
			}
			foreach (GameObject gameObject4 in m_backgroundLayerFurther)
			{
				gameObject4.AddComponent<BaseTransform>();
			}
			foreach (GameObject gameObject5 in m_backgroundLayerSky)
			{
				gameObject5.AddComponent<BaseTransform>();
			}
			foreach (GameObject gameObject6 in m_backgroundLayerFixedFollowCamera)
			{
				gameObject6.AddComponent<BaseTransform>();
			}
			foreach (ParallaxCustomLayer parallaxCustomLayer in m_miscellanousLayer)
			{
				parallaxCustomLayer.layer.AddComponent<BaseTransform>();
			}
			if (num > 0)
			{
				m_fgLimitY = m_backgroundLayerForeground[0].transform.position.y;
			}
			m_oldPosition = transform.position;
		}

		private void SetHorizontalPosition(GameObject[] objects, float scale)
		{
			foreach (GameObject gameObject in objects)
			{
				Vector3 position = gameObject.transform.position;
				position.x = gameObject.GetComponent<BaseTransform>().position.x + m_offset.x * scale;
				gameObject.transform.position = position;
			}
		}

		private void Update()
		{
			float num = transform.position.x - m_oldPosition.x;
			float num2 = transform.position.y - m_oldPosition.y;
			m_offset.x = m_offset.x + num;
			if (num != 0f)
			{
				SetHorizontalPosition(m_backgroundLayerForeground, -0.4f);
				SetHorizontalPosition(m_backgroundLayerFurther, 0.7f);
				SetHorizontalPosition(m_backgroundLayerFar, 0.6f);
				SetHorizontalPosition(m_backgroundLayerNear, 0.4f);
				SetHorizontalPosition(m_backgroundLayerSky, 0.8f);
				SetHorizontalPosition(m_backgroundLayerFixedFollowCamera, 1f);
				for (int i = 0; i < m_miscellanousLayer.Count; i++)
				{
					ParallaxCustomLayer parallaxCustomLayer = m_miscellanousLayer[i];
					Vector3 position = parallaxCustomLayer.layer.transform.position;
					position.x = parallaxCustomLayer.layer.GetComponent<BaseTransform>().position.x + m_offset.x * parallaxCustomLayer.speedX;
					parallaxCustomLayer.layer.transform.position = position;
				}
			}
			if (num2 != 0f)
			{
				for (int j = 0; j < m_backgroundLayerForeground.Length; j++)
				{
					GameObject gameObject = m_backgroundLayerForeground[j];
					Vector3 vector = gameObject.transform.position;
					if (vector.y <= m_fgLimitY)
					{
						vector -= Vector3.up * num2 * 0.2f;
					}
					else
					{
						vector.y = m_fgLimitY;
					}
					gameObject.transform.position = vector;
				}
			}
			m_oldPosition = transform.position;
		}

		public void RegisterParallaxLayer(ParallaxCustomLayer pcl)
		{
			m_miscellanousLayer.Add(pcl);
			pcl.layer.AddComponent<BaseTransform>();
		}

		protected GameObject[] m_backgroundLayerFurther;

		protected GameObject[] m_backgroundLayerFar;

		protected GameObject[] m_backgroundLayerNear;

		protected GameObject[] m_backgroundLayerSky;

		protected GameObject[] m_backgroundLayerForeground;

		protected GameObject[] m_backgroundLayerFixedFollowCamera;

		protected float m_fgLimitY;

		protected List<ParallaxCustomLayer> m_miscellanousLayer = new List<ParallaxCustomLayer>();

		protected Vector3 m_offset;

		protected Vector3 m_oldPosition;

		public struct ParallaxCustomLayer
		{
			public GameObject layer;

			public float speedX;
		}
	}
}
