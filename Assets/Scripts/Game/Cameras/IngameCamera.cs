using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Presentation;
using RiseAndSwine.Replay;
using RiseAndSwine.Ui;
using UnityEngine;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace RiseAndSwine.Cameras
{
	public partial class IngameCamera : WPFMonoBehaviour
	{
		public IngameCamera.CameraState State
		{
			get
			{
				return m_state;
			}
		}

		public bool IsShowingBuildGrid(float allowedDistance)
		{
			if (m_state == IngameCamera.CameraState.Building)
			{
				Vector3 previewPosition = m_cameraPreview.ControlPoints[m_cameraPreview.ControlPoints.Count - 1].Position;
				float cameraBuildZoom = m_cameraBuildZoom;
				EnforceCameraLimits(ref previewPosition, ref cameraBuildZoom);
				Vector2 positionOffset = previewPosition - m_currentPosition;
				float zoomOffset = cameraBuildZoom - m_currentFov;
				return positionOffset.magnitude < allowedDistance && Mathf.Abs(zoomOffset) < allowedDistance;
			}
			return false;
		}

		private void Start()
		{
			m_camera = GetComponent<Camera>();
			m_camera.orthographic = true;
			m_cameraLimits = WPFMonoBehaviour.levelManager.CurrentCameraLimits;
			m_cameraMaxZoom = Mathf.Min(Mathf.Min(m_cameraLimits.Size.x, m_cameraLimits.Size.y) / 2f, 20f);
			m_cameraMinZoom = 7f;
			if (Singleton<BuildCustomizationLoader>.Instance.IsHDVersion)
			{
				if (ScreenPlacement.IsAspectRatioNarrowerThan(3f, 2f))
				{
					m_cameraMinZoom = 8.4f;
				}
				else
				{
					m_cameraMinZoom = 7.7f;
				}
			}
			m_camera.orthographicSize = m_cameraMinZoom;
			m_cameraPreview = GetComponent<CameraPreview>();
			if (m_cameraPreview == null && WPFMonoBehaviour.levelManager.GoalPosition != null)
			{
				m_cameraPreview = gameObject.AddComponent<CameraPreview>();
				CameraPreview.CameraControlPoint goalPoint = new CameraPreview.CameraControlPoint();
				goalPoint.Position = WPFMonoBehaviour.levelManager.GoalPosition.transform.position + WPFMonoBehaviour.levelManager.PreviewOffset;
				goalPoint.Zoom = WPFMonoBehaviour.levelManager.PreviewOffset.z / 2f;
				m_cameraPreview.ControlPoints.Add(goalPoint);
				m_cameraPreview.ControlPoints.Add(goalPoint);
				CameraPreview.CameraControlPoint overviewPoint = new CameraPreview.CameraControlPoint();
				overviewPoint.Position = new Vector2(m_cameraLimits.TopLeft.x + m_cameraLimits.Size.x / 2f, m_cameraLimits.TopLeft.y - m_cameraLimits.Size.y / 2f);
				overviewPoint.Zoom = m_cameraMaxZoom;
				m_cameraPreview.ControlPoints.Add(overviewPoint);
				CameraPreview.CameraControlPoint constructionPoint = new CameraPreview.CameraControlPoint();
				constructionPoint.Position = WPFMonoBehaviour.levelManager.StartingPosition + WPFMonoBehaviour.levelManager.ConstructionOffset;
				constructionPoint.Zoom = WPFMonoBehaviour.levelManager.ConstructionOffset.z;
				m_cameraPreview.ControlPoints.Add(constructionPoint);
				m_cameraPreview.ControlPoints.Add(constructionPoint);
				m_cameraPreview.AnimationTime = WPFMonoBehaviour.levelManager.PreviewMoveTime;
				if (m_cameraPreview.AnimationTime < 1f)
				{
					m_cameraPreview.AnimationTime = 1f;
				}
			}
			if (m_cameraPreview != null)
			{
				WPFMonoBehaviour.levelManager.PreviewMoveTime = m_cameraPreview.AnimationTime;
			}
			m_cameraBuildZoom = m_cameraPreview.ControlPoints[m_cameraPreview.ControlPoints.Count - 1].Zoom;
			gameObject.SetActive(true);
		}

		private void OnEnable()
		{
			EventManager.Connect<BirdWakeUpEvent>(this, new EventManager.OnEvent<BirdWakeUpEvent>(ReceiveBirdWakeUpEvent));
			KeyListener.keyPressed += HandleKeyInput;
			KeyListener.keyHold += HandleKeyInput;
		}

		private void OnDisable()
		{
			EventManager.Disconnect<BirdWakeUpEvent>(new EventManager.OnEvent<BirdWakeUpEvent>(ReceiveBirdWakeUpEvent));
			KeyListener.keyPressed -= HandleKeyInput;
			KeyListener.keyHold -= HandleKeyInput;
		}

		private void Update()
		{
			UpdatePosition();
			ProcessInput();
			m_keyZoomDelta = 0f;
		}

		private void ReceiveBirdWakeUpEvent(BirdWakeUpEvent data)
		{
			if (!m_freeCameraMode)
			{
				m_autoZoomEnabled = true;
			}
		}

		private IEnumerator EnablePreviewMode()
		{
			m_transitionToPreviewActive = true;
			while ((double)(9f - m_currentFov) > 0.1)
			{
				float zoomRemaining = 9f - m_currentFov;
				m_currentFov += zoomRemaining * GameTime.DeltaTime * 4f;
				m_camera.orthographicSize = m_currentFov;
				yield return new WaitForEndOfFrame();
			}
			m_transitionToPreviewActive = false;
			yield break;
		}

		private void StopTransitionToPreview()
		{
			if (m_previewModeCoroutine != null)
			{
				StopCoroutine(m_previewModeCoroutine);
				m_previewModeCoroutine = null;
			}
			m_transitionToPreviewActive = false;
		}

		protected Vector3 m_integratedVelocity;

		private LevelManager.CameraLimits m_cameraLimits;

		private CameraPreview m_cameraPreview;

		private Camera m_camera;

		private Vector3 m_currentPosition;

		private Vector3 m_panPosition;

		private bool m_freeCameraMode;

		private float m_mouseZoomDelta;

		private float m_keyZoomDelta;

		private float m_zoomGestureDistance;

		private float m_zoomIntent;

		private Component m_cameraTargetObject;

		private Rigidbody m_cameraTargetBody;

		private float m_zoomIntentTime = -10f;

		private bool m_isPanning;

		private float m_currentFov;

		private float m_autoZoomAmount;

		private bool m_autoZoomEnabled = true;

		private float m_cameraBuildZoom;

		private float m_cameraMaxZoom;

		private float m_cameraMinZoom;

		protected IngameCamera.CameraState m_state;

		private Vector3 m_panStartPosition;

		private int m_panTouchFingerId;

		private float m_transitionTimer;

		private bool m_isStartingPan;

		private bool m_transitionToPreviewActive;

		private Coroutine m_previewModeCoroutine;

		private float m_returnToCenterTimer;

		private float m_returnToCenterSpeed;

		private Queue<IngameCamera.PanningData> m_panningHistory = new Queue<IngameCamera.PanningData>();

		private float m_panningSpeed;

		private Vector3 m_panningVelocity;

		private bool m_returningToDefaultPosition;

		private GameObject[] m_birdsCache;

		public enum CameraState
		{
			Follow,
			Pan,
			Zoom,
			Wait,
			Building,
			Preview
		}

		private class PanningData
		{
			public PanningData(float time, Vector3 delta)
			{
				Time = time;
				Delta = delta;
			}

			public float Time;

			public Vector3 Delta;
		}
	}
}
