using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

// Settings screen for the options in GraphicsOptions (graphics, frame rate,
// audio, language, cursor) plus the desktop controls. Built with UI Toolkit in
// code, in the look of the game's own popups; it needs no prefab or atlas.
//
// Open it with Cmd+, (macOS) / Ctrl+, or F10, or with the button shown at the
// bottom of the screen while the game's own Settings popup is open (the way in
// on touch devices). While it is open the game receives no pointer, keyboard
// or scroll input (see GuiManager, KeyListener and TrackpadInput).
public class DesktopSettingsPanel : MonoBehaviour
{
	public static bool IsOpen { get; private set; }

	// True when the given screen position (bottom-left origin) is over the panel
	// or over its entry button, so the game should ignore that pointer.
	public static bool CapturesPointer(Vector3 screenPosition)
	{
		if (DesktopSettingsPanel.IsOpen)
		{
			return true;
		}
		return DesktopSettingsPanel.s_entryVisible && DesktopSettingsPanel.s_instance != null && RuntimeUi.Captures(DesktopSettingsPanel.s_instance.m_document, screenPosition);
	}

	public static void Open()
	{
		DesktopSettingsPanel.IsOpen = true;
		TrackpadInput.Suppressed = true;
		if (DesktopSettingsPanel.s_instance != null)
		{
			DesktopSettingsPanel.s_instance.m_dirty = true;
		}
	}

	public static void Close()
	{
		DesktopSettingsPanel.IsOpen = false;
		TrackpadInput.Suppressed = false;
	}

	private void Awake()
	{
		DesktopSettingsPanel.s_instance = this;
		this.m_document = RuntimeUi.CreateDocument(base.gameObject, 900);
	}

	private void OnDestroy()
	{
		if (DesktopSettingsPanel.s_instance == this)
		{
			DesktopSettingsPanel.s_instance = null;
		}
	}

	private void Update()
	{
		var keyboard = Keyboard.current;
		bool modifierHeld = keyboard != null && (keyboard.leftCommandKey.isPressed || keyboard.rightCommandKey.isPressed || keyboard.ctrlKey.isPressed);
		if ((modifierHeld && keyboard.commaKey.wasPressedThisFrame) || keyboard?.f10Key.wasPressedThisFrame == true)
		{
			if (DesktopSettingsPanel.IsOpen)
			{
				DesktopSettingsPanel.Close();
			}
			else
			{
				DesktopSettingsPanel.Open();
			}
		}
		else if (DesktopSettingsPanel.IsOpen && keyboard?.escapeKey.wasPressedThisFrame == true)
		{
			DesktopSettingsPanel.Close();
		}
		DesktopSettingsPanel.s_entryVisible = !DesktopSettingsPanel.IsOpen && SettingsPopup.AnyOpen;
		this.Sync();
	}

	private void OnDisable()
	{
		DesktopSettingsPanel.Close();
		DesktopSettingsPanel.s_entryVisible = false;
		this.Sync();
	}

	// Builds or rebuilds the screen when what it shows changed, and keeps the
	// scale and safe-area insets current (windows resize, phones rotate).
	private void Sync()
	{
		if (this.m_document == null || this.m_document.rootVisualElement == null)
		{
			return;
		}
		bool flag = DesktopSettingsPanel.IsOpen || DesktopSettingsPanel.s_entryVisible;
		string currentLocale = RuntimeUi.CurrentLocale;
		if (currentLocale != this.m_locale)
		{
			this.m_dirty = true;
		}
		if (flag && (this.m_dirty || this.m_root == null))
		{
			this.Build(currentLocale);
		}
		if (this.m_root == null)
		{
			return;
		}
		float num = RuntimeUi.PointScale(360f, 300f);
		if (this.m_document.panelSettings.scale != num)
		{
			this.m_document.panelSettings.scale = num;
		}
		Vector4 vector = RuntimeUi.SafeInsets(num);
		this.m_root.style.paddingLeft = vector.x;
		this.m_root.style.paddingTop = vector.y;
		this.m_root.style.paddingRight = vector.z;
		this.m_root.style.paddingBottom = vector.w;
		RuntimeUi.SetVisible(this.m_root, flag);
		RuntimeUi.SetVisible(this.m_backdrop, DesktopSettingsPanel.IsOpen);
		RuntimeUi.SetVisible(this.m_frame, DesktopSettingsPanel.IsOpen);
		RuntimeUi.SetVisible(this.m_entry, DesktopSettingsPanel.s_entryVisible);
	}

	// --- look ------------------------------------------------------------------

