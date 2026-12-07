namespace RiseAndSwine.Saves
{
	/// <summary>
	/// Every PlayerPrefs key. The text is the save format: never edit it.
	/// tools/namecheck allows only string literals here.
	/// </summary>
	public static class PrefsKeys
	{
		// HatchManager's per-install PlayFab CustomId. PlayerPrefs already holds the
		// per-install offline progress key, so it is the natural place for it.
		public const string HatchInstallId = "hatch_install_id";
	}
}
