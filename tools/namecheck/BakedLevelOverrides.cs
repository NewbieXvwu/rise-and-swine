namespace NameCheck;

/// <summary>
/// The baked levels (Assets/LevelBaked) are the levels' only source since I3
/// step (d) deleted Rovio's binary level data: each record's level values are
/// prefab overrides of its template, keyed by field name. Every override must
/// still reach a serialized field by its name or a former name
/// ([FormerlySerializedAs]), or a rename would drop a level's value without a
/// word, as a renamed name in the binary data once did. FormerNames resolves
/// each override to the object it overrides and walks its path; a target or
/// segment it cannot resolve, and a key of a baked level's own components
/// that is no serialized field, is a problem. A tree without baked levels
/// (the self-test's fixture) has nothing to check.
/// </summary>
internal static class BakedLevelOverrides
{
	public const string Folder = "Assets/LevelBaked/";

	public static void Run(string root, List<string> problems)
	{
		if (!Directory.Exists(Path.Combine(root, Folder)))
		{
			return;
		}
		var own = new List<string>();
		var model = FormerNames.LoadModel(root, own);
		var result = FormerNames.Find(root, model, own, path => path.StartsWith(Folder, StringComparison.Ordinal));
		problems.AddRange(own.Where(problem => problem.StartsWith(Folder, StringComparison.Ordinal) || problem.StartsWith("Assets:", StringComparison.Ordinal)));
		problems.AddRange(result.Unresolved.Select(unresolved => $"{unresolved}: a baked level's override that reaches no serialized field; "
			+ "keep the old name with [FormerlySerializedAs] when a field is renamed"));
	}
}