	private static readonly Color Blue = new Color32(30, 143, 227, byte.MaxValue);

	private static readonly Color BlueDark = new Color32(10, 79, 143, byte.MaxValue);

	private static readonly Color BlueLight = new Color32(108, 203, byte.MaxValue, byte.MaxValue);

	private static readonly Color Ink = new Color32(8, 52, 96, byte.MaxValue);

	private static readonly Color Yellow = new Color32(byte.MaxValue, 222, 77, byte.MaxValue);

	private static readonly Color ButtonYellow = new Color32(byte.MaxValue, 201, 60, byte.MaxValue);

	private static readonly Color ButtonYellowEdge = new Color32(214, 154, 18, byte.MaxValue);

	private static readonly Color Brown = new Color32(74, 44, 8, byte.MaxValue);

	private UiTheme Theme(string locale)
	{
		return new UiTheme
		{
			font = RuntimeUi.GameFont(locale),
			text = Color.white,
			subtext = new Color32(206, 233, byte.MaxValue, byte.MaxValue),
			textOutline = DesktopSettingsPanel.Ink,
			textOutlineWidth = 0.18f,
			card = new Color32(8, 70, 140, 110),
			cardRadius = 18f,
			accent = new Color32(123, 209, 63, byte.MaxValue),
			accentEdge = new Color32(70, 150, 30, byte.MaxValue),
			accentText = Color.white,
			track = new Color32(9, 74, 138, byte.MaxValue),
			trackText = new Color32(206, 233, byte.MaxValue, byte.MaxValue),
			knob = Color.white,
			controlHeight = 44f,
			titleSize = 20f,
			descriptionSize = 14f,
			controlTextSize = 16f,
			lip = 4f
		};
	}

	// --- building ----------------------------------------------------------------

	private void Build(string locale)
	{
		this.m_dirty = false;
		this.m_locale = locale;
		this.m_lang = DesktopSettingsPanel.LanguageIndex(locale);
		UiTheme uitheme = this.Theme(locale);
		this.m_theme = uitheme;
		VisualElement rootVisualElement = this.m_document.rootVisualElement;
		rootVisualElement.Clear();
		rootVisualElement.pickingMode = PickingMode.Ignore;
		RuntimeUi.Fill(rootVisualElement);
		this.m_root = RuntimeUi.Box();
		RuntimeUi.Fill(this.m_root);
		this.m_root.style.unityFontDefinition = uitheme.font;
		this.m_root.style.alignItems = Align.Center;
		this.m_root.style.justifyContent = Justify.Center;
		rootVisualElement.Add(this.m_root);
		this.m_backdrop = RuntimeUi.Tappable(new Action(DesktopSettingsPanel.Close));
		this.m_backdrop.style.position = Position.Absolute;
		this.m_backdrop.style.left = -200f;
		this.m_backdrop.style.top = -200f;
		this.m_backdrop.style.right = -200f;
		this.m_backdrop.style.bottom = -200f;
		this.m_backdrop.style.backgroundColor = new Color(0f, 0.04f, 0.1f, 0.6f);
		this.m_root.Add(this.m_backdrop);
		this.m_frame = this.BuildPanel(uitheme);
		this.m_root.Add(this.m_frame);
		this.m_entry = this.BuildEntry(uitheme);
		this.m_root.Add(this.m_entry);
	}

