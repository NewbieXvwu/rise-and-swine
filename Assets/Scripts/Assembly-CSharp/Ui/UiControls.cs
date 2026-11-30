using System;
using UnityEngine;
using UnityEngine.UIElements;

// Colours and sizes for one look (the cartoon settings screen, the dark debug
// menu). Sizes are in UI units (points).
public class UiTheme
{
	public FontDefinition font;

	public Color text = Color.white;

	public Color subtext = new Color(0.8f, 0.8f, 0.8f);

	public Color textOutline = Color.clear;

	public float textOutlineWidth;

	public Color card = new Color(0f, 0f, 0f, 0.2f);

	public float cardRadius = 14f;

	public Color accent = new Color(0.48f, 0.82f, 0.25f);

	public Color accentEdge = new Color(0.29f, 0.6f, 0.13f);

	public Color accentText = Color.white;

	public Color track = new Color(0f, 0f, 0f, 0.3f);

	public Color trackText = new Color(0.85f, 0.9f, 0.95f);

	public Color knob = Color.white;

	public Color danger = new Color(0.9f, 0.22f, 0.24f);

	public Color dangerEdge = new Color(0.62f, 0.1f, 0.12f);

	public float controlHeight = 40f;

	public float titleSize = 17f;

	public float descriptionSize = 13f;

	public float controlTextSize = 15f;

	// 3D lip under raised controls (the cartoon look); 0 for flat.
	public float lip;
}

public static class UiControls
{
	public static Label Title(UiTheme theme, string text, float size, Color color)
	{
		Label label = RuntimeUi.Text(text, size, color);
		if (theme.textOutlineWidth > 0f)
		{
			RuntimeUi.Outline(label, theme.textOutlineWidth, theme.textOutline);
		}
		return label;
	}

	// A raised pill button.
	public static VisualElement Pill(UiTheme theme, string text, Color face, Color edge, Color textColor, Action onTap)
	{
		VisualElement visualElement = RuntimeUi.Tappable(onTap);
		visualElement.style.minHeight = theme.controlHeight;
		visualElement.style.justifyContent = Justify.Center;
		visualElement.style.alignItems = Align.Center;
		visualElement.style.flexDirection = FlexDirection.Row;
		RuntimeUi.Padding(visualElement, 0f, 18f);
		RuntimeUi.Radius(visualElement, theme.controlHeight * 0.5f);
		visualElement.style.backgroundColor = face;
		visualElement.style.borderBottomWidth = theme.lip;
		visualElement.style.borderBottomColor = edge;
		Label label = UiControls.Title(theme, text, theme.controlTextSize, textColor);
		label.name = "text";
		label.style.unityTextAlign = TextAnchor.MiddleCenter;
		label.style.whiteSpace = WhiteSpace.NoWrap;
		visualElement.Add(label);
		UiControls.PressFeedback(visualElement);
		return visualElement;
	}

	public static void SetPillText(VisualElement pill, string text)
	{
		Label label = pill.Q<Label>("text");
		if (label != null)
		{
			label.text = text;
		}
	}

	// Darkens a control while it is held down.
	public static void PressFeedback(VisualElement element)
	{
		element.RegisterCallback<PointerDownEvent>(delegate (PointerDownEvent e)
		{
			element.style.opacity = 0.75f;
		}, TrickleDown.TrickleDown);
		EventCallback<PointerUpEvent> up = delegate (PointerUpEvent e)
		{
			element.style.opacity = 1f;
		};
		element.RegisterCallback<PointerUpEvent>(up, TrickleDown.TrickleDown);
		element.RegisterCallback<PointerLeaveEvent>(delegate (PointerLeaveEvent e)
		{
			element.style.opacity = 1f;
		});
		element.RegisterCallback<PointerCancelEvent>(delegate (PointerCancelEvent e)
		{
			element.style.opacity = 1f;
		});
	}

