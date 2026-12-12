using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// The boundary of `LegacyPartType`, the frozen enum of the part integers. I2
/// (the resource IDs note) moved the game to `ResourceId`; since I2-6 the enum
/// is left only where old data or old code is read: the table between the
/// enum and resource IDs, contraption XML, the types whose serialized fields
/// still hold the integer (until I2-7b), the parsing of `PartOrder.bytes` and
/// the app config, SimHost, the cheat menu (`part_MAX`) and the enum
/// overloads of the sandbox part counts it calls.
/// `known-part-type-uses.txt` lists those files, how many references each
/// has and why. It is a fixed boundary: a reference in any other file is an
/// error, no count may grow, and `--update-snapshots` only lowers counts and
/// drops files that no longer name the enum; it never adds a file or raises
/// a count. Against a Git base, no file may allow more than the base allowed.
/// The references are counted in `Assets/Scripts`, `Assets/Editor` and
/// `Assets/Tests`, in every `#if` branch. A reference is a name Roslyn binds
/// to the enum type, however it is written (`LegacyPartType`, a `using`
/// alias, `nameof`, a documentation `cref`, Unicode escapes); a value of the
/// type that never names it (`m_partType`) is not one. The files of the table, the IDs taken from it and the test
/// support that checks against the enum (Boundary) may name it without limit;
/// each is pinned by its path and must declare exactly its one type at top
/// level, or it is counted like any other file.
/// </summary>
internal static class PartTypeUses
{
	public const string ListPath = "tools/namecheck/known-part-type-uses.txt";

	/// <summary>The enum's name without its namespace, as the checks find it.</summary>
	public const string EnumName = "LegacyPartType";

	private const string PartTypeName = EnumName;

	// The files that may reference the enum without limit, with the one
	// top-level type each must declare: the table, the IDs taken from it, the
	// table's test support, which has to name the enum to check the table, and
	// the part registry's, which keeps copies of the lookups by part type it
	// replaced to check the new ones against.
	public static readonly (string Path, string Type)[] Boundary =
	{
		("Assets/Scripts/Game/Parts/LegacyPartIds.cs", "RiseAndSwine.Parts.LegacyPartIds"),
		("Assets/Scripts/Game/Parts/PartIds.cs", "RiseAndSwine.Parts.PartIds"),
		("Assets/Scripts/Game/TestSupport/LegacyPartIdsTestSupport.cs", "RiseAndSwine.TestSupport.LegacyPartIdsTestSupport"),
		("Assets/Scripts/Game/TestSupport/PartRegistryTestSupport.cs", "RiseAndSwine.TestSupport.PartRegistryTestSupport"),
	};