	private VisualElement BuildPanel(UiTheme theme)
	{
		// Dark outer rim, light inner rim, blue face: the game's popup frame.
		VisualElement visualElement = new VisualElement();
		visualElement.style.width = Length.Percent(100f);
		visualElement.style.maxWidth = 680f;
		visualElement.style.flexGrow = 1f;
		visualElement.style.maxHeight = 640f;
		visualElement.style.marginLeft = 10f;
		visualElement.style.marginRight = 10f;
		visualElement.style.marginTop = 10f;
		visualElement.style.marginBottom = 10f;
		visualElement.style.backgroundColor = DesktopSettingsPanel.BlueDark;
		RuntimeUi.Radius(visualElement, 30f);
		RuntimeUi.Padding(visualElement, 3f, 3f);
		VisualElement visualElement2 = new VisualElement();
		visualElement2.style.flexGrow = 1f;
		visualElement2.style.backgroundColor = DesktopSettingsPanel.Blue;
		RuntimeUi.Radius(visualElement2, 27f);
		RuntimeUi.Border(visualElement2, 5f, DesktopSettingsPanel.BlueLight);
		RuntimeUi.Padding(visualElement2, 12f, 14f);
		visualElement2.style.overflow = Overflow.Hidden;
		visualElement.Add(visualElement2);
		VisualElement visualElement3 = RuntimeUi.Box();
		visualElement3.style.flexDirection = FlexDirection.Row;
		visualElement3.style.alignItems = Align.Center;
		visualElement3.style.marginBottom = 10f;
		visualElement3.style.paddingLeft = 6f;
		Label label = UiControls.Title(theme, this.T("title"), 26f, Color.white);
		label.style.flexGrow = 1f;
		label.style.flexShrink = 1f;
		RuntimeUi.Outline(label, 0.22f, DesktopSettingsPanel.Ink);
		visualElement3.Add(label);
		visualElement3.Add(DesktopSettingsPanel.CloseButton());
		visualElement2.Add(visualElement3);
		ScrollView scrollView = RuntimeUi.Scroller();
		scrollView.contentContainer.style.paddingBottom = 4f;
		this.AddGraphics(scrollView, theme);
		this.AddSmoothness(scrollView, theme);
		this.AddAudio(scrollView, theme);
		this.AddGeneral(scrollView, theme);
		this.AddControls(scrollView, theme);
		this.AddDeveloper(scrollView, theme);
		// Reset sits at the end of the list; closing is the red button (or a
		// tap outside), as on the game's own popups.
		VisualElement visualElement4 = UiControls.Pill(theme, this.T("reset"), DesktopSettingsPanel.ButtonYellow, DesktopSettingsPanel.ButtonYellowEdge, DesktopSettingsPanel.Brown, delegate ()
		{
			GraphicsOptions.ResetToDefaults();
			if (Singleton<Localizer>.IsInstantiated())
			{
				Singleton<Localizer>.Instance.SetLocaleOverride(string.Empty);
			}
			this.m_dirty = true;
		});
		visualElement4.Q<Label>("text").style.unityTextOutlineWidth = 0f;
		visualElement4.style.alignSelf = Align.Center;
		visualElement4.style.marginTop = 16f;
		visualElement4.style.marginBottom = 8f;
		scrollView.Add(visualElement4);
		visualElement2.Add(scrollView);
		return visualElement;
	}

	// Red round button with a white cross, as on the game's popups.
	private static VisualElement CloseButton()
	{
		VisualElement visualElement = RuntimeUi.Tappable(new Action(DesktopSettingsPanel.Close));
		visualElement.style.width = 44f;
		visualElement.style.height = 44f;
		visualElement.style.flexShrink = 0f;
		RuntimeUi.Radius(visualElement, 22f);
		visualElement.style.backgroundColor = (Color)new Color32(232, 52, 58, byte.MaxValue);
		RuntimeUi.Border(visualElement, 3f, Color.white);
		visualElement.style.alignItems = Align.Center;
		visualElement.style.justifyContent = Justify.Center;
		for (int i = 0; i < 2; i++)
		{
			VisualElement visualElement2 = new VisualElement();
			visualElement2.pickingMode = PickingMode.Ignore;
			visualElement2.style.position = Position.Absolute;
			visualElement2.style.width = 22f;
			visualElement2.style.height = 5f;
			RuntimeUi.Radius(visualElement2, 2.5f);
			visualElement2.style.backgroundColor = Color.white;
			visualElement2.style.rotate = new Rotate((i != 0) ? -45f : 45f);
			visualElement.Add(visualElement2);
		}
		UiControls.PressFeedback(visualElement);
		return visualElement;
	}

	private VisualElement BuildEntry(UiTheme theme)
	{
		VisualElement visualElement = UiControls.Pill(theme, this.T("title"), theme.accent, theme.accentEdge, Color.white, new Action(DesktopSettingsPanel.Open));
		visualElement.style.position = Position.Absolute;
		visualElement.style.bottom = 12f;
		visualElement.style.alignSelf = Align.Center;
		RuntimeUi.Border(visualElement, 3f, Color.white);
		visualElement.style.borderBottomWidth = 3f + theme.lip;
		visualElement.style.borderBottomColor = theme.accentEdge;
		return visualElement;
	}

	private void Section(VisualElement parent, UiTheme theme, string key)
	{
		Label label = UiControls.Title(theme, this.T(key), 21f, DesktopSettingsPanel.Yellow);
		RuntimeUi.Outline(label, 0.22f, DesktopSettingsPanel.Ink);
		label.style.marginTop = 12f;
		label.style.marginBottom = 6f;
		label.style.flexShrink = 0f;
		label.style.marginLeft = 6f;
		parent.Add(label);
	}

