namespace RiseAndSwine.Saves
{
	/// <summary>
	/// Every key of Settings.xml (UserSettings). The text is the save format:
	/// never edit it. tools/namecheck allows only string literals in the
	/// constants and only literals, parameters and concatenation in the key
	/// families.
	/// </summary>
	public static class SettingsKeys
	{
		public const string AudioMuted = "AudioMuted";
		public const string MusicVolume = "MusicVolume";
		public const string GameMode = "game_mode";
		public const string CurrentEpisode = "CurrentEpisode";
		public const string CurrentSandboxEpisodeIndex = "CurrentSandboxEpisodeIndex";
		public const string IsEpisodeRotatorToggled = "IsEpisodeRotatorToggled";
		// Data format 3 resets the page the second episode's level selection
		// remembers (ActivePage of that scene).
		public const string Episode2LevelSelectionActivePage = "Episode2LevelSelection_active_page";
		public const string LocaleOverride = "rs_locale_override";
		public const string GfxMsaa = "rs_gfx_msaa";
		public const string GfxRcas = "rs_gfx_rcas";
		public const string GfxRcasStops = "rs_gfx_rcas_stops";
		public const string GfxBicubic = "rs_gfx_bicubic";
		public const string GfxPhysicsInterpolation = "rs_gfx_physics_interpolation";
		public const string OverlayFps = "rs_overlay_fps";
		public const string GfxVsync = "rs_gfx_vsync";
		public const string GfxFrameCap = "rs_gfx_frame_cap";
		public const string AudioMusicVolume = "rs_audio_music_volume";
		public const string AudioSfxVolume = "rs_audio_sfx_volume";
		public const string CartoonCursor = "rs_cartoon_cursor";

		/// <summary>The page a level selection or page selector scene last showed.</summary>
		public static string ActivePage(string sceneName) => sceneName + "_active_page";

		/// <summary>
		/// The skin last used for a part, by the part's save name
		/// (LegacyPartIds.SaveName): its position in the part's
		/// CustomPartInfo.PartList (CustomizationManager).
		/// </summary>
		public static string LastUsedCustomPart(SaveName part) => "LastUsed_" + part;
	}
}
