using System;
using UnityEngine;

// Persistent player options added by the desktop / quality work, stored through
// UserSettings (Settings.xml). Values are read lazily: UserSettings is a spawned
// singleton, so until its Awake() has run the defaults are used, and they are
// re-read once the file is available. Every change raises Changed so the
// systems that depend on an option (render pipeline, audio, text, cursor...)
// apply it immediately (see GameOptionsRuntime).
public static class GraphicsOptions
{
	public static event Action Changed;

	public static readonly int[] MsaaChoices = new int[] { 0, 2, 4, 8 };

	public static readonly float[] SsaaScaleChoices = new float[] { 1.25f, 1.5f, 2f };

	// 0 = follow the display's refresh rate.
	public static readonly int[] FrameRateCapChoices = new int[] { 0, 30, 60, 120 };

	// RCAS sharpness in AMD's units: stops of reduction from maximum sharpness
	// (0 = strongest). 0.5 is a moderate setting that avoids haloing the thick
	// black outlines of the cartoon art.
	public const float DefaultRcasStops = 0.5f;

	public const float MaxRcasStops = 2f;

	public static int Msaa
	{
		get { return GraphicsOptions.SnapMsaa(GraphicsOptions.s_msaa.Value); }
		set { GraphicsOptions.s_msaa.Value = GraphicsOptions.SnapMsaa(value); }
	}

	public static bool Ssaa
	{
		get { return GraphicsOptions.s_ssaa.Value; }
		set { GraphicsOptions.s_ssaa.Value = value; }
	}

	public static float SsaaScale
	{
		get { return Mathf.Clamp(GraphicsOptions.s_ssaaScale.Value, 1f, 2f); }
		set { GraphicsOptions.s_ssaaScale.Value = Mathf.Clamp(value, 1f, 2f); }
	}

	public static bool Rcas
	{
		get { return GraphicsOptions.s_rcas.Value; }
		set { GraphicsOptions.s_rcas.Value = value; }
	}

	public static float RcasStops
	{
		get { return Mathf.Clamp(GraphicsOptions.s_rcasStops.Value, 0f, MaxRcasStops); }
		set { GraphicsOptions.s_rcasStops.Value = Mathf.Clamp(value, 0f, MaxRcasStops); }
	}

	public static bool Bicubic
	{
		get { return GraphicsOptions.s_bicubic.Value; }
		set { GraphicsOptions.s_bicubic.Value = value; }
	}

	public static bool PhysicsInterpolation
	{
		get { return GraphicsOptions.s_physicsInterpolation.Value; }
		set { GraphicsOptions.s_physicsInterpolation.Value = value; }
	}

	// Re-rasterises TextMesh glyphs at a higher resolution (see TextSharpener).
	public static bool SharpText
	{
		get { return GraphicsOptions.s_sharpText.Value; }
		set { GraphicsOptions.s_sharpText.Value = value; }
	}

	public static bool VSync
	{
		get { return GraphicsOptions.s_vsync.Value; }
		set { GraphicsOptions.s_vsync.Value = value; }
	}

	public static int FrameRateCap
	{
		get { return Mathf.Max(0, GraphicsOptions.s_frameRateCap.Value); }
		set { GraphicsOptions.s_frameRateCap.Value = Mathf.Max(0, value); }
	}

	public static float MusicVolume
	{
		get { return Mathf.Clamp01(GraphicsOptions.s_musicVolume.Value); }
		set { GraphicsOptions.s_musicVolume.Value = Mathf.Clamp01(value); }
	}

	public static float SfxVolume
	{
		get { return Mathf.Clamp01(GraphicsOptions.s_sfxVolume.Value); }
		set { GraphicsOptions.s_sfxVolume.Value = Mathf.Clamp01(value); }
	}

	public static bool CartoonCursor
	{
		get { return GraphicsOptions.s_cartoonCursor.Value; }
		set { GraphicsOptions.s_cartoonCursor.Value = value; }
	}

	// Interpolation mode for contraption parts, pigs and level props. It renders
	// the 50 Hz physics state smoothly on 120 Hz+ displays.
	public static RigidbodyInterpolation ContraptionInterpolation
	{
		get
		{
			return (!GraphicsOptions.PhysicsInterpolation) ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
		}
	}

	public static void ResetToDefaults()
	{
		GraphicsOptions.s_suppressEvents = true;
		for (int i = 0; i < GraphicsOptions.s_all.Length; i++)
		{
			GraphicsOptions.s_all[i].Reset();
		}
		GraphicsOptions.s_suppressEvents = false;
		GraphicsOptions.RaiseChanged();
	}

	public static void EnsureLoaded()
	{
		if (GraphicsOptions.s_loaded || !UserSettings.IsReady)
		{
			return;
		}
		GraphicsOptions.s_loaded = true;
		for (int i = 0; i < GraphicsOptions.s_all.Length; i++)
		{
			GraphicsOptions.s_all[i].Load();
		}
		GraphicsOptions.RaiseChanged();
	}

	// Option changes are written to Settings.xml in one go a moment after the
	// last change (dragging a slider would otherwise rewrite the file every
	// event). Called by DesktopGraphicsPipeline every frame and on quit.
	public static void FlushIfDue(bool force)
	{
		if (!GraphicsOptions.s_dirty || !UserSettings.IsReady)
		{
			return;
		}
		if (!force && Time.unscaledTime - GraphicsOptions.s_lastChangeTime < 0.5f)
		{
			return;
		}
		GraphicsOptions.s_dirty = false;
		for (int i = 0; i < GraphicsOptions.s_all.Length; i++)
		{
			GraphicsOptions.s_all[i].Flush();
		}
	}

