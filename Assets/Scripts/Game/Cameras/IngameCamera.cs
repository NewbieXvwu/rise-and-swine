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
	public class IngameCamera : WPFMonoBehaviour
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
				Vector3 previewPosition = m_cameraPreview.ControlPoints[m_cameraPreview.ControlPoints.Count - 1].position;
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
				goalPoint.position = WPFMonoBehaviour.levelManager.GoalPosition.transform.position + WPFMonoBehaviour.levelManager.PreviewOffset;
				goalPoint.Zoom = WPFMonoBehaviour.levelManager.PreviewOffset.z / 2f;
				m_cameraPreview.ControlPoints.Add(goalPoint);
				m_cameraPreview.ControlPoints.Add(goalPoint);
				CameraPreview.CameraControlPoint overviewPoint = new CameraPreview.CameraControlPoint();
				overviewPoint.position = new Vector2(m_cameraLimits.TopLeft.x + m_cameraLimits.Size.x / 2f, m_cameraLimits.TopLeft.y - m_cameraLimits.Size.y / 2f);
				overviewPoint.Zoom = m_cameraMaxZoom;
				m_cameraPreview.ControlPoints.Add(overviewPoint);
				CameraPreview.CameraControlPoint constructionPoint = new CameraPreview.CameraControlPoint();
				constructionPoint.position = WPFMonoBehaviour.levelManager.StartingPosition + WPFMonoBehaviour.levelManager.ConstructionOffset;
				constructionPoint.Zoom = WPFMonoBehaviour.levelManager.ConstructionOffset.z;
				m_cameraPreview.ControlPoints.Add(constructionPoint);
				m_cameraPreview.ControlPoints.Add(constructionPoint);
				m_cameraPreview.m_animationTime = WPFMonoBehaviour.levelManager.PreviewMoveTime;
				if (m_cameraPreview.m_animationTime < 1f)
				{
					m_cameraPreview.m_animationTime = 1f;
				}
			}
			if (m_cameraPreview != null)
			{
				WPFMonoBehaviour.levelManager.PreviewMoveTime = m_cameraPreview.m_animationTime;
			}
			m_cameraBuildZoom = m_cameraPreview.ControlPoints[m_cameraPreview.ControlPoints.Count - 1].Zoom;
			gameObject.SetActive(true);
		}

		private void OnEnable()
		{
			EventManager.Connect<BirdWakeUpEvent>(new EventManager.OnEvent<BirdWakeUpEvent>(ReceiveBirdWakeUpEvent));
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

		private void ProcessInput()
		{
			if (ReplayFixture.HudInput != null)
			{
				m_isStartingPan = false;
				m_isPanning = false;
				m_keyZoomDelta = 0f;
				return;
			}
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Completed)
			{
				m_isStartingPan = false;
				m_isPanning = false;
				return;
			}
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Running)
			{
				if (m_state == IngameCamera.CameraState.Wait)
				{
					if (m_transitionTimer > 0f)
					{
						m_transitionTimer -= GameTime.DeltaTime;
					}
					else
					{
						m_state = IngameCamera.CameraState.Follow;
					}
				}
				DoPanning();
			}
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.PreviewWhileBuilding || WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.PreviewWhileRunning)
			{
				DoPanning();
			}
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building)
			{
				if (!Singleton<InputManager>.Instance.UsesTouchInput)
				{
					// Any scroll (or pinch-in) zooms out to the preview, but only once enough
					// of it has accumulated: a resting finger on a trackpad still produces
					// tiny deltas that used to throw the player out of the build view.
					float zoomIntent = AccumulateZoomIntent(BuildingZoomIntent());
					if (zoomIntent <= -1f && !WPFMonoBehaviour.levelManager.ConstructionUI.IsDragging())
					{
						ResetZoomIntent();
						WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.PreviewWhileBuilding);
						Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.cameraZoomOut);
					}
				}
				else if (Touch.activeTouches.Count == 2)
				{
					Touch firstTouch = Touch.activeTouches[0];
					Touch secondTouch = Touch.activeTouches[1];
					Vector2 currentSpread = firstTouch.screenPosition - secondTouch.screenPosition;
					Vector2 previousSpread = firstTouch.screenPosition - firstTouch.delta - (secondTouch.screenPosition - secondTouch.delta);
					float spreadDelta = currentSpread.magnitude - previousSpread.magnitude;
					spreadDelta /= (float)Screen.height;
					m_zoomGestureDistance += spreadDelta;
					if (m_zoomGestureDistance < -0.25f && !WPFMonoBehaviour.levelManager.ConstructionUI.IsDragging())
					{
						WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.PreviewWhileBuilding);
						Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.cameraZoomOut);
					}
				}
				else
				{
					m_zoomGestureDistance = 0f;
				}
			}
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.PreviewWhileBuilding)
			{
				if (!Singleton<InputManager>.Instance.UsesTouchInput)
				{
					if (m_currentFov <= 9f)
					{
						float zoomIntent = AccumulateZoomIntent(PreviewZoomIntent());
						if (zoomIntent >= 1f)
						{
							ResetZoomIntent();
							StopTransitionToPreview();
							WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.Building);
							Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.cameraZoomIn);
						}
					}
					else
					{
						ResetZoomIntent();
					}
				}
				else if (Touch.activeTouches.Count == 2 && m_currentFov < 10f)
				{
					Touch firstTouch = Touch.activeTouches[0];
					Touch secondTouch = Touch.activeTouches[1];
					Vector2 currentSpread = firstTouch.screenPosition - secondTouch.screenPosition;
					Vector2 previousSpread = firstTouch.screenPosition - firstTouch.delta - (secondTouch.screenPosition - secondTouch.delta);
					float spreadDelta = currentSpread.magnitude - previousSpread.magnitude;
					spreadDelta /= (float)Screen.height;
					m_zoomGestureDistance += spreadDelta;
					if (m_zoomGestureDistance > 0.25f)
					{
						StopTransitionToPreview();
						WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.Building);
						Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.cameraZoomIn);
					}
				}
				else
				{
					m_zoomGestureDistance = 0f;
				}
			}
		}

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
					m_currentPosition = m_cameraPreview.ControlPoints[0].position;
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
			Vector3 positionDelta = (Vector3)m_cameraPreview.ControlPoints[m_cameraPreview.ControlPoints.Count - 1].position - currentPos;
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

		private Vector3 GetPanDelta()
		{
			if (!m_isPanning)
			{
				return Vector3.zero;
			}
			if (!Singleton<InputManager>.Instance.UsesTouchInput)
			{
				Vector3 mousePanDelta = WPFMonoBehaviour.ScreenToZ0(m_panStartPosition) - WPFMonoBehaviour.ScreenToZ0(InputManager.MousePosition);
				m_panStartPosition = InputManager.MousePosition;
				CalculatePanningSpeed(mousePanDelta);
				return mousePanDelta;
			}
			if (Touch.activeTouches.Count != 1)
			{
				return Vector3.zero;
			}
			Touch activeTouch = Touch.activeTouches[0];
			if (activeTouch.touchId != m_panTouchFingerId)
			{
				return Vector3.zero;
			}
			Vector3 touchPanDelta = WPFMonoBehaviour.ScreenToZ0(m_panStartPosition) - WPFMonoBehaviour.ScreenToZ0(activeTouch.screenPosition);
			m_panStartPosition = activeTouch.screenPosition;
			CalculatePanningSpeed(touchPanDelta);
			return touchPanDelta;
		}

		private void CalculatePanningSpeed(Vector3 newDelta)
		{
			while (m_panningHistory.Count > 0 && m_panningHistory.Peek().time < Time.time - 0.1f)
			{
				m_panningHistory.Dequeue();
			}
			m_panningHistory.Enqueue(new IngameCamera.PanningData(Time.time, newDelta));
			Vector3 panDeltaSum = Vector3.zero;
			float oldestTime = m_panningHistory.Peek().time;
			float historyElapsed = 0f;
			foreach (IngameCamera.PanningData panSample in m_panningHistory)
			{
				panDeltaSum += panSample.delta;
				historyElapsed = panSample.time - oldestTime;
			}
			if (historyElapsed > 0f)
			{
				panDeltaSum /= historyElapsed;
			}
			m_panningVelocity = panDeltaSum;
			m_panningSpeed = panDeltaSum.magnitude;
		}

		public void HandleKeyInput(KeyCode key)
		{
			// Equals / Minus on the main row as well: MacBook keyboards have no keypad.
			if (key == KeyCode.KeypadPlus || key == KeyCode.Equals)
			{
				m_keyZoomDelta += 1f * Time.deltaTime;
			}
			else if (key == KeyCode.KeypadMinus || key == KeyCode.Minus)
			{
				m_keyZoomDelta -= 1f * Time.deltaTime;
			}
		}

		private float GetZoomDelta()
		{
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Completed)
			{
				return 0f;
			}
			if (Singleton<InputManager>.Instance.UsesTouchInput)
			{
				if (Touch.activeTouches.Count != 2)
				{
					return 0f;
				}
				try
				{
					if (GuiManager.GetPointer(0).touchUsed || GuiManager.GetPointer(1).touchUsed)
					{
						return 0f;
					}
					Touch firstTouch = Touch.activeTouches[0];
					Touch secondTouch = Touch.activeTouches[1];
					Vector2 currentSpread = firstTouch.screenPosition - secondTouch.screenPosition;
					Vector2 previousSpread = firstTouch.screenPosition - firstTouch.delta - (secondTouch.screenPosition - secondTouch.delta);
					float spreadDelta = currentSpread.magnitude - previousSpread.magnitude;
					return -spreadDelta * GameTime.DeltaTime;
				}
				catch
				{
					return 0f;
				}
			}
			// Wheel, modifier + trackpad scroll and pinch all zoom; a plain two-finger
			// trackpad scroll pans instead (see GetTrackpadPanDelta).
			m_mouseZoomDelta += -16f * (TrackpadInput.ZoomAxis + m_keyZoomDelta);
			float appliedZoomDelta = 4f * Time.deltaTime * m_mouseZoomDelta;
			if (m_mouseZoomDelta < 0f)
			{
				appliedZoomDelta = Mathf.Max(appliedZoomDelta, m_mouseZoomDelta);
			}
			else if (m_mouseZoomDelta > 0f)
			{
				appliedZoomDelta = Mathf.Min(appliedZoomDelta, m_mouseZoomDelta);
			}
			m_mouseZoomDelta -= appliedZoomDelta;
			return appliedZoomDelta;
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

		// Two-finger trackpad scroll converted into a world-space camera offset. The
		// map follows the fingers: with natural scrolling a swipe up moves the
		// content up, i.e. the camera down, exactly like dragging it.
		private Vector3 GetTrackpadPanDelta(float orthoSize)
		{
			if (Singleton<InputManager>.Instance.UsesTouchInput)
			{
				return Vector3.zero;
			}
			Vector2 panLines = TrackpadInput.PanLines;
			if (panLines == Vector2.zero)
			{
				return Vector3.zero;
			}
			float worldUnitsPerPixel = 2f * orthoSize / (float)Screen.height;
			return new Vector3(-TrackpadInput.LinesToPixels(panLines.x) * worldUnitsPerPixel, TrackpadInput.LinesToPixels(panLines.y) * worldUnitsPerPixel, 0f);
		}

		// Zoom-out intent in build mode, normalised so that -1 leaves the build view:
		// one wheel notch, ~5 lines of trackpad travel or a moderate pinch.
		private float BuildingZoomIntent()
		{
			if (TrackpadInput.ScrollClaimedRecently)
			{
				return 0f;
			}
			Vector2 scrollDelta = TrackpadInput.ScrollDelta;
			float zoomIntent = m_keyZoomDelta / 0.05f + TrackpadInput.PinchDelta / 0.2f;
			if (scrollDelta.y != 0f)
			{
				zoomIntent += scrollDelta.y * TrackpadInput.LineToWheelAxis / ((!TrackpadInput.IsPreciseScroll) ? 0.05f : 0.5f);
			}
			return zoomIntent;
		}

		// Zoom-in intent in the preview, normalised so that +1 returns to building.
		// Plain trackpad scrolls pan the preview, so they do not count here.
		private float PreviewZoomIntent()
		{
			Vector2 scrollDelta = TrackpadInput.ScrollDelta;
			float zoomIntent = m_keyZoomDelta / 0.05f + TrackpadInput.PinchDelta / 0.2f;
			if (scrollDelta.y != 0f)
			{
				if (!TrackpadInput.IsPreciseScroll)
				{
					zoomIntent += scrollDelta.y * TrackpadInput.LineToWheelAxis / 0.05f;
				}
				else if (TrackpadInput.ZoomModifierHeld)
				{
					zoomIntent += scrollDelta.y * TrackpadInput.LineToWheelAxis / 0.5f;
				}
			}
			return zoomIntent;
		}

		private float AccumulateZoomIntent(float intent)
		{
			float unscaledTime = Time.unscaledTime;
			if (unscaledTime - m_zoomIntentTime > 0.35f)
			{
				m_zoomIntent = 0f;
			}
			if (intent != 0f)
			{
				if (m_zoomIntent != 0f && Mathf.Sign(intent) != Mathf.Sign(m_zoomIntent))
				{
					m_zoomIntent = 0f;
				}
				m_zoomIntent += intent;
				m_zoomIntentTime = unscaledTime;
			}
			return m_zoomIntent;
		}

		private void ResetZoomIntent()
		{
			m_zoomIntent = 0f;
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

		private void DoPanning()
		{
			if (Singleton<InputManager>.Instance.UsesTouchInput)
			{
				if (Touch.activeTouches.Count == 1)
				{
					if (!m_isPanning)
					{
						if (!m_isStartingPan && Touch.activeTouches[0].phase == TouchPhase.Began && !GuiManager.GetPointer().onWidget)
						{
							m_panStartPosition = Touch.activeTouches[0].screenPosition;
							m_panTouchFingerId = Touch.activeTouches[0].touchId;
							m_isStartingPan = true;
						}
						if (m_isStartingPan && Touch.activeTouches[0].touchId == m_panTouchFingerId && Vector3.Distance(Touch.activeTouches[0].screenPosition, m_panStartPosition) > DisplayMetrics.Scale(30f))
						{
							m_isPanning = true;
							m_panningSpeed = 0f;
						}
					}
				}
				else
				{
					m_isStartingPan = false;
					m_isPanning = false;
				}
			}
			else
			{
				GuiManager.Pointer mousePointer = GuiManager.GetPointer();
				if (mousePointer.down && !mousePointer.onWidget)
				{
					m_panStartPosition = InputManager.MousePosition;
					m_isStartingPan = true;
				}
				if (mousePointer.dragging)
				{
					if (m_isStartingPan && Vector3.Distance(InputManager.MousePosition, m_panStartPosition) > DisplayMetrics.Scale(30f))
					{
						m_isPanning = true;
						m_isStartingPan = false;
						m_panningSpeed = 0f;
					}
				}
				else
				{
					m_isPanning = false;
					m_isStartingPan = false;
				}
			}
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
				this.time = time;
				this.delta = delta;
			}

			public float time;

			public Vector3 delta;
		}
	}
}
