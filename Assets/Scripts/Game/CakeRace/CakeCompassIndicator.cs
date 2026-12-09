using RiseAndSwine.CakeRace;
using RiseAndSwine.Ui;
using UnityEngine;
using RiseAndSwine.Core;

namespace RiseAndSwine.CakeRace
{
	public class CakeCompassIndicator : MonoBehaviour
	{
		public bool Done
		{
			get
			{
				return m_done;
			}
		}

		public void AttachToCake(Cake cake)
		{
			m_cake = cake;
		}

		public void Show()
		{
			if (m_cake == null || m_cake.collected)
			{
				TurnOff();
				return;
			}
			if (!gameObject.activeInHierarchy)
			{
				SetCakeImage();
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

		private void SetCakeImage()
		{
		}

		private void Awake()
		{
			UpdateViewExtents();
			m_animation = GetComponent<SpriteAnimation>();
			m_compassAnimation = transform.Find("CakeCompassArrow").GetComponent<SpriteAnimation>();
			m_meter = transform.Find("CakeCompassArrow/DistanceMeter").GetComponent<LineRenderer>();
		}

		private void Update()
		{
			if (m_cake == null || m_cake.collected || m_cake.transform.position.y < -20f)
			{
				TurnOff();
				return;
			}
			SetCakeImage();
			UpdateArrow();
			DrawMeter(m_normalizedDistanceToCake);
		}

		private void TurnOff()
		{
			m_done = true;
			gameObject.SetActive(false);
		}

		private void DrawMeter(float ratio)
		{
			int pointCount = (int)(ratio * 2f * 3.14159274f / 0.08726647f) + 1;
			m_meter.positionCount = pointCount;
			for (int i = 0; i < pointCount; i++)
			{
				float angle = 1.57079637f - (float)i * 0.08726647f;
				float x = 0.9f * FloatMath.Cos(angle);
				float y = 0.9f * FloatMath.Sin(angle);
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
			if (m_cake == null)
			{
				return;
			}
			// The window can be resized at any time, so derive the HUD extents from the
			// current aspect ratio instead of the one seen in Awake().
			UpdateViewExtents();
			float hudCameraX = 0f;
			float hudCameraY = 0f;
			m_hudCamera = GameObject.FindWithTag("HUDCamera");
			if (m_hudCamera)
			{
				hudCameraX = m_hudCamera.transform.position.x;
				hudCameraY = m_hudCamera.transform.position.y;
			}
			Vector3 position = Camera.main.transform.position;
			Vector2 directionToCake = m_cake.transform.position - position;
			directionToCake.Normalize();
			float edgeDistance = Mathf.Min(Mathf.Abs(m_viewHalfWidth / directionToCake.x), Mathf.Abs(m_viewHalfHeight / directionToCake.y));
			directionToCake.Scale(new Vector3(edgeDistance + m_offset, edgeDistance + m_offset, 0f));
			float orthographicSize = Camera.main.orthographicSize;
			float x = Mathf.Clamp(Mathf.Abs(m_cake.transform.position.x - position.x), orthographicSize * (float)Screen.width / (float)Screen.height, m_maxDistanceToCake) - orthographicSize * (float)Screen.width / (float)Screen.height;
			float y = Mathf.Clamp(Mathf.Abs(m_cake.transform.position.y - position.y), orthographicSize, m_maxDistanceToCake) - orthographicSize;
			Vector3 distanceBeyondView = new Vector3(x, y, 0f);
			m_normalizedDistanceToCake = Mathf.Clamp01(distanceBeyondView.magnitude / m_maxDistanceToCake);
			transform.position = new Vector3(hudCameraX + directionToCake.x, hudCameraY + directionToCake.y, transform.position.z);
			Transform arrow = transform.GetChild(0);
			if (arrow != null)
			{
				arrow.localRotation = Quaternion.LookRotation(arrow.forward, new Vector3(directionToCake.x, directionToCake.y, 0f));
			}
		}

		public bool CheckCakeOnScreen()
		{
			Vector3 position = Camera.main.transform.position;
			return Mathf.Abs(m_cake.transform.position.y - position.y) < Camera.main.orthographicSize && Mathf.Abs(m_cake.transform.position.x - position.x) < Camera.main.orthographicSize * (float)Screen.width / (float)Screen.height;
		}

		private Cake m_cake;

		private GameObject m_hudCamera;

		[SerializeField]
		private float m_offset;

		public const float DefaultCameraSize = 10f;

		private float m_viewHalfWidth;

		private float m_viewHalfHeight;

		private bool m_done;

		private LineRenderer m_meter;

		private SpriteAnimation m_compassAnimation;

		private SpriteAnimation m_animation;

		private float m_normalizedDistanceToCake;

		private float m_maxDistanceToCake = 50f;
	}
}
