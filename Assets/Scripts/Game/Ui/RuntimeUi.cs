using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Presentation;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace RiseAndSwine.Ui
{
	// Shared pieces for the screens built with UI Toolkit (settings, debug menu).
	// Everything is created in code: no UXML, USS or theme assets to keep in sync.
	//
	// One UI unit is one logical point (1 px on a 1x screen, 3 px on a 3x phone),
	// so touch targets keep their size across devices. Text uses TextCore font
	// assets whose CJK fallbacks are explicit, because the legacy font system only
	// uses a font's bundled fallbacks at the font's import size (IMGUI labels at
	// any other size fell back to the OS fonts).
	public static class RuntimeUi
	{
		// Screen density of a 1x screen, used when the screen's points are not
		// known: Android's baseline and the original iPhone's.
		private const float AndroidReferenceDpi = 160f;

		private const float IosReferenceDpi = 163f;

		// Scroll offsets closer than this are treated as the same.
		private const float ScrollTolerance = 0.01f;

		// Points per notch of a mouse wheel. Trackpads report lines of 10 points
		// (TrackpadInput.LinesToPixels), so their deltas map one to one.
		private const float WheelNotch = 40f;

		private const float TrackpadLinePoints = 10f;

		// The scroll bar: a clickable strip inset from the list's top and bottom,
		// with a thinner rounded rail and thumb inside it.
		private const float ScrollBarInset = 4f;

		private const float ScrollBarInsets = ScrollBarInset * 2f;

		private const float ScrollBarWidth = 14f;

		private const float ScrollRailRight = 3f;

		private const float ScrollRailWidth = 8f;

		private const float ScrollRailRadius = 4f;

		// The thumb never gets shorter than this, however long the content.
		private const float MinScrollThumbHeight = 32f;

		public static UIDocument CreateDocument(GameObject host, int sortingOrder)
		{
			PanelSettings panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
			panelSettings.hideFlags = RuntimeUi.Unsaved;
			panelSettings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
			panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
			panelSettings.scale = RuntimeUi.PointScale(0f, 0f);
			panelSettings.sortingOrder = sortingOrder;
			panelSettings.clearColor = false;
			UIDocument uiDocument = host.AddComponent<UIDocument>();
			uiDocument.panelSettings = panelSettings;
			RuntimeUi.Fill(uiDocument.rootVisualElement);
			uiDocument.rootVisualElement.pickingMode = PickingMode.Ignore;
			return uiDocument;
		}

		// Pixels per UI unit: the screen's points, shrunk if needed so that a
		// minWidth x minHeight layout still fits the window.
		public static float PointScale(float minWidth, float minHeight)
		{
			float scale;
			if (RuntimeUi.ScaleOverride > 0f)
			{
				scale = RuntimeUi.ScaleOverride;
			}
			else if (DeviceInfo.IsDesktop)
			{
				scale = DisplayMetrics.PixelsPerPoint;
			}
			else
			{
				float dpi = Screen.dpi;
				float referenceDpi = (Application.platform != RuntimePlatform.IPhonePlayer) ? AndroidReferenceDpi : IosReferenceDpi;
				scale = ((dpi <= 0f) ? 2f : Mathf.Round(dpi / referenceDpi * 2f) * 0.5f);
			}
			if (minWidth > 0f)
			{
				scale = Mathf.Min(scale, (float)Screen.width / minWidth);
			}
			if (minHeight > 0f)
			{
				scale = Mathf.Min(scale, (float)Screen.height / minHeight);
			}
			return Mathf.Max(0.5f, scale);
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			RuntimeUi.ScaleOverride = 0f;
			RuntimeUi.s_wheelFrame = -1;
			RuntimeUi.s_textFocus = null;
			RuntimeUi.s_assets.Clear();
			RuntimeUi.s_chains.Clear();
		}

		// Lets tests force a scale (for example 2 or 3 to check a phone layout).
		public static float ScaleOverride;

		// Screen.safeArea in UI units: left, top, right, bottom insets.
		public static Vector4 SafeInsets(float scale)
		{
			Rect safeArea = Screen.safeArea;
			return new Vector4(Mathf.Max(0f, safeArea.xMin), Mathf.Max(0f, (float)Screen.height - safeArea.yMax), Mathf.Max(0f, (float)Screen.width - safeArea.xMax), Mathf.Max(0f, safeArea.yMin)) / scale;
		}

		// The game's font for the locale (Latin in the game's own style) with the
		// bundled CJK fonts behind it.
		public static FontDefinition GameFont(string locale)
		{
			Font font = null;
			if (Singleton<Localizer>.IsInstantiated())
			{
				font = Singleton<Localizer>.Instance.GetFont(locale);
			}
			return RuntimeUi.Definition(font, locale);
		}

		// The locale's bundled CJK font (which has Latin letters too), with the
		// other bundled CJK fonts behind it, for text-heavy tool screens. Unity's
		// built-in font cannot be used: it has no font data for TextCore, and text
		// in it falls back to the OS fonts, which give Japanese forms of shared Han
		// characters on Apple platforms.
		public static FontDefinition PlainFont(string locale)
		{
			return RuntimeUi.Definition(Resources.Load<Font>(RuntimeUi.CjkFontPaths(locale)[0]), locale);
		}

		private static FontDefinition Definition(Font font, string locale)
		{
			if (font == null)
			{
				return default(FontDefinition);
			}
			// A font asset keeps one fallback list, so each font and locale gets its
			// own asset instead of sharing one whose list keeps being rewritten.
			string[] paths = RuntimeUi.CjkFontPaths(locale);
			string key = font.name + "|" + paths[0];
			FontAsset fontAsset;
			if (!RuntimeUi.s_chains.TryGetValue(key, out fontAsset) || fontAsset == null)
			{
				try
				{
					fontAsset = FontAsset.CreateFontAsset(font);
				}
				catch (Exception exception)
				{
					Debug.LogWarning("RuntimeUi: no font asset for " + font.name + ": " + exception.Message);
					return FontDefinition.FromFont(font);
				}
				if (fontAsset == null)
				{
					return FontDefinition.FromFont(font);
				}
				fontAsset.hideFlags = RuntimeUi.Unsaved;
				List<FontAsset> fallbacks = new List<FontAsset>();
				foreach (string path in paths)
				{
					Font fallbackFont = Resources.Load<Font>(path);
					FontAsset fallbackFontAsset = (!(fallbackFont == font)) ? RuntimeUi.Asset(fallbackFont) : null;
					if (fallbackFontAsset != null)
					{
						fallbacks.Add(fallbackFontAsset);
					}
				}
				fontAsset.fallbackFontAssetTable = fallbacks;
				RuntimeUi.s_chains[key] = fontAsset;
			}
			return FontDefinition.FromSDFFont(fontAsset);
		}

		private static FontAsset Asset(Font font)
		{
			if (font == null)
			{
				return null;
			}
			FontAsset fontAsset;
			if (!RuntimeUi.s_assets.TryGetValue(font, out fontAsset) || fontAsset == null)
			{
				try
				{
					fontAsset = FontAsset.CreateFontAsset(font);
				}
				catch (Exception exception)
				{
					Debug.LogWarning("RuntimeUi: no font asset for " + font.name + ": " + exception.Message);
					fontAsset = null;
				}
				if (fontAsset != null)
				{
					fontAsset.hideFlags = RuntimeUi.Unsaved;
				}
				RuntimeUi.s_assets[font] = fontAsset;
			}
			return fontAsset;
		}

		// The locale's own CJK font first, so shared Han characters take its forms.
		private static string[] CjkFontPaths(string locale)
		{
			const string simplifiedChinese = "Localization/Fonts/zcoolkuaile-regular";
			const string traditionalChinese = "Localization/Fonts/lxgwmarkergothic-regular";
			const string japanese = "Localization/Fonts/mochiypoppone-regular";
			if (locale == "zh-TW")
			{
				return new string[] { traditionalChinese, simplifiedChinese, japanese };
			}
			if (locale == "ja-JP")
			{
				return new string[] { japanese, simplifiedChinese, traditionalChinese };
			}
			return new string[] { simplifiedChinese, traditionalChinese, japanese };
		}

		public static string CurrentLocale
		{
			get
			{
				return (!Singleton<Localizer>.IsInstantiated()) ? "en-EN" : Singleton<Localizer>.Instance.CurrentLocale;
			}
		}

		// --- small layout helpers -------------------------------------------------

		// Stretches an element over its whole parent.
		public static void Fill(VisualElement element)
		{
			element.style.position = Position.Absolute;
			element.style.left = 0f;
			element.style.top = 0f;
			element.style.right = 0f;
			element.style.bottom = 0f;
		}

		public static VisualElement Box()
		{
			VisualElement box = new VisualElement();
			box.pickingMode = PickingMode.Ignore;
			return box;
		}

		public static Label Text(string text, float size, Color color)
		{
			Label label = new Label(text);
			label.pickingMode = PickingMode.Ignore;
			label.style.fontSize = size;
			label.style.color = color;
			label.style.whiteSpace = WhiteSpace.Normal;
			label.style.marginLeft = 0f;
			label.style.marginRight = 0f;
			label.style.marginTop = 0f;
			label.style.marginBottom = 0f;
			label.style.paddingLeft = 0f;
			label.style.paddingRight = 0f;
			label.style.paddingTop = 0f;
			label.style.paddingBottom = 0f;
			return label;
		}

		public static void Radius(VisualElement element, float radius)
		{
			element.style.borderTopLeftRadius = radius;
			element.style.borderTopRightRadius = radius;
			element.style.borderBottomLeftRadius = radius;
			element.style.borderBottomRightRadius = radius;
		}

		public static void Border(VisualElement element, float width, Color color)
		{
			element.style.borderLeftWidth = width;
			element.style.borderRightWidth = width;
			element.style.borderTopWidth = width;
			element.style.borderBottomWidth = width;
			element.style.borderLeftColor = color;
			element.style.borderRightColor = color;
			element.style.borderTopColor = color;
			element.style.borderBottomColor = color;
		}

		public static void Padding(VisualElement element, float vertical, float horizontal)
		{
			element.style.paddingTop = vertical;
			element.style.paddingBottom = vertical;
			element.style.paddingLeft = horizontal;
			element.style.paddingRight = horizontal;
		}

		public static void Outline(Label label, float width, Color color)
		{
			label.style.unityTextOutlineWidth = width;
			label.style.unityTextOutlineColor = color;
		}

		// A clickable element. UI Toolkit's own Button has no look without a theme,
		// and every screen here styles its controls itself anyway.
		public static VisualElement Tappable(Action onTap)
		{
			VisualElement element = new VisualElement();
			element.focusable = false;
			element.AddManipulator(new Clickable(onTap));
			return element;
		}

		// A list that scrolls with a finger, the mouse wheel or a trackpad.
		//
		// Touch drags use UI Toolkit's elastic scrolling. Wheel and trackpad input
		// is applied here instead of by the ScrollView: trackpad deltas (including
		// the inertial tail) move the content point for point, a wheel notch moves
		// it 40 points, and the list stops hard at both ends. The ScrollView's own
		// wheel handling moved a fixed step per event and, together with the
		// elastic overscroll, made the list shake at the ends on a trackpad.
		public static ScrollView Scroller()
		{
			ScrollView scrollView = new ScrollView(ScrollViewMode.Vertical);
			scrollView.touchScrollBehavior = ((!DeviceInfo.IsDesktop) ? ScrollView.TouchScrollBehavior.Elastic : ScrollView.TouchScrollBehavior.Clamped);
			// Left on Auto so the scroll range stays up to date (Hidden stops it
			// from updating), but taken out of the layout and made invisible.
			scrollView.verticalScrollerVisibility = ScrollerVisibility.Auto;
			scrollView.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
			scrollView.verticalScroller.style.position = Position.Absolute;
			scrollView.verticalScroller.style.width = 0f;
			scrollView.verticalScroller.style.opacity = 0f;
			scrollView.verticalScroller.pickingMode = PickingMode.Ignore;
			scrollView.style.flexGrow = 1f;
			scrollView.style.flexShrink = 1f;
			scrollView.style.flexBasis = 0f;
			scrollView.style.minHeight = 0f;
			scrollView.style.overflow = Overflow.Hidden;
			// What the default theme would set on the parts of a ScrollView.
			VisualElement viewportParent = scrollView.contentViewport.parent;
			if (viewportParent != null && viewportParent != scrollView)
			{
				viewportParent.style.flexDirection = FlexDirection.Row;
				viewportParent.style.flexGrow = 1f;
				viewportParent.style.flexShrink = 1f;
			}
			scrollView.contentViewport.style.flexGrow = 1f;
			scrollView.contentViewport.style.flexShrink = 1f;
			scrollView.contentViewport.style.overflow = Overflow.Hidden;
			scrollView.contentContainer.style.flexShrink = 0f;
			scrollView.contentContainer.style.flexGrow = 0f;
			// Items keep their height instead of being squeezed to fit.
			scrollView.contentContainer.RegisterCallback<GeometryChangedEvent>(delegate (GeometryChangedEvent e)
			{
				foreach (VisualElement child in scrollView.contentContainer.Children())
				{
					child.style.flexShrink = 0f;
				}
				RuntimeUi.ScrollTo(scrollView, scrollView.scrollOffset.y);
			});
			// Keep the ScrollView's own wheel handling out; Update below scrolls.
			scrollView.RegisterCallback<WheelEvent>(delegate (WheelEvent e)
			{
				e.StopImmediatePropagation();
			}, TrickleDown.TrickleDown);
			scrollView.schedule.Execute(delegate ()
			{
				RuntimeUi.ApplyWheel(scrollView);
			}).Every(0L);
			return scrollView;
		}

		public static float MaxScroll(ScrollView scrollView)
		{
			return Mathf.Max(0f, scrollView.contentContainer.layout.height - scrollView.contentViewport.layout.height);
		}

		// Sets the vertical scroll position, kept inside the content.
		public static void ScrollTo(ScrollView scrollView, float y)
		{
			float offset = Mathf.Clamp(float.IsNaN(y) ? 0f : y, 0f, RuntimeUi.MaxScroll(scrollView));
			if (Mathf.Abs(scrollView.scrollOffset.y - offset) > ScrollTolerance)
			{
				scrollView.scrollOffset = new Vector2(0f, offset);
			}
		}

		private static void ApplyWheel(ScrollView scrollView)
		{
			if (scrollView.panel == null || Time.frameCount == RuntimeUi.s_wheelFrame || !RuntimeUi.IsShown(scrollView))
			{
				return;
			}
			Vector2 rawScrollDelta = TrackpadInput.RawScrollDelta;
			if (rawScrollDelta.y == 0f)
			{
				return;
			}
			Vector3 mousePosition = InputManager.MousePosition;
			Vector2 point = RuntimePanelUtils.ScreenToPanel(scrollView.panel, new Vector2(mousePosition.x, (float)Screen.height - mousePosition.y));
			if (!scrollView.worldBound.Contains(point))
			{
				return;
			}
			// One list per frame: nested or overlapping lists must not both move.
			RuntimeUi.s_wheelFrame = Time.frameCount;
			float delta = (!TrackpadInput.IsPreciseScroll) ? (rawScrollDelta.y * RuntimeUi.WheelNotch) : (rawScrollDelta.y * TrackpadLinePoints);
			// +y means "reveal the content above", i.e. a smaller offset.
			RuntimeUi.ScrollTo(scrollView, scrollView.scrollOffset.y - delta);
			TrackpadInput.ClaimScroll();
		}

		private static bool IsShown(VisualElement element)
		{
			for (VisualElement ancestor = element; ancestor != null; ancestor = ancestor.parent)
			{
				if (ancestor.resolvedStyle.display == DisplayStyle.None)
				{
					return false;
				}
			}
			return element.worldBound.width > 0f && element.worldBound.height > 0f;
		}

		private static int s_wheelFrame = -1;

		// A slim scroll bar on the right edge of a list: shows where the view is,
		// and its thumb can be dragged or the track clicked to jump.
		public static void AddScrollBar(ScrollView scrollView, Color track, Color thumb)
		{
			VisualElement bar = new VisualElement();
			bar.style.position = Position.Absolute;
			bar.style.right = 2f;
			bar.style.top = ScrollBarInset;
			bar.style.bottom = ScrollBarInset;
			bar.style.width = ScrollBarWidth;
			VisualElement rail = new VisualElement();
			rail.pickingMode = PickingMode.Ignore;
			rail.style.position = Position.Absolute;
			rail.style.right = ScrollRailRight;
			rail.style.top = 0f;
			rail.style.bottom = 0f;
			rail.style.width = ScrollRailWidth;
			rail.style.backgroundColor = track;
			RuntimeUi.Radius(rail, ScrollRailRadius);
			bar.Add(rail);
			VisualElement knob = new VisualElement();
			knob.pickingMode = PickingMode.Ignore;
			knob.style.position = Position.Absolute;
			knob.style.right = ScrollRailRight;
			knob.style.width = ScrollRailWidth;
			knob.style.backgroundColor = thumb;
			RuntimeUi.Radius(knob, ScrollRailRadius);
			bar.Add(knob);
			scrollView.hierarchy.Add(bar);
			float knobHeight = 0f;
			float knobTop = 0f;
			Action layout = delegate ()
			{
				// From the list, not the bar: a hidden bar has no height of its own.
				float trackHeight = scrollView.layout.height - ScrollBarInsets;
				float contentHeight = scrollView.contentContainer.layout.height;
				float viewportHeight = scrollView.contentViewport.layout.height;
				float maxScroll = RuntimeUi.MaxScroll(scrollView);
				bool barVisible = maxScroll > 1f && trackHeight > 0f && contentHeight > 0f;
				bar.style.display = ((!barVisible) ? DisplayStyle.None : DisplayStyle.Flex);
				if (!barVisible)
				{
					return;
				}
				knobHeight = Mathf.Max(MinScrollThumbHeight, trackHeight * viewportHeight / contentHeight);
				knobTop = (trackHeight - knobHeight) * Mathf.Clamp01(scrollView.scrollOffset.y / maxScroll);
				knob.style.height = knobHeight;
				knob.style.top = knobTop;
			};
			scrollView.schedule.Execute(layout).Every(0L);
			int dragging = -1;
			float grabOffset = 0f;
			Action<float> dragTo = delegate (float y)
			{
				float thumbTravel = scrollView.layout.height - ScrollBarInsets - knobHeight;
				if (thumbTravel > 0f)
				{
					RuntimeUi.ScrollTo(scrollView, (y - grabOffset) / thumbTravel * RuntimeUi.MaxScroll(scrollView));
					layout();
				}
			};
			bar.RegisterCallback<PointerDownEvent>(delegate (PointerDownEvent e)
			{
				float pointerY = e.localPosition.y;
				// On the thumb: keep the grab point. On the track: centre the thumb
				// under the pointer, then drag from there.
				grabOffset = ((pointerY < knobTop || pointerY > knobTop + knobHeight) ? (knobHeight * 0.5f) : (pointerY - knobTop));
				dragging = e.pointerId;
				bar.CapturePointer(e.pointerId);
				dragTo(pointerY);
				e.StopPropagation();
			});
			bar.RegisterCallback<PointerMoveEvent>(delegate (PointerMoveEvent e)
			{
				if (e.pointerId == dragging)
				{
					dragTo(e.localPosition.y);
					e.StopPropagation();
				}
			});
			bar.RegisterCallback<PointerUpEvent>(delegate (PointerUpEvent e)
			{
				if (e.pointerId == dragging)
				{
					dragging = -1;
					bar.ReleasePointer(e.pointerId);
				}
			});
			bar.RegisterCallback<PointerCaptureOutEvent>(delegate (PointerCaptureOutEvent e)
			{
				dragging = -1;
			});
		}

		public static void SetVisible(VisualElement element, bool visible)
		{
			element.style.display = ((!visible) ? DisplayStyle.None : DisplayStyle.Flex);
		}

		// True while a text field made with TrackTextInput has keyboard focus, so
		// the game's single-key shortcuts stay quiet while the player types.
		public static bool TextInputActive
		{
			get
			{
				return RuntimeUi.s_textFocus != null && RuntimeUi.s_textFocus.panel != null;
			}
		}

		public static void TrackTextInput(TextField field)
		{
			field.RegisterCallback<FocusInEvent>(delegate (FocusInEvent e)
			{
				RuntimeUi.s_textFocus = field;
			});
			field.RegisterCallback<FocusOutEvent>(delegate (FocusOutEvent e)
			{
				if (RuntimeUi.s_textFocus == field)
				{
					RuntimeUi.s_textFocus = null;
				}
			});
		}

		private static TextField s_textFocus;

		// True when the screen position (bottom-left origin) is over a pickable
		// element of the document.
		public static bool Captures(UIDocument document, Vector3 screenPosition)
		{
			if (document == null || document.rootVisualElement == null || document.rootVisualElement.panel == null)
			{
				return false;
			}
			IPanel panel = document.rootVisualElement.panel;
			Vector2 point = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screenPosition.x, (float)Screen.height - screenPosition.y));
			VisualElement picked = panel.Pick(point);
			return picked != null && picked != document.rootVisualElement;
		}

		// Made in code, so never saved, but free to unload. HideFlags.DontSave also
		// has DontUnloadUnusedAsset: in the Editor every Play mode session then left
		// its panel settings and, once a domain reload had emptied the caches below,
		// their font assets loaded until the Editor quit (PlayModeObjectLeakTests).
		private const HideFlags Unsaved = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;

