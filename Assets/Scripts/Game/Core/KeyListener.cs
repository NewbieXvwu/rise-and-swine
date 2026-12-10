using System;
using System.Collections.Generic;
using RiseAndSwine.Menus;
using RiseAndSwine.Replay;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RiseAndSwine.Core
{
	/// <summary>Turns keyboard and scroll input into events. Objects can take the focus in a stack: while any holds it, only the handler of the newest one is called.</summary>
	public class KeyListener : Singleton<KeyListener>
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			keyPressed = null;
			keyReleased = null;
			keyHold = null;
			mouseWheel = null;
			mouseScroll = null;
			focusCount = 0;
		}

		public static event Action<KeyCode> keyPressed;

		public static event Action<KeyCode> keyReleased;

		public static event Action<KeyCode> keyHold;

		public static event Action<float> mouseWheel;

		// Raw two-axis scroll in lines (see TrackpadInput for units and signs). Unlike
		// mouseWheel this also carries horizontal trackpad swipes.
		public static event Action<Vector2> mouseScroll;

		public void GrabFocus(object obj)
		{
			focusCount++;
			m_focusQueue.Add(obj);
		}

		public void ReleaseFocus(object obj)
		{
			focusCount--;
			m_focusQueue.Remove(obj);
		}

		private bool HasFocus(object obj)
		{
			return m_focusQueue[m_focusQueue.Count - 1] == obj;
		}

		private void InvokeDelegates<T>(Action<T> multicastDelegate, T arg)
		{
			Delegate[] invocationList = multicastDelegate.GetInvocationList();
			if (m_focusQueue.Count == 0)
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
					if (HasFocus(delegate2.Target))
					{
						((Action<T>)delegate2)(arg);
						break;
					}
				}
			}
		}

		private void Update()
		{
			if (ReplayFixture.HudInput != null)
			{
				return;
			}
			// No game shortcuts (F, S, Space...) while the settings screen is open or
			// text is being typed into one of the UI Toolkit screens.
			if (!Singleton<GuiManager>.Instance.IsEnabled || DesktopSettingsPanel.IsOpen || RuntimeUi.TextInputActive)
			{
				return;
			}
			var keyboard = Keyboard.current;
			if (keyboard != null && (keyPressed != null || keyReleased != null || keyHold != null))
			{
				for (int i = 0; i < m_hotkeys.Count; i++)
				{
					KeyCode keyCode = m_hotkeys[i];
					Key key = ToInputSystemKey(keyCode);
					if (key == Key.None)
					{
						continue;
					}
					var control = keyboard[key];
					if (control.wasReleasedThisFrame && keyReleased != null)
					{
						InvokeDelegates(keyReleased, keyCode);
					}
					if (control.wasPressedThisFrame && keyPressed != null)
					{
						InvokeDelegates(keyPressed, keyCode);
					}
					if (control.isPressed && keyHold != null)
					{
						InvokeDelegates(keyHold, keyCode);
					}
				}
			}
			if (mouseWheel != null)
			{
				float axisRaw = InputManager.MouseWheelAxis;
				if (axisRaw != 0f)
				{
					InvokeDelegates(mouseWheel, axisRaw);
				}
			}
			if (mouseScroll != null)
			{
				Vector2 scrollDelta = TrackpadInput.ScrollDelta;
				if (scrollDelta != Vector2.zero)
				{
					InvokeDelegates(mouseScroll, scrollDelta);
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
			SetAsPersistant();
		}

		public List<KeyCode> m_hotkeys;

		private List<object> m_focusQueue = new List<object>();

		private static int focusCount;
	}
}