	private VisualElement Row(UiTheme theme, string key, VisualElement control)
	{
		return UiControls.Row(theme, this.T(key), this.T(key + "_d", false), control);
	}

	private static int Index(int[] values, int value)
	{
		for (int i = 0; i < values.Length; i++)
		{
			if (values[i] == value)
			{
				return i;
			}
		}
		return 0;
	}

	private void AddGraphics(VisualElement parent, UiTheme theme)
	{
		this.Section(parent, theme, "graphics");
		parent.Add(this.Row(theme, "msaa", new UiControls.Segmented(theme, new string[] { this.T("off"), "2x", "4x", "8x" }, DesktopSettingsPanel.Index(GraphicsOptions.MsaaChoices, GraphicsOptions.Msaa), delegate (int i)
		{
			GraphicsOptions.Msaa = GraphicsOptions.MsaaChoices[i];
		})));
		// The slider shows strength (right = sharper); RCAS itself takes stops.
		VisualElement strength = this.Row(theme, "strength", new UiControls.Slider(theme, 1f - GraphicsOptions.RcasStops / GraphicsOptions.MaxRcasStops, null, delegate (float v)
		{
			GraphicsOptions.RcasStops = (1f - v) * GraphicsOptions.MaxRcasStops;
		}));
		parent.Add(this.Row(theme, "rcas", new UiControls.Switch(theme, GraphicsOptions.Rcas, delegate (bool on)
		{
			GraphicsOptions.Rcas = on;
			RuntimeUi.SetVisible(strength, on);
		})));
		strength.style.marginLeft = 24f;
		RuntimeUi.SetVisible(strength, GraphicsOptions.Rcas);
		parent.Add(strength);
		parent.Add(this.Row(theme, "bicubic", new UiControls.Switch(theme, GraphicsOptions.Bicubic, delegate (bool on)
		{
			GraphicsOptions.Bicubic = on;
		})));
		parent.Add(this.Row(theme, "sharptext", new UiControls.Switch(theme, GraphicsOptions.SharpText, delegate (bool on)
		{
			GraphicsOptions.SharpText = on;
		})));
		if (DeviceInfo.IsDesktop)
		{
			parent.Add(this.Row(theme, "showfps", new UiControls.Switch(theme, GraphicsOptions.ShowFps, delegate (bool on)
			{
				GraphicsOptions.ShowFps = on;
			})));
		}
	}

	private void AddSmoothness(VisualElement parent, UiTheme theme)
	{
		this.Section(parent, theme, "smooth");
		parent.Add(this.Row(theme, "interp", new UiControls.Switch(theme, GraphicsOptions.PhysicsInterpolation, delegate (bool on)
		{
			GraphicsOptions.PhysicsInterpolation = on;
		})));
		if (DeviceInfo.IsDesktop)
		{
			parent.Add(this.Row(theme, "vsync", new UiControls.Switch(theme, GraphicsOptions.VSync, delegate (bool on)
			{
				GraphicsOptions.VSync = on;
			})));
		}
		parent.Add(this.Row(theme, "fps", new UiControls.Segmented(theme, new string[] { this.T("display"), "30", "60", "120" }, DesktopSettingsPanel.Index(GraphicsOptions.FrameRateCapChoices, GraphicsOptions.FrameRateCap), delegate (int i)
		{
			GraphicsOptions.FrameRateCap = GraphicsOptions.FrameRateCapChoices[i];
		})));
	}

	private void AddAudio(VisualElement parent, UiTheme theme)
	{
		this.Section(parent, theme, "audio");
		parent.Add(this.Row(theme, "music", new UiControls.Slider(theme, GraphicsOptions.MusicVolume, null, delegate (float v)
		{
			GraphicsOptions.MusicVolume = v;
		})));
		parent.Add(this.Row(theme, "sfx", new UiControls.Slider(theme, GraphicsOptions.SfxVolume, null, delegate (float v)
		{
			GraphicsOptions.SfxVolume = v;
		})));
	}

