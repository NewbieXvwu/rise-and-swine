using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Menus
{
	public class GadgetButtonList : MonoBehaviour
	{
		// The gadget hotkeys are 1..5, and the buttons are placed within ten
		// world units either side of the screen centre; a tight row uses a
		// quarter of the normal spacing.
		private const int MaxHotkeyIndex = 4;
		private const float ScreenHalfWidth = 10f;
		private const float TightSpacingScale = 0.25f;

		public List<GadgetButton> Buttons
		{
			get
			{
				return m_buttons;
			}
		}

		private void Start()
		{
			if (m_buttons.Count > 0)
			{
				m_spriteSize = m_buttons[0].GetComponent<Sprite>().Size;
			}
		}

		public void Sort(IComparer<GadgetButton> comparer)
		{
			m_buttons.Sort(comparer);
			PlaceButtons((float)Screen.width, (float)Screen.height);
		}

		private void OnEnable()
		{
			KeyListener.keyPressed += HandleKeyPressed;
			KeyListener.keyReleased += HandleKeyReleased;
		}

		private void OnDisable()
		{
			KeyListener.keyPressed -= HandleKeyPressed;
			KeyListener.keyReleased -= HandleKeyReleased;
			ReleaseAllHotkeys();
		}

		// Keys 1-5 drive the gadget buttons in the order they appear on screen (left
		// to right) and Space drives the engine (or the first gadget if there is no
		// engine). The key behaves like a finger on the button: press on key down,
		// release on key up, so toggle, press and hold buttons all keep their logic.
		private void HandleKeyPressed(KeyCode key)
		{
			if (Singleton<InputManager>.Instance.UsesTouchInput || m_heldHotkeys.ContainsKey(key))
			{
				return;
			}
			GadgetButton gadgetButton = ButtonForHotkey(key);
			if (gadgetButton == null)
			{
				return;
			}
			m_heldHotkeys[key] = gadgetButton;
			gadgetButton.SendInput(new InputEvent(InputEvent.EventType.Press, ScreenPosition(gadgetButton)));
		}

		private void HandleKeyReleased(KeyCode key)
		{
			GadgetButton gadgetButton;
			if (!m_heldHotkeys.TryGetValue(key, out gadgetButton))
			{
				// A key that holds no gadget button.
				return;
			}
			m_heldHotkeys.Remove(key);
			ReleaseHotkeyButton(gadgetButton);
		}

		private void ReleaseAllHotkeys()
		{
			foreach (GadgetButton gadgetButton in m_heldHotkeys.Values)
			{
				ReleaseHotkeyButton(gadgetButton);
			}
			m_heldHotkeys.Clear();
		}

		private void ReleaseHotkeyButton(GadgetButton button)
		{
			if (button == null)
			{
				return;
			}
			Vector3 position = ScreenPosition(button);
			button.SendInput(new InputEvent(InputEvent.EventType.Release, position));
			button.SendInput(new InputEvent(InputEvent.EventType.MouseLeave, position));
		}

		private GadgetButton ButtonForHotkey(KeyCode key)
		{
			m_visibleButtons.Clear();
			for (int buttonIndex = 0; buttonIndex < m_buttons.Count; buttonIndex++)
			{
				GadgetButton gadgetButton = m_buttons[buttonIndex];
				if (gadgetButton != null && gadgetButton.Enabled && gadgetButton.gameObject.activeInHierarchy)
				{
					m_visibleButtons.Add(gadgetButton);
				}
			}
			if (m_visibleButtons.Count == 0)
			{
				return null;
			}
			m_visibleButtons.Sort((GadgetButton a, GadgetButton b) => a.transform.position.x.CompareTo(b.transform.position.x));
			if (key == KeyCode.Space)
			{
				for (int visibleIndex = 0; visibleIndex < m_visibleButtons.Count; visibleIndex++)
				{
					if (m_visibleButtons[visibleIndex].Id == PartIds.Engine)
					{
						return m_visibleButtons[visibleIndex];
					}
				}
				return m_visibleButtons[0];
			}
			int hotkeyIndex = key - KeyCode.Alpha1;
			if (hotkeyIndex < 0 || hotkeyIndex > MaxHotkeyIndex || hotkeyIndex >= m_visibleButtons.Count)
			{
				return null;
			}
			return m_visibleButtons[hotkeyIndex];
		}

		private Vector3 ScreenPosition(GadgetButton button)
		{
			Camera camera = Singleton<GuiManager>.Instance.FindCamera();
			if (camera == null)
			{
				return Vector3.zero;
			}
			return camera.WorldToScreenPoint(button.transform.position);
		}

		private void Update()
		{
			if (m_screenWidth != (float)Screen.width || m_screenHeight != (float)Screen.height)
			{
				PlaceButtons((float)Screen.width, (float)Screen.height);
				m_screenWidth = (float)Screen.width;
				m_screenHeight = (float)Screen.height;
			}
		}

		private void PlaceButtons(float screenWidth, float screenHeight)
		{
			int enabledCount = 0;
			for (int buttonIndex = 0; buttonIndex < m_buttons.Count; buttonIndex++)
			{
				if (m_buttons[buttonIndex].Enabled)
				{
					enabledCount++;
				}
			}
			float step = m_spriteSize.x + m_spacing;
			Vector3 nextPosition = transform.position - 0.5f * ((float)(enabledCount - 1) * step) * Vector3.right;
			float scale = 1f;
			float leftOffset = nextPosition.x - transform.position.x;
			float availableHalfWidth = ScreenHalfWidth * screenWidth / screenHeight - 0.5f * step;
			if (leftOffset < -availableHalfWidth)
			{
				step = m_spriteSize.x + TightSpacingScale * m_spacing;
				leftOffset = (transform.position - 0.5f * ((float)(enabledCount - 1) * step) * Vector3.right).x - transform.position.x;
				availableHalfWidth = ScreenHalfWidth * screenWidth / screenHeight - 0.5f * step;
			}
			if (leftOffset < -availableHalfWidth)
			{
				scale = -availableHalfWidth / leftOffset;
				transform.localScale = new Vector3(scale, 1f, 1f);
			}
			else
			{
				transform.localScale = Vector3.one;
			}
			nextPosition = transform.position - scale * (0.5f * ((float)(enabledCount - 1) * step) * Vector3.right);
			step *= scale;
			for (int visibleIndex = 0; visibleIndex < m_buttons.Count; visibleIndex++)
			{
				if (m_buttons[visibleIndex].Enabled)
				{
					m_buttons[visibleIndex].transform.position = nextPosition;
					nextPosition += step * Vector3.right;
				}
			}
		}

		[SerializeField]
		private float m_spacing = 1f;

		[SerializeField]
		private List<GadgetButton> m_buttons;

		private Vector2 m_spriteSize;

		private float m_screenWidth;

		private float m_screenHeight;

		private readonly Dictionary<KeyCode, GadgetButton> m_heldHotkeys = new Dictionary<KeyCode, GadgetButton>();

		private readonly List<GadgetButton> m_visibleButtons = new List<GadgetButton>();

		public class NameComparer : IComparer<GameObject>
		{
			public int Compare(GameObject obj1, GameObject obj2)
			{
				return string.Compare(obj1.name, obj2.name);
			}
		}
	}
}
