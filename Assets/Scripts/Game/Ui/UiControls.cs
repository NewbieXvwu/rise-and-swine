using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace RiseAndSwine.Ui
{
	// Colours and sizes for one look (the cartoon settings screen, the dark debug
	// menu). Sizes are in UI units (points).
	public class UiTheme
	{
		// The cartoon palette and starting sizes the settings screen has always
		// used. Sizes are in UI points.
		private const float SubtextValue = 0.8f;

		private const float CardAlpha = 0.2f;
		private const float CardRadius = 14f;

		private const float AccentRed = 0.48f;
		private const float AccentGreen = 0.82f;
		private const float AccentBlue = 0.25f;

		private const float AccentEdgeRed = 0.29f;
		private const float AccentEdgeGreen = 0.6f;
		private const float AccentEdgeBlue = 0.13f;

		private const float TrackAlpha = 0.3f;

		private const float TrackTextRed = 0.85f;
		private const float TrackTextGreen = 0.9f;
		private const float TrackTextBlue = 0.95f;

		private const float DangerRed = 0.9f;
		private const float DangerGreen = 0.22f;
		private const float DangerBlue = 0.24f;

		private const float DangerEdgeRed = 0.62f;
		private const float DangerEdgeGreen = 0.1f;
		private const float DangerEdgeBlue = 0.12f;

		private const float DefaultControlHeight = 40f;
		private const float DefaultTitleSize = 17f;
		private const float DefaultDescriptionSize = 13f;
		private const float DefaultControlTextSize = 15f;

		public FontDefinition font;

		public Color text = Color.white;

		public Color subtext = new Color(SubtextValue, SubtextValue, SubtextValue);

		public Color textOutline = Color.clear;

		public float textOutlineWidth;

		public Color card = new Color(0f, 0f, 0f, CardAlpha);

		public float cardRadius = CardRadius;

		public Color accent = new Color(AccentRed, AccentGreen, AccentBlue);

		public Color accentEdge = new Color(AccentEdgeRed, AccentEdgeGreen, AccentEdgeBlue);

		public Color accentText = Color.white;

		public Color track = new Color(0f, 0f, 0f, TrackAlpha);

		public Color trackText = new Color(TrackTextRed, TrackTextGreen, TrackTextBlue);

		public Color knob = Color.white;

		public Color danger = new Color(DangerRed, DangerGreen, DangerBlue);

		public Color dangerEdge = new Color(DangerEdgeRed, DangerEdgeGreen, DangerEdgeBlue);

		public float controlHeight = DefaultControlHeight;

		public float titleSize = DefaultTitleSize;

		public float descriptionSize = DefaultDescriptionSize;

		public float controlTextSize = DefaultControlTextSize;

		// 3D lip under raised controls (the cartoon look); 0 for flat.
		public float lip;
	}

	public static class UiControls
	{
		// The controls' spacing, in UI points. A switch is 1.75 times as wide
		// as it is high and its knob sits 8 points inside it, 4 points from an
		// edge; a slider's track is 12 points high.
		private const float PillHorizontalPadding = 18f;
		private const float PressedOpacity = 0.75f;

		private const float SwitchHeightRatio = 0.8f;
		private const float SwitchWidthRatio = 1.75f;
		private const float KnobInset = 8f;
		private const float KnobOffset = 4f;
		private const float SwitchOffTrackAlpha = 0.25f;

		private const float SegmentedInset = 3f;
		private const float SegmentedItemInset = 6f;
		private const float SegmentedItemPadding = 12f;
		private const float SegmentedMinWidthRatio = 1.2f;

		private const float SliderMinWidth = 180f;
		private const float TrackHeight = 12f;
		private const float TrackMarginRatio = 0.35f;
		private const float KnobSizeRatio = 0.7f;
		private const float KnobBorderWidth = 3f;
		private const float SliderLabelWidth = 52f;

		// The slider stores a whole percent, so a drag rounds to hundredths.
		private const float PercentScale = 100f;
		private const float DragEpsilon = 0.0001f;

		// A settings row pads its content and wraps the control under it on
		// narrow screens.
		private const float RowPaddingVertical = 10f;
		private const float RowPaddingHorizontal = 16f;
		private const float RowMarginBottom = 8f;
		private const float RowMinHeightExtra = 20f;
		private const float TextColumnWidth = 200f;
		private const float TextColumnGap = 12f;
		private const float DescriptionTopMargin = 3f;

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
			RuntimeUi.Padding(pill, 0f, PillHorizontalPadding);
			RuntimeUi.Radius(pill, theme.controlHeight * 0.5f);
			pill.style.backgroundColor = face;
			pill.style.borderBottomWidth = theme.lip;
			pill.style.borderBottomColor = edge;
			Label label = Title(theme, text, theme.controlTextSize, textColor);
			label.name = "text";
			label.style.unityTextAlign = TextAnchor.MiddleCenter;
			label.style.whiteSpace = WhiteSpace.NoWrap;
			pill.Add(label);
			PressFeedback(pill);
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
			element.RegisterCallback<PointerDownEvent>((PointerDownEvent e) =>
			{
				element.style.opacity = PressedOpacity;
			}, TrickleDown.TrickleDown);
			EventCallback<PointerUpEvent> onPointerUp = (PointerUpEvent e) =>
			{
				element.style.opacity = 1f;
			};
			element.RegisterCallback<PointerUpEvent>(onPointerUp, TrickleDown.TrickleDown);
			element.RegisterCallback<PointerLeaveEvent>((PointerLeaveEvent e) =>
			{
				element.style.opacity = 1f;
			});
			element.RegisterCallback<PointerCancelEvent>((PointerCancelEvent e) =>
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
				float switchHeight = theme.controlHeight * SwitchHeightRatio;
				style.width = switchHeight * SwitchWidthRatio;
				style.height = switchHeight;
				style.flexShrink = 0f;
				RuntimeUi.Radius(this, switchHeight * 0.5f);
				style.justifyContent = Justify.Center;
				m_knob = new VisualElement();
				m_knob.pickingMode = PickingMode.Ignore;
				float knobSize = switchHeight - KnobInset;
				m_knob.style.width = knobSize;
				m_knob.style.height = knobSize;
				RuntimeUi.Radius(m_knob, knobSize * 0.5f);
				m_knob.style.backgroundColor = theme.knob;
				m_knob.style.position = Position.Absolute;
				m_knob.style.top = KnobOffset - theme.lip * 0.5f;
				Add(m_knob);
				m_travel = switchHeight * SwitchWidthRatio - knobSize - KnobInset;
				this.AddManipulator(new Clickable(() =>
				{
					Set(!m_value);
					if (m_onChange != null)
					{
						m_onChange(m_value);
					}
				}));
				Set(value);
			}

			public bool Value => m_value;

			public void Set(bool value)
			{
				m_value = value;
				style.backgroundColor = ((!value) ? m_theme.track : m_theme.accent);
				style.borderBottomWidth = m_theme.lip;
				style.borderBottomColor = ((!value) ? new Color(0f, 0f, 0f, SwitchOffTrackAlpha) : m_theme.accentEdge);
				m_knob.style.left = KnobOffset + ((!value) ? 0f : m_travel);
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
				RuntimeUi.Radius(this, theme.controlHeight * 0.5f + SegmentedInset);
				RuntimeUi.Padding(this, SegmentedInset, SegmentedInset);
				style.flexShrink = 1f;
				m_items = new VisualElement[options.Length];
				for (int i = 0; i < options.Length; i++)
				{
					int index = i;
					VisualElement item = RuntimeUi.Tappable(() =>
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
					item.style.minHeight = theme.controlHeight - SegmentedItemInset;
					item.style.minWidth = theme.controlHeight * SegmentedMinWidthRatio;
					item.style.flexGrow = 1f;
					item.style.justifyContent = Justify.Center;
					item.style.alignItems = Align.Center;
					RuntimeUi.Padding(item, 0f, SegmentedItemPadding);
					RuntimeUi.Radius(item, (theme.controlHeight - SegmentedItemInset) * 0.5f);
					Label label = Title(theme, options[i], theme.controlTextSize, theme.trackText);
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
				style.minWidth = SliderMinWidth;
				m_hit = new VisualElement();
				m_hit.style.flexGrow = 1f;
				m_hit.style.height = theme.controlHeight;
				m_hit.style.justifyContent = Justify.Center;
				Add(m_hit);
				VisualElement track = new VisualElement();
				track.pickingMode = PickingMode.Ignore;
				track.style.height = TrackHeight;
				track.style.backgroundColor = theme.track;
				RuntimeUi.Radius(track, TrackHeight * 0.5f);
				track.style.marginLeft = theme.controlHeight * TrackMarginRatio;
				track.style.marginRight = theme.controlHeight * TrackMarginRatio;
				m_hit.Add(track);
				m_fill = new VisualElement();
				m_fill.pickingMode = PickingMode.Ignore;
				m_fill.style.height = TrackHeight;
				m_fill.style.backgroundColor = theme.accent;
				RuntimeUi.Radius(m_fill, TrackHeight * 0.5f);
				track.Add(m_fill);
				m_knob = new VisualElement();
				m_knob.pickingMode = PickingMode.Ignore;
				float knobSize = theme.controlHeight * KnobSizeRatio;
				m_knob.style.position = Position.Absolute;
				m_knob.style.width = knobSize;
				m_knob.style.height = knobSize;
				m_knob.style.top = (TrackHeight - knobSize) * 0.5f;
				m_knob.style.marginLeft = -knobSize * 0.5f;
				RuntimeUi.Radius(m_knob, knobSize * 0.5f);
				m_knob.style.backgroundColor = theme.knob;
				RuntimeUi.Border(m_knob, KnobBorderWidth, theme.accentEdge);
				track.Add(m_knob);
				m_track = track;
				m_value = Clamp01(value);
				m_label = Title(theme, string.Empty, theme.controlTextSize, theme.text);
				m_label.style.width = SliderLabelWidth;
				m_label.style.unityTextAlign = TextAnchor.MiddleRight;
				m_label.style.whiteSpace = WhiteSpace.NoWrap;
				Add(m_label);
				m_hit.RegisterCallback<PointerDownEvent>(new EventCallback<PointerDownEvent>(OnDown));
				m_hit.RegisterCallback<PointerMoveEvent>(new EventCallback<PointerMoveEvent>(OnMove));
				m_hit.RegisterCallback<PointerUpEvent>(new EventCallback<PointerUpEvent>(OnUp));
				m_hit.RegisterCallback<PointerCaptureOutEvent>((PointerCaptureOutEvent e) =>
				{
					m_dragging = -1;
				});
				m_track.RegisterCallback<GeometryChangedEvent>((GeometryChangedEvent e) =>
				{
					Refresh();
				});
				Refresh();
			}

			public void Set(float value)
			{
				m_value = Clamp01(value);
				Refresh();
			}

			private static float Clamp01(float value)
			{
				return Mathf.Clamp01(value);
			}

			private void Refresh()
			{
				float percent = m_value * PercentScale;
				m_fill.style.width = Length.Percent(percent);
				m_knob.style.left = Length.Percent(percent);
				m_label.text = ((m_format == null) ? $"{percent:0}%" : m_format(m_value));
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
				newValue = Mathf.Round(newValue * PercentScale) / PercentScale;
				if (Mathf.Abs(newValue - m_value) < DragEpsilon)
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
			RuntimeUi.Padding(row, RowPaddingVertical, RowPaddingHorizontal);
			row.style.marginBottom = RowMarginBottom;
			row.style.flexShrink = 0f;
			row.style.minHeight = theme.controlHeight + RowMinHeightExtra;
			VisualElement textColumn = RuntimeUi.Box();
			textColumn.style.flexGrow = 1f;
			textColumn.style.flexShrink = 1f;
			textColumn.style.flexBasis = TextColumnWidth;
			textColumn.style.marginRight = TextColumnGap;
			textColumn.style.paddingTop = 2f;
			textColumn.style.paddingBottom = 2f;
			Label titleLabel = Title(theme, title, theme.titleSize, theme.text);
			titleLabel.name = "title";
			textColumn.Add(titleLabel);
			if (!string.IsNullOrEmpty(description))
			{
				Label descriptionLabel = RuntimeUi.Text(description, theme.descriptionSize, theme.subtext);
				descriptionLabel.name = "description";
				descriptionLabel.style.marginTop = DescriptionTopMargin;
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
