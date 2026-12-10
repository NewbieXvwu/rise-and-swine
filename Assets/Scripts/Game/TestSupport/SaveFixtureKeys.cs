#if UNITY_EDITOR
namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Keys the save tests invent to exercise the storage itself
	/// (SaveCompatTestSupport's golden files): one of each value type, a
	/// negative number, a fraction and text that needs escaping. The game never
	/// saves them, so they are not in the RiseAndSwine.Saves catalogues or the
	/// namecheck snapshots. tools/namecheck trusts them in TestSupport code only
	/// and rejects one with the text of a game key, which comes from its own
	/// catalogue. The text is in the committed fixtures: never edit it.
	/// </summary>
	public static class SaveFixtureKeys
	{
		// Seeded into Progress.dat and Progress.xml.
		public const string TotalStars = "totalStars";
		public const string MusicVolume = "musicVolume";
		public const string SoundEnabled = "soundEnabled";
		public const string PlayerName = "playerName";
		public const string LastLevel = "lastLevel";
		public const string NegativeValue = "negativeValue";
		public const string Ratio = "ratio";
		// Written to Settings.xml.
		public const string Volume = "volume";
		public const string Language = "language";
		public const string Fullscreen = "fullscreen";
		public const string WindowWidth = "windowWidth";
	}
}
#endif
