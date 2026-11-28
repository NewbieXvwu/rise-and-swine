using System.Collections.Generic;
using UnityEngine;

public class GadgetButtonList : MonoBehaviour
{
	public List<GadgetButton> Buttons
	{
		get
		{
			return this.m_buttons;
		}
	}

	private void Start()
	{
		if (this.m_buttons.Count > 0)
		{
			this.m_spriteSize = this.m_buttons[0].GetComponent<Sprite>().Size;
		}
	}

	public void Sort(IComparer<GadgetButton> comparer)
	{
		this.m_buttons.Sort(comparer);
		this.PlaceButtons((float)Screen.width, (float)Screen.height);
	}

	private void OnEnable()
	{
		KeyListener.keyPressed += this.HandleKeyPressed;
		KeyListener.keyReleased += this.HandleKeyReleased;
	}

	private void OnDisable()
	{
		KeyListener.keyPressed -= this.HandleKeyPressed;
		KeyListener.keyReleased -= this.HandleKeyReleased;
		this.ReleaseAllHotkeys();
	}

	// Keys 1-5 drive the gadget buttons in the order they appear on screen (left
	// to right) and Space drives the engine (or the first gadget if there is no
	// engine). The key behaves like a finger on the button: press on key down,
	// release on key up, so toggle, press and hold buttons all keep their logic.
	private void HandleKeyPressed(KeyCode key)
	{
		if (Singleton<InputManager>.Instance.UsesTouchInput || this.m_heldHotkeys.ContainsKey(key))
		{
			return;
		}
		GadgetButton gadgetButton = this.ButtonForHotkey(key);
		if (gadgetButton == null)
		{
			return;
		}
		this.m_heldHotkeys[key] = gadgetButton;
		gadgetButton.SendInput(new InputEvent(InputEvent.EventType.Press, this.ScreenPosition(gadgetButton)));
	}

	private void HandleKeyReleased(KeyCode key)
	{
		GadgetButton gadgetButton;
		if (!this.m_heldHotkeys.TryGetValue(key, out gadgetButton))
		{
			return;
		}
		this.m_heldHotkeys.Remove(key);
		this.ReleaseHotkeyButton(gadgetButton);
	}

	private void ReleaseAllHotkeys()
	{
		foreach (GadgetButton gadgetButton in this.m_heldHotkeys.Values)
		{
			this.ReleaseHotkeyButton(gadgetButton);
		}
		this.m_heldHotkeys.Clear();
	}

	private void ReleaseHotkeyButton(GadgetButton button)
	{
		if (button == null)
		{
			return;
		}
		Vector3 position = this.ScreenPosition(button);
		button.SendInput(new InputEvent(InputEvent.EventType.Release, position));
		button.SendInput(new InputEvent(InputEvent.EventType.MouseLeave, position));
	}

	private GadgetButton ButtonForHotkey(KeyCode key)
	{
		this.m_visibleButtons.Clear();
		for (int i = 0; i < this.m_buttons.Count; i++)
		{
			GadgetButton gadgetButton = this.m_buttons[i];
			if (gadgetButton != null && gadgetButton.Enabled && gadgetButton.gameObject.activeInHierarchy)
			{
				this.m_visibleButtons.Add(gadgetButton);
			}
		}
		if (this.m_visibleButtons.Count == 0)
		{
			return null;
		}
		this.m_visibleButtons.Sort((GadgetButton a, GadgetButton b) => a.transform.position.x.CompareTo(b.transform.position.x));
		if (key == KeyCode.Space)
		{
			for (int j = 0; j < this.m_visibleButtons.Count; j++)
			{
				if (this.m_visibleButtons[j].m_partType == BasePart.PartType.Engine)
				{
					return this.m_visibleButtons[j];
				}
			}
			return this.m_visibleButtons[0];
		}
		int num = key - KeyCode.Alpha1;
		if (num < 0 || num > 4 || num >= this.m_visibleButtons.Count)
		{
			return null;
		}
		return this.m_visibleButtons[num];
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
		if (this.m_screenWidth != (float)Screen.width || this.m_screenHeight != (float)Screen.height)
		{
			this.PlaceButtons((float)Screen.width, (float)Screen.height);
			this.m_screenWidth = (float)Screen.width;
			this.m_screenHeight = (float)Screen.height;
		}
	}

	private void PlaceButtons(float screenWidth, float screenHeight)
	{
		int num = 0;
		for (int i = 0; i < this.m_buttons.Count; i++)
		{
			if (this.m_buttons[i].Enabled)
			{
				num++;
			}
		}
		float num2 = this.m_spriteSize.x + this.m_spacing;
		Vector3 vector = base.transform.position - 0.5f * ((float)(num - 1) * num2) * Vector3.right;
		float num3 = 1f;
		float num4 = vector.x - base.transform.position.x;
		float num5 = 10f * screenWidth / screenHeight - 0.5f * num2;
		if (num4 < -num5)
		{
			num2 = this.m_spriteSize.x + 0.25f * this.m_spacing;
			num4 = (base.transform.position - 0.5f * ((float)(num - 1) * num2) * Vector3.right).x - base.transform.position.x;
			num5 = 10f * screenWidth / screenHeight - 0.5f * num2;
		}
		if (num4 < -num5)
		{
			num3 = -num5 / num4;
			base.transform.localScale = new Vector3(num3, 1f, 1f);
		}
		else
		{
			base.transform.localScale = Vector3.one;
		}
		vector = base.transform.position - num3 * (0.5f * ((float)(num - 1) * num2) * Vector3.right);
		num2 *= num3;
		for (int j = 0; j < this.m_buttons.Count; j++)
		{
			if (this.m_buttons[j].Enabled)
			{
				this.m_buttons[j].transform.position = vector;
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
