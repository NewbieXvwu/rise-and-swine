using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Presentation;
using RiseAndSwine.Replay;
using UnityEngine;
using UnityEngine.InputSystem;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace RiseAndSwine.Ui
{
	public class GuiManager : Singleton<GuiManager>
	{
		// Pointers tracked at once (mouse or touches).
		private const int MaxPointers = 4;

		// The smallest window opened when the game started in full screen, and
		// the fraction of the display it otherwise takes.
		private const int MinimumWindowWidth = 640;

		private const int MinimumWindowHeight = 480;

		private const float WindowedDisplayFraction = 0.75f;

		// How far the GUI raycast reaches from the GUI camera.
		private const float RaycastDistance = 100f;

		// A second click within this time and distance (logical pixels) is a
		// double click.
		private const float DoubleClickSeconds = 0.4f;

		private const float DoubleClickLogicalPixels = 100f;

		// Far enough in the past that no full-screen change is pending at start.
		private const float NoFullScreenChangeTime = -10f;

		public static int PointerCount
		{
			get
			{
				return Singleton<GuiManager>.instance.m_pointers.Count;
			}
		}

		public static int TouchCount
		{
			get
			{
				return Singleton<GuiManager>.instance.m_touchCount;
			}
		}

		// Widget under the primary pointer, even while a dialog has grabbed the
		// pointer (GetPointer() then returns an empty pointer). Used for hover tests.
		public static Widget HoveredWidget
		{
			get
			{
				GuiManager guiManager = Singleton<GuiManager>.instance;
				if (guiManager == null || guiManager.m_pointers == null || guiManager.m_pointers.Count == 0)
				{
					return null;
				}
				return guiManager.m_pointers[0].widget;
			}
		}

		public AudioSource DefaultButtonAudio
		{
			get
			{
				return m_defaultButtonAudio;
			}
			set
			{
				m_defaultButtonAudio = value;
			}
		}

		// True while a dialog has grabbed the pointer (GetPointer() returns an empty
		// pointer then), i.e. when dragging the content behind it is not possible.
		public static bool PointerGrabbed
		{
			get
			{
				return GuiManager.pointerGrabCount > 0;
			}
		}

		public static Pointer GetPointer()
		{
			if (GuiManager.pointerGrabCount > 0)
			{
				return new Pointer();
			}
			return Singleton<GuiManager>.instance.m_pointers[0];
		}

		public static Pointer GetPointer(int index)
		{
			if (GuiManager.pointerGrabCount > 0)
			{
				return new Pointer();
			}
			return Singleton<GuiManager>.instance.m_pointers[index];
		}

		// Called for every pointer every frame (RayCast); cache the tag lookup and
		// redo it when the camera goes away or a new scene was loaded.
		public Camera FindCamera()
		{
			if (m_hudCamera != null && m_hudCameraScene == GuiManager.s_sceneLoadCount && m_hudCamera.isActiveAndEnabled)
			{
				return m_hudCamera;
			}
			m_hudCamera = null;
			m_hudCameraScene = GuiManager.s_sceneLoadCount;
			GameObject cameraObject = GameObject.FindGameObjectWithTag("HUDCamera");
			if (cameraObject)
			{
				m_hudCamera = cameraObject.GetComponent<Camera>();
			}
			return m_hudCamera;
		}

		// Camera.main (cached by Unity) or, in scenes without one, the HUD camera.
		public static Camera MainOrHudCamera()
		{
			Camera mainCamera = Camera.main;
			if (mainCamera != null)
			{
				return mainCamera;
			}
			return (!(Singleton<GuiManager>.instance != null)) ? null : Singleton<GuiManager>.instance.FindCamera();
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void RegisterSceneCounter()
		{
			// Without a domain reload the last Play session's subscription is still there.
			UnityEngine.SceneManagement.SceneManager.sceneLoaded -= GuiManager.CountSceneLoad;
			UnityEngine.SceneManagement.SceneManager.sceneLoaded += GuiManager.CountSceneLoad;
		}

		private static void CountSceneLoad(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
		{
			GuiManager.s_sceneLoadCount++;
		}

		public void GrabPointer(object obj)
		{
			GuiManager.pointerGrabCount++;
			m_pointerGrabList.Add(obj);
		}

		public void ReleasePointer(object obj)
		{
			GuiManager.pointerGrabCount--;
			m_pointerGrabList.Remove(obj);
		}

		public void ResetFocus()
		{
			foreach (FocusData focusData in m_focusData)
			{
				if (focusData.mouseOver != null)
				{
					focusData.mouseOver.SendInput(new InputEvent(InputEvent.EventType.MouseLeave, InputManager.MousePosition));
					focusData.mouseOver = null;
				}
				focusData.target = null;
				focusData.fingerId = -1;
				focusData.primary = false;
			}
		}

		private void Awake()
		{
			DontDestroyOnLoad(this);
			Singleton<GuiManager>.instance = this;
			guiLayerMask = 1 << gameObject.layer;
			m_touchIds = new List<int>();
			m_focusData = new List<FocusData>();
			m_pointers = new List<Pointer>();
			for (int pointerIndex = 0; pointerIndex < MaxPointers; pointerIndex++)
			{
				m_touchIds.Add(-1);
				m_focusData.Add(new FocusData());
				m_pointers.Add(new Pointer());
			}
			m_originalResolutionWidth = Screen.width;
			m_originalResolutionHeight = Screen.height;
			m_startedInFullScreen = Screen.fullScreen;
			m_lastFullScreen = Screen.fullScreen;
			if (m_startedInFullScreen && DeviceInfo.IsDesktop)
			{
				// m_originalResolution* is the size to restore when leaving full screen
				// (kept up to date by TrackWindowedSize). If the game has never been
				// windowed, open a comfortable window instead of a display-sized one.
				Resolution currentResolution = Screen.currentResolution;
				m_originalResolutionWidth = Mathf.Max(MinimumWindowWidth, Mathf.RoundToInt((float)currentResolution.width * WindowedDisplayFraction));
				m_originalResolutionHeight = Mathf.Max(MinimumWindowHeight, Mathf.RoundToInt((float)currentResolution.height * WindowedDisplayFraction));
			}
		}

		public bool IsEnabled
		{
			get
			{
				return m_enabled;
			}
			set
			{
				m_enabled = value;
			}
		}

#if UNITY_EDITOR
		public static Action<Ray, bool, RaycastHit> RaycastTraced;

		public Widget RayCastForTests(Vector2 screenPosition)
		{
			return RayCast(screenPosition);
		}
#endif

		private Widget RayCast(Vector2 screenPosition)
		{
			Widget widget = null;
			Camera camera = FindCamera();
			guiLayerMask = 1 << camera.gameObject.layer;
			Ray ray = camera.ScreenPointToRay(screenPosition);
			RaycastHit raycastHit;
#if UNITY_EDITOR
			bool didHit = GamePhysics.Raycast(ray, out raycastHit, RaycastDistance, guiLayerMask);
			if (RaycastTraced != null)
			{
				RaycastTraced(ray, didHit, raycastHit);
			}
			if (didHit)
#else
			if (GamePhysics.Raycast(ray, out raycastHit, RaycastDistance, guiLayerMask))
#endif
			{
				widget = raycastHit.collider.gameObject.GetComponent<Widget>();
			}
			if (widget != null && widget.transform.position.z > m_layerBottomZ)
			{
				widget = null;
			}
			return widget;
		}

		// The widget a screen point hits, as a real pointer's UI raycast would.
		internal Widget WidgetAtScreenPoint(Vector2 screenPosition) => RayCast(screenPosition);

		private void MouseInput()
		{
			FocusData focusData = m_focusData[0];
			focusData.primary = true;
			var mouse = Mouse.current;
			var primaryButton = mouse?.leftButton;
			var secondaryButton = mouse?.rightButton;
			bool pressed = primaryButton?.isPressed == true;
			bool released = primaryButton?.wasReleasedThisFrame == true;
			PointerInput(0, true, primaryButton?.wasPressedThisFrame == true, released, pressed, InputManager.MousePosition, 0, focusData, m_pointers[0]);
			m_pointers[0].secondaryDown = secondaryButton?.wasPressedThisFrame == true;
			m_pointers[0].secondaryUp = secondaryButton?.wasReleasedThisFrame == true;
			m_pointers[0].secondaryDragging = secondaryButton?.isPressed == true;
			if (pressed || released)
			{
				m_touchCount = 1;
			}
			else
			{
				m_touchCount = 0;
			}
		}

		private void TouchInput()
		{
			m_touchCount = 0;
			for (int pointerIndex = 0; pointerIndex < m_touchIds.Count; pointerIndex++)
			{
				int touchIndex = FindTouch(pointerIndex);
				if (touchIndex != -1)
				{
					Touch touch = Touch.activeTouches[touchIndex];
					m_touchIds[pointerIndex] = touch.touchId;
					bool ended = touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled;
					FocusData focusData = GetFocusData(touch.touchId);
					if (pointerIndex == 0)
					{
						focusData.primary = true;
					}
					PointerInput(pointerIndex, true, touch.phase == TouchPhase.Began, ended, !ended, touch.screenPosition, touch.touchId, focusData, m_pointers[pointerIndex]);
					m_touchCount++;
				}
				else
				{
					m_touchIds[pointerIndex] = -1;
					PointerInput(pointerIndex, false, false, false, false, Vector3.zero, -1, null, m_pointers[pointerIndex]);
				}
			}
		}

		private FocusData GetFocusData(int fingerId)
		{
			for (int focusIndex = 0; focusIndex < m_focusData.Count; focusIndex++)
			{
				if (m_focusData[focusIndex].fingerId == fingerId)
				{
					return m_focusData[focusIndex];
				}
			}
			for (int freeSlotIndex = 0; freeSlotIndex < m_focusData.Count; freeSlotIndex++)
			{
				if (m_focusData[freeSlotIndex].fingerId == -1)
				{
					m_focusData[freeSlotIndex].fingerId = fingerId;
					return m_focusData[freeSlotIndex];
				}
			}
			return new FocusData();
		}

		private int FindTouch(int touchIdIndex)
		{
			int matchIndex = -1;
			for (int activeTouchIndex = 0; activeTouchIndex < Touch.activeTouches.Count; activeTouchIndex++)
			{
				Touch touch = Touch.activeTouches[activeTouchIndex];
				if (m_touchIds[touchIdIndex] == -1 || m_touchIds[touchIdIndex] == touch.touchId)
				{
					bool claimed = false;
					for (int earlierPointerIndex = 0; earlierPointerIndex < touchIdIndex; earlierPointerIndex++)
					{
						if (touch.touchId == m_touchIds[earlierPointerIndex])
						{
							claimed = true;
							break;
						}
					}
					if (!claimed)
					{
						matchIndex = activeTouchIndex;
						break;
					}
				}
			}
			return matchIndex;
		}

		private void Update()
		{
			// The SimHost's run-bar presses, where pointer input reaches the widgets.
			// A real mouse, touch or key must not reach the game during an attempt.
			if (ReplayFixture.HudInput != null)
			{
				ReplayFixture.HudInput();
				return;
			}
			if (!m_enabled)
			{
				return;
			}
			bool usesTouchInput = Singleton<InputManager>.Instance.UsesTouchInput;
			if (OverlayCapturesPointer(usesTouchInput))
			{
				// The settings overlay is under the pointer: keep clicks and
				// taps from also reaching the game widgets behind it.
				if (!m_pointerCapturedByOverlay)
				{
					ResetFocus();
					m_pointerCapturedByOverlay = true;
				}
				ClearPointers();
			}
			else if (usesTouchInput)
			{
				m_pointerCapturedByOverlay = false;
				TouchInput();
				HandleDoubleClick();
			}
			else
			{
				m_pointerCapturedByOverlay = false;
				MouseInput();
				HandleDoubleClick();
			}
			TrackWindowedSize();
		}

		private bool OverlayCapturesPointer(bool usesTouchInput)
		{
			if (!usesTouchInput)
			{
				return DesktopSettingsPanel.CapturesPointer(InputManager.MousePosition);
			}
			if (DesktopSettingsPanel.IsOpen)
			{
				return true;
			}
			for (int touchIndex = 0; touchIndex < Touch.activeTouches.Count; touchIndex++)
			{
				if (DesktopSettingsPanel.CapturesPointer(Touch.activeTouches[touchIndex].screenPosition))
				{
					return true;
				}
			}
			return false;
		}

		private void ClearPointers()
		{
			m_touchCount = 0;
			m_doubleClickActive = false;
			for (int pointerIndex = 0; pointerIndex < m_pointers.Count; pointerIndex++)
			{
				Pointer pointer = m_pointers[pointerIndex];
				pointer.touching = false;
				pointer.down = false;
				pointer.up = false;
				pointer.dragging = false;
				pointer.secondaryDown = false;
				pointer.secondaryUp = false;
				pointer.secondaryDragging = false;
				pointer.doubleClick = false;
				pointer.onWidget = false;
				pointer.touchUsed = false;
				pointer.widget = null;
			}
		}

		// Remembers the size the player gave the (resizable) window, so that leaving
		// full screen with F restores it. A size only counts once it has been stable
		// for half a second, and never right after a full-screen switch, which
		// filters out the intermediate sizes reported while macOS animates the window.
		private void TrackWindowedSize()
		{
			bool fullScreen = Screen.fullScreen;
			float unscaledTime = Time.unscaledTime;
			if (fullScreen != m_lastFullScreen)
			{
				m_lastFullScreen = fullScreen;
				m_fullScreenChangeTime = unscaledTime;
			}
			if (!DeviceInfo.IsDesktop || fullScreen || unscaledTime - m_fullScreenChangeTime < 1f)
			{
				m_windowedCandidateWidth = -1;
				return;
			}
			int width = Screen.width;
			int height = Screen.height;
			if (width == m_originalResolutionWidth && height == m_originalResolutionHeight)
			{
				return;
			}
			if (width != m_windowedCandidateWidth || height != m_windowedCandidateHeight)
			{
				m_windowedCandidateWidth = width;
				m_windowedCandidateHeight = height;
				m_windowedCandidateTime = unscaledTime;
				return;
			}
			if (unscaledTime - m_windowedCandidateTime >= 0.5f)
			{
				m_originalResolutionWidth = width;
				m_originalResolutionHeight = height;
			}
		}

		private void HandleDoubleClick()
		{
			if (m_touchCount == 1)
			{
				Pointer pointer = m_pointers[0];
				if (pointer.secondaryDragging)
				{
					m_doubleClickActive = false;
				}
				else if (!m_doubleClickActive)
				{
					if (pointer.up)
					{
						m_doubleClickActive = true;
						m_doubleClickStartTime = Time.time;
						m_doubleClickPosition = pointer.position;
					}
				}
				else if (pointer.up)
				{
					// 100 logical pixels, i.e. 200 physical pixels on a 2x Retina display.
					float doubleClickDistance = DisplayMetrics.Scale(DoubleClickLogicalPixels);
					if (Time.time - m_doubleClickStartTime < DoubleClickSeconds && (pointer.position - m_doubleClickPosition).sqrMagnitude < doubleClickDistance * doubleClickDistance)
					{
						m_doubleClickActive = false;
						pointer.doubleClick = true;
					}
					else
					{
						m_doubleClickActive = true;
						m_doubleClickStartTime = Time.time;
						m_doubleClickPosition = pointer.position;
					}
				}
			}
			else if (m_touchCount > 1)
			{
				m_doubleClickActive = false;
			}
		}

		private void PointerInput(int pointerIndex, bool touching, bool pointerDown, bool pointerUp, bool dragging, Vector3 position, int fingerId, FocusData focus, Pointer pointer)
		{
			Widget widget = RayCast(position);
			pointer.touching = touching;
			pointer.down = pointerDown;
			pointer.up = pointerUp;
			pointer.dragging = dragging;
			pointer.position = position;
			pointer.fingerId = fingerId;
			pointer.onWidget = (widget != null);
			pointer.widget = widget;
			pointer.doubleClick = false;
			if (widget && pointerDown)
			{
				pointer.touchUsed = true;
			}
			else if (pointerUp || !touching)
			{
				pointer.touchUsed = false;
			}
			if (widget != null && focus != null && !focus.primary && !widget.AllowMultitouch())
			{
				widget = null;
			}
			if (pointerDown)
			{
				if (widget)
				{
					focus.target = widget;
					focus.target.SendInput(new InputEvent(InputEvent.EventType.Press, position));
				}
				else
				{
					focus.target = null;
				}
			}
			if (pointerUp)
			{
				if (widget && widget == focus.target)
				{
					widget.SendInput(new InputEvent(InputEvent.EventType.Release, position));
				}
				focus.target = null;
			}
			if (touching)
			{
				if (widget != null && focus.mouseOver != widget && (focus.target == null || focus.target == widget))
				{
					if (focus.mouseOver != null)
					{
						focus.mouseOver.SendInput(new InputEvent(InputEvent.EventType.MouseLeave, position));
					}
					focus.mouseOver = widget;
					widget.SendInput(new InputEvent(InputEvent.EventType.MouseEnter, position));
					if (widget == focus.target && !pointerDown)
					{
						widget.SendInput(new InputEvent(InputEvent.EventType.MouseReturn, position));
					}
				}
				if (focus.mouseOver != null && widget != focus.mouseOver)
				{
					focus.mouseOver.SendInput(new InputEvent(InputEvent.EventType.MouseLeave, position));
					focus.mouseOver = null;
				}
			}
			if (pointerUp)
			{
				if (focus.mouseOver != null)
				{
					focus.mouseOver.SendInput(new InputEvent(InputEvent.EventType.MouseLeave, InputManager.MousePosition));
				}
				focus.mouseOver = null;
				focus.target = null;
				focus.fingerId = -1;
				focus.primary = false;
			}
			if (focus != null && focus.target != null)
			{
				focus.target.SendInput(new InputEvent(InputEvent.EventType.Drag, position));
			}
		}

		private void OnEnable()
		{
			KeyListener.keyPressed += HandleKeyListenerkeyPressed;
			HUDLayer[] layers = FindObjectsByType<HUDLayer>();
		}

		private void OnDisable()
		{
			KeyListener.keyPressed -= HandleKeyListenerkeyPressed;
		}

		public void AddLayer(HUDLayer layer)
		{
			float topLayerZ = GetTopLayerZ();
			Vector3 position = layer.transform.position;
			position.z = topLayerZ;
			layer.transform.position = position;
			m_layerBottomZ = position.z + 1f;
			m_layers.Add(layer);
			UpdateCameraZ();
		}

		public void RemoveLayer(HUDLayer layer)
		{
			m_layers.Remove(layer);
			if (m_layers.Count > 0)
			{
				m_layerBottomZ = m_layers[m_layers.Count - 1].transform.position.z + 1f;
			}
			UpdateCameraZ();
		}

		private float GetTopLayerZ()
		{
			if (m_layers.Count > 0)
			{
				HUDLayer topLayer = m_layers[m_layers.Count - 1];
				return topLayer.transform.position.z - topLayer.GetDepth() - 2f;
			}
			return 0f;
		}

		private void UpdateCameraZ()
		{
			float topLayerZ = GetTopLayerZ();
			Camera camera = FindCamera();
			if (camera)
			{
				Vector3 position = camera.transform.position;
				position.z = topLayerZ;
				camera.transform.position = position;
			}
		}

		private void HandleKeyListenerkeyPressed(KeyCode obj)
		{
			// F (which also covers the macOS habit Ctrl+Cmd+F) and Alt+Enter toggle
			// full screen.
			bool altEnter = obj == KeyCode.Return && Keyboard.current?.altKey.isPressed == true;
			if (DeviceInfo.IsDesktop && (obj == KeyCode.F || altEnter))
			{
				SetFullscreen();
			}
		}

		public void SetFullscreen()
		{
			bool enterFullscreen = !Screen.fullScreen;
			if (enterFullscreen)
			{
				// m_originalResolution* now tracks the windowed size, so full screen
				// always uses the display's native resolution.
				Screen.SetResolution(Screen.currentResolution.width, Screen.currentResolution.height, true);
			}
			else
			{
				Screen.SetResolution(m_originalResolutionWidth, m_originalResolutionHeight, false);
			}
		}

		private void OnApplicationFocus(bool focus)
		{
			if (Application.platform == RuntimePlatform.OSXPlayer && focus && Screen.fullScreen && (Screen.currentResolution.width != Screen.width || Screen.currentResolution.height != Screen.height))
			{
				Screen.SetResolution(Screen.currentResolution.width, Screen.currentResolution.height, true);
			}
		}

		[SerializeField]
		private Texture m_hackTex;

		[SerializeField]
		private AudioSource m_defaultButtonAudio;

		private int guiLayerMask = 1;

		private bool m_enabled = true;

		private List<int> m_touchIds;

		private List<FocusData> m_focusData;

		private List<Pointer> m_pointers;

		private int m_touchCount;

		private List<object> m_pointerGrabList = new List<object>();

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
#if UNITY_EDITOR
			GuiManager.RaycastTraced = null;
#endif
			GuiManager.pointerGrabCount = 0;
			GuiManager.s_sceneLoadCount = 0;
		}

		private static int pointerGrabCount;

		private bool m_doubleClickActive;

		private float m_doubleClickStartTime;

		private Vector3 m_doubleClickPosition;

		private List<HUDLayer> m_layers = new List<HUDLayer>();

		private float m_layerBottomZ;

		private int m_originalResolutionWidth;

		private int m_originalResolutionHeight;

		private bool m_startedInFullScreen;

		private Camera m_hudCamera;

		private int m_hudCameraScene = -1;

		private static int s_sceneLoadCount;

		private int m_windowedCandidateWidth;

		private int m_windowedCandidateHeight;

		private float m_windowedCandidateTime;

		private bool m_lastFullScreen;

		private float m_fullScreenChangeTime = NoFullScreenChangeTime;

		private bool m_pointerCapturedByOverlay;

		public class Pointer
		{
			public bool touching;

			public bool down;

			public bool up;

			public bool dragging;

			public bool secondaryDown;

			public bool secondaryUp;

			public bool secondaryDragging;

			public bool doubleClick;

			public bool onWidget;

			public bool touchUsed;

			public int fingerId;

			public Widget widget;

			public Vector3 position;
		}

		private class FocusData
		{
			public int fingerId = -1;

			public bool primary;

			public Widget target;

			public Widget mouseOver;
		}
	}
}
