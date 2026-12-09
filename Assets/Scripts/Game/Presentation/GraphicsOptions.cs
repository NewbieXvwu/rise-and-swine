using System;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	// Persistent player options added by the desktop / quality work, stored through
	// UserSettings (Settings.xml). Values are read lazily: UserSettings is a spawned
	// singleton, so until its Awake() has run the defaults are used, and they are
	// re-read once the file is available. Every change raises Changed so the
	// systems that depend on an option (render pipeline, audio, text, cursor...)
	// apply it immediately (see GameOptionsRuntime).
	public static class GraphicsOptions
	{
		// MSAA sample counts a stored value snaps down to (besides 2 and off).
		private const int Msaa8x = 8;

		private const int Msaa4x = 4;

		public static event Action Changed;

		public static readonly int[] MsaaChoices = new int[] { 0, 2, 4, 8 };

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

		// Desktop-only: phones have no settings panel, and the counter would only
		// cost frames there. The stored value is ignored on mobile so a Settings.xml
		// copied from a desktop machine cannot turn it on.
		public static bool ShowFps
		{
			get { return DeviceInfo.IsDesktop && GraphicsOptions.s_showFps.Value; }
			set { GraphicsOptions.s_showFps.Value = DeviceInfo.IsDesktop && value; }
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
			if (value >= Msaa8x)
			{
				return Msaa8x;
			}
			if (value >= Msaa4x)
			{
				return Msaa4x;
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

		// Without a domain reload, put back what the type initializer set. The
		// option defaults read the device (Screen.dpi), so the reset must not
		// run the initializers before the game first uses the options: it is
		// registered once the type is initialized.
		static GraphicsOptions()
		{
			StaticState.ResetOnPlay(() =>
			{
				GraphicsOptions.Changed = null;
				GraphicsOptions.s_loaded = false;
				GraphicsOptions.s_suppressEvents = false;
				GraphicsOptions.s_dirty = false;
				GraphicsOptions.s_lastChangeTime = 0f;
				for (int i = 0; i < GraphicsOptions.s_all.Length; i++)
				{
					GraphicsOptions.s_all[i].Unload();
				}
			});
		}

		private static bool s_loaded;

		private static bool s_suppressEvents;

		private static bool s_dirty;

		private static float s_lastChangeTime;

		private static readonly Option<int> s_msaa = new Option<int>(SettingsKeys.GfxMsaa, 4);

		// RCAS restores detail lost when the art (drawn for 768 px tall screens)
		// is magnified. On tablets (~260 ppi, ~2.7x magnification on a 13" iPad)
		// that blur is visible and sharpening pays off. On ~460 ppi phones the
		// blur is at the limit of what the eye resolves, so the extra full-screen
		// pass would only cost battery; it stays available but starts off there.
		private static readonly Option<bool> s_rcas = new Option<bool>(SettingsKeys.GfxRcas, DeviceInfo.IsDesktop || (Screen.dpi > 0f && Screen.dpi < 350f));

		private static readonly Option<float> s_rcasStops = new Option<float>(SettingsKeys.GfxRcasStops, DefaultRcasStops);

		private static readonly Option<bool> s_bicubic = new Option<bool>(SettingsKeys.GfxBicubic, true);

		private static readonly Option<bool> s_physicsInterpolation = new Option<bool>(SettingsKeys.GfxPhysicsInterpolation, true);

		private static readonly Option<bool> s_showFps = new Option<bool>(SettingsKeys.OverlayFps, false);

		private static readonly Option<bool> s_vsync = new Option<bool>(SettingsKeys.GfxVsync, true);

		private static readonly Option<int> s_frameRateCap = new Option<int>(SettingsKeys.GfxFrameCap, 0);

		private static readonly Option<float> s_musicVolume = new Option<float>(SettingsKeys.AudioMusicVolume, 1f);

		private static readonly Option<float> s_sfxVolume = new Option<float>(SettingsKeys.AudioSfxVolume, 1f);

		private static readonly Option<bool> s_cartoonCursor = new Option<bool>(SettingsKeys.CartoonCursor, false);

		private static readonly IOption[] s_all = new IOption[]
		{
			GraphicsOptions.s_msaa,
			GraphicsOptions.s_rcas,
			GraphicsOptions.s_rcasStops,
			GraphicsOptions.s_bicubic,
			GraphicsOptions.s_physicsInterpolation,
			GraphicsOptions.s_showFps,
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

			void Unload();
		}

		private sealed class Option<T> : IOption where T : IEquatable<T>
		{
			public Option([SaveKey] string key, T defaultValue)
			{
				m_key = key;
				m_default = defaultValue;
				m_value = defaultValue;
			}

			public T Value
			{
				get
				{
					GraphicsOptions.EnsureLoaded();
					return m_value;
				}
				set
				{
					GraphicsOptions.EnsureLoaded();
					if (m_value.Equals(value))
					{
						return;
					}
					m_value = value;
					m_dirty = true;
					GraphicsOptions.s_dirty = true;
					GraphicsOptions.s_lastChangeTime = Time.unscaledTime;
					GraphicsOptions.RaiseChanged();
				}
			}

			public void Load()
			{
				object loadedValue;
				if (typeof(T) == typeof(bool))
				{
					loadedValue = UserSettings.GetBool(m_key, (bool)(object)m_default);
				}
				else if (typeof(T) == typeof(int))
				{
					loadedValue = UserSettings.GetInt(m_key, (int)(object)m_default);
				}
				else
				{
					loadedValue = UserSettings.GetFloat(m_key, (float)(object)m_default);
				}
				m_value = (T)loadedValue;
			}

			public void Reset()
			{
				Value = m_default;
			}

			// Back to the state the constructor left, without raising Changed.
			public void Unload()
			{
				m_value = m_default;
				m_dirty = false;
			}

			public void Flush()
			{
				if (!m_dirty || !UserSettings.IsReady)
				{
					return;
				}
				m_dirty = false;
				object currentValue = m_value;
				if (currentValue is bool)
				{
					UserSettings.SetBool(m_key, (bool)currentValue);
				}
				else if (currentValue is int)
				{
					UserSettings.SetInt(m_key, (int)currentValue);
				}
				else
				{
					UserSettings.SetFloat(m_key, (float)currentValue);
				}
			}

			private readonly string m_key;

			private readonly T m_default;

			private T m_value;

			private bool m_dirty;
		}
	}
}
