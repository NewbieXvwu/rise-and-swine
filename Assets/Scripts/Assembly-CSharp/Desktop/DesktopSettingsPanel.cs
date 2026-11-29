using UnityEngine;

// Lightweight IMGUI settings panel for the options in GraphicsOptions (graphics,
// frame rate, audio, language, splash, cursor) plus a cheat sheet of the
// desktop controls. It needs no prefab or atlas changes.
//
// Open it with Cmd+, (macOS) / Ctrl+, or F10, or with the button shown at the
// bottom of the screen while the game's own Settings popup is open (which also
// works on touch devices). While it is open the game receives no pointer,
// keyboard or scroll input (see GuiManager, KeyListener and TrackpadInput).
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
		if (!DesktopSettingsPanel.s_entryVisible)
		{
			return false;
		}
		Rect rect = DesktopSettingsPanel.s_entryScreenRect;
		return rect.Contains(new Vector2(screenPosition.x, (float)Screen.height - screenPosition.y));
	}

	public static void Open()
	{
		DesktopSettingsPanel.IsOpen = true;
		TrackpadInput.Suppressed = true;
	}

	public static void Close()
	{
		DesktopSettingsPanel.IsOpen = false;
		TrackpadInput.Suppressed = false;
	}

	private void Update()
	{
		bool flag = Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand) || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
		if ((flag && Input.GetKeyDown(KeyCode.Comma)) || Input.GetKeyDown(KeyCode.F10))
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
		else if (DesktopSettingsPanel.IsOpen && Input.GetKeyDown(KeyCode.Escape))
		{
			DesktopSettingsPanel.Close();
		}
		DesktopSettingsPanel.s_entryVisible = !DesktopSettingsPanel.IsOpen && SettingsPopup.AnyOpen;
		// IMGUI only sees touches as mouse events when touch-to-mouse simulation
		// is on; the game turns it off, so enable it just while our UI is shown.
		if (Input.touchSupported)
		{
			bool flag2 = DesktopSettingsPanel.IsOpen || DesktopSettingsPanel.s_entryVisible;
			if (flag2 != this.m_simulatingMouse)
			{
				this.m_simulatingMouse = flag2;
				Input.simulateMouseWithTouches = flag2;
			}
		}
	}

	private void OnDisable()
	{
		DesktopSettingsPanel.Close();
		DesktopSettingsPanel.s_entryVisible = false;
		if (this.m_simulatingMouse)
		{
			this.m_simulatingMouse = false;
			Input.simulateMouseWithTouches = false;
		}
	}

	private float UiScale()
	{
		float num = DisplayMetrics.PixelsPerPoint;
		if (!DeviceInfo.IsDesktop && Screen.dpi > 0f)
		{
			num = Mathf.Max(1f, Screen.dpi / 160f);
		}
		// Never larger than what fits the window.
		return Mathf.Max(0.5f, Mathf.Min(num, Mathf.Min((float)Screen.height / 620f, (float)Screen.width / 480f)));
	}

	private void OnGUI()
	{
		if (!DesktopSettingsPanel.IsOpen && !DesktopSettingsPanel.s_entryVisible)
		{
			return;
		}
		CjkFontFallback.ApplyToSkin(GUI.skin);
		this.EnsureStyles();
		float num = this.UiScale();
		GUI.matrix = Matrix4x4.Scale(new Vector3(num, num, 1f));
		float num2 = (float)Screen.width / num;
		float num3 = (float)Screen.height / num;
		// Keep the button and the panel clear of the home indicator, the notch
		// and rounded corners (Screen.safeArea has a bottom-left origin).
		Rect safeArea = Screen.safeArea;
		float safeBottom = Mathf.Max(0f, safeArea.yMin) / num;
		float safeTop = Mathf.Max(0f, (float)Screen.height - safeArea.yMax) / num;
		float safeSide = Mathf.Max(0f, Mathf.Max(safeArea.xMin, (float)Screen.width - safeArea.xMax)) / num;
		if (!DesktopSettingsPanel.IsOpen)
		{
			Rect position = new Rect(num2 * 0.5f - 130f, num3 - safeBottom - 58f, 260f, 40f);
			DesktopSettingsPanel.s_entryScreenRect = new Rect(position.x * num, position.y * num, position.width * num, position.height * num);
			if (GUI.Button(position, this.T("⚙  画面、音频与操控…", "⚙  Graphics, audio & controls…"), this.m_buttonStyle))
			{
				DesktopSettingsPanel.Open();
			}
			GUI.matrix = Matrix4x4.identity;
			return;
		}
		GUI.Box(new Rect(0f, 0f, num2, num3), GUIContent.none, this.m_dimStyle);
		float num4 = Mathf.Min(460f, num2 - 2f * safeSide - 20f);
		float num5 = Mathf.Min(600f, num3 - safeTop - safeBottom - 20f);
		Rect screenRect = new Rect((num2 - num4) * 0.5f, safeTop + (num3 - safeTop - safeBottom - num5) * 0.5f, num4, num5);
		GUILayout.BeginArea(screenRect, this.m_panelStyle);
		GUILayout.Label(this.T("画面、音频与操控", "Graphics, audio & controls"), this.m_titleStyle);
		this.m_scroll = GUILayout.BeginScrollView(this.m_scroll, false, false);
		this.DrawGraphics();
		this.DrawPerformance();
		this.DrawAudio();
		this.DrawGeneral();
		this.DrawControls();
		GUILayout.EndScrollView();
		GUILayout.Space(6f);
		GUILayout.BeginHorizontal();
		if (GUILayout.Button(this.T("恢复默认", "Reset to defaults"), this.m_buttonStyle))
		{
			GraphicsOptions.ResetToDefaults();
			if (Singleton<Localizer>.IsInstantiated())
			{
				Singleton<Localizer>.Instance.SetLocaleOverride(string.Empty);
			}
		}
		GUILayout.FlexibleSpace();
		if (GUILayout.Button(this.T("完成", "Done"), this.m_buttonStyle, GUILayout.Width(120f)))
		{
			DesktopSettingsPanel.Close();
		}
		GUILayout.EndHorizontal();
		GUILayout.EndArea();
		GUI.matrix = Matrix4x4.identity;
	}

	private void DrawGraphics()
	{
		this.Header(this.T("画面", "Graphics"));
		GraphicsOptions.Msaa = this.Choice(this.T("多重采样抗锯齿 (MSAA)", "Multisample anti-aliasing (MSAA)"), GraphicsOptions.Msaa, GraphicsOptions.MsaaChoices, new string[]
		{
			this.T("关", "Off"),
			"2x",
			"4x",
			"8x"
		});
		GraphicsOptions.Ssaa = this.Toggle(this.T("超采样 (SSAA)：消除透明边缘锯齿", "Supersampling (SSAA): smooth sprite edges"), GraphicsOptions.Ssaa);
		if (GraphicsOptions.Ssaa)
		{
			int num = 1;
			for (int i = 0; i < GraphicsOptions.SsaaScaleChoices.Length; i++)
			{
				if (Mathf.Approximately(GraphicsOptions.SsaaScaleChoices[i], GraphicsOptions.SsaaScale))
				{
					num = i;
				}
			}
			int num2 = this.Toolbar(this.T("    渲染倍率", "    Render scale"), num, new string[] { "1.25x", "1.5x", "2x" });
			GraphicsOptions.SsaaScale = GraphicsOptions.SsaaScaleChoices[num2];
			if (DesktopGraphicsPipeline.Instance != null && DesktopGraphicsPipeline.Instance.IsActive)
			{
				float effectiveScale = DesktopGraphicsPipeline.Instance.EffectiveScale;
				if (effectiveScale + 0.01f < GraphicsOptions.SsaaScale)
				{
					GUILayout.Label(string.Format(this.T("    此分辨率下限制为 {0:0.00}x", "    Limited to {0:0.00}x at this resolution"), effectiveScale), this.m_hintStyle);
				}
			}
		}
		GraphicsOptions.Rcas = this.Toggle(this.T("AMD FSR 1.0 RCAS 锐化", "AMD FSR 1.0 RCAS sharpening"), GraphicsOptions.Rcas);
		if (GraphicsOptions.Rcas)
		{
			// The slider shows strength (right = sharper); RCAS itself takes stops.
			float num3 = 1f - GraphicsOptions.RcasStops / GraphicsOptions.MaxRcasStops;
			float num4 = this.Slider(this.T("    锐化强度", "    Strength"), num3, string.Format("{0:0}%", num3 * 100f));
			if (Mathf.Abs(num4 - num3) > 0.0001f)
			{
				GraphicsOptions.RcasStops = (1f - num4) * GraphicsOptions.MaxRcasStops;
			}
		}
		GraphicsOptions.Bicubic = this.Toggle(this.T("贴图双三次放大 (Catmull-Rom)", "Bicubic sprite magnification (Catmull-Rom)"), GraphicsOptions.Bicubic);
		GraphicsOptions.SharpText = this.Toggle(this.T("高清文字（高分屏重新栅格化）", "Sharp text on high-DPI screens"), GraphicsOptions.SharpText);
	}

	private void DrawPerformance()
	{
		this.Header(this.T("流畅度", "Smoothness"));
		GraphicsOptions.PhysicsInterpolation = this.Toggle(this.T("物理插值（高刷屏更丝滑）", "Physics interpolation (smoother on 120 Hz)"), GraphicsOptions.PhysicsInterpolation);
		if (DeviceInfo.IsDesktop)
		{
			GraphicsOptions.VSync = this.Toggle(this.T("垂直同步 (VSync)", "VSync"), GraphicsOptions.VSync);
		}
		GraphicsOptions.FrameRateCap = this.Choice(this.T("帧率上限", "Frame rate limit"), GraphicsOptions.FrameRateCap, GraphicsOptions.FrameRateCapChoices, new string[]
		{
			this.T("跟随屏幕", "Display"),
			"30",
			"60",
			"120"
		});
	}

	private void DrawAudio()
	{
		this.Header(this.T("音频", "Audio"));
		float musicVolume = GraphicsOptions.MusicVolume;
		GraphicsOptions.MusicVolume = this.Slider(this.T("背景音乐", "Music"), musicVolume, string.Format("{0:0}%", musicVolume * 100f));
		float sfxVolume = GraphicsOptions.SfxVolume;
		GraphicsOptions.SfxVolume = this.Slider(this.T("音效", "Sound effects"), sfxVolume, string.Format("{0:0}%", sfxVolume * 100f));
	}

	private void DrawGeneral()
	{
		this.Header(this.T("通用", "General"));
		if (Singleton<Localizer>.IsInstantiated())
		{
			Localizer instance = Singleton<Localizer>.Instance;
			string[] selectableLocales = instance.SelectableLocales;
			string localeOverride = Localizer.LocaleOverride;
			string[] array = new string[selectableLocales.Length + 1];
			array[0] = this.T("跟随系统", "System");
			int num = 0;
			for (int i = 0; i < selectableLocales.Length; i++)
			{
				array[i + 1] = DesktopSettingsPanel.LocaleName(selectableLocales[i]);
				if (selectableLocales[i] == localeOverride)
				{
					num = i + 1;
				}
			}
			GUILayout.Label(this.T("语言", "Language"), this.m_labelStyle);
			int num2 = GUILayout.SelectionGrid(num, array, 3, this.m_toolbarStyle);
			if (num2 != num)
			{
				instance.SetLocaleOverride((num2 != 0) ? selectableLocales[num2 - 1] : string.Empty);
			}
		}
		if (DeviceInfo.IsDesktop)
		{
			GraphicsOptions.CartoonCursor = this.Toggle(this.T("使用游戏卡通光标", "Cartoon mouse cursor"), GraphicsOptions.CartoonCursor);
		}
	}

	private void DrawControls()
	{
		if (!DeviceInfo.IsDesktop)
		{
			return;
		}
		this.Header(this.T("快捷操作", "Controls"));
		string text = this.T("双指滑动：翻页 / 滚动列表 / 平移地图\n⌘ 或 ⌥ + 双指上下、双指捏合：缩放 · = / −：缩放\n⌥ 或 Ctrl + 点击/拖动：删除零件 · Q / E：翻转鼠标下的零件\nSpace：试飞（建造）/ 引擎（飞行） · 1–5：机关 · R：重新飞行\nF、⌃⌘F 或 Alt+Enter：全屏 · S：静音 · ⌘ , 或 F10：本面板", "Two-finger swipe: page / scroll lists / pan the map\n⌘ or ⌥ + two-finger scroll, pinch, = / −: zoom\n⌥ or Ctrl + click/drag: delete parts · Q / E: flip the part under the mouse\nSpace: launch (build) / engine (flight) · 1–5: gadgets · R: restart flight\nF, ⌃⌘F or Alt+Enter: full screen · S: mute · ⌘ , or F10: this panel");
		GUILayout.Label(text, this.m_hintStyle);
	}

	private void Header(string text)
	{
		GUILayout.Space(8f);
		GUILayout.Label(text, this.m_headerStyle);
	}

	private bool Toggle(string label, bool value)
	{
		return GUILayout.Toggle(value, " " + label, this.m_toggleStyle);
	}

	private int Toolbar(string label, int selected, string[] options)
	{
		GUILayout.BeginHorizontal();
		GUILayout.Label(label, this.m_labelStyle, GUILayout.Width(170f));
		int result = GUILayout.Toolbar(Mathf.Clamp(selected, 0, options.Length - 1), options, this.m_toolbarStyle);
		GUILayout.EndHorizontal();
		return result;
	}

	private int Choice(string label, int value, int[] values, string[] names)
	{
		int num = 0;
		for (int i = 0; i < values.Length; i++)
		{
			if (values[i] == value)
			{
				num = i;
			}
		}
		return values[this.Toolbar(label, num, names)];
	}

	private float Slider(string label, float value, string valueText)
	{
		GUILayout.BeginHorizontal();
		GUILayout.Label(label, this.m_labelStyle, GUILayout.Width(170f));
		float result = GUILayout.HorizontalSlider(value, 0f, 1f, GUILayout.MinWidth(120f));
		GUILayout.Label(valueText, this.m_labelStyle, GUILayout.Width(48f));
		GUILayout.EndHorizontal();
		return result;
	}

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
		case "ko-KR":
			return "한국어";
		case "ru-RU":
			return "Русский";
		case "tr-TR":
			return "Türkçe";
		}
		return locale;
	}

	private string T(string chinese, string english)
	{
		string text = (!Singleton<Localizer>.IsInstantiated()) ? string.Empty : Singleton<Localizer>.Instance.CurrentLocale;
		bool flag = (!string.IsNullOrEmpty(text)) ? text.StartsWith("zh") : (Application.systemLanguage == SystemLanguage.Chinese || Application.systemLanguage == SystemLanguage.ChineseSimplified || Application.systemLanguage == SystemLanguage.ChineseTraditional);
		return (!flag) ? english : chinese;
	}

	private void EnsureStyles()
	{
		if (this.m_panelStyle != null)
		{
			return;
		}
		this.m_panelTexture = DesktopSettingsPanel.MakeTexture(new Color(0.11f, 0.12f, 0.14f, 0.97f));
		this.m_dimTexture = DesktopSettingsPanel.MakeTexture(new Color(0f, 0f, 0f, 0.45f));
		this.m_buttonTexture = DesktopSettingsPanel.MakeTexture(new Color(0.98f, 0.76f, 0.18f, 1f));
		this.m_buttonHoverTexture = DesktopSettingsPanel.MakeTexture(new Color(1f, 0.84f, 0.35f, 1f));
		this.m_panelStyle = new GUIStyle(GUI.skin.box);
		this.m_panelStyle.normal.background = this.m_panelTexture;
		this.m_panelStyle.padding = new RectOffset(18, 18, 14, 14);
		this.m_dimStyle = new GUIStyle();
		this.m_dimStyle.normal.background = this.m_dimTexture;
		this.m_titleStyle = new GUIStyle(GUI.skin.label);
		this.m_titleStyle.fontSize = 18;
		this.m_titleStyle.fontStyle = FontStyle.Bold;
		this.m_titleStyle.normal.textColor = Color.white;
		this.m_headerStyle = new GUIStyle(GUI.skin.label);
		this.m_headerStyle.fontSize = 13;
		this.m_headerStyle.fontStyle = FontStyle.Bold;
		this.m_headerStyle.normal.textColor = new Color(0.98f, 0.76f, 0.18f);
		this.m_labelStyle = new GUIStyle(GUI.skin.label);
		this.m_labelStyle.fontSize = 13;
		this.m_labelStyle.normal.textColor = new Color(0.92f, 0.92f, 0.92f);
		this.m_hintStyle = new GUIStyle(this.m_labelStyle);
		this.m_hintStyle.fontSize = 11;
		this.m_hintStyle.wordWrap = true;
		this.m_hintStyle.normal.textColor = new Color(0.7f, 0.72f, 0.76f);
		this.m_toggleStyle = new GUIStyle(GUI.skin.toggle);
		this.m_toggleStyle.fontSize = 13;
		this.m_toggleStyle.normal.textColor = new Color(0.92f, 0.92f, 0.92f);
		this.m_toggleStyle.onNormal.textColor = Color.white;
		this.m_toggleStyle.hover.textColor = Color.white;
		this.m_toggleStyle.onHover.textColor = Color.white;
		this.m_toolbarStyle = new GUIStyle(GUI.skin.button);
		this.m_toolbarStyle.fontSize = 12;
		this.m_buttonStyle = new GUIStyle(GUI.skin.button);
		this.m_buttonStyle.fontSize = 14;
		this.m_buttonStyle.fontStyle = FontStyle.Bold;
		this.m_buttonStyle.normal.background = this.m_buttonTexture;
		this.m_buttonStyle.hover.background = this.m_buttonHoverTexture;
		this.m_buttonStyle.active.background = this.m_buttonTexture;
		this.m_buttonStyle.normal.textColor = new Color(0.2f, 0.12f, 0.02f);
		this.m_buttonStyle.hover.textColor = new Color(0.2f, 0.12f, 0.02f);
		this.m_buttonStyle.active.textColor = new Color(0.2f, 0.12f, 0.02f);
		this.m_buttonStyle.padding = new RectOffset(12, 12, 8, 8);
	}

	private static Texture2D MakeTexture(Color color)
	{
		Texture2D texture2D = new Texture2D(1, 1, TextureFormat.RGBA32, false);
		texture2D.hideFlags = HideFlags.HideAndDontSave;
		texture2D.SetPixel(0, 0, color);
		texture2D.Apply();
		return texture2D;
	}

	private void OnDestroy()
	{
		UnityEngine.Object.Destroy(this.m_panelTexture);
		UnityEngine.Object.Destroy(this.m_dimTexture);
		UnityEngine.Object.Destroy(this.m_buttonTexture);
		UnityEngine.Object.Destroy(this.m_buttonHoverTexture);
	}

	private static bool s_entryVisible;

	private static Rect s_entryScreenRect;

	private bool m_simulatingMouse;

	private Vector2 m_scroll;

	private Texture2D m_panelTexture;

	private Texture2D m_dimTexture;

	private Texture2D m_buttonTexture;

	private Texture2D m_buttonHoverTexture;

	private GUIStyle m_panelStyle;

	private GUIStyle m_dimStyle;

	private GUIStyle m_titleStyle;

	private GUIStyle m_headerStyle;

	private GUIStyle m_labelStyle;

	private GUIStyle m_hintStyle;

	private GUIStyle m_toggleStyle;

	private GUIStyle m_toolbarStyle;

	private GUIStyle m_buttonStyle;
}
