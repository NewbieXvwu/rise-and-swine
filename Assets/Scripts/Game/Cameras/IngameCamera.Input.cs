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
			while (m_panningHistory.Count > 0 && m_panningHistory.Peek().Time < Time.time - 0.1f)
			{
				m_panningHistory.Dequeue();
			}
			m_panningHistory.Enqueue(new IngameCamera.PanningData(Time.time, newDelta));
			Vector3 panDeltaSum = Vector3.zero;
			float oldestTime = m_panningHistory.Peek().Time;
			float historyElapsed = 0f;
			foreach (IngameCamera.PanningData panSample in m_panningHistory)
			{
				panDeltaSum += panSample.Delta;
				historyElapsed = panSample.Time - oldestTime;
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
	}
}