	private static int SnapMsaa(int value)
	{
		if (value >= 8)
		{
			return 8;
		}
		if (value >= 4)
		{
			return 4;
		}
		if (value >= 2)
		{
			return 2;
		}
		return 0;
	}

	private static void RaiseChanged()
	{
		if (!GraphicsOptions.s_suppressEvents && GraphicsOptions.Changed != null)
		{
			GraphicsOptions.Changed();
		}
	}

	private static bool s_loaded;

	private static bool s_suppressEvents;

	private static bool s_dirty;

	private static float s_lastChangeTime;

	private static readonly Option<int> s_msaa = new Option<int>("rs_gfx_msaa", 4);

	// Supersampling defaults to on for desktops. On phones the panel is already
	// ~460 ppi, so 1.5x supersampling is invisible while costing battery and heat;
	// it stays available but starts off there.
	private static readonly Option<bool> s_ssaa = new Option<bool>("rs_gfx_ssaa", DeviceInfo.IsDesktop);

	private static readonly Option<float> s_ssaaScale = new Option<float>("rs_gfx_ssaa_scale", 1.5f);

	// RCAS restores detail lost when the art (drawn for 768 px tall screens)
	// is magnified. On tablets (~260 ppi, ~2.7x magnification on a 13" iPad)
	// that blur is visible and sharpening pays off. On ~460 ppi phones the
	// blur is at the limit of what the eye resolves, so the extra full-screen
	// pass would only cost battery; it stays available but starts off there.
	private static readonly Option<bool> s_rcas = new Option<bool>("rs_gfx_rcas", DeviceInfo.IsDesktop || (Screen.dpi > 0f && Screen.dpi < 350f));

	private static readonly Option<float> s_rcasStops = new Option<float>("rs_gfx_rcas_stops", DefaultRcasStops);

	private static readonly Option<bool> s_bicubic = new Option<bool>("rs_gfx_bicubic", true);

	private static readonly Option<bool> s_physicsInterpolation = new Option<bool>("rs_gfx_physics_interpolation", true);

	private static readonly Option<bool> s_sharpText = new Option<bool>("rs_gfx_sharp_text", true);

	private static readonly Option<bool> s_vsync = new Option<bool>("rs_gfx_vsync", true);

	private static readonly Option<int> s_frameRateCap = new Option<int>("rs_gfx_frame_cap", 0);

	private static readonly Option<float> s_musicVolume = new Option<float>("rs_audio_music_volume", 1f);

	private static readonly Option<float> s_sfxVolume = new Option<float>("rs_audio_sfx_volume", 1f);

	private static readonly Option<bool> s_cartoonCursor = new Option<bool>("rs_cartoon_cursor", false);

	private static readonly IOption[] s_all = new IOption[]
	{
		GraphicsOptions.s_msaa,
		GraphicsOptions.s_ssaa,
		GraphicsOptions.s_ssaaScale,
		GraphicsOptions.s_rcas,
		GraphicsOptions.s_rcasStops,
		GraphicsOptions.s_bicubic,
		GraphicsOptions.s_physicsInterpolation,
		GraphicsOptions.s_sharpText,
		GraphicsOptions.s_vsync,
		GraphicsOptions.s_frameRateCap,
		GraphicsOptions.s_musicVolume,
		GraphicsOptions.s_sfxVolume,
		GraphicsOptions.s_cartoonCursor
	};

	private interface IOption
	{
		void Load();

		void Reset();

		void Flush();
	}

	private sealed class Option<T> : IOption where T : IEquatable<T>
	{
		public Option(string key, T defaultValue)
		{
			this.m_key = key;
			this.m_default = defaultValue;
			this.m_value = defaultValue;
		}

		public T Value
		{
			get
			{
				GraphicsOptions.EnsureLoaded();
				return this.m_value;
			}
			set
			{
				GraphicsOptions.EnsureLoaded();
				if (this.m_value.Equals(value))
				{
					return;
				}
				this.m_value = value;
				this.m_dirty = true;
				GraphicsOptions.s_dirty = true;
				GraphicsOptions.s_lastChangeTime = Time.unscaledTime;
				GraphicsOptions.RaiseChanged();
			}
		}

		public void Load()
		{
			object obj;
			if (typeof(T) == typeof(bool))
			{
				obj = UserSettings.GetBool(this.m_key, (bool)(object)this.m_default);
			}
			else if (typeof(T) == typeof(int))
			{
				obj = UserSettings.GetInt(this.m_key, (int)(object)this.m_default);
			}
			else
			{
				obj = UserSettings.GetFloat(this.m_key, (float)(object)this.m_default);
			}
			this.m_value = (T)obj;
		}

		public void Reset()
		{
			this.Value = this.m_default;
		}

		public void Flush()
		{
			if (!this.m_dirty || !UserSettings.IsReady)
			{
				return;
			}
			this.m_dirty = false;
			object value = this.m_value;
			if (value is bool)
			{
				UserSettings.SetBool(this.m_key, (bool)value);
			}
			else if (value is int)
			{
				UserSettings.SetInt(this.m_key, (int)value);
			}
			else
			{
				UserSettings.SetFloat(this.m_key, (float)value);
			}
		}

		private readonly string m_key;

		private readonly T m_default;

		private T m_value;

		private bool m_dirty;
	}
}
