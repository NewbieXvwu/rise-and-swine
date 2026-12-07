namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Session kind decided before the first scene loads and before any save file opens.
	/// </summary>
	public enum ModSessionKind
	{
		Vanilla = 0,
		Automation = 1,
		Profile = 2,
		Blocked = 3,
	}
}
