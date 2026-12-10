using RiseAndSwine.Replay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace RiseAndSwine.Core
{
	/// <summary>Reads the mouse and touch through the Input System and decides whether the game is using touch input.</summary>
	public class InputManager : Singleton<InputManager>
	{
		public bool UsesTouchInput { get; set; } // * This value may change at any time

		// Game code uses bottom-left screen pixels, including when the panel converts to UI coordinates.
		public static Vector3 MousePosition => Mouse.current?.position.ReadValue() ?? Vector2.zero;

		public static Vector2 MouseScroll => Mouse.current?.scroll.ReadValue() ?? Vector2.zero;

		public static float MouseWheelAxis => MouseScroll.y * TrackpadInput.LineToWheelAxis;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void EnableTouchInput()
		{
			if (!EnhancedTouchSupport.enabled)
			{
				EnhancedTouchSupport.Enable();
			}
		}

#if !UNITY_WEBGL
		private void Awake()
		{
			RuntimePlatform runtimePlatform = Application.platform;
			UsesTouchInput = runtimePlatform == RuntimePlatform.IPhonePlayer || runtimePlatform == RuntimePlatform.Android; // * This is just a default value
			SetAsPersistant();
		}

		private void Update()
		{
			if (ReplayFixture.HudInput != null)
			{
				return;
			}
			bool usesTouch = UsesTouchInput;

			if (!usesTouch && Touch.activeTouches.Count != 0)
			{
				UsesTouchInput = true;
			}
			else if (usesTouch && InputManager.CheckMouse())
			{
				UsesTouchInput = false;
			}
		}

		private static bool CheckMouse()
		{
			var mouse = Mouse.current;
			return mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame);
		}
#endif
	}
}
