using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class CrateCompassIndicator : WPFMonoBehaviour
	{
		public bool Done
		{
			get
			{
				return m_done;
			}
		}

		private void Awake()
		{
			UpdateViewExtents();
			m_meter = transform.Find("CrateCompassArrow/DistanceMeter").GetComponent<LineRenderer>();
		}

		private void Update()
		{
			if (m_crate == null || m_crate.collected || m_crate.transform.position.y < -20f)
			{
				TurnOff();
				return;
			}
			UpdateArrow();
			DrawMeter(m_normalizedDistance);
		}

		public void AttachToCrate(LootCrate crate)
		{
			m_crate = crate;
			SetCrateImage();
		}

		public void Show()
		{
			if (m_crate == null || m_crate.Collected)
			{
				TurnOff();
				return;
			}
			if (!gameObject.activeInHierarchy)
			{
				SetCrateImage();
				UpdateArrow();
				gameObject.SetActive(true);
			}
		}

		public void Hide()
		{
			if (gameObject.activeInHierarchy)
			{
				gameObject.SetActive(false);
			}
		}

		private void TurnOff()
		{
			m_done = true;
			gameObject.SetActive(false);
		}

		private void SetCrateImage()
		{
			if (m_crate == null || m_currentSprite != null)
			{
				return;
			}
			m_currentSprite = LootCrateGraphicSpawner.CreateCrateSmall(m_crate.CrateType, m_spriteParent, Vector3.zero, Vector3.one, Quaternion.identity);
			LayerHelper.SetLayer(m_currentSprite, gameObject.layer, true);
		}

		private void DrawMeter(float ratio)
		{
			int pointCount = (int)(ratio * 2f * 3.14159274f / 0.08726647f) + 1;
			m_meter.positionCount = pointCount;
			for (int i = 0; i < pointCount; i++)
			{
				float angle = 1.57079637f - (float)i * 0.08726647f;
				float x = 0.9f * RiseAndSwine.Core.FloatMath.Cos(angle);
				float y = 0.9f * RiseAndSwine.Core.FloatMath.Sin(angle);
				m_meter.SetPosition(i, new Vector3(x, y));
			}
		}

		private void UpdateViewExtents()
		{
			m_viewHalfWidth = 10f * (float)Screen.width / (float)Screen.height;
			m_viewHalfHeight = m_viewHalfWidth * (float)Screen.height / (float)Screen.width;
		}

		private void UpdateArrow()
		{
			if (m_crate == null)
			{
				return;
			}
			// The window can be resized at any time, so derive the HUD extents from the
			// current aspect ratio instead of the one seen in Awake().
			UpdateViewExtents();
			float hudCameraX = 0f;
			float hudCameraY = 0f;
			if (WPFMonoBehaviour.hudCamera)
			{
				hudCameraX = WPFMonoBehaviour.hudCamera.transform.position.x;
				hudCameraY = WPFMonoBehaviour.hudCamera.transform.position.y;
			}
			Vector3 cameraPosition = WPFMonoBehaviour.mainCamera.transform.position;
			Vector2 directionToCrate = m_crate.transform.position - cameraPosition;
			directionToCrate.Normalize();
			float edgeDistance = Mathf.Min(Mathf.Abs(m_viewHalfWidth / directionToCrate.x), Mathf.Abs(m_viewHalfHeight / directionToCrate.y));
			directionToCrate.Scale(new Vector3(edgeDistance + m_offset, edgeDistance + m_offset, 0f));
			float orthographicSize = WPFMonoBehaviour.mainCamera.orthographicSize;
			float x = Mathf.Clamp(Mathf.Abs(m_crate.transform.position.x - cameraPosition.x), orthographicSize * (float)Screen.width / (float)Screen.height, 50f) - orthographicSize * (float)Screen.width / (float)Screen.height;
			float y = Mathf.Clamp(Mathf.Abs(m_crate.transform.position.y - cameraPosition.y), orthographicSize, 50f) - orthographicSize;
			Vector3 distanceBeyondView = new Vector3(x, y, 0f);
			m_normalizedDistance = Mathf.Clamp01(distanceBeyondView.magnitude / 50f);
			transform.position = new Vector3(hudCameraX + directionToCrate.x, hudCameraY + directionToCrate.y, transform.position.z);
			Transform arrow = transform.GetChild(0);
			if (arrow != null)
			{
				arrow.localRotation = Quaternion.LookRotation(arrow.forward, new Vector3(directionToCrate.x, directionToCrate.y, 0f));
			}
		}

		public bool CheckCrateOnScreen()
		{
			Vector3 cameraPosition = Camera.main.transform.position;
			return Mathf.Abs(m_crate.transform.position.y - cameraPosition.y) < Camera.main.orthographicSize && Mathf.Abs(m_crate.transform.position.x - cameraPosition.x) < Camera.main.orthographicSize * (float)Screen.width / (float)Screen.height;
		}

		[SerializeField]
		private float m_offset;

		[SerializeField]
		private Transform m_spriteParent;

		private LootCrate m_crate;

		private GameObject m_currentSprite;

		private float m_viewHalfWidth;

		private float m_viewHalfHeight;

		private bool m_done;

		private LineRenderer m_meter;

		private float m_normalizedDistance;
	}
}
