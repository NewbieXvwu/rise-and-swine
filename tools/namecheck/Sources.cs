namespace NameCheck;

/// <summary>
/// Reads the game's C# files. tools/format/RenameMembers runs the checks on
/// the text a rename would write before it writes anything, by putting that
/// text in Overlay (full path to text).
/// </summary>
internal static class Sources
{
	public static IReadOnlyDictionary<string, string>? Overlay { get; set; }

	public static string Read(string path)
	{
		if (Overlay != null && Overlay.TryGetValue(Path.GetFullPath(path), out var text))
		{
			return text;
		}
		return File.ReadAllText(path);
	}
}
