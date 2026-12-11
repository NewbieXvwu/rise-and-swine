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
	public partial class IngameCamera
	{
		private void UpdatePosition()
		{
			LevelManager.GameState gameState = LevelManager.GameState.Building;
			if (WPFMonoBehaviour.levelManager)
			{
				gameState = WPFMonoBehaviour.levelManager.gameState;
			}
			m_currentPosition = transform.position;
			m_currentFov = m_camera.orthographicSize;
			switch (gameState)
			{
				case LevelManager.GameState.Building:
					if (m_state != IngameCamera.CameraState.Building)
					{
						StopTransitionToPreview();
					}
					m_state = IngameCamera.CameraState.Building;
					UpdateGameCamera(ref m_currentPosition, ref m_currentFov);
					break;
				case LevelManager.GameState.Preview:
					m_currentPosition = m_cameraPreview.ControlPoints[0].Position;
					m_currentFov = m_cameraPreview.ControlPoints[0].Zoom;
					break;
				case LevelManager.GameState.PreviewMoving:
					m_cameraPreview.UpdateCameraPreview(ref m_currentPosition, ref m_currentFov);
					if (m_cameraPreview.Done)
					{
						WPFMonoBehaviour.levelManager.CameraPreviewDone();
					}
					break;
				case LevelManager.GameState.PreviewWhileBuilding:
					if (m_state == IngameCamera.CameraState.Building)
					{
						m_state = IngameCamera.CameraState.Preview;
						m_previewModeCoroutine = StartCoroutine(EnablePreviewMode());
					}
					UpdateGameCamera(ref m_currentPosition, ref m_currentFov);
					break;
				case LevelManager.GameState.PreviewWhileRunning:
					m_state = IngameCamera.CameraState.Preview;
					UpdateGameCamera(ref m_currentPosition, ref m_currentFov);
					break;
				case LevelManager.GameState.Running:
					if (!WPFMonoBehaviour.levelManager.ContraptionRunning.m_cameraTarget || GameTime.DeltaTime == 0f)
					{
						return;
					}
					if (m_state != IngameCamera.CameraState.Follow)
					{
						m_state = IngameCamera.CameraState.Follow;
						m_freeCameraMode = false;
						m_autoZoomAmount = 0f;
						m_autoZoomEnabled = true;
						m_panPosition = Vector3.zero;
						m_mouseZoomDelta = 0f;
						m_birdsCache = null;
					}
					UpdateGameCamera(ref m_currentPosition, ref m_currentFov);
					m_currentFov = Mathf.Clamp(m_currentFov, 2f, 20f);
					break;
				case LevelManager.GameState.Completed:
					UpdateGameCamera(ref m_currentPosition, ref m_currentFov);
					m_currentFov = Mathf.Clamp(m_currentFov, 2f, 20f);
					break;
				case LevelManager.GameState.ShowingUnlockedParts:
					if (m_state != IngameCamera.CameraState.Building)
					{
						StopTransitionToPreview();
					}
					m_state = IngameCamera.CameraState.Building;
					UpdateGameCamera(ref m_currentPosition, ref m_currentFov);
					break;
			}
			EnforceCameraLimits(ref m_currentPosition, ref m_currentFov);
			if (!float.IsNaN(m_currentPosition.x) && !float.IsNaN(m_currentPosition.y) && !float.IsNaN(m_currentPosition.z))
			{
				transform.position = m_currentPosition;
			}
			m_camera.orthographicSize = m_currentFov;
		}

		private void UpdateGameCamera(ref Vector3 currentPos, ref float currentFOV)
		{
			switch (m_state)
			{
				case IngameCamera.CameraState.Follow:
					UpdateCameraFollow(ref currentPos, ref currentFOV);
					break;
				case IngameCamera.CameraState.Building:
					UpdateCameraBuilding(ref currentPos, ref currentFOV);
					break;
				case IngameCamera.CameraState.Preview:
					UpdateCameraPreview(ref currentPos, ref currentFOV);
					break;
			}
		}

		private void UpdateCameraBuilding(ref Vector3 currentPos, ref float currentFOV)
		{
			Vector3 positionDelta = (Vector3)m_cameraPreview.ControlPoints[m_cameraPreview.ControlPoints.Count - 1].Position - currentPos;
			currentPos += positionDelta * GameTime.DeltaTime * 4f;
			float zoomDelta = m_cameraBuildZoom - currentFOV;
			currentFOV += zoomDelta * GameTime.DeltaTime * 4f;
		}

		private void ClampToCameraLimits(ref Rect box)
		{
			Rect limits = new Rect(m_cameraLimits.TopLeft.x, m_cameraLimits.TopLeft.y - m_cameraLimits.Size.y, m_cameraLimits.Size.x, m_cameraLimits.Size.y);
			if (box.xMin < limits.xMin)
			{
				box = Rect.MinMaxRect(limits.xMin, box.yMin, Mathf.Max(limits.xMin, box.xMax), box.yMax);
			}
			if (box.yMin < limits.yMin)
			{
				box = Rect.MinMaxRect(box.xMin, limits.yMin, box.xMax, Mathf.Max(limits.yMin, box.yMax));
			}
			if (box.xMax > limits.xMax)
			{
				box = Rect.MinMaxRect(Mathf.Min(box.xMin, limits.xMax), box.yMin, limits.xMax, box.yMax);
			}
			if (box.yMax > limits.yMax)
			{
				box = Rect.MinMaxRect(box.xMin, Mathf.Min(box.yMin, limits.yMax), box.xMax, limits.yMax);
			}
		}

		private void AddBirdsToBoundingBox(ref Rect box)
		{
			if (m_birdsCache == null)
			{
				m_birdsCache = GameObject.FindGameObjectsWithTag("Bird");
			}
			if (m_birdsCache != null)
			{
				for (int birdIndex = 0; birdIndex < m_birdsCache.Length; birdIndex++)
				{
					GameObject bird = m_birdsCache[birdIndex];
					if (bird.GetComponent<Bird>().IsDisturbed() && ((Mathf.Abs(bird.transform.position.y - m_currentPosition.y) < 20f && Mathf.Abs(bird.transform.position.x - m_currentPosition.x) < 20f * (float)Screen.width / (float)Screen.height) || bird.GetComponent<Bird>().IsAttacking()))
					{
						Vector3 birdPosition = bird.transform.position;
						Vector2 birdMin = new Vector2(birdPosition.x - 8f, birdPosition.y - 2f);
						Vector2 birdMax = new Vector2(birdPosition.x + 4f, birdPosition.y + 2f);
						Contraption.AddToBoundingBox(ref box, birdMin, birdMax);
					}
				}
			}
		}

		private void AutoZoom(ref Vector3 currentPos, ref float currentFOV)
		{
			if (!m_autoZoomEnabled || m_returningToDefaultPosition)
			{
				return;
			}
			Rect contraptionBounds = WPFMonoBehaviour.levelManager.ContraptionRunning.BoundingBox();
			Rect boundsWithBirds = contraptionBounds;
			bool boundsGrew = false;
			AddBirdsToBoundingBox(ref boundsWithBirds);
			if (boundsWithBirds.width > contraptionBounds.width || boundsWithBirds.height > boundsWithBirds.height)
			{
				boundsGrew = true;
			}
			ClampToCameraLimits(ref boundsWithBirds);
			Vector3 viewportMin = currentPos - new Vector3((float)Screen.width * currentFOV / (float)Screen.height, currentFOV, 0f);
			Vector3 viewportMax = currentPos + new Vector3((float)Screen.width * currentFOV / (float)Screen.height, currentFOV, 0f);
			Rect viewportBounds = default(Rect);
			float viewportMargin = 0.3f;
			viewportBounds.xMin = viewportMin.x + viewportMargin;
			viewportBounds.xMax = viewportMax.x - viewportMargin;
			viewportBounds.yMin = viewportMin.y + viewportMargin;
			viewportBounds.yMax = viewportMax.y - viewportMargin;
			float overflow = -10f;
			overflow = Mathf.Max(overflow, viewportMin.x - boundsWithBirds.xMin);
			overflow = Mathf.Max(overflow, viewportMin.y - boundsWithBirds.yMin);
			overflow = Mathf.Max(overflow, boundsWithBirds.xMax - viewportMax.x);
			overflow = Mathf.Max(overflow, boundsWithBirds.yMax - viewportMax.y);
			overflow = Mathf.Clamp(overflow, -4f, 2f);
			if (overflow > 0f)
			{
				float zoomOutStep = (!boundsGrew) ? 10f : 4f;
				float zoomOutDelta = zoomOutStep * Time.deltaTime * overflow;
				if (currentFOV + zoomOutDelta > 20f)
				{
					zoomOutDelta = 20f - currentFOV;
				}
				currentFOV += zoomOutDelta;
				m_autoZoomAmount += zoomOutDelta;
			}
			else if (m_autoZoomAmount > 0f && overflow < -0.5f)
			{
				float minimumZoomInDelta = (overflow + 0.5f) * Time.deltaTime;
				float zoomInRate = (!boundsGrew) ? 1f : 2f;
				float zoomInDelta = -zoomInRate * Time.deltaTime * m_autoZoomAmount;
				zoomInDelta = Mathf.Max(zoomInDelta, minimumZoomInDelta);
				if (currentFOV + zoomInDelta < m_cameraMinZoom)
				{
					zoomInDelta = m_cameraMinZoom - currentFOV;
				}
				currentFOV += zoomInDelta;
				m_autoZoomAmount += zoomInDelta;
			}
		}

		private void UpdateCameraFollow(ref Vector3 currentPos, ref float currentFOV)
		{
			if (WPFMonoBehaviour.levelManager.ContraptionRunning == null)
			{
				return;
			}
			AutoZoom(ref currentPos, ref currentFOV);
			float zoomDelta = GetZoomDelta();
			Vector3 trackpadPanDelta = GetTrackpadPanDelta(currentFOV);
			bool trackpadPanned = trackpadPanDelta != Vector3.zero;
			if (trackpadPanned)
			{
				m_returningToDefaultPosition = false;
			}
			if (currentFOV < m_cameraMinZoom)
			{
				float zoomInDeficit = m_cameraMinZoom - currentFOV;
				currentFOV += 3.5f * zoomInDeficit * GameTime.DeltaTime;
			}
			Vector3 targetPosition = WPFMonoBehaviour.levelManager.ContraptionRunning.m_cameraTarget.transform.position;
			float horizontalOffset = (currentPos.x - targetPosition.x) / (currentFOV * ((float)Screen.width / (float)Screen.height));
			float verticalOffset = (currentPos.y - targetPosition.y) / currentFOV;
			if ((Mathf.Abs(horizontalOffset) > 1f || Mathf.Abs(verticalOffset) > 1f) && !m_returningToDefaultPosition)
			{
				if (m_isPanning || zoomDelta != 0f || trackpadPanned)
				{
					m_freeCameraMode = true;
				}
			}
			else if (m_freeCameraMode)
			{
				m_freeCameraMode = false;
				m_returningToDefaultPosition = true;
				m_returnToCenterSpeed = 50f;
			}
			Vector3 followDelta;
			if (m_freeCameraMode)
			{
				followDelta = Vector3.zero;
			}
			else
			{
				followDelta = targetPosition + Vector3.ClampMagnitude(CameraTargetBody(WPFMonoBehaviour.levelManager.ContraptionRunning.m_cameraTarget).linearVelocity * 1.5f, 20f) - (currentPos - m_panPosition);
			}
			currentPos += followDelta * GameTime.DeltaTime;
			if (m_isPanning || m_panningSpeed > 10f || trackpadPanned)
			{
				Vector3 panDelta = GetPanDelta();
				if (trackpadPanned)
				{
					panDelta += trackpadPanDelta;
					m_panningSpeed = 0f;
				}
				else if (!m_isPanning)
				{
					panDelta = Time.deltaTime * (m_panningSpeed - 10f) * m_panningVelocity.normalized;
					m_panningSpeed *= FloatMath.Pow(0.925f, Time.deltaTime / 0.0166666675f);
				}
				m_autoZoomEnabled = false;
				m_autoZoomAmount = 0f;
				Vector3 clampedPosition = currentPos + panDelta;
				EnforceCameraLimits(ref clampedPosition, ref currentFOV);
				Vector3 limitCorrection = clampedPosition - (currentPos + panDelta);
				panDelta += limitCorrection;
				m_panPosition += panDelta;
				currentPos += panDelta;
			}
			if (zoomDelta != 0f)
			{
				if (Mathf.Abs(zoomDelta) > 0.01f)
				{
					m_returningToDefaultPosition = false;
					m_autoZoomEnabled = false;
					m_autoZoomAmount = 0f;
				}
				float previousFov = currentFOV;
				currentFOV += zoomDelta;
				currentFOV = Mathf.Clamp(currentFOV, m_cameraMinZoom, m_cameraMaxZoom);
				Vector3 zoomedPosition = currentPos;
				EnforceCameraLimits(ref zoomedPosition, ref currentFOV);
				Vector3 zoomLimitCorrection = zoomedPosition - currentPos;
				m_panPosition += zoomLimitCorrection;
				float appliedZoomDelta = currentFOV - previousFov;
				if (appliedZoomDelta < 0f)
				{
					Vector3 zoomPivot = WPFMonoBehaviour.ScreenToZ0(InputManager.MousePosition) - currentPos;
					zoomPivot.z = 0f;
					Vector3 zoomPan = -0.15f * appliedZoomDelta * zoomPivot;
					Vector3 zoomedAndClampedPosition = currentPos + zoomPan;
					EnforceCameraLimits(ref zoomedAndClampedPosition, ref currentFOV);
					Vector3 zoomPanCorrection = zoomedAndClampedPosition - (currentPos + zoomPan);
					zoomPan += zoomPanCorrection;
					m_panPosition += zoomPan;
					currentPos += zoomPan;
				}
			}
			if (GuiManager.GetPointer().doubleClick && !GuiManager.GetPointer().onWidget)
			{
				m_returningToDefaultPosition = true;
				if (m_freeCameraMode)
				{
					m_returnToCenterSpeed = 50f;
				}
			}
			else if (GuiManager.TouchCount != 0)
			{
				m_returningToDefaultPosition = false;
			}
			if (m_returningToDefaultPosition)
			{
				if (m_freeCameraMode)
				{
					m_freeCameraMode = false;
				}
				m_autoZoomEnabled = true;
				Vector3 unpannedPosition = currentPos - m_panPosition;
				EnforceCameraLimits(ref unpannedPosition, ref currentFOV);
				if (m_returnToCenterSpeed < 200f)
				{
					m_returnToCenterSpeed += 100f * Time.deltaTime;
				}
				Vector3 panDirection = -m_panPosition;
				if (panDirection.sqrMagnitude > 1f)
				{
					panDirection = panDirection.normalized;
				}
				Vector3 returnStep = m_returnToCenterSpeed * Time.deltaTime * panDirection;
				Vector3 returnedPosition = currentPos + returnStep;
				EnforceCameraLimits(ref returnedPosition, ref currentFOV);
				Vector3 returnCorrection = returnedPosition - (currentPos + returnStep);
				returnStep += returnCorrection;
				m_panPosition += returnStep;
				currentPos += returnStep;
				if (Vector3.Distance(currentPos, unpannedPosition) < 0.01f && Mathf.Abs(m_cameraMinZoom - currentFOV) < 0.01f)
				{
					m_returningToDefaultPosition = false;
				}
				if (currentFOV > m_cameraMinZoom)
				{
					float returnZoomDelta = m_cameraMinZoom - currentFOV;
					returnZoomDelta = Mathf.Clamp(returnZoomDelta, -1f, 1f);
					currentFOV += 0.2f * m_returnToCenterSpeed * returnZoomDelta * Time.deltaTime;
				}
			}
			else if (!m_isPanning && zoomDelta == 0f && !trackpadPanned)
			{
				m_returnToCenterTimer += Time.deltaTime;
				if (m_returnToCenterTimer > 4f)
				{
					if (m_freeCameraMode)
					{
						m_returnToCenterSpeed = 50f;
					}
					m_freeCameraMode = false;
					if (m_returnToCenterSpeed < 80f)
					{
						m_returnToCenterSpeed += 40f * Time.deltaTime;
					}
					Vector3 panDirection = -m_panPosition;
					if (panDirection.sqrMagnitude > 1f)
					{
						panDirection = panDirection.normalized;
					}
					Vector3 returnStep = m_returnToCenterSpeed * Time.deltaTime * panDirection;
					Vector3 returnedPosition = currentPos + returnStep;
					EnforceCameraLimits(ref returnedPosition, ref currentFOV);
					Vector3 returnCorrection = returnedPosition - (currentPos + returnStep);
					returnStep += returnCorrection;
					m_panPosition += returnStep;
					currentPos += returnStep;
				}
			}
			else
			{
				m_returnToCenterTimer = 0f;
				m_returnToCenterSpeed = 0f;
			}
		}

		private void UpdateCameraPreview(ref Vector3 currentPos, ref float currentFOV)
		{
			Vector3 panDelta = GetPanDelta();
			Vector3 trackpadPanDelta = GetTrackpadPanDelta(currentFOV);
			if (trackpadPanDelta != Vector3.zero)
			{
				// Two-finger swipe on a trackpad pans the map directly (with the OS
				// inertia), replacing any leftover mouse-drag momentum.
				panDelta += trackpadPanDelta;
				m_panningSpeed = 0f;
			}
			else if (!m_isPanning && m_panningSpeed > 10f)
			{
				panDelta = Time.deltaTime * (m_panningSpeed - 10f) * m_panningVelocity.normalized;
				m_panningSpeed *= FloatMath.Pow(0.925f, Time.deltaTime / 0.0166666675f);
			}
			currentPos += panDelta;
			float zoomDelta = GetZoomDelta();
			if (!m_transitionToPreviewActive || zoomDelta > 0f)
			{
				float previousFov = currentFOV;
				currentFOV += zoomDelta;
				float minZoom = (!m_transitionToPreviewActive) ? 9f : m_cameraBuildZoom;
				currentFOV = Mathf.Clamp(currentFOV, minZoom, m_cameraMaxZoom);
				float appliedZoomDelta = currentFOV - previousFov;
				if (appliedZoomDelta < 0f)
				{
					Vector3 zoomPivot = WPFMonoBehaviour.ScreenToZ0(InputManager.MousePosition) - currentPos;
					zoomPivot.z = 0f;
					Vector3 zoomPan = -0.15f * appliedZoomDelta * zoomPivot;
					Vector3 zoomedPosition = currentPos + zoomPan;
					EnforceCameraLimits(ref zoomedPosition, ref currentFOV);
					Vector3 zoomCorrection = zoomedPosition - (currentPos + zoomPan);
					zoomPan += zoomCorrection;
					m_panPosition += zoomPan;
					currentPos += zoomPan;
				}
			}
			if (GuiManager.GetPointer().doubleClick && !GuiManager.GetPointer().onWidget)
			{
				WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.Building);
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.cameraZoomIn);
			}
		}

		// The follow target rarely changes; avoid a GetComponent every frame.
		private Rigidbody CameraTargetBody(Component target)
		{
			if (target != m_cameraTargetObject || m_cameraTargetBody == null)
			{
				m_cameraTargetObject = target;
				m_cameraTargetBody = target.GetComponent<Rigidbody>();
			}
			return m_cameraTargetBody;
		}

		private void EnforceCameraLimits(ref Vector3 newPos, ref float ortoSize)
		{
			float aspectRatio = (float)Screen.width / (float)Screen.height;
			float horizontalLimit = m_cameraLimits.Size.x / 2f / aspectRatio;
			float verticalLimit = m_cameraLimits.Size.y / 2f;
			float maxOrthoSize = Mathf.Min(horizontalLimit, verticalLimit);
			if (ortoSize > maxOrthoSize)
			{
				ortoSize = maxOrthoSize;
			}
			float minX = m_cameraLimits.TopLeft.x + ortoSize * aspectRatio;
			float maxX = m_cameraLimits.TopLeft.x + m_cameraLimits.Size.x - ortoSize * aspectRatio;
			float maxY = m_cameraLimits.TopLeft.y - m_camera.orthographicSize;
			float minY = m_cameraLimits.TopLeft.y - m_cameraLimits.Size.y + ortoSize;
			newPos.x = Mathf.Clamp(newPos.x, minX, maxX);
			newPos.y = Mathf.Clamp(newPos.y, minY, maxY);
			newPos.z = -15f;
		}
	}
}
