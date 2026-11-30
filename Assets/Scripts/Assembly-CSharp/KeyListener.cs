using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class KeyListener : Singleton<KeyListener>
{
	public static event Action<KeyCode> keyPressed;

	public static event Action<KeyCode> keyReleased;

	public static event Action<KeyCode> keyHold;

	public static event Action<float> mouseWheel;

	// Raw two-axis scroll in lines (see TrackpadInput for units and signs). Unlike
	// mouseWheel this also carries horizontal trackpad swipes.
	public static event Action<Vector2> mouseScroll;

	public void GrabFocus(object obj)
	{
		KeyListener.focusCount++;
		this.m_focusQueue.Add(obj);
	}

	public void ReleaseFocus(object obj)
	{
		KeyListener.focusCount--;
		this.m_focusQueue.Remove(obj);
	}

	private bool HasFocus(object obj)
	{
		return this.m_focusQueue[this.m_focusQueue.Count - 1] == obj;
	}

	private void InvokeDelegates<T>(Action<T> multicastDelegate, T arg)
	{
		Delegate[] invocationList = multicastDelegate.GetInvocationList();
		if (this.m_focusQueue.Count == 0)
		{
			foreach (Delegate @delegate in invocationList)
			{
				((Action<T>)@delegate)(arg);
			}
		}
		else
		{
			foreach (Delegate delegate2 in invocationList)
			{
				if (this.HasFocus(delegate2.Target))
				{
					((Action<T>)delegate2)(arg);
					break;
				}
			}
		}
	}

	private void Update()
	{
		// No game shortcuts (F, S, Space...) while the settings screen is open or
		// text is being typed into one of the UI Toolkit screens.
		if (!Singleton<GuiManager>.Instance.IsEnabled || DesktopSettingsPanel.IsOpen || RuntimeUi.TextInputActive)
		{
			return;
		}
		var keyboard = Keyboard.current;
		if (keyboard != null && (KeyListener.keyPressed != null || KeyListener.keyReleased != null || KeyListener.keyHold != null))
		{
			for (int i = 0; i < this.m_hotkeys.Count; i++)
			{
				KeyCode keyCode = this.m_hotkeys[i];
				Key key = ToInputSystemKey(keyCode);
				if (key == Key.None)
				{
					continue;
				}
				var control = keyboard[key];
				if (control.wasReleasedThisFrame && KeyListener.keyReleased != null)
				{
					this.InvokeDelegates(KeyListener.keyReleased, keyCode);
				}
				if (control.wasPressedThisFrame && KeyListener.keyPressed != null)
				{
					this.InvokeDelegates(KeyListener.keyPressed, keyCode);
				}
				if (control.isPressed && KeyListener.keyHold != null)
				{
					this.InvokeDelegates(KeyListener.keyHold, keyCode);
				}
			}
		}
		if (KeyListener.mouseWheel != null)
		{
			float axisRaw = InputManager.MouseWheelAxis;
			if (axisRaw != 0f)
			{
				this.InvokeDelegates(KeyListener.mouseWheel, axisRaw);
			}
		}
		if (KeyListener.mouseScroll != null)
		{
			Vector2 scrollDelta = TrackpadInput.ScrollDelta;
			if (scrollDelta != Vector2.zero)
			{
				this.InvokeDelegates(KeyListener.mouseScroll, scrollDelta);
			}
		}
	}

	// The prefab stores KeyCode values and game listeners consume them in prefab order.
	private static Key ToInputSystemKey(KeyCode keyCode) => keyCode switch
	{
		KeyCode.S => Key.S,
		KeyCode.Escape => Key.Escape,
		KeyCode.Menu => Key.ContextMenu,
		KeyCode.F => Key.F,
		KeyCode.RightArrow => Key.RightArrow,
		KeyCode.LeftArrow => Key.LeftArrow,
		KeyCode.KeypadPlus => Key.NumpadPlus,
		KeyCode.KeypadMinus => Key.NumpadMinus,
		KeyCode.Return => Key.Enter,
		KeyCode.Alpha1 => Key.Digit1,
		KeyCode.Alpha2 => Key.Digit2,
		KeyCode.Alpha3 => Key.Digit3,
		KeyCode.Alpha4 => Key.Digit4,
		KeyCode.Alpha5 => Key.Digit5,
		KeyCode.D => Key.D,
		KeyCode.Space => Key.Space,
		KeyCode.Equals => Key.Equals,
		KeyCode.Minus => Key.Minus,
		KeyCode.R => Key.R,
		KeyCode.Q => Key.Q,
		KeyCode.E => Key.E,
		_ => Key.None
	};

	private void Awake()
	{
		base.SetAsPersistant();
	}

	public List<KeyCode> m_hotkeys;

	private List<object> m_focusQueue = new List<object>();

	private static int focusCount;
}
