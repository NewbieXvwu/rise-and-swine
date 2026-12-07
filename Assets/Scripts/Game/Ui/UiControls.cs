using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace RiseAndSwine.Ui
{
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
			VisualElement pill = RuntimeUi.Tappable(onTap);
			pill.style.minHeight = theme.controlHeight;
			pill.style.justifyContent = Justify.Center;
			pill.style.alignItems = Align.Center;
			pill.style.flexDirection = FlexDirection.Row;
			RuntimeUi.Padding(pill, 0f, 18f);
			RuntimeUi.Radius(pill, theme.controlHeight * 0.5f);
			pill.style.backgroundColor = face;
			pill.style.borderBottomWidth = theme.lip;
			pill.style.borderBottomColor = edge;
			Label label = UiControls.Title(theme, text, theme.controlTextSize, textColor);
			label.name = "text";
			label.style.unityTextAlign = TextAnchor.MiddleCenter;
			label.style.whiteSpace = WhiteSpace.NoWrap;
			pill.Add(label);
			UiControls.PressFeedback(pill);
			return pill;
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
			EventCallback<PointerUpEvent> onPointerUp = delegate (PointerUpEvent e)
			{
				element.style.opacity = 1f;
			};
			element.RegisterCallback<PointerUpEvent>(onPointerUp, TrickleDown.TrickleDown);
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
				m_theme = theme;
				m_onChange = onChange;
				float switchHeight = theme.controlHeight * 0.8f;
				style.width = switchHeight * 1.75f;
				style.height = switchHeight;
				style.flexShrink = 0f;
				RuntimeUi.Radius(this, switchHeight * 0.5f);
				style.justifyContent = Justify.Center;
				m_knob = new VisualElement();
				m_knob.pickingMode = PickingMode.Ignore;
				float knobSize = switchHeight - 8f;
				m_knob.style.width = knobSize;
				m_knob.style.height = knobSize;
				RuntimeUi.Radius(m_knob, knobSize * 0.5f);
				m_knob.style.backgroundColor = theme.knob;
				m_knob.style.position = Position.Absolute;
				m_knob.style.top = 4f - theme.lip * 0.5f;
				Add(m_knob);
				m_travel = switchHeight * 1.75f - knobSize - 8f;
				this.AddManipulator(new Clickable(delegate ()
				{
					Set(!m_value);
					if (m_onChange != null)
					{
						m_onChange(m_value);
					}
				}));
				Set(value);
			}

			public bool Value
			{
				get
				{
					return m_value;
				}
			}

			public void Set(bool value)
			{
				m_value = value;
				style.backgroundColor = ((!value) ? m_theme.track : m_theme.accent);
				style.borderBottomWidth = m_theme.lip;
				style.borderBottomColor = ((!value) ? new Color(0f, 0f, 0f, 0.25f) : m_theme.accentEdge);
				m_knob.style.left = 4f + ((!value) ? 0f : m_travel);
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
				m_theme = theme;
				m_onChange = onChange;
				style.flexDirection = FlexDirection.Row;
				style.flexWrap = Wrap.Wrap;
				style.backgroundColor = theme.track;
				RuntimeUi.Radius(this, theme.controlHeight * 0.5f + 3f);
				RuntimeUi.Padding(this, 3f, 3f);
				style.flexShrink = 1f;
				m_items = new VisualElement[options.Length];
				for (int i = 0; i < options.Length; i++)
				{
					int index = i;
					VisualElement item = RuntimeUi.Tappable(delegate ()
					{
						if (index == m_selected)
						{
							return;
						}
						Set(index);
						if (m_onChange != null)
						{
							m_onChange(index);
						}
					});
					item.style.minHeight = theme.controlHeight - 6f;
					item.style.minWidth = theme.controlHeight * 1.2f;
					item.style.flexGrow = 1f;
					item.style.justifyContent = Justify.Center;
					item.style.alignItems = Align.Center;
					RuntimeUi.Padding(item, 0f, 12f);
					RuntimeUi.Radius(item, (theme.controlHeight - 6f) * 0.5f);
					Label label = UiControls.Title(theme, options[i], theme.controlTextSize, theme.trackText);
					label.name = "text";
					label.style.whiteSpace = WhiteSpace.NoWrap;
					item.Add(label);
					Add(item);
					m_items[i] = item;
				}
				Set(selected);
			}

			public void Set(int selected)
			{
				m_selected = selected;
				for (int i = 0; i < m_items.Length; i++)
				{
					bool isSelected = i == selected;
					VisualElement item = m_items[i];
					item.style.backgroundColor = ((!isSelected) ? Color.clear : m_theme.accent);
					item.style.borderBottomWidth = ((!isSelected) ? 0f : m_theme.lip);
					item.style.borderBottomColor = m_theme.accentEdge;
					item.Q<Label>("text").style.color = ((!isSelected) ? m_theme.trackText : m_theme.accentText);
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
				m_theme = theme;
				m_format = format;
				m_onChange = onChange;
				style.flexDirection = FlexDirection.Row;
				style.alignItems = Align.Center;
				style.flexGrow = 1f;
				style.minWidth = 180f;
				m_hit = new VisualElement();
				m_hit.style.flexGrow = 1f;
				m_hit.style.height = theme.controlHeight;
				m_hit.style.justifyContent = Justify.Center;
				Add(m_hit);
				VisualElement track = new VisualElement();
				track.pickingMode = PickingMode.Ignore;
				track.style.height = 12f;
				track.style.backgroundColor = theme.track;
				RuntimeUi.Radius(track, 6f);
				track.style.marginLeft = theme.controlHeight * 0.35f;
				track.style.marginRight = theme.controlHeight * 0.35f;
				m_hit.Add(track);
				m_fill = new VisualElement();
				m_fill.pickingMode = PickingMode.Ignore;
				m_fill.style.height = 12f;
				m_fill.style.backgroundColor = theme.accent;
				RuntimeUi.Radius(m_fill, 6f);
				track.Add(m_fill);
				m_knob = new VisualElement();
				m_knob.pickingMode = PickingMode.Ignore;
				float knobSize = theme.controlHeight * 0.7f;
				m_knob.style.position = Position.Absolute;
				m_knob.style.width = knobSize;
				m_knob.style.height = knobSize;
				m_knob.style.top = (12f - knobSize) * 0.5f;
				m_knob.style.marginLeft = -knobSize * 0.5f;
				RuntimeUi.Radius(m_knob, knobSize * 0.5f);
				m_knob.style.backgroundColor = theme.knob;
				RuntimeUi.Border(m_knob, 3f, theme.accentEdge);
				track.Add(m_knob);
				m_track = track;
				m_value = UiControls.Slider.Clamp01(value);
				m_label = UiControls.Title(theme, string.Empty, theme.controlTextSize, theme.text);
				m_label.style.width = 52f;
				m_label.style.unityTextAlign = TextAnchor.MiddleRight;
				m_label.style.whiteSpace = WhiteSpace.NoWrap;
				Add(m_label);
				m_hit.RegisterCallback<PointerDownEvent>(new EventCallback<PointerDownEvent>(OnDown));
				m_hit.RegisterCallback<PointerMoveEvent>(new EventCallback<PointerMoveEvent>(OnMove));
				m_hit.RegisterCallback<PointerUpEvent>(new EventCallback<PointerUpEvent>(OnUp));
				m_hit.RegisterCallback<PointerCaptureOutEvent>(delegate (PointerCaptureOutEvent e)
				{
					m_dragging = -1;
				});
				m_track.RegisterCallback<GeometryChangedEvent>(delegate (GeometryChangedEvent e)
				{
					Refresh();
				});
				Refresh();
			}

			public void Set(float value)
			{
				m_value = UiControls.Slider.Clamp01(value);
				Refresh();
			}

			private static float Clamp01(float value)
			{
				return Mathf.Clamp01(value);
			}

			private void Refresh()
			{
				float percent = m_value * 100f;
				m_fill.style.width = Length.Percent(percent);
				m_knob.style.left = Length.Percent(percent);
				m_label.text = ((m_format == null) ? string.Format("{0:0}%", percent) : m_format(m_value));
			}

			private void OnDown(PointerDownEvent e)
			{
				m_dragging = e.pointerId;
				m_hit.CapturePointer(e.pointerId);
				Drag(e.position);
				e.StopPropagation();
			}

			private void OnMove(PointerMoveEvent e)
			{
				if (e.pointerId == m_dragging)
				{
					Drag(e.position);
					e.StopPropagation();
				}
			}

			private void OnUp(PointerUpEvent e)
			{
				if (e.pointerId == m_dragging)
				{
					m_dragging = -1;
					m_hit.ReleasePointer(e.pointerId);
				}
			}

			private void Drag(Vector2 panelPosition)
			{
				Rect worldBound = m_track.worldBound;
				if (worldBound.width <= 1f)
				{
					return;
				}
				float newValue = Mathf.Clamp01((panelPosition.x - worldBound.xMin) / worldBound.width);
				// Snap to whole percent so the label and the stored value agree.
				newValue = Mathf.Round(newValue * 100f) / 100f;
				if (Mathf.Abs(newValue - m_value) < 0.0001f)
				{
					return;
				}
				m_value = newValue;
				Refresh();
				if (m_onChange != null)
				{
					m_onChange(newValue);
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
			VisualElement row = new VisualElement();
			row.style.flexDirection = FlexDirection.Row;
			row.style.flexWrap = Wrap.Wrap;
			row.style.alignItems = Align.Center;
			row.style.backgroundColor = theme.card;
			RuntimeUi.Radius(row, theme.cardRadius);
			RuntimeUi.Padding(row, 10f, 16f);
			row.style.marginBottom = 8f;
			row.style.flexShrink = 0f;
			row.style.minHeight = theme.controlHeight + 20f;
			VisualElement textColumn = RuntimeUi.Box();
			textColumn.style.flexGrow = 1f;
			textColumn.style.flexShrink = 1f;
			textColumn.style.flexBasis = 200f;
			textColumn.style.marginRight = 12f;
			textColumn.style.paddingTop = 2f;
			textColumn.style.paddingBottom = 2f;
			Label titleLabel = UiControls.Title(theme, title, theme.titleSize, theme.text);
			titleLabel.name = "title";
			textColumn.Add(titleLabel);
			if (!string.IsNullOrEmpty(description))
			{
				Label descriptionLabel = RuntimeUi.Text(description, theme.descriptionSize, theme.subtext);
				descriptionLabel.name = "description";
				descriptionLabel.style.marginTop = 3f;
				textColumn.Add(descriptionLabel);
			}
			row.Add(textColumn);
			if (control != null)
			{
				control.style.flexShrink = 0f;
				control.style.marginTop = 2f;
				control.style.marginBottom = 2f;
				row.Add(control);
			}
			return row;
		}
	}
}
