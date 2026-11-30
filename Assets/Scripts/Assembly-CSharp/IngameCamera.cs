using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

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
			Vector3 v = m_cameraPreview.ControlPoints[m_cameraPreview.ControlPoints.Count - 1].position;
			float cameraBuildZoom = m_cameraBuildZoom;
			EnforceCameraLimits(ref v, ref cameraBuildZoom);
			Vector2 vector = v - currentPos;
			float f = cameraBuildZoom - currentFOV;
			return vector.magnitude < allowedDistance && Mathf.Abs(f) < allowedDistance;
		}
		return false;
	}

	private void Start()
	{
		m_camera = base.GetComponent<Camera>();
		m_camera.orthographic = true;
		m_cameraLimits = WPFMonoBehaviour.levelManager.CurrentCameraLimits;
		m_cameraMaxZoom = Mathf.Min(Mathf.Min(m_cameraLimits.size.x, m_cameraLimits.size.y) / 2f, 20f);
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
		m_cameraPreview = base.GetComponent<CameraPreview>();
		if (m_cameraPreview == null && WPFMonoBehaviour.levelManager.GoalPosition != null)
		{
			m_cameraPreview = base.gameObject.AddComponent<CameraPreview>();
			CameraPreview.CameraControlPoint cameraControlPoint = new CameraPreview.CameraControlPoint();
			cameraControlPoint.position = WPFMonoBehaviour.levelManager.GoalPosition.transform.position + WPFMonoBehaviour.levelManager.PreviewOffset;
			cameraControlPoint.zoom = WPFMonoBehaviour.levelManager.PreviewOffset.z / 2f;
			m_cameraPreview.ControlPoints.Add(cameraControlPoint);
			m_cameraPreview.ControlPoints.Add(cameraControlPoint);
			CameraPreview.CameraControlPoint cameraControlPoint2 = new CameraPreview.CameraControlPoint();
			cameraControlPoint2.position = new Vector2(m_cameraLimits.topLeft.x + m_cameraLimits.size.x / 2f, m_cameraLimits.topLeft.y - m_cameraLimits.size.y / 2f);
			cameraControlPoint2.zoom = m_cameraMaxZoom;
			m_cameraPreview.ControlPoints.Add(cameraControlPoint2);
			CameraPreview.CameraControlPoint cameraControlPoint3 = new CameraPreview.CameraControlPoint();
			cameraControlPoint3.position = WPFMonoBehaviour.levelManager.StartingPosition + WPFMonoBehaviour.levelManager.ConstructionOffset;
			cameraControlPoint3.zoom = WPFMonoBehaviour.levelManager.ConstructionOffset.z;
			m_cameraPreview.ControlPoints.Add(cameraControlPoint3);
			m_cameraPreview.ControlPoints.Add(cameraControlPoint3);
			m_cameraPreview.m_animationTime = WPFMonoBehaviour.levelManager.m_previewMoveTime;
			if (m_cameraPreview.m_animationTime < 1f)
			{
				m_cameraPreview.m_animationTime = 1f;
			}
		}
		if (m_cameraPreview != null)
		{
			WPFMonoBehaviour.levelManager.m_previewMoveTime = m_cameraPreview.m_animationTime;
		}
		m_cameraBuildZoom = m_cameraPreview.ControlPoints[m_cameraPreview.ControlPoints.Count - 1].zoom;
		base.gameObject.SetActive(true);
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
		while ((double)(9f - currentFOV) > 0.1)
		{
			float ortoPreviewDelta = 9f - currentFOV;
			currentFOV += ortoPreviewDelta * GameTime.DeltaTime * 4f;
			m_camera.orthographicSize = currentFOV;
			yield return new WaitForEndOfFrame();
		}
		m_transitionToPreviewActive = false;
		yield break;
	}

	private void StopTransitionToPreview()
	{
		if (m_previewModeCoroutine != null)
		{
			base.StopCoroutine(m_previewModeCoroutine);
			m_previewModeCoroutine = null;
		}
		m_transitionToPreviewActive = false;
	}

	private void ProcessInput()
	{
		if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Completed)
		{
			m_isStartingPan = false;
			isPanning = false;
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
				float num = AccumulateZoomIntent(BuildingZoomIntent());
				if (num <= -1f && !WPFMonoBehaviour.levelManager.ConstructionUI.IsDragging())
				{
					ResetZoomIntent();
					WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.PreviewWhileBuilding);
					Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.cameraZoomOut);
				}
			}
			else if (Touch.activeTouches.Count == 2)
			{
				Touch touch = Touch.activeTouches[0];
				Touch touch2 = Touch.activeTouches[1];
				Vector2 vector = touch.screenPosition - touch2.screenPosition;
				Vector2 vector2 = touch.screenPosition - touch.delta - (touch2.screenPosition - touch2.delta);
				float num2 = vector.magnitude - vector2.magnitude;
				num2 /= (float)Screen.height;
				m_zoomGestureDistance += num2;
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
				if (currentFOV <= 9f)
				{
					float num3 = AccumulateZoomIntent(PreviewZoomIntent());
					if (num3 >= 1f)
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
			else if (Touch.activeTouches.Count == 2 && currentFOV < 10f)
			{
				Touch touch3 = Touch.activeTouches[0];
				Touch touch4 = Touch.activeTouches[1];
				Vector2 vector3 = touch3.screenPosition - touch4.screenPosition;
				Vector2 vector4 = touch3.screenPosition - touch3.delta - (touch4.screenPosition - touch4.delta);
				float num4 = vector3.magnitude - vector4.magnitude;
				num4 /= (float)Screen.height;
				m_zoomGestureDistance += num4;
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
		currentPos = base.transform.position;
		currentFOV = m_camera.orthographicSize;
		switch (gameState)
		{
			case LevelManager.GameState.Building:
				if (m_state != IngameCamera.CameraState.Building)
				{
					StopTransitionToPreview();
				}
				m_state = IngameCamera.CameraState.Building;
				UpdateGameCamera(ref currentPos, ref currentFOV);
				break;
			case LevelManager.GameState.Preview:
				currentPos = m_cameraPreview.ControlPoints[0].position;
				currentFOV = m_cameraPreview.ControlPoints[0].zoom;
				break;
			case LevelManager.GameState.PreviewMoving:
				m_cameraPreview.UpdateCameraPreview(ref currentPos, ref currentFOV);
				if (m_cameraPreview.Done)
				{
					WPFMonoBehaviour.levelManager.CameraPreviewDone();
				}
				break;
			case LevelManager.GameState.PreviewWhileBuilding:
				if (m_state == IngameCamera.CameraState.Building)
				{
					m_state = IngameCamera.CameraState.Preview;
					m_previewModeCoroutine = base.StartCoroutine(EnablePreviewMode());
				}
				UpdateGameCamera(ref currentPos, ref currentFOV);
				break;
			case LevelManager.GameState.PreviewWhileRunning:
				m_state = IngameCamera.CameraState.Preview;
				UpdateGameCamera(ref currentPos, ref currentFOV);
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
					panPosition = Vector3.zero;
					m_mouseZoomDelta = 0f;
					m_birdsCache = null;
				}
				UpdateGameCamera(ref currentPos, ref currentFOV);
				currentFOV = Mathf.Clamp(currentFOV, 2f, 20f);
				break;
			case LevelManager.GameState.Completed:
				UpdateGameCamera(ref currentPos, ref currentFOV);
				currentFOV = Mathf.Clamp(currentFOV, 2f, 20f);
				break;
			case LevelManager.GameState.ShowingUnlockedParts:
				if (m_state != IngameCamera.CameraState.Building)
				{
					StopTransitionToPreview();
				}
				m_state = IngameCamera.CameraState.Building;
				UpdateGameCamera(ref currentPos, ref currentFOV);
				break;
		}
		EnforceCameraLimits(ref currentPos, ref currentFOV);
		if (!float.IsNaN(currentPos.x) && !float.IsNaN(currentPos.y) && !float.IsNaN(currentPos.z))
		{
			base.transform.position = currentPos;
		}
		m_camera.orthographicSize = currentFOV;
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
		Vector3 a = (Vector3)m_cameraPreview.ControlPoints[m_cameraPreview.ControlPoints.Count - 1].position - currentPos;
		currentPos += a * GameTime.DeltaTime * 4f;
		float num = m_cameraBuildZoom - currentFOV;
		currentFOV += num * GameTime.DeltaTime * 4f;
	}

	private void ClampToCameraLimits(ref Rect box)
	{
		Rect rect = new Rect(m_cameraLimits.topLeft.x, m_cameraLimits.topLeft.y - m_cameraLimits.size.y, m_cameraLimits.size.x, m_cameraLimits.size.y);
		if (box.xMin < rect.xMin)
		{
			box = Rect.MinMaxRect(rect.xMin, box.yMin, Mathf.Max(rect.xMin, box.xMax), box.yMax);
		}
		if (box.yMin < rect.yMin)
		{
			box = Rect.MinMaxRect(box.xMin, rect.yMin, box.xMax, Mathf.Max(rect.yMin, box.yMax));
		}
		if (box.xMax > rect.xMax)
		{
			box = Rect.MinMaxRect(Mathf.Min(box.xMin, rect.xMax), box.yMin, rect.xMax, box.yMax);
		}
		if (box.yMax > rect.yMax)
		{
			box = Rect.MinMaxRect(box.xMin, Mathf.Min(box.yMin, rect.yMax), box.xMax, rect.yMax);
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
			for (int i = 0; i < m_birdsCache.Length; i++)
			{
				GameObject gameObject = m_birdsCache[i];
				if (gameObject.GetComponent<Bird>().IsDisturbed() && ((Mathf.Abs(gameObject.transform.position.y - currentPos.y) < 20f && Mathf.Abs(gameObject.transform.position.x - currentPos.x) < 20f * (float)Screen.width / (float)Screen.height) || gameObject.GetComponent<Bird>().IsAttacking()))
				{
					Vector3 position = gameObject.transform.position;
					Vector2 min = new Vector2(position.x - 8f, position.y - 2f);
					Vector2 max = new Vector2(position.x + 4f, position.y + 2f);
					Contraption.AddToBoundingBox(ref box, min, max);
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
		Rect rect = WPFMonoBehaviour.levelManager.ContraptionRunning.BoundingBox();
		Rect rect2 = rect;
		bool flag = false;
		AddBirdsToBoundingBox(ref rect2);
		if (rect2.width > rect.width || rect2.height > rect2.height)
		{
			flag = true;
		}
		ClampToCameraLimits(ref rect2);
		Vector3 vector = currentPos - new Vector3((float)Screen.width * currentFOV / (float)Screen.height, currentFOV, 0f);
		Vector3 vector2 = currentPos + new Vector3((float)Screen.width * currentFOV / (float)Screen.height, currentFOV, 0f);
		Rect rect3 = default(Rect);
		float num = 0.3f;
		rect3.xMin = vector.x + num;
		rect3.xMax = vector2.x - num;
		rect3.yMin = vector.y + num;
		rect3.yMax = vector2.y - num;
		float num2 = -10f;
		num2 = Mathf.Max(num2, vector.x - rect2.xMin);
		num2 = Mathf.Max(num2, vector.y - rect2.yMin);
		num2 = Mathf.Max(num2, rect2.xMax - vector2.x);
		num2 = Mathf.Max(num2, rect2.yMax - vector2.y);
		num2 = Mathf.Clamp(num2, -4f, 2f);
		if (num2 > 0f)
		{
			float num3 = (!flag) ? 10f : 4f;
			float num4 = num3 * Time.deltaTime * num2;
			if (currentFOV + num4 > 20f)
			{
				num4 = 20f - currentFOV;
			}
			currentFOV += num4;
			m_autoZoomAmount += num4;
		}
		else if (m_autoZoomAmount > 0f && num2 < -0.5f)
		{
			float b = (num2 + 0.5f) * Time.deltaTime;
			float num5 = (!flag) ? 1f : 2f;
			float num6 = -num5 * Time.deltaTime * m_autoZoomAmount;
			num6 = Mathf.Max(num6, b);
			if (currentFOV + num6 < m_cameraMinZoom)
			{
				num6 = m_cameraMinZoom - currentFOV;
			}
			currentFOV += num6;
			m_autoZoomAmount += num6;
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
		bool flag0 = trackpadPanDelta != Vector3.zero;
		if (flag0)
		{
			m_returningToDefaultPosition = false;
		}
		if (currentFOV < m_cameraMinZoom)
		{
			float num = m_cameraMinZoom - currentFOV;
			currentFOV += 3.5f * num * GameTime.DeltaTime;
		}
		Vector3 position = WPFMonoBehaviour.levelManager.ContraptionRunning.m_cameraTarget.transform.position;
		float f = (currentPos.x - position.x) / (currentFOV * ((float)Screen.width / (float)Screen.height));
		float f2 = (currentPos.y - position.y) / currentFOV;
		if ((Mathf.Abs(f) > 1f || Mathf.Abs(f2) > 1f) && !m_returningToDefaultPosition)
		{
			if (isPanning || zoomDelta != 0f || flag0)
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
		Vector3 a;
		if (m_freeCameraMode)
		{
			a = Vector3.zero;
		}
		else
		{
			a = position + Vector3.ClampMagnitude(CameraTargetBody(WPFMonoBehaviour.levelManager.ContraptionRunning.m_cameraTarget).linearVelocity * 1.5f, 20f) - (currentPos - panPosition);
		}
		currentPos += a * GameTime.DeltaTime;
		if (isPanning || m_panningSpeed > 10f || flag0)
		{
			Vector3 vector = GetPanDelta();
			if (flag0)
			{
				vector += trackpadPanDelta;
				m_panningSpeed = 0f;
			}
			else if (!isPanning)
			{
				vector = Time.deltaTime * (m_panningSpeed - 10f) * m_panningVelocity.normalized;
				m_panningSpeed *= Mathf.Pow(0.925f, Time.deltaTime / 0.0166666675f);
			}
			m_autoZoomEnabled = false;
			m_autoZoomAmount = 0f;
			Vector3 a2 = currentPos + vector;
			EnforceCameraLimits(ref a2, ref currentFOV);
			Vector3 b = a2 - (currentPos + vector);
			vector += b;
			panPosition += vector;
			currentPos += vector;
		}
		if (zoomDelta != 0f)
		{
			if (Mathf.Abs(zoomDelta) > 0.01f)
			{
				m_returningToDefaultPosition = false;
				m_autoZoomEnabled = false;
				m_autoZoomAmount = 0f;
			}
			float num2 = currentFOV;
			currentFOV += zoomDelta;
			currentFOV = Mathf.Clamp(currentFOV, m_cameraMinZoom, m_cameraMaxZoom);
			Vector3 a3 = currentPos;
			EnforceCameraLimits(ref a3, ref currentFOV);
			Vector3 b2 = a3 - currentPos;
			panPosition += b2;
			float num3 = currentFOV - num2;
			if (num3 < 0f)
			{
				Vector3 a4 = WPFMonoBehaviour.ScreenToZ0(InputManager.MousePosition) - currentPos;
				a4.z = 0f;
				Vector3 vector2 = -0.15f * num3 * a4;
				Vector3 a5 = currentPos + vector2;
				EnforceCameraLimits(ref a5, ref currentFOV);
				Vector3 b3 = a5 - (currentPos + vector2);
				vector2 += b3;
				panPosition += vector2;
				currentPos += vector2;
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
			Vector3 b4 = currentPos - panPosition;
			EnforceCameraLimits(ref b4, ref currentFOV);
			if (m_returnToCenterSpeed < 200f)
			{
				m_returnToCenterSpeed += 100f * Time.deltaTime;
			}
			Vector3 a6 = -panPosition;
			if (a6.sqrMagnitude > 1f)
			{
				a6 = a6.normalized;
			}
			Vector3 vector3 = m_returnToCenterSpeed * Time.deltaTime * a6;
			Vector3 a7 = currentPos + vector3;
			EnforceCameraLimits(ref a7, ref currentFOV);
			Vector3 b5 = a7 - (currentPos + vector3);
			vector3 += b5;
			panPosition += vector3;
			currentPos += vector3;
			if (Vector3.Distance(currentPos, b4) < 0.01f && Mathf.Abs(m_cameraMinZoom - currentFOV) < 0.01f)
			{
				m_returningToDefaultPosition = false;
			}
			if (currentFOV > m_cameraMinZoom)
			{
				float num4 = m_cameraMinZoom - currentFOV;
				num4 = Mathf.Clamp(num4, -1f, 1f);
				currentFOV += 0.2f * m_returnToCenterSpeed * num4 * Time.deltaTime;
			}
		}
		else if (!isPanning && zoomDelta == 0f && !flag0)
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
				Vector3 a8 = -panPosition;
				if (a8.sqrMagnitude > 1f)
				{
					a8 = a8.normalized;
				}
				Vector3 vector4 = m_returnToCenterSpeed * Time.deltaTime * a8;
				Vector3 a9 = currentPos + vector4;
				EnforceCameraLimits(ref a9, ref currentFOV);
				Vector3 b6 = a9 - (currentPos + vector4);
				vector4 += b6;
				panPosition += vector4;
				currentPos += vector4;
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
		Vector3 b = GetPanDelta();
		Vector3 vector0 = GetTrackpadPanDelta(currentFOV);
		if (vector0 != Vector3.zero)
		{
			// Two-finger swipe on a trackpad pans the map directly (with the OS
			// inertia), replacing any leftover mouse-drag momentum.
			b += vector0;
			m_panningSpeed = 0f;
		}
		else if (!isPanning && m_panningSpeed > 10f)
		{
			b = Time.deltaTime * (m_panningSpeed - 10f) * m_panningVelocity.normalized;
			m_panningSpeed *= Mathf.Pow(0.925f, Time.deltaTime / 0.0166666675f);
		}
		currentPos += b;
		float zoomDelta = GetZoomDelta();
		if (!m_transitionToPreviewActive || zoomDelta > 0f)
		{
			float num = currentFOV;
			currentFOV += zoomDelta;
			float min = (!m_transitionToPreviewActive) ? 9f : m_cameraBuildZoom;
			currentFOV = Mathf.Clamp(currentFOV, min, m_cameraMaxZoom);
			float num2 = currentFOV - num;
			if (num2 < 0f)
			{
				Vector3 a = WPFMonoBehaviour.ScreenToZ0(InputManager.MousePosition) - currentPos;
				a.z = 0f;
				Vector3 vector = -0.15f * num2 * a;
				Vector3 a2 = currentPos + vector;
				EnforceCameraLimits(ref a2, ref currentFOV);
				Vector3 b2 = a2 - (currentPos + vector);
				vector += b2;
				panPosition += vector;
				currentPos += vector;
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
		if (!isPanning)
		{
			return Vector3.zero;
		}
		if (!Singleton<InputManager>.Instance.UsesTouchInput)
		{
			Vector3 vector = WPFMonoBehaviour.ScreenToZ0(m_panStartPosition) - WPFMonoBehaviour.ScreenToZ0(InputManager.MousePosition);
			m_panStartPosition = InputManager.MousePosition;
			CalculatePanningSpeed(vector);
			return vector;
		}
		if (Touch.activeTouches.Count != 1)
		{
			return Vector3.zero;
		}
		Touch touch = Touch.activeTouches[0];
		if (touch.touchId != m_panTouchFingerId)
		{
			return Vector3.zero;
		}
		Vector3 vector2 = WPFMonoBehaviour.ScreenToZ0(m_panStartPosition) - WPFMonoBehaviour.ScreenToZ0(touch.screenPosition);
		m_panStartPosition = touch.screenPosition;
		CalculatePanningSpeed(vector2);
		return vector2;
	}

	private void CalculatePanningSpeed(Vector3 newDelta)
	{
		while (m_panningHistory.Count > 0 && m_panningHistory.Peek().time < Time.time - 0.1f)
		{
			m_panningHistory.Dequeue();
		}
		m_panningHistory.Enqueue(new IngameCamera.PanningData(Time.time, newDelta));
		Vector3 vector = Vector3.zero;
		float time = m_panningHistory.Peek().time;
		float num = 0f;
		foreach (IngameCamera.PanningData panningData in m_panningHistory)
		{
			vector += panningData.delta;
			num = panningData.time - time;
		}
		if (num > 0f)
		{
			vector /= num;
		}
		m_panningVelocity = vector;
		m_panningSpeed = vector.magnitude;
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
				Touch touch = Touch.activeTouches[0];
				Touch touch2 = Touch.activeTouches[1];
				Vector2 vector = touch.screenPosition - touch2.screenPosition;
				Vector2 vector2 = touch.screenPosition - touch.delta - (touch2.screenPosition - touch2.delta);
				float num = vector.magnitude - vector2.magnitude;
				return -num * GameTime.DeltaTime;
			}
			catch
			{
				return 0f;
			}
		}
		// Wheel, modifier + trackpad scroll and pinch all zoom; a plain two-finger
		// trackpad scroll pans instead (see GetTrackpadPanDelta).
		m_mouseZoomDelta += -16f * (TrackpadInput.ZoomAxis + m_keyZoomDelta);
		float num2 = 4f * Time.deltaTime * m_mouseZoomDelta;
		if (m_mouseZoomDelta < 0f)
		{
			num2 = Mathf.Max(num2, m_mouseZoomDelta);
		}
		else if (m_mouseZoomDelta > 0f)
		{
			num2 = Mathf.Min(num2, m_mouseZoomDelta);
		}
		m_mouseZoomDelta -= num2;
		return num2;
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
		float num = 2f * orthoSize / (float)Screen.height;
		return new Vector3(-TrackpadInput.LinesToPixels(panLines.x) * num, TrackpadInput.LinesToPixels(panLines.y) * num, 0f);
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
		float num = m_keyZoomDelta / 0.05f + TrackpadInput.PinchDelta / 0.2f;
		if (scrollDelta.y != 0f)
		{
			num += scrollDelta.y * TrackpadInput.LineToWheelAxis / ((!TrackpadInput.IsPreciseScroll) ? 0.05f : 0.5f);
		}
		return num;
	}

	// Zoom-in intent in the preview, normalised so that +1 returns to building.
	// Plain trackpad scrolls pan the preview, so they do not count here.
	private float PreviewZoomIntent()
	{
		Vector2 scrollDelta = TrackpadInput.ScrollDelta;
		float num = m_keyZoomDelta / 0.05f + TrackpadInput.PinchDelta / 0.2f;
		if (scrollDelta.y != 0f)
		{
			if (!TrackpadInput.IsPreciseScroll)
			{
				num += scrollDelta.y * TrackpadInput.LineToWheelAxis / 0.05f;
			}
			else if (TrackpadInput.ZoomModifierHeld)
			{
				num += scrollDelta.y * TrackpadInput.LineToWheelAxis / 0.5f;
			}
		}
		return num;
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
		float num = (float)Screen.width / (float)Screen.height;
		float a = m_cameraLimits.size.x / 2f / num;
		float b = m_cameraLimits.size.y / 2f;
		float num2 = Mathf.Min(a, b);
		if (ortoSize > num2)
		{
			ortoSize = num2;
		}
		float min = m_cameraLimits.topLeft.x + ortoSize * num;
		float max = m_cameraLimits.topLeft.x + m_cameraLimits.size.x - ortoSize * num;
		float max2 = m_cameraLimits.topLeft.y - m_camera.orthographicSize;
		float min2 = m_cameraLimits.topLeft.y - m_cameraLimits.size.y + ortoSize;
		newPos.x = Mathf.Clamp(newPos.x, min, max);
		newPos.y = Mathf.Clamp(newPos.y, min2, max2);
		newPos.z = -15f;
	}

	private void DoPanning()
	{
		if (Singleton<InputManager>.Instance.UsesTouchInput)
		{
			if (Touch.activeTouches.Count == 1)
			{
				if (!isPanning)
				{
					if (!m_isStartingPan && Touch.activeTouches[0].phase == TouchPhase.Began && !GuiManager.GetPointer().onWidget)
					{
						m_panStartPosition = Touch.activeTouches[0].screenPosition;
						m_panTouchFingerId = Touch.activeTouches[0].touchId;
						m_isStartingPan = true;
					}
					if (m_isStartingPan && Touch.activeTouches[0].touchId == m_panTouchFingerId && Vector3.Distance(Touch.activeTouches[0].screenPosition, m_panStartPosition) > DisplayMetrics.Scale(30f))
					{
						isPanning = true;
						m_panningSpeed = 0f;
					}
				}
			}
			else
			{
				m_isStartingPan = false;
				isPanning = false;
			}
		}
		else
		{
			GuiManager.Pointer pointer = GuiManager.GetPointer();
			if (pointer.down && !pointer.onWidget)
			{
				m_panStartPosition = InputManager.MousePosition;
				m_isStartingPan = true;
			}
			if (pointer.dragging)
			{
				if (m_isStartingPan && Vector3.Distance(InputManager.MousePosition, m_panStartPosition) > DisplayMetrics.Scale(30f))
				{
					isPanning = true;
					m_isStartingPan = false;
					m_panningSpeed = 0f;
				}
			}
			else
			{
				isPanning = false;
				m_isStartingPan = false;
			}
		}
	}

	protected Vector3 m_integratedVelocity;

	private LevelManager.CameraLimits m_cameraLimits;

	private const float ShowNextTargetCameraDelay = 2f;

	private const bool ZoomToNextBoxWhenCompleted = false;

	private CameraPreview m_cameraPreview;

	private Camera m_camera;

	private Vector3 currentPos;

	private Vector3 followPosition;

	private Vector3 panPosition;

	private bool m_freeCameraMode;

	private float m_mouseZoomDelta;

	private float m_keyZoomDelta;

	private float m_zoomGestureDistance;

	private float m_zoomIntent;

	private Component m_cameraTargetObject;

	private Rigidbody m_cameraTargetBody;

	private float m_zoomIntentTime = -10f;

	private bool isPanning;

	private float currentFOV;

	private float m_autoZoomAmount;

	private bool m_autoZoomEnabled = true;

	private const float CAMERA_MAX_ZOOM = 20f;

	private const float CAMERA_PREVIEW_ZOOM = 9f;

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
