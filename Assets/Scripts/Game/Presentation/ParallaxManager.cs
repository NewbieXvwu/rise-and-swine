using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class ParallaxManager : MonoBehaviour
	{
		// How far each layer moves for each unit the camera moves sideways: 1 follows
		// the camera exactly, smaller values lag behind (farther away), and the foreground
		// moves against the camera because it is closer than the play plane.
		private const float ForegroundSpeedX = 0.4f;

		private const float FurtherSpeedX = 0.7f;

		private const float FarSpeedX = 0.6f;

		private const float NearSpeedX = 0.4f;

		private const float SkySpeedX = 0.8f;

		// The foreground slides down by this fraction of the camera's vertical movement.
		private const float ForegroundSpeedY = 0.2f;

		private void Start()
		{
			m_backgroundLayerFurther = GameObject.FindGameObjectsWithTag("ParallaxLayerFurther");
			m_backgroundLayerFar = GameObject.FindGameObjectsWithTag("ParallaxLayerFar");
			m_backgroundLayerNear = GameObject.FindGameObjectsWithTag("ParallaxLayerNear");
			m_backgroundLayerSky = GameObject.FindGameObjectsWithTag("ParallaxLayerSky");
			m_backgroundLayerFixedFollowCamera = GameObject.FindGameObjectsWithTag("ParallaxLayerFixedFollowCamera");
			int foregroundCount = GameObject.FindGameObjectsWithTag("ParallaxLayerForeground").Length;
			m_backgroundLayerForeground = GameObject.FindGameObjectsWithTag("ParallaxLayerForeground");
			foreach (GameObject foregroundLayer in m_backgroundLayerForeground)
			{
				foregroundLayer.AddComponent<BaseTransform>();
			}
			foreach (GameObject farLayer in m_backgroundLayerFar)
			{
				farLayer.AddComponent<BaseTransform>();
			}
			foreach (GameObject nearLayer in m_backgroundLayerNear)
			{
				nearLayer.AddComponent<BaseTransform>();
			}
			foreach (GameObject furtherLayer in m_backgroundLayerFurther)
			{
				furtherLayer.AddComponent<BaseTransform>();
			}
			foreach (GameObject skyLayer in m_backgroundLayerSky)
			{
				skyLayer.AddComponent<BaseTransform>();
			}
			foreach (GameObject fixedFollowCameraLayer in m_backgroundLayerFixedFollowCamera)
			{
				fixedFollowCameraLayer.AddComponent<BaseTransform>();
			}
			foreach (ParallaxCustomLayer customLayer in m_miscellanousLayer)
			{
				customLayer.layer.AddComponent<BaseTransform>();
			}
			if (foregroundCount > 0)
			{
				m_fgLimitY = m_backgroundLayerForeground[0].transform.position.y;
			}
			m_oldPosition = transform.position;
		}

		private void SetHorizontalPosition(GameObject[] objects, float scale)
		{
			foreach (GameObject layer in objects)
			{
				Vector3 layerPosition = layer.transform.position;
				layerPosition.x = layer.GetComponent<BaseTransform>().position.x + m_offset.x * scale;
				layer.transform.position = layerPosition;
			}
		}

		private void Update()
		{
			float deltaX = transform.position.x - m_oldPosition.x;
			float deltaY = transform.position.y - m_oldPosition.y;
			m_offset.x = m_offset.x + deltaX;
			if (deltaX != 0f)
			{
				SetHorizontalPosition(m_backgroundLayerForeground, -ForegroundSpeedX);
				SetHorizontalPosition(m_backgroundLayerFurther, FurtherSpeedX);
				SetHorizontalPosition(m_backgroundLayerFar, FarSpeedX);
				SetHorizontalPosition(m_backgroundLayerNear, NearSpeedX);
				SetHorizontalPosition(m_backgroundLayerSky, SkySpeedX);
				SetHorizontalPosition(m_backgroundLayerFixedFollowCamera, 1f);
				for (int customLayerIndex = 0; customLayerIndex < m_miscellanousLayer.Count; customLayerIndex++)
				{
					ParallaxCustomLayer customLayer = m_miscellanousLayer[customLayerIndex];
					Vector3 layerPosition = customLayer.layer.transform.position;
					layerPosition.x = customLayer.layer.GetComponent<BaseTransform>().position.x + m_offset.x * customLayer.speedX;
					customLayer.layer.transform.position = layerPosition;
				}
			}
			if (deltaY != 0f)
			{
				for (int foregroundIndex = 0; foregroundIndex < m_backgroundLayerForeground.Length; foregroundIndex++)
				{
					GameObject foregroundLayer = m_backgroundLayerForeground[foregroundIndex];
					Vector3 foregroundPosition = foregroundLayer.transform.position;
					if (foregroundPosition.y <= m_fgLimitY)
					{
						foregroundPosition -= Vector3.up * deltaY * ForegroundSpeedY;
					}
					else
					{
						foregroundPosition.y = m_fgLimitY;
					}
					foregroundLayer.transform.position = foregroundPosition;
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