	// An on/off switch. Set(value) updates it without calling onChange.
	public sealed class Switch : VisualElement
	{
		public Switch(UiTheme theme, bool value, Action<bool> onChange)
		{
			this.m_theme = theme;
			this.m_onChange = onChange;
			float num = theme.controlHeight * 0.8f;
			base.style.width = num * 1.75f;
			base.style.height = num;
			base.style.flexShrink = 0f;
			RuntimeUi.Radius(this, num * 0.5f);
			base.style.justifyContent = Justify.Center;
			this.m_knob = new VisualElement();
			this.m_knob.pickingMode = PickingMode.Ignore;
			float num2 = num - 8f;
			this.m_knob.style.width = num2;
			this.m_knob.style.height = num2;
			RuntimeUi.Radius(this.m_knob, num2 * 0.5f);
			this.m_knob.style.backgroundColor = theme.knob;
			this.m_knob.style.position = Position.Absolute;
			this.m_knob.style.top = 4f - theme.lip * 0.5f;
			base.Add(this.m_knob);
			this.m_travel = num * 1.75f - num2 - 8f;
			this.AddManipulator(new Clickable(delegate ()
			{
				this.Set(!this.m_value);
				if (this.m_onChange != null)
				{
					this.m_onChange(this.m_value);
				}
			}));
			this.Set(value);
		}

		public bool Value
		{
			get
			{
				return this.m_value;
			}
		}

		public void Set(bool value)
		{
			this.m_value = value;
			base.style.backgroundColor = ((!value) ? this.m_theme.track : this.m_theme.accent);
			base.style.borderBottomWidth = this.m_theme.lip;
			base.style.borderBottomColor = ((!value) ? new Color(0f, 0f, 0f, 0.25f) : this.m_theme.accentEdge);
			this.m_knob.style.left = 4f + ((!value) ? 0f : this.m_travel);
		}

		private readonly UiTheme m_theme;

		private readonly Action<bool> m_onChange;

		private readonly VisualElement m_knob;

		private readonly float m_travel;

		private bool m_value;
	}

	// A row of mutually exclusive choices.
	public sealed class Segmented : VisualElement
	{
		public Segmented(UiTheme theme, string[] options, int selected, Action<int> onChange)
		{
			this.m_theme = theme;
			this.m_onChange = onChange;
			base.style.flexDirection = FlexDirection.Row;
			base.style.flexWrap = Wrap.Wrap;
			base.style.backgroundColor = theme.track;
			RuntimeUi.Radius(this, theme.controlHeight * 0.5f + 3f);
			RuntimeUi.Padding(this, 3f, 3f);
			base.style.flexShrink = 1f;
			this.m_items = new VisualElement[options.Length];
			for (int i = 0; i < options.Length; i++)
			{
				int index = i;
				VisualElement visualElement = RuntimeUi.Tappable(delegate ()
				{
					if (index == this.m_selected)
					{
						return;
					}
					this.Set(index);
					if (this.m_onChange != null)
					{
						this.m_onChange(index);
					}
				});
				visualElement.style.minHeight = theme.controlHeight - 6f;
				visualElement.style.minWidth = theme.controlHeight * 1.2f;
				visualElement.style.flexGrow = 1f;
				visualElement.style.justifyContent = Justify.Center;
				visualElement.style.alignItems = Align.Center;
				RuntimeUi.Padding(visualElement, 0f, 12f);
				RuntimeUi.Radius(visualElement, (theme.controlHeight - 6f) * 0.5f);
				Label label = UiControls.Title(theme, options[i], theme.controlTextSize, theme.trackText);
				label.name = "text";
				label.style.whiteSpace = WhiteSpace.NoWrap;
				visualElement.Add(label);
				base.Add(visualElement);
				this.m_items[i] = visualElement;
			}
			this.Set(selected);
		}

