namespace RiseAndSwine.Modding
{
	/// <summary>
	/// The ambient sound a level loops while it is played
	/// (<see cref="LevelDefinition.Ambient" />). Each value names one of the
	/// game's ambient loops; <see cref="None" /> plays none.
	/// </summary>
	/// <remarks>
	/// Definition assets store the number: append members, never reorder or
	/// renumber them.
	/// </remarks>
	public enum LevelAmbient
	{
		/// <summary>No ambient sound.</summary>
		None = 0,

		/// <summary>The jungle loop.</summary>
		Jungle = 1,

		/// <summary>The plateau loop.</summary>
		Plateau = 2,

		/// <summary>The cave loop, which every dark level also plays.</summary>
		Cave = 3,

		/// <summary>The night loop.</summary>
		Night = 4,

		/// <summary>The morning loop, played over the forest background.</summary>
		Morning = 5,

		/// <summary>The Halloween loop.</summary>
		Halloween = 6,

		/// <summary>The Maya loop.</summary>
		Maya = 7,
	}
}