	public static void Run(string root, CodeModel model, string? baseRef, bool update, List<string> problems)
	{
		if (model.ByNameWithoutNamespace(PartTypeName) is not { IsEnum: true } partType)
		{
			problems.Add($"Assets/Scripts: enum {PartTypeName} not found; {ListPath} lists its boundary (update {nameof(PartTypeUses)}.{nameof(EnumName)} if it moved)");
			return;
		}
		var uses = Uses(root, model, partType, problems, out var groups);
		var path = Path.Combine(root, ListPath);
		if (!File.Exists(path))
		{
			problems.Add($"{ListPath}: missing");
			return;
		}
		var allowed = Parse(File.ReadAllLines(path), ListPath, requireReason: true, problems);
		if (update)
		{
			// Lower the counts to the uses and drop the files without any,
			// following the files Git saw move; never add or raise anything.
			var moves = baseRef != null ? StyleChecks.Renames(root, baseRef) : new Dictionary<string, string>();
			var lowered = new Dictionary<string, (int Count, string Reason)>(StringComparer.Ordinal);
			foreach (var (file, entry) in allowed)
			{
				var current = File.Exists(Path.Combine(root, file)) ? file : moves.GetValueOrDefault(file, file);
				var count = Math.Min(entry.Count, uses[current].Count());
				if (count > 0)
				{
					lowered[current] = (count, entry.Reason);
				}
			}
			File.WriteAllText(path,
				"# path|count|reason: the files that may name LegacyPartType, how often, and why (resource IDs note, I2-6).\n" +
				"# A fixed boundary: no file joins it and no count grows. `--update-snapshots` only lowers counts and drops files.\n" +
				string.Concat(lowered.OrderBy(entry => entry.Key, StringComparer.Ordinal)
					.Select(entry => $"{entry.Key}|{entry.Value.Count.ToString(CultureInfo.InvariantCulture)}|{entry.Value.Reason}\n")),
				new System.Text.UTF8Encoding(false));
			allowed = lowered;
		}
		foreach (var group in uses.OrderBy(group => group.Key, StringComparer.Ordinal))
		{
			if (!allowed.TryGetValue(group.Key, out var entry))
			{
				foreach (var line in group)
				{
					problems.Add($"{group.Key}:{line}: references {PartTypeName} outside its boundary ({group.Count()} in the file); only the files {ListPath} lists may, and the boundary does not grow");
				}
			}
			else if (group.Count() > entry.Count)
			{
				foreach (var line in group)
				{
					problems.Add($"{group.Key}:{line}: references {PartTypeName} ({group.Count()} in the file, {entry.Count} allowed by {ListPath}); the boundary's counts do not grow");
				}
			}
		}
		foreach (var (file, entry) in allowed.OrderBy(entry => entry.Key, StringComparer.Ordinal))
		{
			var remaining = uses[file].Count();
			if (remaining < entry.Count)
			{
				problems.Add($"{ListPath}: {file} {entry.Count} → {remaining}; update the list with --update-snapshots");
			}
		}
		// No file may allow more than the base allowed it (under its old path
		// when the file moved), except that the files of one partial type
		// share their allowance, so a class split into partial files takes its
		// uses along (H3g). Without a list in the base there is nothing to
		// compare with. A base from before I2-6 has no reasons.
		if (baseRef != null && StyleChecks.ReadGitBaseline(root, baseRef, ListPath) is { } baseLines)
		{
			var moves = StyleChecks.Renames(root, baseRef);
			var previous = new Dictionary<string, int>(StringComparer.Ordinal);
			foreach (var (file, entry) in Parse(baseLines, $"{baseRef}:{ListPath}", requireReason: false, problems))
			{
				previous[moves.GetValueOrDefault(file, file)] = entry.Count;
			}
			foreach (var (file, entry) in allowed.OrderBy(entry => entry.Key, StringComparer.Ordinal))
			{
				if (entry.Count > previous.GetValueOrDefault(file)
					&& !PartialGroups.WithinGroup(groups, file, path => allowed.TryGetValue(path, out var value) ? value.Count : 0,
						previous.GetValueOrDefault, out var now, out var before, out var members))
				{
					problems.Add($"{ListPath}: the list grew for {file} ({previous.GetValueOrDefault(file)} → {entry.Count}); the boundary does not grow"
						+ (members.Count == 0 ? "" : $" (the files of its partial type, {string.Join(", ", members)}, together: {before} → {now})"));
				}
			}
		}
	}