		public void Set(int selected)
		{
			this.m_selected = selected;
			for (int i = 0; i < this.m_items.Length; i++)
			{
				bool flag = i == selected;
				VisualElement visualElement = this.m_items[i];
				visualElement.style.backgroundColor = ((!flag) ? Color.clear : this.m_theme.accent);
				visualElement.style.borderBottomWidth = ((!flag) ? 0f : this.m_theme.lip);
				visualElement.style.borderBottomColor = this.m_theme.accentEdge;
				visualElement.Q<Label>("text").style.color = ((!flag) ? this.m_theme.trackText : this.m_theme.accentText);
			}
		}

		private readonly UiTheme m_theme;

		private readonly Action<int> m_onChange;

		private readonly VisualElement[] m_items;

		private int m_selected;
	}

	// A 0..1 slider that follows the finger or the mouse while held.
	public sealed class Slider : VisualElement
	{
		public Slider(UiTheme theme, float value, Func<float, string> format, Action<float> onChange)
		{
			this.m_theme = theme;
			this.m_format = format;
			this.m_onChange = onChange;
			base.style.flexDirection = FlexDirection.Row;
			base.style.alignItems = Align.Center;
			base.style.flexGrow = 1f;
			base.style.minWidth = 180f;
			this.m_hit = new VisualElement();
			this.m_hit.style.flexGrow = 1f;
			this.m_hit.style.height = theme.controlHeight;
			this.m_hit.style.justifyContent = Justify.Center;
			base.Add(this.m_hit);
			VisualElement visualElement = new VisualElement();
			visualElement.pickingMode = PickingMode.Ignore;
			visualElement.style.height = 12f;
			visualElement.style.backgroundColor = theme.track;
			RuntimeUi.Radius(visualElement, 6f);
			visualElement.style.marginLeft = theme.controlHeight * 0.35f;
			visualElement.style.marginRight = theme.controlHeight * 0.35f;
			this.m_hit.Add(visualElement);
			this.m_fill = new VisualElement();
			this.m_fill.pickingMode = PickingMode.Ignore;
			this.m_fill.style.height = 12f;
			this.m_fill.style.backgroundColor = theme.accent;
			RuntimeUi.Radius(this.m_fill, 6f);
			visualElement.Add(this.m_fill);
			this.m_knob = new VisualElement();
			this.m_knob.pickingMode = PickingMode.Ignore;
			float num = theme.controlHeight * 0.7f;
			this.m_knob.style.position = Position.Absolute;
			this.m_knob.style.width = num;
			this.m_knob.style.height = num;
			this.m_knob.style.top = (12f - num) * 0.5f;
			this.m_knob.style.marginLeft = -num * 0.5f;
			RuntimeUi.Radius(this.m_knob, num * 0.5f);
			this.m_knob.style.backgroundColor = theme.knob;
			RuntimeUi.Border(this.m_knob, 3f, theme.accentEdge);
			visualElement.Add(this.m_knob);
			this.m_track = visualElement;
			this.m_value = UiControls.Slider.Clamp01(value);
			this.m_label = UiControls.Title(theme, string.Empty, theme.controlTextSize, theme.text);
			this.m_label.style.width = 52f;
			this.m_label.style.unityTextAlign = TextAnchor.MiddleRight;
			this.m_label.style.whiteSpace = WhiteSpace.NoWrap;
			base.Add(this.m_label);
			this.m_hit.RegisterCallback<PointerDownEvent>(new EventCallback<PointerDownEvent>(this.OnDown));
			this.m_hit.RegisterCallback<PointerMoveEvent>(new EventCallback<PointerMoveEvent>(this.OnMove));
			this.m_hit.RegisterCallback<PointerUpEvent>(new EventCallback<PointerUpEvent>(this.OnUp));
			this.m_hit.RegisterCallback<PointerCaptureOutEvent>(delegate (PointerCaptureOutEvent e)
			{
				this.m_dragging = -1;
			});
			this.m_track.RegisterCallback<GeometryChangedEvent>(delegate (GeometryChangedEvent e)
			{
				this.Refresh();
			});
			this.Refresh();
		}

