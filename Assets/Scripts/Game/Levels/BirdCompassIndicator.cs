using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class BirdCompassIndicator : WPFMonoBehaviour
	{
		// Below this height the bird has fallen out of the level, so the compass gives up on it.
		private const float FallenOutHeight = 20f;

		// The meter is an arc drawn clockwise from the top of the dial, one point every
		// 5 degrees (in radians), at this radius around the arrow.
		private const float Pi = 3.14159274f;

		private const float MeterStepRadians = 0.08726647f;

		private const float MeterStartRadians = 1.57079637f;

		private const float MeterRadius = 0.9f;

		// The HUD camera's orthographic size: half the view height in world units.
		public const float DefaultCameraSize = 10f;

		public bool Done
		{
			get
			{
				return m_done;
			}
		}

		public void AttachToBird(Bird bird)
		{
			m_bird = bird;
		}

		public void Show()
		{
			if (m_bird == null || m_bird.IsCollided())
			{
				TurnOff();
				return;
			}
			if (!gameObject.activeInHierarchy)
			{
				SetBirdImage();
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

		private void SetBirdImage()
		{
			string animationName = m_bird.GetBirdType().ToString();
			if (m_bird.IsSleeping())
			{
				animationName += "_sleep";
				m_compassAnimation.Play("Sleep");
			}
			else
			{
				animationName += "_awake";
				m_compassAnimation.Play("Awake");
			}
			m_animation.Play(animationName);
		}

		private void Awake()
		{
			UpdateViewExtents();
			m_animation = GetComponent<SpriteAnimation>();
			m_compassAnimation = transform.Find("BirdCompassArrow").GetComponent<SpriteAnimation>();
			m_meter = transform.Find("BirdCompassArrow/WakeUpMeter").GetComponent<LineRenderer>();
		}

		private void Update()
		{
			if (m_bird == null || m_bird.IsCollided() || m_bird.transform.position.y < -FallenOutHeight)
			{
				TurnOff();
				return;
			}
			SetBirdImage();
			DrawMeter(m_bird.WakeUpProgress());
			UpdateArrow();
		}

		private void TurnOff()
		{
			m_done = true;
			gameObject.SetActive(false);
		}

		private void DrawMeter(float ratio)
		{
			int pointCount = (int)(ratio * 2f * Pi / MeterStepRadians) + 1;
			m_meter.positionCount = pointCount;
			for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
			{
				float angleRadians = MeterStartRadians - (float)pointIndex * MeterStepRadians;
				float offsetX = MeterRadius * FloatMath.Cos(angleRadians);
				float offsetY = MeterRadius * FloatMath.Sin(angleRadians);
				m_meter.SetPosition(pointIndex, new Vector3(offsetX, offsetY));
			}
		}

		private void UpdateViewExtents()
		{
			m_viewHalfWidth = DefaultCameraSize * (float)Screen.width / (float)Screen.height;
			m_viewHalfHeight = m_viewHalfWidth * (float)Screen.height / (float)Screen.width;
		}

		private void UpdateArrow()
		{
			if (m_bird == null)
			{
				return;
			}
			// The window can be resized at any time, so derive the HUD extents from the
			// current aspect ratio instead of the one seen in Awake().
			UpdateViewExtents();
			float hudCenterX = 0f;
			float hudCenterY = 0f;
			m_hudCamera = GameObject.FindWithTag("HUDCamera");
			if (m_hudCamera)
			{
				hudCenterX = m_hudCamera.transform.position.x;
				hudCenterY = m_hudCamera.transform.position.y;
			}
			Vector2 birdDirection = m_bird.transform.position - Camera.main.transform.position;
			birdDirection.Normalize();
			float arrowScale = Mathf.Min(Mathf.Abs(m_viewHalfWidth / birdDirection.x), Mathf.Abs(m_viewHalfHeight / birdDirection.y));
			birdDirection.Scale(new Vector3(arrowScale + m_offset, arrowScale + m_offset, 0f));
			transform.position = new Vector3(hudCenterX + birdDirection.x, hudCenterY + birdDirection.y, transform.position.z);
			Transform arrowTransform = transform.GetChild(0);
			if (arrowTransform != null)
			{
				arrowTransform.localRotation = Quaternion.LookRotation(arrowTransform.forward, new Vector3(birdDirection.x, birdDirection.y, 0f));
			}
		}

		public bool CheckBirdOnScreen()
		{
			Vector3 cameraPosition = Camera.main.transform.position;
			return Mathf.Abs(m_bird.transform.position.y - cameraPosition.y) < Camera.main.orthographicSize && Mathf.Abs(m_bird.transform.position.x - cameraPosition.x) < Camera.main.orthographicSize * (float)Screen.width / (float)Screen.height;
		}

		private Bird m_bird;

		private GameObject m_hudCamera;

		[SerializeField]
		private float m_offset;

		private float m_viewHalfWidth;

		private float m_viewHalfHeight;

		private bool m_done;

		private LineRenderer m_meter;

		private SpriteAnimation m_compassAnimation;

		private SpriteAnimation m_animation;
	}
}
