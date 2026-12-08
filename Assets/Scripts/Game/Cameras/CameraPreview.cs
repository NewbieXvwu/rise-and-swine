using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Cameras
{
	public class CameraPreview : WPFMonoBehaviour
	{
		public bool Done
		{
			get
			{
				return m_done;
			}
		}

		// Level data sets it; IngameCamera raises it to the level's preview time.
		public float AnimationTime
		{
			get => m_animationTime;
			set => m_animationTime = value;
		}

		public List<CameraControlPoint> ControlPoints
		{
			get
			{
				if (Application.isPlaying && WPFMonoBehaviour.levelManager.CustomPreview != null)
				{
					return WPFMonoBehaviour.levelManager.CustomPreview;
				}
				return m_controlPoints;
			}
		}

		private void Awake()
		{
		}

		private void Start()
		{
			m_controlPoints = ControlPoints;
			const int minPreviewControlPoints = 3;
			if (m_controlPoints.Count < minPreviewControlPoints)
			{
				return;
			}
			m_controlPoints.Insert(0, m_controlPoints[0]);
			m_controlPoints.Add(m_controlPoints[m_controlPoints.Count - 1]);
			if (Singleton<BuildCustomizationLoader>.Instance.IsHDVersion)
			{
				const float hdBuildZoomPadding = 0.35f;
				m_controlPoints[m_controlPoints.Count - 1].Zoom += hdBuildZoomPadding;
			}
			int partSelectorRows = WPFMonoBehaviour.levelManager.ConstructionUI.PartSelectorRowCount();
			const int tallGridLastRowThreshold = 6;
			if (partSelectorRows > 1 && WPFMonoBehaviour.levelManager.ConstructionGridRows.Count - 1 >= tallGridLastRowThreshold)
			{
				const float tallGridVerticalOffset = -0.5f;
				const float tallGridZoomPadding = 0.5f;
				m_controlPoints[m_controlPoints.Count - 1].Position += tallGridVerticalOffset * Vector2.up;
				m_controlPoints[m_controlPoints.Count - 1].Zoom += tallGridZoomPadding;
			}
			WPFMonoBehaviour.levelManager.ConstructionUI.SetPartSelectorMaxRowCount(partSelectorRows);
		}

		public void UpdateCameraPreview(ref Vector3 cameraPosition, ref float cameraOrtoSize)
		{
			if (m_done)
			{
				return;
			}
			if (GuiManager.GetPointer().down)
			{
				const int tappedPreviewSpeedMultiplier = 6;
				m_fastPreviewMultiplier = tappedPreviewSpeedMultiplier;
			}
			// There are two padded endpoints and one fewer segment than real points.
			const int pointCountToSegmentCountOffset = 3;
			Vector2 currentPosition = cameraPosition;
			m_timer += Time.deltaTime * (float)m_fastPreviewMultiplier;
			float distanceToNextPoint = (currentPosition - new Vector2(m_controlPoints[m_currentControlPointIndex + 1].Position.x, m_controlPoints[m_currentControlPointIndex + 1].Position.y)).magnitude;
			float zoomDifference = Mathf.Abs(cameraOrtoSize - m_controlPoints[m_currentControlPointIndex + 1].Zoom);
			if (m_timer > m_animationTime / (float)(m_controlPoints.Count - pointCountToSegmentCountOffset))
			{
				m_timer = m_animationTime / (float)(m_controlPoints.Count - pointCountToSegmentCountOffset);
				distanceToNextPoint = 0f;
				zoomDifference = 0f;
			}
			const float controlPointPositionTolerance = 0.5f;
			const float controlPointZoomTolerance = 0.5f;
			if (distanceToNextPoint < controlPointPositionTolerance && zoomDifference < controlPointZoomTolerance)
			{
				m_currentControlPointIndex++;
				m_timer = 0f;
				if (m_currentControlPointIndex == m_controlPoints.Count - 2)
				{
					m_done = true;
					return;
				}
			}
			float easingProgress;
			switch (m_easing)
			{
				case CameraPreview.EasingAnimation.EasingIn:
					easingProgress = MathsUtil.EasingInQuad(m_timer, 0f, 1f, m_animationTime / (float)(m_controlPoints.Count - pointCountToSegmentCountOffset));
					break;
				case CameraPreview.EasingAnimation.EasingOut:
					easingProgress = MathsUtil.EasingOutQuad(m_timer, 0f, 1f, m_animationTime / (float)(m_controlPoints.Count - pointCountToSegmentCountOffset));
					break;
				case CameraPreview.EasingAnimation.EasingInOut:
					easingProgress = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, m_animationTime / (float)(m_controlPoints.Count - pointCountToSegmentCountOffset));
					break;
				default:
					easingProgress = m_timer / (m_animationTime / (float)(m_controlPoints.Count - pointCountToSegmentCountOffset));
					break;
			}
			float interpolatedX = MathsUtil.CatmullRomInterpolate(m_controlPoints[m_currentControlPointIndex - 1].Position.x, m_controlPoints[m_currentControlPointIndex].Position.x, m_controlPoints[m_currentControlPointIndex + 1].Position.x, m_controlPoints[m_currentControlPointIndex + 2].Position.x, easingProgress);
			float interpolatedY = MathsUtil.CatmullRomInterpolate(m_controlPoints[m_currentControlPointIndex - 1].Position.y, m_controlPoints[m_currentControlPointIndex].Position.y, m_controlPoints[m_currentControlPointIndex + 1].Position.y, m_controlPoints[m_currentControlPointIndex + 2].Position.y, easingProgress);
			float interpolatedZoom = MathsUtil.CatmullRomInterpolate(m_controlPoints[m_currentControlPointIndex - 1].Zoom, m_controlPoints[m_currentControlPointIndex].Zoom, m_controlPoints[m_currentControlPointIndex + 1].Zoom, m_controlPoints[m_currentControlPointIndex + 2].Zoom, easingProgress);
			cameraPosition = new Vector3(interpolatedX, interpolatedY, cameraPosition.z);
			cameraOrtoSize = interpolatedZoom;
		}

		[SerializeField]
		private EasingAnimation m_easing;

		[SerializeField]
		private List<CameraControlPoint> m_controlPoints = new List<CameraControlPoint>();

		[SerializeField]
		private float m_animationTime;

		private int m_currentControlPointIndex = 1;

		private float m_timer;

		private bool m_done;

		private int m_fastPreviewMultiplier = 1;

		public enum EasingAnimation
		{
			None,
			EasingIn,
			EasingOut,
			EasingInOut
		}

		[Serializable]
		public class CameraControlPoint
		{
			public CameraControlPoint()
			{
				Zoom = 1f;
				Easing = CameraPreview.EasingAnimation.EasingInOut;
			}

			[FormerlySerializedAs("position")]
			[LevelDataName("position")]
			public Vector2 Position;

			[FormerlySerializedAs("zoom")]
			[LevelDataName("zoom")]
			public float Zoom = 2f;

			[FormerlySerializedAs("easing")]
			[LevelDataName("easing")]
			public EasingAnimation Easing;
		}
	}
}
