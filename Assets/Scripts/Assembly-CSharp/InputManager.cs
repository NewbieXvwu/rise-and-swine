using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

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
		this.UsesTouchInput = runtimePlatform == RuntimePlatform.IPhonePlayer || runtimePlatform == RuntimePlatform.Android; // * This is just a default value
		base.SetAsPersistant();
	}

	private void Update()
	{
		bool usesTouch = this.UsesTouchInput;

		if (!usesTouch && Touch.activeTouches.Count != 0)
		{
			this.UsesTouchInput = true;
		}
		else if (usesTouch && InputManager.CheckMouse())
		{
			this.UsesTouchInput = false;		
		}
	}

	private static bool CheckMouse()
	{
		var mouse = Mouse.current;
		return mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame);
	}
#endif
}
