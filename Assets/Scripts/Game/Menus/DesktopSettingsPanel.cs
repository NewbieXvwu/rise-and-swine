using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Presentation;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace RiseAndSwine.Menus
{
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
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			DesktopSettingsPanel.IsOpen = false;
			DesktopSettingsPanel.s_instance = null;
			DesktopSettingsPanel.s_entryVisible = false;
		}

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
			m_document = RuntimeUi.CreateDocument(gameObject, 900);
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
			Sync();
		}

		private void OnDisable()
		{
			DesktopSettingsPanel.Close();
			DesktopSettingsPanel.s_entryVisible = false;
			Sync();
		}

		// Builds or rebuilds the screen when what it shows changed, and keeps the
		// scale and safe-area insets current (windows resize, phones rotate).
		private void Sync()
		{
			if (m_document == null || m_document.rootVisualElement == null)
			{
				return;
			}
			bool isShown = DesktopSettingsPanel.IsOpen || DesktopSettingsPanel.s_entryVisible;
			string currentLocale = RuntimeUi.CurrentLocale;
			if (currentLocale != m_locale)
			{
				m_dirty = true;
			}
			if (isShown && (m_dirty || m_root == null))
			{
				Build(currentLocale);
			}
			if (m_root == null)
			{
				return;
			}
			float pointScale = RuntimeUi.PointScale(360f, 300f);
			if (m_document.panelSettings.scale != pointScale)
			{
				m_document.panelSettings.scale = pointScale;
			}
			Vector4 safeInsets = RuntimeUi.SafeInsets(pointScale);
			m_root.style.paddingLeft = safeInsets.x;
			m_root.style.paddingTop = safeInsets.y;
			m_root.style.paddingRight = safeInsets.z;
			m_root.style.paddingBottom = safeInsets.w;
			RuntimeUi.SetVisible(m_root, isShown);
			RuntimeUi.SetVisible(m_backdrop, DesktopSettingsPanel.IsOpen);
			RuntimeUi.SetVisible(m_frame, DesktopSettingsPanel.IsOpen);
			RuntimeUi.SetVisible(m_entry, DesktopSettingsPanel.s_entryVisible);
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
			m_dirty = false;
			m_locale = locale;
			m_lang = DesktopSettingsPanel.LanguageIndex(locale);
			UiTheme theme = Theme(locale);
			m_theme = theme;
			VisualElement rootVisualElement = m_document.rootVisualElement;
			rootVisualElement.Clear();
			rootVisualElement.pickingMode = PickingMode.Ignore;
			RuntimeUi.Fill(rootVisualElement);
			m_root = RuntimeUi.Box();
			RuntimeUi.Fill(m_root);
			m_root.style.unityFontDefinition = theme.font;
			m_root.style.alignItems = Align.Center;
			m_root.style.justifyContent = Justify.Center;
			rootVisualElement.Add(m_root);
			m_backdrop = RuntimeUi.Tappable(new Action(DesktopSettingsPanel.Close));
			m_backdrop.style.position = Position.Absolute;
			m_backdrop.style.left = -200f;
			m_backdrop.style.top = -200f;
			m_backdrop.style.right = -200f;
			m_backdrop.style.bottom = -200f;
			m_backdrop.style.backgroundColor = new Color(0f, 0.04f, 0.1f, 0.6f);
			m_root.Add(m_backdrop);
			m_frame = BuildPanel(theme);
			m_root.Add(m_frame);
			m_entry = BuildEntry(theme);
			m_root.Add(m_entry);
		}

		private VisualElement BuildPanel(UiTheme theme)
		{
			// Dark outer rim, light inner rim, blue face: the game's popup frame.
			VisualElement panel = new VisualElement();
			panel.style.width = Length.Percent(100f);
			panel.style.maxWidth = 680f;
			panel.style.flexGrow = 1f;
			panel.style.maxHeight = 640f;
			panel.style.marginLeft = 10f;
			panel.style.marginRight = 10f;
			panel.style.marginTop = 10f;
			panel.style.marginBottom = 10f;
			panel.style.backgroundColor = DesktopSettingsPanel.BlueDark;
			RuntimeUi.Radius(panel, 30f);
			RuntimeUi.Padding(panel, 3f, 3f);
			VisualElement face = new VisualElement();
			face.style.flexGrow = 1f;
			face.style.backgroundColor = DesktopSettingsPanel.Blue;
			RuntimeUi.Radius(face, 27f);
			RuntimeUi.Border(face, 5f, DesktopSettingsPanel.BlueLight);
			RuntimeUi.Padding(face, 12f, 14f);
			face.style.overflow = Overflow.Hidden;
			panel.Add(face);
			VisualElement header = RuntimeUi.Box();
			header.style.flexDirection = FlexDirection.Row;
			header.style.alignItems = Align.Center;
			header.style.marginBottom = 10f;
			header.style.paddingLeft = 6f;
			Label titleLabel = UiControls.Title(theme, T("title"), 26f, Color.white);
			titleLabel.style.flexGrow = 1f;
			titleLabel.style.flexShrink = 1f;
			RuntimeUi.Outline(titleLabel, 0.22f, DesktopSettingsPanel.Ink);
			header.Add(titleLabel);
			header.Add(DesktopSettingsPanel.CloseButton());
			face.Add(header);
			ScrollView scrollView = RuntimeUi.Scroller();
			scrollView.contentContainer.style.paddingBottom = 4f;
			AddGraphics(scrollView, theme);
			AddSmoothness(scrollView, theme);
			AddAudio(scrollView, theme);
			AddGeneral(scrollView, theme);
			AddControls(scrollView, theme);
			AddDeveloper(scrollView, theme);
			// Reset sits at the end of the list; closing is the red button (or a
			// tap outside), as on the game's own popups.
			VisualElement resetButton = UiControls.Pill(theme, T("reset"), DesktopSettingsPanel.ButtonYellow, DesktopSettingsPanel.ButtonYellowEdge, DesktopSettingsPanel.Brown, delegate ()
			{
				GraphicsOptions.ResetToDefaults();
				if (Singleton<Localizer>.IsInstantiated())
				{
					Singleton<Localizer>.Instance.SetLocaleOverride(string.Empty);
				}
				m_dirty = true;
			});
			resetButton.Q<Label>("text").style.unityTextOutlineWidth = 0f;
			resetButton.style.alignSelf = Align.Center;
			resetButton.style.marginTop = 16f;
			resetButton.style.marginBottom = 8f;
			scrollView.Add(resetButton);
			face.Add(scrollView);
			return panel;
		}

		// Red round button with a white cross, as on the game's popups.
		private static VisualElement CloseButton()
		{
			VisualElement button = RuntimeUi.Tappable(new Action(DesktopSettingsPanel.Close));
			button.style.width = 44f;
			button.style.height = 44f;
			button.style.flexShrink = 0f;
			RuntimeUi.Radius(button, 22f);
			button.style.backgroundColor = (Color)new Color32(232, 52, 58, byte.MaxValue);
			RuntimeUi.Border(button, 3f, Color.white);
			button.style.alignItems = Align.Center;
			button.style.justifyContent = Justify.Center;
			for (int i = 0; i < 2; i++)
			{
				VisualElement crossBar = new VisualElement();
				crossBar.pickingMode = PickingMode.Ignore;
				crossBar.style.position = Position.Absolute;
				crossBar.style.width = 22f;
				crossBar.style.height = 5f;
				RuntimeUi.Radius(crossBar, 2.5f);
				crossBar.style.backgroundColor = Color.white;
				crossBar.style.rotate = new Rotate((i != 0) ? -45f : 45f);
				button.Add(crossBar);
			}
			UiControls.PressFeedback(button);
			return button;
		}

		private VisualElement BuildEntry(UiTheme theme)
		{
			VisualElement entryButton = UiControls.Pill(theme, T("title"), theme.accent, theme.accentEdge, Color.white, new Action(DesktopSettingsPanel.Open));
			entryButton.style.position = Position.Absolute;
			entryButton.style.bottom = 12f;
			entryButton.style.alignSelf = Align.Center;
			RuntimeUi.Border(entryButton, 3f, Color.white);
			entryButton.style.borderBottomWidth = 3f + theme.lip;
			entryButton.style.borderBottomColor = theme.accentEdge;
			return entryButton;
		}

		private void Section(VisualElement parent, UiTheme theme, string key)
		{
			Label label = UiControls.Title(theme, T(key), 21f, DesktopSettingsPanel.Yellow);
			RuntimeUi.Outline(label, 0.22f, DesktopSettingsPanel.Ink);
			label.style.marginTop = 12f;
			label.style.marginBottom = 6f;
			label.style.flexShrink = 0f;
			label.style.marginLeft = 6f;
			parent.Add(label);
		}

		private VisualElement Row(UiTheme theme, string key, VisualElement control)
		{
			return UiControls.Row(theme, T(key), T(key + "_d", false), control);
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
			Section(parent, theme, "graphics");
			parent.Add(Row(theme, "msaa", new UiControls.Segmented(theme, new string[] { T("off"), "2x", "4x", "8x" }, DesktopSettingsPanel.Index(GraphicsOptions.MsaaChoices, GraphicsOptions.Msaa), delegate (int i)
			{
				GraphicsOptions.Msaa = GraphicsOptions.MsaaChoices[i];
			})));
			// The slider shows strength (right = sharper); RCAS itself takes stops.
			VisualElement strength = Row(theme, "strength", new UiControls.Slider(theme, 1f - GraphicsOptions.RcasStops / GraphicsOptions.MaxRcasStops, null, delegate (float v)
			{
				GraphicsOptions.RcasStops = (1f - v) * GraphicsOptions.MaxRcasStops;
			}));
			parent.Add(Row(theme, "rcas", new UiControls.Switch(theme, GraphicsOptions.Rcas, delegate (bool on)
			{
				GraphicsOptions.Rcas = on;
				RuntimeUi.SetVisible(strength, on);
			})));
			strength.style.marginLeft = 24f;
			RuntimeUi.SetVisible(strength, GraphicsOptions.Rcas);
			parent.Add(strength);
			parent.Add(Row(theme, "bicubic", new UiControls.Switch(theme, GraphicsOptions.Bicubic, delegate (bool on)
			{
				GraphicsOptions.Bicubic = on;
			})));
			if (DeviceInfo.IsDesktop)
			{
				parent.Add(Row(theme, "showfps", new UiControls.Switch(theme, GraphicsOptions.ShowFps, delegate (bool on)
				{
					GraphicsOptions.ShowFps = on;
				})));
			}
		}

		private void AddSmoothness(VisualElement parent, UiTheme theme)
		{
			Section(parent, theme, "smooth");
			parent.Add(Row(theme, "interp", new UiControls.Switch(theme, GraphicsOptions.PhysicsInterpolation, delegate (bool on)
			{
				GraphicsOptions.PhysicsInterpolation = on;
			})));
			if (DeviceInfo.IsDesktop)
			{
				parent.Add(Row(theme, "vsync", new UiControls.Switch(theme, GraphicsOptions.VSync, delegate (bool on)
				{
					GraphicsOptions.VSync = on;
				})));
			}
			parent.Add(Row(theme, "fps", new UiControls.Segmented(theme, new string[] { T("display"), "30", "60", "120" }, DesktopSettingsPanel.Index(GraphicsOptions.FrameRateCapChoices, GraphicsOptions.FrameRateCap), delegate (int i)
			{
				GraphicsOptions.FrameRateCap = GraphicsOptions.FrameRateCapChoices[i];
			})));
		}

		private void AddAudio(VisualElement parent, UiTheme theme)
		{
			Section(parent, theme, "audio");
			parent.Add(Row(theme, "music", new UiControls.Slider(theme, GraphicsOptions.MusicVolume, null, delegate (float v)
			{
				GraphicsOptions.MusicVolume = v;
			})));
			parent.Add(Row(theme, "sfx", new UiControls.Slider(theme, GraphicsOptions.SfxVolume, null, delegate (float v)
			{
				GraphicsOptions.SfxVolume = v;
			})));
		}

		private void AddGeneral(VisualElement parent, UiTheme theme)
		{
			Section(parent, theme, "general");
			if (Singleton<Localizer>.IsInstantiated())
			{
				Localizer localizer = Singleton<Localizer>.Instance;
				string[] locales = localizer.SelectableLocales;
				string[] localeLabels = new string[locales.Length + 1];
				localeLabels[0] = T("system");
				int selectedIndex = 0;
				for (int i = 0; i < locales.Length; i++)
				{
					localeLabels[i + 1] = DesktopSettingsPanel.LocaleName(locales[i]);
					if (locales[i] == Localizer.LocaleOverride)
					{
						selectedIndex = i + 1;
					}
				}
				UiControls.Segmented segmented = new UiControls.Segmented(theme, localeLabels, selectedIndex, delegate (int i)
				{
					// Rebuilt in the new language on the next frame.
					localizer.SetLocaleOverride((i != 0) ? locales[i - 1] : string.Empty);
				});
				foreach (VisualElement segmentOption in segmented.Children())
				{
					segmentOption.style.flexBasis = Length.Percent(30f);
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
				VisualElement languageRow = Row(theme, "language", segmented);
				segmented.style.flexBasis = Length.Percent(100f);
				segmented.style.flexShrink = 1f;
				segmented.style.marginTop = 8f;
				languageRow.Add(segmented);
				parent.Add(languageRow);
			}
			if (DeviceInfo.IsDesktop)
			{
				parent.Add(Row(theme, "cursor", new UiControls.Switch(theme, GraphicsOptions.CartoonCursor, delegate (bool on)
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
			Section(parent, theme, "controls");
			bool isMacOS = Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor;
			string modifierName = (!isMacOS) ? "Ctrl" : "Cmd";
			string altName = (!isMacOS) ? "Alt" : "Option";
			VisualElement shortcutsBox = RuntimeUi.Box();
			shortcutsBox.style.backgroundColor = theme.card;
			RuntimeUi.Radius(shortcutsBox, theme.cardRadius);
			RuntimeUi.Padding(shortcutsBox, 8f, 16f);
			foreach (string[] shortcut in DesktopSettingsPanel.Shortcuts)
			{
				string actionText = Pick(shortcut, 0).Replace("{mod}", modifierName).Replace("{alt}", altName);
				if (shortcut.Length > 8)
				{
					actionText = ((!isMacOS) ? shortcut[9] : shortcut[8]);
				}
				VisualElement shortcutRow = RuntimeUi.Box();
				shortcutRow.style.flexDirection = FlexDirection.Row;
				shortcutRow.style.flexWrap = Wrap.Wrap;
				shortcutRow.style.paddingTop = 5f;
				shortcutRow.style.paddingBottom = 5f;
				shortcutRow.style.flexShrink = 0f;
				Label keysLabel = UiControls.Title(theme, actionText, 15f, DesktopSettingsPanel.Yellow);
				keysLabel.style.flexBasis = 210f;
				keysLabel.style.flexGrow = 0f;
				keysLabel.style.flexShrink = 0f;
				keysLabel.style.marginRight = 12f;
				shortcutRow.Add(keysLabel);
				Label actionLabel = RuntimeUi.Text(Pick(shortcut, 4), 15f, Color.white);
				actionLabel.style.flexGrow = 1f;
				actionLabel.style.flexBasis = 160f;
				shortcutRow.Add(actionLabel);
				shortcutsBox.Add(shortcutRow);
			}
			parent.Add(shortcutsBox);
		}

		// The way into the debug menu, in builds that have it.
		private void AddDeveloper(VisualElement parent, UiTheme theme)
		{
			if (!Singleton<BuildCustomizationLoader>.IsInstantiated() || (!Singleton<BuildCustomizationLoader>.Instance.CheatsEnabled && !Singleton<BuildCustomizationLoader>.Instance.LessCheats))
			{
				return;
			}
			Section(parent, theme, "developer");
			parent.Add(Row(theme, "debug", UiControls.Pill(theme, T("open"), theme.track, new Color(0f, 0f, 0f, 0.25f), Color.white, delegate ()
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
			int languageOffset = (m_lang >= 1 && m_lang <= 3) ? m_lang : 0;
			return row[offset + languageOffset];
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
			return T(key, true);
		}

		private string T(string key, bool required)
		{
			string[] translations;
			if (!DesktopSettingsPanel.Strings.TryGetValue(key, out translations))
			{
				return (!required) ? null : key;
			}
			return translations[m_lang];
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
}