	// The line of every reference, by file: the scripts with Assets/Editor and
	// Assets/Tests, each file in every combination of the symbols its #if
	// directives test (PhysicsQueryChecks.SymbolSets), so Editor-only and
	// platform code counts. A reference is counted once by its position. A
	// Boundary file is skipped when, across all those combinations (the test
	// support is Editor-only), its top-level types are exactly its own one.
	private static ILookup<string, int> Uses(string root, CodeModel model, ModelType partType, List<string> problems,
		out Dictionary<string, IReadOnlyList<string>> groups)
	{
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var others = new[] { "Editor", "Tests" }
			.Select(dir => Path.Combine(root, "Assets", dir))
			.Where(Directory.Exists)
			.SelectMany(dir => Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
			.OrderBy(path => path, StringComparer.Ordinal)
			.Select(path => Sources.Parse(Sources.Read(path), options, path));
		var trees = model.SyntaxTrees.Concat(others).ToArray();
		var files = trees.Select(tree => (File: CodeModel.Relative(root, tree.FilePath), Tree: tree)).ToArray();
		// The style ratchet owns the plans and reports a problem in one; here a
		// refused plan only leaves its helper file out of the group, as there.
		groups = PartialGroups.Of(files, MovePlans.Helpers(root, files, null));
		var compilation = CSharpCompilation.Create("PartTypeUses", trees,
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		var uses = new List<(string File, int Line)>();
		var seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (var tree in trees)
		{
			var text = tree.GetText().ToString();
			var file = CodeModel.Relative(root, tree.FilePath);
			if (Boundary.Where(entry => entry.Path == file).Select(entry => entry.Type).FirstOrDefault() is { } boundaryType)
			{
				seen.Add(file);
				var declared = PhysicsQueryChecks.SymbolSets(text)
					.SelectMany(symbols => TopLevelTypes(CSharpSyntaxTree.ParseText(text, options.WithPreprocessorSymbols(symbols), tree.FilePath)))
					.ToHashSet(StringComparer.Ordinal);
				if (declared.SetEquals(new[] { boundaryType }))
				{
					continue;
				}
				problems.Add($"{file}: a {PartTypeName} boundary file must declare {boundaryType} and no other top-level type, but declares {string.Join(", ", declared.Order(StringComparer.Ordinal))}; its references are counted");
			}
			// Every reference, an alias's included, spells the name somewhere in
			// the file, unless it spells a letter as a Unicode escape
			// (`Legacy\u0050artType`) or, in a cref, as a character reference
			// (`Legacy&#80;artType`); Roslyn reads both as the name.
			if (!text.Contains(EnumName, StringComparison.Ordinal) && !text.Contains("\\u", StringComparison.Ordinal) &&
				!text.Contains("\\U", StringComparison.Ordinal) && !text.Contains("&#", StringComparison.Ordinal))
			{
				continue;
			}
			var found = new SortedSet<(int Line, int Column)>();
			foreach (var symbols in PhysicsQueryChecks.SymbolSets(text))
			{
				var variant = symbols.Length == 0 ? tree : Sources.Parse(text, options.WithPreprocessorSymbols(symbols), tree.FilePath);
				var semantics = (variant == tree ? compilation : compilation.ReplaceSyntaxTree(tree, variant)).GetSemanticModel(variant);
				var unit = variant.GetCompilationUnitRoot();
				// The names a reference can have: the type's own and every
				// `using` alias in the file (`using PT = LegacyPartType;`).
				var names = unit.DescendantNodes().OfType<UsingDirectiveSyntax>()
					.Where(u => u.Alias != null)
					.Select(u => u.Alias!.Name.Identifier.ValueText)
					.Append(EnumName)
					.ToHashSet(StringComparer.Ordinal);
				// The code and the crefs of its documentation comments
				// (`<see cref="LegacyPartType"/>`), which name the type too.
				var crefs = unit.DescendantTrivia()
					.Select(trivia => trivia.GetStructure())
					.OfType<DocumentationCommentTriviaSyntax>()
					.SelectMany(comment => comment.DescendantNodes().OfType<CrefSyntax>());
				foreach (var name in unit.DescendantNodes().Concat(crefs.SelectMany(cref => cref.DescendantNodesAndSelf())).OfType<IdentifierNameSyntax>())
				{
					if (!names.Contains(name.Identifier.ValueText))
					{
						continue;
					}
					var info = semantics.GetSymbolInfo(name);
					var symbol = info.Symbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] : null);
					if (symbol is INamedTypeSymbol named && model.FromSymbol(named) == partType)
					{
						var position = name.GetLocation().GetLineSpan().StartLinePosition;
						found.Add((position.Line + 1, position.Character));
					}
				}
			}
			uses.AddRange(found.Select(f => (file, f.Line)));
		}
		foreach (var (path, type) in Boundary.Where(entry => !seen.Contains(entry.Path)))
		{
			problems.Add($"{path}: not found; it is the {PartTypeName} boundary file of {type} (update {nameof(PartTypeUses)}.{nameof(Boundary)} if it moved)");
		}
		return uses.ToLookup(use => use.File, use => use.Line, StringComparer.Ordinal);
	}

	// The full names of the types and delegates a file declares outside any type.
	private static IEnumerable<string> TopLevelTypes(SyntaxTree tree) =>
		tree.GetCompilationUnitRoot().DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
			.OfType<MemberDeclarationSyntax>()
			.Where(member => member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
			.Select(member => string.Join('.', member.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse()
				.Select(ns => ns.Name.ToString())
				.Append(member switch
				{
					BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
					DelegateDeclarationSyntax @delegate => @delegate.Identifier.ValueText,
					_ => "",
				})));

	// path|count|reason; a base list from before I2-6 has no reason.
	private static Dictionary<string, (int Count, string Reason)> Parse(IEnumerable<string> lines, string file, bool requireReason, List<string> problems)
	{
		var entries = new Dictionary<string, (int, string)>(StringComparer.Ordinal);
		foreach (var line in lines.Where(line => line.Length > 0 && !line.StartsWith('#')))
		{
			var columns = line.Split('|', 3);
			var reason = columns.Length == 3 ? columns[2].Trim() : "";
			if (columns.Length < 2 || columns[0].Length == 0 || (requireReason && reason.Length == 0) ||
				!int.TryParse(columns[1], NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count <= 0 ||
				!entries.TryAdd(columns[0], (count, reason)))
			{
				problems.Add($"{file}: invalid or duplicate entry (path|count|reason): {line}");
			}
		}
		return entries;
	}
}
