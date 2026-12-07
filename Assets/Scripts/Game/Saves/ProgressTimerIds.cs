namespace RiseAndSwine.Saves
{
	/// <summary>
	/// The fixed ids of TimeManager's timers. TimeManager records the ids in
	/// Progress.dat (ProgressKeys.TimerIds) and keys each timer's date with its
	/// id (ProgressKeys.TimerDate), so the text is the save format: never edit
	/// it. Loot crate slots name their timers with their slot key instead.
	/// </summary>
	public static class ProgressTimerIds
	{
		public const string DailyChallenge = "daily_challenge_timer";
	}
}