	private void AddGeneral(VisualElement parent, UiTheme theme)
	{
		this.Section(parent, theme, "general");
		if (Singleton<Localizer>.IsInstantiated())
		{
			Localizer localizer = Singleton<Localizer>.Instance;
			string[] locales = localizer.SelectableLocales;
			string[] array = new string[locales.Length + 1];
			array[0] = this.T("system");
			int selected = 0;
			for (int i = 0; i < locales.Length; i++)
			{
				array[i + 1] = DesktopSettingsPanel.LocaleName(locales[i]);
				if (locales[i] == Localizer.LocaleOverride)
				{
					selected = i + 1;
				}
			}
			UiControls.Segmented segmented = new UiControls.Segmented(theme, array, selected, delegate (int i)
			{
				// Rebuilt in the new language on the next frame.
				localizer.SetLocaleOverride((i != 0) ? locales[i - 1] : string.Empty);
			});
			foreach (VisualElement visualElement in segmented.Children())
			{
				visualElement.style.flexBasis = Length.Percent(30f);
			}
			// Each Chinese and Japanese entry is written in that language's own
			// font, whatever the current language is.
			for (int j = 0; j < locales.Length; j++)
			{
				if (locales[j] == "zh-CN" || locales[j] == "zh-TW" || locales[j] == "ja-JP")
				{
					segmented[j + 1].Q<Label>("text").style.unityFontDefinition = RuntimeUi.PlainFont(locales[j]);
				}
			}
			VisualElement visualElement2 = this.Row(theme, "language", segmented);
			segmented.style.flexBasis = Length.Percent(100f);
			segmented.style.flexShrink = 1f;
			segmented.style.marginTop = 8f;
			visualElement2.Add(segmented);
			parent.Add(visualElement2);
		}
		if (DeviceInfo.IsDesktop)
		{
			parent.Add(this.Row(theme, "cursor", new UiControls.Switch(theme, GraphicsOptions.CartoonCursor, delegate (bool on)
			{
				GraphicsOptions.CartoonCursor = on;
			})));
		}
	}

	// Keyboard and trackpad shortcuts; touch devices have none to show.
	private void AddControls(VisualElement parent, UiTheme theme)
	{
		if (!DeviceInfo.IsDesktop)
		{
			return;
		}
		this.Section(parent, theme, "controls");
		bool flag = Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor;
		string mod = (!flag) ? "Ctrl" : "Cmd";
		string alt = (!flag) ? "Alt" : "Option";
		VisualElement visualElement = RuntimeUi.Box();
		visualElement.style.backgroundColor = theme.card;
		RuntimeUi.Radius(visualElement, theme.cardRadius);
		RuntimeUi.Padding(visualElement, 8f, 16f);
		foreach (string[] array in DesktopSettingsPanel.Shortcuts)
		{
			string text = this.Pick(array, 0).Replace("{mod}", mod).Replace("{alt}", alt);
			if (array.Length > 8)
			{
				text = ((!flag) ? array[9] : array[8]);
			}
			VisualElement visualElement2 = RuntimeUi.Box();
			visualElement2.style.flexDirection = FlexDirection.Row;
			visualElement2.style.flexWrap = Wrap.Wrap;
			visualElement2.style.paddingTop = 5f;
			visualElement2.style.paddingBottom = 5f;
			visualElement2.style.flexShrink = 0f;
			Label label = UiControls.Title(theme, text, 15f, DesktopSettingsPanel.Yellow);
			label.style.flexBasis = 210f;
			label.style.flexGrow = 0f;
			label.style.flexShrink = 0f;
			label.style.marginRight = 12f;
			visualElement2.Add(label);
			Label label2 = RuntimeUi.Text(this.Pick(array, 4), 15f, Color.white);
			label2.style.flexGrow = 1f;
			label2.style.flexBasis = 160f;
			visualElement2.Add(label2);
			visualElement.Add(visualElement2);
		}
		parent.Add(visualElement);
	}

	// The way into the debug menu, in builds that have it.
	private void AddDeveloper(VisualElement parent, UiTheme theme)
	{
		if (!Singleton<BuildCustomizationLoader>.IsInstantiated() || (!Singleton<BuildCustomizationLoader>.Instance.CheatsEnabled && !Singleton<BuildCustomizationLoader>.Instance.LessCheats))
		{
			return;
		}
		this.Section(parent, theme, "developer");
		parent.Add(this.Row(theme, "debug", UiControls.Pill(theme, this.T("open"), theme.track, new Color(0f, 0f, 0f, 0.25f), Color.white, delegate ()
		{
			DesktopSettingsPanel.Close();
			Singleton<GameManager>.Instance.LoadCheatsPanel();
		})));
	}