#if UNITY_EDITOR
		// Unloading is not enough for the font assets on Unity 7.0: after the code
		// reload that empties the caches below, something outside them still
		// holds every font asset a Play mode session made, and they stay loaded
		// until the Editor quits. Destroying them when the Editor is back in Edit
		// mode frees them on 6.7 and 7.0 alike; the panels that drew with them are
		// gone by then, and the next Play session makes new ones.
		[UnityEditor.InitializeOnLoadMethod]
		private static void DestroyFontAssetsAfterPlayMode()
		{
			UnityEditor.EditorApplication.playModeStateChanged -= RuntimeUi.OnPlayModeStateChanged;
			UnityEditor.EditorApplication.playModeStateChanged += RuntimeUi.OnPlayModeStateChanged;
		}

		private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange change)
		{
			if (change != UnityEditor.PlayModeStateChange.EnteredEditMode)
			{
				return;
			}
			var made = new HashSet<FontAsset>(RuntimeUi.s_chains.Values);
			made.UnionWith(RuntimeUi.s_assets.Values);
			RuntimeUi.s_chains.Clear();
			RuntimeUi.s_assets.Clear();
			foreach (FontAsset fontAsset in made)
			{
				if (fontAsset != null)
				{
					UnityEngine.Object.DestroyImmediate(fontAsset);
				}
			}
		}
#endif

		private static readonly Dictionary<Font, FontAsset> s_assets = new Dictionary<Font, FontAsset>();

		private static readonly Dictionary<string, FontAsset> s_chains = new Dictionary<string, FontAsset>();
	}
}