		public void Set(float value)
		{
			this.m_value = UiControls.Slider.Clamp01(value);
			this.Refresh();
		}

		private static float Clamp01(float value)
		{
			return Mathf.Clamp01(value);
		}

		private void Refresh()
		{
			float num = this.m_value * 100f;
			this.m_fill.style.width = Length.Percent(num);
			this.m_knob.style.left = Length.Percent(num);
			this.m_label.text = ((this.m_format == null) ? string.Format("{0:0}%", num) : this.m_format(this.m_value));
		}

		private void OnDown(PointerDownEvent e)
		{
			this.m_dragging = e.pointerId;
			this.m_hit.CapturePointer(e.pointerId);
			this.Drag(e.position);
			e.StopPropagation();
		}

		private void OnMove(PointerMoveEvent e)
		{
			if (e.pointerId == this.m_dragging)
			{
				this.Drag(e.position);
				e.StopPropagation();
			}
		}

		private void OnUp(PointerUpEvent e)
		{
			if (e.pointerId == this.m_dragging)
			{
				this.m_dragging = -1;
				this.m_hit.ReleasePointer(e.pointerId);
			}
		}

		private void Drag(Vector2 panelPosition)
		{
			Rect worldBound = this.m_track.worldBound;
			if (worldBound.width <= 1f)
			{
				return;
			}
			float num = Mathf.Clamp01((panelPosition.x - worldBound.xMin) / worldBound.width);
			// Snap to whole percent so the label and the stored value agree.
			num = Mathf.Round(num * 100f) / 100f;
			if (Mathf.Abs(num - this.m_value) < 0.0001f)
			{
				return;
			}
			this.m_value = num;
			this.Refresh();
			if (this.m_onChange != null)
			{
				this.m_onChange(num);
			}
		}

		private readonly UiTheme m_theme;

		private readonly Func<float, string> m_format;

		private readonly Action<float> m_onChange;

		private readonly VisualElement m_hit;

		private readonly VisualElement m_track;

		private readonly VisualElement m_fill;

		private readonly VisualElement m_knob;

		private readonly Label m_label;

		private float m_value;

		private int m_dragging = -1;
	}

	// A setting: title and optional description on the left, the control on
	// the right. On narrow screens the control wraps under the text.
	public static VisualElement Row(UiTheme theme, string title, string description, VisualElement control)
	{
		VisualElement visualElement = new VisualElement();
		visualElement.style.flexDirection = FlexDirection.Row;
		visualElement.style.flexWrap = Wrap.Wrap;
		visualElement.style.alignItems = Align.Center;
		visualElement.style.backgroundColor = theme.card;
		RuntimeUi.Radius(visualElement, theme.cardRadius);
		RuntimeUi.Padding(visualElement, 10f, 16f);
		visualElement.style.marginBottom = 8f;
		visualElement.style.flexShrink = 0f;
		visualElement.style.minHeight = theme.controlHeight + 20f;
		VisualElement visualElement2 = RuntimeUi.Box();
		visualElement2.style.flexGrow = 1f;
		visualElement2.style.flexShrink = 1f;
		visualElement2.style.flexBasis = 200f;
		visualElement2.style.marginRight = 12f;
		visualElement2.style.paddingTop = 2f;
		visualElement2.style.paddingBottom = 2f;
		Label label = UiControls.Title(theme, title, theme.titleSize, theme.text);
		label.name = "title";
		visualElement2.Add(label);
		if (!string.IsNullOrEmpty(description))
		{
			Label label2 = RuntimeUi.Text(description, theme.descriptionSize, theme.subtext);
			label2.name = "description";
			label2.style.marginTop = 3f;
			visualElement2.Add(label2);
		}
		visualElement.Add(visualElement2);
		if (control != null)
		{
			control.style.flexShrink = 0f;
			control.style.marginTop = 2f;
			control.style.marginBottom = 2f;
			visualElement.Add(control);
		}
		return visualElement;
	}
}