	// keys (en, zh-CN, zh-TW, ja), action (en, zh-CN, zh-TW, ja)[, keys on
	// macOS, keys elsewhere]. Other languages use the English text.
	private static readonly string[][] Shortcuts = new string[][]
	{
		new string[] { "Two-finger swipe", "双指滑动", "雙指滑動", "2本指スワイプ", "Turn pages, scroll lists, pan the map", "翻页、滚动列表、平移地图", "翻頁、捲動列表、平移地圖", "ページ送り、リストのスクロール、マップ移動" },
		new string[] { "Pinch, = / -, {mod} + two-finger scroll", "双指捏合、= / -、{mod} + 双指上下", "雙指捏合、= / -、{mod} + 雙指上下", "ピンチ、= / -、{mod} + 2本指スクロール", "Zoom", "缩放", "縮放", "ズーム" },
		new string[] { "{alt} or Ctrl + click / drag", "{alt} 或 Ctrl + 点击 / 拖动", "{alt} 或 Ctrl + 點擊 / 拖曳", "{alt} か Ctrl + クリック / ドラッグ", "Delete parts", "删除零件", "刪除零件", "パーツを削除" },
		new string[] { "Q / E", "Q / E", "Q / E", "Q / E", "Flip the part under the pointer", "翻转鼠标下的零件", "翻轉滑鼠下的零件", "ポインタ下のパーツを反転" },
		new string[] { "Space", "空格", "空白鍵", "スペース", "Launch (building) / engine (flying)", "试飞（建造时）/ 引擎（飞行时）", "試飛（建造時）/ 引擎（飛行時）", "発進（組み立て中）/ エンジン（飛行中）" },
		new string[] { "1 - 5", "1 - 5", "1 - 5", "1 - 5", "Gadgets", "机关", "機關", "ギミック" },
		new string[] { "R", "R", "R", "R", "Restart the flight", "重新飞行", "重新飛行", "飛行をやり直す" },
		new string[] { string.Empty, string.Empty, string.Empty, string.Empty, "Full screen", "全屏", "全螢幕", "フルスクリーン", "F, Ctrl + Cmd + F", "F, Alt + Enter" },
		new string[] { "S", "S", "S", "S", "Mute", "静音", "靜音", "ミュート" },
		new string[] { "{mod} + , / F10", "{mod} + , / F10", "{mod} + , / F10", "{mod} + , / F10", "Open this screen", "打开本页", "開啟本頁", "この画面を開く" }
	};

	private string Pick(string[] row, int offset)
	{
		int num = (this.m_lang >= 1 && this.m_lang <= 3) ? this.m_lang : 0;
		return row[offset + num];
	}

	// --- text ----------------------------------------------------------------------

	// en, zh-CN, zh-TW, ja-JP, fr-FR, de-DE, it-IT, es-ES
	private static int LanguageIndex(string locale)
	{
		switch (locale)
		{
			case "zh-CN":
				return 1;
			case "zh-TW":
				return 2;
			case "ja-JP":
				return 3;
			case "fr-FR":
				return 4;
			case "de-DE":
				return 5;
			case "it-IT":
				return 6;
			case "es-ES":
				return 7;
		}
		return 0;
	}

	private string T(string key)
	{
		return this.T(key, true);
	}

	private string T(string key, bool required)
	{
		string[] array;
		if (!DesktopSettingsPanel.Strings.TryGetValue(key, out array))
		{
			return (!required) ? null : key;
		}
		return array[this.m_lang];
	}

