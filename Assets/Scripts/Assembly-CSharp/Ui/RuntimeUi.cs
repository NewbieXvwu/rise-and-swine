using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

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
	public static UIDocument CreateDocument(GameObject host, int sortingOrder)
	{
		PanelSettings panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
		panelSettings.hideFlags = HideFlags.DontSave;
		panelSettings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
		panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
		panelSettings.scale = RuntimeUi.PointScale(0f, 0f);
		panelSettings.sortingOrder = sortingOrder;
		panelSettings.clearColor = false;
		UIDocument uidocument = host.AddComponent<UIDocument>();
		uidocument.panelSettings = panelSettings;
		RuntimeUi.Fill(uidocument.rootVisualElement);
		uidocument.rootVisualElement.pickingMode = PickingMode.Ignore;
		return uidocument;
	}

	// Pixels per UI unit: the screen's points, shrunk if needed so that a
	// minWidth x minHeight layout still fits the window.
	public static float PointScale(float minWidth, float minHeight)
	{
		float num;
		if (RuntimeUi.ScaleOverride > 0f)
		{
			num = RuntimeUi.ScaleOverride;
		}
		else if (DeviceInfo.IsDesktop)
		{
			num = DisplayMetrics.PixelsPerPoint;
		}
		else
		{
			float dpi = Screen.dpi;
			float num2 = (Application.platform != RuntimePlatform.IPhonePlayer) ? 160f : 163f;
			num = ((dpi <= 0f) ? 2f : Mathf.Round(dpi / num2 * 2f) * 0.5f);
		}
		if (minWidth > 0f)
		{
			num = Mathf.Min(num, (float)Screen.width / minWidth);
		}
		if (minHeight > 0f)
		{
			num = Mathf.Min(num, (float)Screen.height / minHeight);
		}
		return Mathf.Max(0.5f, num);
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
			catch (Exception ex)
			{
				Debug.LogWarning("RuntimeUi: no font asset for " + font.name + ": " + ex.Message);
				return FontDefinition.FromFont(font);
			}
			if (fontAsset == null)
			{
				return FontDefinition.FromFont(font);
			}
			fontAsset.hideFlags = HideFlags.DontSave;
			List<FontAsset> list = new List<FontAsset>();
			foreach (string path in paths)
			{
				Font font2 = Resources.Load<Font>(path);
				FontAsset fontAsset2 = (!(font2 == font)) ? RuntimeUi.Asset(font2) : null;
				if (fontAsset2 != null)
				{
					list.Add(fontAsset2);
				}
			}
			fontAsset.fallbackFontAssetTable = list;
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
			catch (Exception ex)
			{
				Debug.LogWarning("RuntimeUi: no font asset for " + font.name + ": " + ex.Message);
				fontAsset = null;
			}
			if (fontAsset != null)
			{
				fontAsset.hideFlags = HideFlags.DontSave;
			}
			RuntimeUi.s_assets[font] = fontAsset;
		}
		return fontAsset;
	}

	// The locale's own CJK font first, so shared Han characters take its forms.
	private static string[] CjkFontPaths(string locale)
	{
		const string sc = "Localization/Fonts/zcoolkuaile-regular";
		const string tc = "Localization/Fonts/lxgwmarkergothic-regular";
		const string ja = "Localization/Fonts/mochiypoppone-regular";
		if (locale == "zh-TW")
		{
			return new string[] { tc, sc, ja };
		}
		if (locale == "ja-JP")
		{
			return new string[] { ja, sc, tc };
		}
		return new string[] { sc, tc, ja };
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
		VisualElement visualElement = new VisualElement();
		visualElement.pickingMode = PickingMode.Ignore;
		return visualElement;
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
		VisualElement visualElement = new VisualElement();
		visualElement.focusable = false;
		visualElement.AddManipulator(new Clickable(onTap));
		return visualElement;
	}

	// A list that scrolls with a finger, the mouse wheel or a trackpad. The
	// scroll bar is not shown: without a theme it has no look.
	public static ScrollView Scroller()
	{
		ScrollView scrollView = new ScrollView(ScrollViewMode.Vertical);
		scrollView.touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic;
		// Left on Auto so the scroll range stays up to date (Hidden stops it
		// from updating, which leaves the wheel stuck at the top), but taken out
		// of the layout and made invisible.
		scrollView.verticalScrollerVisibility = ScrollerVisibility.Auto;
		scrollView.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
		scrollView.verticalScroller.style.position = Position.Absolute;
		scrollView.verticalScroller.style.width = 0f;
		scrollView.verticalScroller.style.opacity = 0f;
		scrollView.verticalScroller.pickingMode = PickingMode.Ignore;
		scrollView.mouseWheelScrollSize = 60f;
		scrollView.style.flexGrow = 1f;
		scrollView.style.flexShrink = 1f;
		scrollView.style.flexBasis = 0f;
		scrollView.style.minHeight = 0f;
		scrollView.style.overflow = Overflow.Hidden;
		// What the default theme would set on the parts of a ScrollView.
		VisualElement visualElement = scrollView.contentViewport.parent;
		if (visualElement != null && visualElement != scrollView)
		{
			visualElement.style.flexDirection = FlexDirection.Row;
			visualElement.style.flexGrow = 1f;
			visualElement.style.flexShrink = 1f;
		}
		scrollView.contentViewport.style.flexGrow = 1f;
		scrollView.contentViewport.style.flexShrink = 1f;
		scrollView.contentViewport.style.overflow = Overflow.Hidden;
		scrollView.contentContainer.style.flexShrink = 0f;
		scrollView.contentContainer.style.flexGrow = 0f;
		// Items keep their height instead of being squeezed to fit.
		scrollView.contentContainer.RegisterCallback<GeometryChangedEvent>(delegate(GeometryChangedEvent e)
		{
			foreach (VisualElement visualElement2 in scrollView.contentContainer.Children())
			{
				visualElement2.style.flexShrink = 0f;
			}
		});
		return scrollView;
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
		field.RegisterCallback<FocusInEvent>(delegate(FocusInEvent e)
		{
			RuntimeUi.s_textFocus = field;
		});
		field.RegisterCallback<FocusOutEvent>(delegate(FocusOutEvent e)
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
		VisualElement visualElement = panel.Pick(point);
		return visualElement != null && visualElement != document.rootVisualElement;
	}

	private static readonly Dictionary<Font, FontAsset> s_assets = new Dictionary<Font, FontAsset>();

	private static readonly Dictionary<string, FontAsset> s_chains = new Dictionary<string, FontAsset>();
}
