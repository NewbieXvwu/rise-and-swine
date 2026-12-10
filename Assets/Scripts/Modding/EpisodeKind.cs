namespace RiseAndSwine.Modding
{
	/// <summary>
	/// What kind of episode an <see cref="EpisodeDefinition" /> is. The kind
	/// decides how the game labels, unlocks and lists its levels; the rules
	/// themselves are the game's (the level and episode definitions note, I3).
	/// </summary>
	/// <remarks>
	/// The values are those of the game's own episode type, and definition
	/// assets store the number: append members, never reorder or renumber
	/// them.
	/// </remarks>
	public enum EpisodeKind
	{
		/// <summary>A main episode: pages of levels, every fifth a star level.</summary>
		Normal = 1,

		/// <summary>The sandboxes: free building, no blueprint of their own.</summary>
		Sandbox = 2,

		/// <summary>The race levels.</summary>
		Race = 3,
	}
}