	private static readonly Dictionary<string, string[]> Strings = new Dictionary<string, string[]>
	{
		{ "title", new string[] { "Graphics, audio & controls", "画面、音频与操控", "畫面、音訊與操控", "グラフィック・サウンド・操作", "Graphismes, son et commandes", "Grafik, Audio & Steuerung", "Grafica, audio e comandi", "Gráficos, audio y controles" } },
		{ "graphics", new string[] { "Graphics", "画面", "畫面", "グラフィック", "Graphismes", "Grafik", "Grafica", "Gráficos" } },
		{ "msaa", new string[] { "Anti-aliasing (MSAA)", "抗锯齿 (MSAA)", "反鋸齒 (MSAA)", "アンチエイリアス (MSAA)", "Anticrénelage (MSAA)", "Kantenglättung (MSAA)", "Antialiasing (MSAA)", "Antialiasing (MSAA)" } },
		{ "msaa_d", new string[] { "Smoother edges. Higher settings cost more GPU time.", "让边缘更平滑，倍数越高越吃显卡", "讓邊緣更平滑，倍數越高越吃顯示卡", "輪郭をなめらかに。倍率が高いほど GPU の負荷が増えます", "Bords plus lisses. Plus c'est élevé, plus le GPU travaille.", "Glattere Kanten. Höhere Stufen kosten mehr GPU-Leistung.", "Bordi più morbidi. Livelli più alti pesano di più sulla GPU.", "Bordes más suaves. Cuanto más alto, más trabajo para la GPU." } },
		{ "off", new string[] { "Off", "关", "關", "オフ", "Non", "Aus", "No", "No" } },
		{ "rcas", new string[] { "Sharpening (AMD FSR 1.0 RCAS)", "锐化 (AMD FSR 1.0 RCAS)", "銳化 (AMD FSR 1.0 RCAS)", "シャープ化 (AMD FSR 1.0 RCAS)", "Netteté (AMD FSR 1.0 RCAS)", "Schärfen (AMD FSR 1.0 RCAS)", "Nitidezza (AMD FSR 1.0 RCAS)", "Nitidez (AMD FSR 1.0 RCAS)" } },
		{ "rcas_d", new string[] { "A crisper picture after upscaling", "让放大后的画面更清晰", "讓放大後的畫面更清晰", "拡大後の画面をくっきりさせます", "Une image plus nette après la mise à l'échelle", "Ein schärferes Bild nach dem Hochskalieren", "Un'immagine più nitida dopo l'upscaling", "Una imagen más nítida tras el reescalado" } },
		{ "strength", new string[] { "Strength", "锐化强度", "銳化強度", "強さ", "Intensité", "Stärke", "Intensità", "Intensidad" } },
		{ "bicubic", new string[] { "Smooth sprite scaling", "贴图平滑放大", "貼圖平滑放大", "スプライトのなめらか拡大", "Agrandissement lissé", "Glatte Sprite-Skalierung", "Ingrandimento morbido", "Escalado suave" } },
		{ "bicubic_d", new string[] { "Bicubic (Catmull-Rom) filtering keeps enlarged art from blurring", "用双三次插值 (Catmull-Rom) 放大，边缘不发糊", "用雙三次插值 (Catmull-Rom) 放大，邊緣不發糊", "バイキュービック (Catmull-Rom) 補間でぼやけを抑えます", "Un filtrage bicubique (Catmull-Rom) évite le flou", "Bikubische Filterung (Catmull-Rom) gegen Unschärfe", "Il filtro bicubico (Catmull-Rom) evita la sfocatura", "El filtrado bicúbico (Catmull-Rom) evita el desenfoque" } },
		{ "sharptext", new string[] { "Sharp text", "高清文字", "高清文字", "くっきり文字", "Texte net", "Scharfer Text", "Testo nitido", "Texto nítido" } },
		{ "sharptext_d", new string[] { "Redraws text at full resolution on high-DPI screens", "在高分屏上按实际像素重新绘制文字", "在高解析度螢幕上按實際像素重新繪製文字", "高解像度の画面で文字を実ピクセルで描き直します", "Redessine le texte en pleine résolution sur les écrans haute densité", "Zeichnet Text auf hochauflösenden Bildschirmen neu", "Ridisegna il testo a piena risoluzione sugli schermi ad alta densità", "Redibuja el texto a resolución completa en pantallas de alta densidad" } },
		{ "showfps", new string[] { "FPS counter", "帧率显示", "幀率顯示", "FPS カウンター", "Compteur FPS", "FPS-Anzeige", "Contatore FPS", "Contador de FPS" } },
		{ "showfps_d", new string[] { "Shows the frame rate at the bottom-left corner of the screen", "在屏幕左下角显示实时帧率", "在螢幕左下角顯示即時幀率", "画面の左下にフレームレートを表示します", "Affiche la fréquence d'images en bas à gauche de l'écran", "Zeigt die Bildrate unten links auf dem Bildschirm", "Mostra i fotogrammi al secondo in basso a sinistra", "Muestra la tasa de fotogramas en la esquina inferior izquierda" } },
		{ "smooth", new string[] { "Smoothness", "流畅度", "流暢度", "なめらかさ", "Fluidité", "Flüssigkeit", "Fluidità", "Fluidez" } },
		{ "interp", new string[] { "Physics interpolation", "物理插值", "物理插值", "物理補間", "Interpolation physique", "Physik-Interpolation", "Interpolazione fisica", "Interpolación física" } },
		{ "interp_d", new string[] { "Smoother motion on 120 Hz screens", "高刷新率屏幕上运动更丝滑", "高更新率螢幕上動態更流暢", "120 Hz の画面で動きがなめらかに", "Des mouvements plus fluides sur les écrans 120 Hz", "Flüssigere Bewegung auf 120-Hz-Bildschirmen", "Movimento più fluido sugli schermi a 120 Hz", "Movimiento más fluido en pantallas de 120 Hz" } },
		{ "vsync", new string[] { "VSync", "垂直同步", "垂直同步", "垂直同期", "Synchro verticale", "VSync", "V-Sync", "Sincronización vertical" } },
		{ "vsync_d", new string[] { "Prevents screen tearing", "防止画面撕裂", "防止畫面撕裂", "画面のティアリングを防ぎます", "Évite le déchirement de l'image", "Verhindert Bildreißen", "Evita lo strappo dell'immagine", "Evita el desgarro de imagen" } },
		{ "fps", new string[] { "Frame rate limit", "帧率上限", "幀率上限", "フレームレート上限", "Images par seconde max.", "Bildratenlimit", "Limite fotogrammi", "Límite de FPS" } },
		{ "display", new string[] { "Display", "跟随屏幕", "跟隨螢幕", "画面に合わせる", "Écran", "Bildschirm", "Schermo", "Pantalla" } },
		{ "audio", new string[] { "Audio", "音频", "音訊", "サウンド", "Son", "Audio", "Audio", "Audio" } },
		{ "music", new string[] { "Music", "背景音乐", "背景音樂", "BGM", "Musique", "Musik", "Musica", "Música" } },
		{ "sfx", new string[] { "Sound effects", "音效", "音效", "効果音", "Effets sonores", "Soundeffekte", "Effetti sonori", "Efectos de sonido" } },
		{ "general", new string[] { "General", "通用", "一般", "一般", "Général", "Allgemein", "Generali", "General" } },
		{ "language", new string[] { "Language", "语言", "語言", "言語", "Langue", "Sprache", "Lingua", "Idioma" } },
		{ "system", new string[] { "System", "跟随系统", "跟隨系統", "システム", "Système", "System", "Sistema", "Sistema" } },
		{ "cursor", new string[] { "Cartoon cursor", "卡通光标", "卡通游標", "カートゥーンカーソル", "Curseur cartoon", "Cartoon-Mauszeiger", "Cursore cartoon", "Cursor de dibujos" } },
		{ "cursor_d", new string[] { "Use the game's hand pointer instead of the system cursor", "用游戏里的手形光标代替系统光标", "用遊戲裡的手形游標代替系統游標", "システムのカーソルの代わりにゲームの手のカーソルを使います", "Utilise la main du jeu à la place du curseur système", "Nutzt die Hand aus dem Spiel statt des System-Mauszeigers", "Usa la mano del gioco al posto del cursore di sistema", "Usa la mano del juego en lugar del cursor del sistema" } },
		{ "controls", new string[] { "Controls", "快捷操作", "快捷操作", "操作", "Commandes", "Steuerung", "Comandi", "Controles" } },
		{ "developer", new string[] { "Developer", "开发者", "開發者", "開発者", "Développeur", "Entwickler", "Sviluppatore", "Desarrollador" } },
		{ "debug", new string[] { "Debug menu", "调试菜单", "偵錯選單", "デバッグメニュー", "Menu de débogage", "Debug-Menü", "Menu di debug", "Menú de depuración" } },
		{ "debug_d", new string[] { "Cheats and diagnostics for testing", "测试用的作弊和诊断工具", "測試用的作弊與診斷工具", "テスト用のチートと診断ツール", "Triches et diagnostics pour les tests", "Cheats und Diagnose zum Testen", "Trucchi e diagnostica per i test", "Trucos y diagnóstico para pruebas" } },
		{ "open", new string[] { "Open", "打开", "開啟", "開く", "Ouvrir", "Öffnen", "Apri", "Abrir" } },
		{ "reset", new string[] { "Reset to defaults", "恢复默认", "恢復預設", "初期設定に戻す", "Réinitialiser", "Zurücksetzen", "Ripristina", "Restablecer" } }
	};

	private static string LocaleName(string locale)
	{
		switch (locale)
		{
			case "en-EN":
				return "English";
			case "fr-FR":
				return "Français";
			case "it-IT":
				return "Italiano";
			case "de-DE":
				return "Deutsch";
			case "es-ES":
				return "Español";
			case "zh-CN":
				return "简体中文";
			case "zh-TW":
				return "繁體中文";
			case "ja-JP":
				return "日本語";
		}
		return locale;
	}

	private static DesktopSettingsPanel s_instance;

	private static bool s_entryVisible;

	private UIDocument m_document;

	private VisualElement m_root;

	private VisualElement m_backdrop;

	private VisualElement m_frame;

	private VisualElement m_entry;

	private UiTheme m_theme;

	private string m_locale;

	private int m_lang;

	private bool m_dirty = true;
}
