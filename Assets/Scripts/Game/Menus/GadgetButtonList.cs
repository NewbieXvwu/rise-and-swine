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
			for (int i = 0; i < m_buttons.Count; i++)
			{
				GadgetButton gadgetButton = m_buttons[i];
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
				for (int j = 0; j < m_visibleButtons.Count; j++)
				{
					if (m_visibleButtons[j].m_partType == BasePart.PartType.Engine)
					{
						return m_visibleButtons[j];
					}
				}
				return m_visibleButtons[0];
			}
			int num = key - KeyCode.Alpha1;
			if (num < 0 || num > 4 || num >= m_visibleButtons.Count)
			{
				return null;
			}
			return m_visibleButtons[num];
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
			int num = 0;
			for (int i = 0; i < m_buttons.Count; i++)
			{
				if (m_buttons[i].Enabled)
				{
					num++;
				}
			}
			float num2 = m_spriteSize.x + m_spacing;
			Vector3 vector = transform.position - 0.5f * ((float)(num - 1) * num2) * Vector3.right;
			float num3 = 1f;
			float num4 = vector.x - transform.position.x;
			float num5 = 10f * screenWidth / screenHeight - 0.5f * num2;
			if (num4 < -num5)
			{
				num2 = m_spriteSize.x + 0.25f * m_spacing;
				num4 = (transform.position - 0.5f * ((float)(num - 1) * num2) * Vector3.right).x - transform.position.x;
				num5 = 10f * screenWidth / screenHeight - 0.5f * num2;
			}
			if (num4 < -num5)
			{
				num3 = -num5 / num4;
				transform.localScale = new Vector3(num3, 1f, 1f);
			}
			else
			{
				transform.localScale = Vector3.one;
			}
			vector = transform.position - num3 * (0.5f * ((float)(num - 1) * num2) * Vector3.right);
			num2 *= num3;
			for (int j = 0; j < m_buttons.Count; j++)
			{
				if (m_buttons[j].Enabled)
				{
					m_buttons[j].transform.position = vector;
					vector += num2 * Vector3.right;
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
