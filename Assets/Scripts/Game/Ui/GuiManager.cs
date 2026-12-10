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
	public partial class GuiManager : Singleton<GuiManager>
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

		private void OnEnable()
		{
			KeyListener.keyPressed += HandleKeyListenerkeyPressed;
			HUDLayer[] layers = FindObjectsByType<HUDLayer>();
		}

		private void OnDisable()
		{
			KeyListener.keyPressed -= HandleKeyListenerkeyPressed;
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
