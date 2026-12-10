using NamespacePass;

namespace AssemblySplit;

// The assemblies H4d splits Assembly-CSharp into, and which file goes where.
// The first-party files follow the namespace pass's layout
// (tools/format/namespaces/layout.json): RiseAndSwine.Desktop goes to the
// Desktop assembly, every other namespace of Assets/Scripts/Game to Game. The
// vendored files stay where they are and get their own assembly. Before the
// pass a file is placed by the layout; after it, by its folder (a file moved
// from Desktop to Game after the pass counts where it is now).
public sealed class Groups
{
	public const string Game = "RiseAndSwine.Game";
	public const string Desktop = "RiseAndSwine.Desktop";
	public const string E2d = "RiseAndSwine.ThirdParty.E2d";
	public const string MentalTools = "RiseAndSwine.ThirdParty.MentalTools";
	public const string Messages = "RiseAndSwine.Messages";
	public const string Modding = "RiseAndSwine.Modding";
	public const string ModLoader = "RiseAndSwine.ModLoader";
	public const string Unplaced = "(unplaced)";

	// The split assemblies, lowest first, and what each references (Plan): the
	// target graph. Any other first-party edge must be cut first.
	public IReadOnlyList<PlannedAssembly> Plan { get; }

	private const string Vendored = "Assets/Scripts/Assembly-CSharp/";

	private readonly Dictionary<string, string> m_byPath = new(StringComparer.Ordinal);

	private readonly IReadOnlyDictionary<string, string> m_overrides;

	// overrides: file name (Foo.cs) -> planned assembly, to try a cut before
	// making it.
	public Groups(Layout layout, IReadOnlyList<PlannedAssembly> plan, IReadOnlyDictionary<string, string>? overrides = null)
	{
		Plan = plan;
		m_overrides = overrides ?? new Dictionary<string, string>();
		foreach (var (file, placed) in m_overrides)
		{
			if (!plan.Any(p => p.Name == placed))
				throw new InvalidDataException($"--place {file}={placed}: not one of {string.Join(", ", plan.Select(p => p.Name))}");
		}
		foreach (var entry in layout.Namespaces)
		{
			var group = entry.Namespace switch
			{
				"RiseAndSwine.Desktop" => Desktop,
				"RiseAndSwine.Messages" => Messages,
				"RiseAndSwine.Modding" => Modding,
				_ => Game,
			};
			foreach (var file in entry.Files)
			{
				m_byPath[file] = group;
				m_byPath[layout.NewPath(file)] = group;
			}
		}
	}

	public string Of(string path)
	{
		if (m_overrides.TryGetValue(Path.GetFileName(path), out var placed))
			return placed;
		// A planned assembly in a folder inside Game or Desktop (H5 step 2a:
		// Replay, TestSupport, SpineBake) takes that folder, as the nearest
		// asmdef does in Unity.
		if (NestedOwner(Plan, path) is { } nested)
			return nested;
		// After the pass the folder decides, as the asmdefs will.
		if (path.StartsWith("Assets/Scripts/Game/", StringComparison.Ordinal))
			return Game;
		if (path.StartsWith("Assets/Scripts/Desktop/", StringComparison.Ordinal))
			return Desktop;
		if (m_byPath.TryGetValue(path, out var group))
			return group;
		if (path.StartsWith(Vendored + "MentalTools/", StringComparison.Ordinal))
			return MentalTools;
		if (Path.GetDirectoryName(path)?.Replace('\\', '/') + "/" == Vendored && Path.GetFileName(path).StartsWith("e2d", StringComparison.Ordinal))
			return E2d;
		if (path.StartsWith("Assets/Scripts/Messages/", StringComparison.Ordinal))
			return Messages;
		if (path.StartsWith("Assets/Scripts/Modding/", StringComparison.Ordinal))
			return Modding;
		if (path.StartsWith("Assets/Scripts/ModLoader/", StringComparison.Ordinal))
			return ModLoader;
		return Unplaced;
	}

	// The planned assembly whose folder, inside Game's or Desktop's, holds
	// path most closely, or null.
	internal static string? NestedOwner(IEnumerable<PlannedAssembly> plan, string path) =>
		plan.Where(p => p.Folder.StartsWith("Assets/Scripts/Game/", StringComparison.Ordinal) || p.Folder.StartsWith("Assets/Scripts/Desktop/", StringComparison.Ordinal))
			.Where(p => path.StartsWith(p.Folder + "/", StringComparison.Ordinal))
			.MaxBy(p => p.Folder.Length)?.Name;

	public bool Allowed(string from, string to) =>
		from == to || Plan.Any(p => p.Name == from && p.References.Contains(to));
}
