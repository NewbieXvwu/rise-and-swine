using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace FindClassifier;

/// <summary>
/// `FindClassifier rewrite`: the source side of an H5 3a migration batch.
/// Each selected site, which the classifier must have marked Auto, becomes a
/// `[FormerFindPath(path)] [SerializeField] private` field of its script, and
/// the call is replaced by the field; whatever followed the call
/// (GetComponent, a member access) is kept. A `.gameObject` after the call
/// is folded into a GameObject field when every selected call of that path
/// in the type uses it, as the plan's "same type the old code used" asks.
///
/// The edit is exact and minimal: the call's text is replaced, the fields
/// are inserted after the type's last field (or before its closing brace),
/// a using is added only when missing, and nothing else in the file moves.
/// Each field is also added to the manifest FindMigrations.txt, which the
/// name guard and `check-migrations` compare with the code. The prefabs are
/// written by the Editor tool FindMigration, which reads the attribute;
/// until it has run, the fields are empty.
///
/// The rewrite refuses, and writes nothing, when a selected site is not
/// Auto, when it is a kind this rewrite does not handle (GameObject.Find, a
/// chained Find, a Find whose result is the receiver of another Find, also
/// through `.gameObject.transform`, Editor-only code, a script a scene uses),
/// when a field name cannot be chosen without clashing, or when the
/// rewritten files bind differently from the originals (a new compiler
/// diagnostic against the Unity stub).
/// </summary>
internal static class Rewrite
{
	public sealed record Migrated(Result Result, string Field, string FieldType);

	// The fields of one type, keyed by path, in first-use order.
	private sealed class TypeFields
	{
		public TypeDeclarationSyntax Declaration = null!;
		public List<(string Path, string Name, string Type)> Fields { get; } = new();
	}

	public static int Run(string root, IReadOnlyList<string> selectors, bool dryRun)
	{
		var code = Code.Load(root);
		var assets = Assets.Load(root);
		var results = Classifier.Classify(code, assets);
		var (edits, migrated, errors) = Plan(code, results, selectors);
		if (errors.Count == 0)
			errors.AddRange(Verify(code, edits));
		var manifest = Migrations.WithLines(root, ManifestLines(migrated));
		if (manifest == null)
			errors.Add($"{Migrations.ManifestPath}: missing; the rewrite lists every field it adds there");
		foreach (var error in errors)
			Console.Error.WriteLine($"findclassifier rewrite: {error}");
		if (errors.Count > 0)
		{
			Console.Error.WriteLine("Nothing was written.");
			return 1;
		}
		Console.WriteLine(Table(migrated));
		if (dryRun)
		{
			Console.WriteLine($"Dry run: {migrated.Count} sites in {edits.Count} files would be rewritten.");
			return 0;
		}
		foreach (var (file, text) in edits)
			Write(Path.Combine(root, file), text);
		Write(Path.Combine(root, Migrations.ManifestPath), manifest!);
		Console.WriteLine($"Rewrote {migrated.Count} sites in {edits.Count} files. Run the Editor apply (FindMigration.ApplyFromCommandLine) before using them.");
		return 0;
	}

	/// <summary>The new text of each file, the migrated sites, and why the batch is refused.</summary>
	public static (Dictionary<string, string> Edits, List<Migrated> Migrated, List<string> Errors) Plan(
		Code code, List<Result> results, IReadOnlyList<string> selectors)
	{
		var errors = new List<string>();
		var selected = new List<Result>();
		foreach (var selector in selectors)
		{
			var picked = Select(results, selector, errors);
			foreach (var result in picked)
			{
				if (!selected.Contains(result))
					selected.Add(result);
			}
		}
		// Sites whose result another Find searches under, directly or through
		// `.transform`/`.gameObject` (the classifier links them as a chain).
		var receivers = results.Select(r => r.Site.Inner).OfType<Site>().ToHashSet();
		foreach (var result in selected)
		{
			if (Unsupported(result, receivers) is { } why)
				errors.Add($"{Where(result)}: {why}");
		}
		if (selected.Count == 0 && errors.Count == 0)
			errors.Add("no site selected");
		if (errors.Count > 0)
			return (new(), new(), errors);

		selected = selected.OrderBy(r => r.Site.File, StringComparer.Ordinal).ThenBy(r => r.Site.Position).ToList();
		var types = new Dictionary<INamedTypeSymbol, TypeFields>(SymbolEqualityComparer.Default);
		var migrated = new List<Migrated>();
		var changes = new Dictionary<SyntaxTree, List<TextChange>>();
		foreach (var group in selected.GroupBy(r => (Type: r.Site.Script!, Path: r.Site.FullPath!), new SiteKey()))
		{
			var script = group.Key.Type;
			if (!types.TryGetValue(script, out var fields))
			{
				var declaration = group.First().Site.Syntax!.Ancestors().OfType<TypeDeclarationSyntax>().First();
				types[script] = fields = new TypeFields { Declaration = declaration };
			}
			var fieldType = group.All(r => r.Site.Use == "GameObject") ? "GameObject" : "Transform";
			var name = FieldName(code, script, group.Key.Path, fieldType, group.ToList(), types, errors);
			if (name == null)
				continue;
			fields.Fields.Add((group.Key.Path, name, fieldType));
			foreach (var result in group)
			{
				var invocation = result.Site.Syntax!;
				SyntaxNode replaced = invocation;
				if (fieldType == "GameObject")
				{
					while (replaced.Parent is ParenthesizedExpressionSyntax)
						replaced = replaced.Parent;
					replaced = replaced.Parent!;
				}
				Changes(changes, invocation.SyntaxTree).Add(new TextChange(replaced.Span, name));
				migrated.Add(new Migrated(result, name, fieldType));
			}
		}
		if (errors.Count > 0)
			return (new(), new(), errors);

		foreach (var (_, fields) in types)
			AddFields(changes, fields);
		var edits = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var (tree, list) in changes)
			edits[tree.FilePath] = tree.GetText().WithChanges(list.OrderBy(c => c.Span.Start)).ToString();
		return (edits, migrated.OrderBy(m => m.Result.Site.File, StringComparer.Ordinal).ThenBy(m => m.Result.Site.Position).ToList(), errors);
	}

	// `Folder/File.cs:LINE:COLUMN` picks one site, which must be Auto;
	// anything else is a path prefix under Assets/Scripts/Game/ and picks
	// every Auto site under it.
	private static List<Result> Select(List<Result> results, string selector, List<string> errors)
	{
		var parts = selector.Split(':');
		if (parts.Length == 3 && int.TryParse(parts[1], out var line) && int.TryParse(parts[2], out var column))
		{
			var file = Code.GameFolder + parts[0];
			var site = results.FirstOrDefault(r => r.Site.File == file && r.Site.Line == line && r.Site.Column == column);
			if (site == null)
			{
				errors.Add($"{selector}: no Find site there");
				return new();
			}
			if (!site.Auto)
			{
				errors.Add($"{selector}: the classifier marked it Manual ({string.Join("; ", site.Reasons.Select(r => r.Key))}); only Auto sites are rewritten");
				return new();
			}
			return new() { site };
		}
		var prefix = Code.GameFolder + selector;
		var under = results.Where(r => r.Site.File.StartsWith(prefix, StringComparison.Ordinal)).ToList();
		if (under.Count == 0)
			errors.Add($"{selector}: no Find site under {prefix}");
		else if (!under.Any(r => r.Auto))
			errors.Add($"{selector}: no Auto site under {prefix}");
		return under.Where(r => r.Auto).ToList();
	}

	private static string? Unsupported(Result result, HashSet<Site> receivers)
	{
		var site = result.Site;
		if (!result.Auto)
			return "not Auto";
		if (site.Kind != FindKind.Transform)
			return "GameObject.Find is not rewritten yet (the field would be a scene reference)";
		if (site.Anchor != Anchor.Self)
			return "a chained Find is not rewritten yet";
		if (site.Use == "receiver of Find" || receivers.Contains(site))
			return "the result is the receiver of another Find; a chain is not rewritten yet";
		if (site.EditorOnly || site.Syntax == null || site.Script == null || site.FullPath == null)
			return "not a player-compiled call with a constant path in a component";
		// FindMigration and its name guard do not open scenes, so they could
		// neither write nor check a user there (a scene object or a prefab
		// instance in a scene).
		if (result.UserPaths.FirstOrDefault(p => p.EndsWith(".unity", StringComparison.Ordinal)) is { } scene)
			return $"a scene uses the script ({scene}); FindMigration does not write scenes yet";
		return null;
	}

	private static List<TextChange> Changes(Dictionary<SyntaxTree, List<TextChange>> changes, SyntaxTree tree)
	{
		if (!changes.TryGetValue(tree, out var list))
			changes[tree] = list = new List<TextChange>();
		return list;
	}

	// `m_` and the last segment in camelCase; if that clashes, the whole
	// path; then the field type as a suffix. A name clashes with any member
	// of the type, its base types and its subtypes (Unity serializes the
	// whole chain under one set of names), any [FormerlySerializedAs] name
	// there, a field this batch already chose, and anything the name would
	// bind to at a replaced call (a local, a parameter).
	private static string? FieldName(Code code, INamedTypeSymbol script, string path, string fieldType, List<Result> sites,
		Dictionary<INamedTypeSymbol, TypeFields> types, List<string> errors)
	{
		var taken = new HashSet<string>(StringComparer.Ordinal);
		var related = code.SelfAndSubtypes(script).ToList();
		for (var current = script.BaseType; current != null; current = current.BaseType)
			related.Add(current);
		foreach (var type in related)
		{
			foreach (var member in type.GetMembers())
			{
				taken.Add(member.Name);
				foreach (var attribute in member.GetAttributes())
				{
					if (attribute.AttributeClass?.Name is "FormerlySerializedAsAttribute" or "FormerlySerializedAs" &&
						attribute.ConstructorArguments.FirstOrDefault().Value is string old)
						taken.Add(old);
				}
			}
			if (types.TryGetValue(type, out var chosen))
				taken.UnionWith(chosen.Fields.Select(f => f.Name));
		}
		var segments = path.Split('/');
		var last = Camel(segments[^1]);
		var full = Camel(string.Join(" ", segments));
		var candidates = new List<string>();
		if (last.Length > 0)
			candidates.Add("m_" + last);
		if (full.Length > 0)
			candidates.Add("m_" + full);
		if (full.Length > 0)
			candidates.Add("m_" + full + (fieldType == "GameObject" ? "Object" : "Transform"));
		foreach (var candidate in candidates)
		{
			if (taken.Contains(candidate) || !SyntaxFacts.IsValidIdentifier(candidate))
				continue;
			if (sites.Any(r => code.Model(r.Site.Syntax!.SyntaxTree).LookupSymbols(r.Site.Syntax!.SpanStart, name: candidate).Length > 0))
				continue;
			return candidate;
		}
		errors.Add($"{Where(sites[0])}: no free field name for `{path}` (tried {string.Join(", ", candidates)})");
		return null;
	}

	// "LonePig1Star" -> "lonePig1Star", "BN_Shake" -> "bnShake",
	// "SkeletonUtility-Root" -> "skeletonUtilityRoot"; words are split at
	// every character that cannot be in an identifier.
	public static string Camel(string text)
	{
		var words = new List<string>();
		var word = new StringBuilder();
		foreach (var c in text)
		{
			if (char.IsLetterOrDigit(c))
				word.Append(c);
			else if (word.Length > 0)
			{
				words.Add(word.ToString());
				word.Clear();
			}
		}
		if (word.Length > 0)
			words.Add(word.ToString());
		var result = new StringBuilder();
		foreach (var w in words)
			result.Append(char.ToUpperInvariant(w[0])).Append(w, 1, w.Length - 1);
		var pascal = result.ToString();
		if (pascal.Length == 0)
			return "";
		// Lower the leading capitals; when a run of them is followed by a
		// lower-case letter, its last capital starts the next word
		// ("BNShake" -> "bnShake", "UI" -> "ui", "PlayerLabel" -> "playerLabel").
		var upper = 0;
		while (upper < pascal.Length && char.IsUpper(pascal[upper]))
			upper++;
		var lower = upper > 1 && upper < pascal.Length && char.IsLower(pascal[upper]) ? upper - 1 : Math.Max(upper, 1);
		var camel = pascal[..lower].ToLowerInvariant() + pascal[lower..];
		return char.IsDigit(camel[0]) ? "" : camel;
	}

	private static void AddFields(Dictionary<SyntaxTree, List<TextChange>> changes, TypeFields fields)
	{
		var declaration = fields.Declaration;
		var tree = declaration.SyntaxTree;
		var text = tree.GetText().ToString();
		var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
		var lastField = declaration.Members.OfType<FieldDeclarationSyntax>().LastOrDefault();
		int position;
		string indent;
		var block = new StringBuilder();
		if (lastField != null)
		{
			position = lastField.FullSpan.End;
			indent = Indent(text, lastField.SpanStart);
			if (!text[..position].EndsWith(newline, StringComparison.Ordinal))
				block.Append(newline);
		}
		else
		{
			position = LineStart(text, declaration.CloseBraceToken.SpanStart);
			indent = declaration.Members.Count > 0 ? Indent(text, declaration.Members[0].SpanStart) : Indent(text, declaration.CloseBraceToken.SpanStart) + "\t";
		}
		var first = lastField == null && declaration.Members.Count == 0;
		foreach (var (path, name, type) in fields.Fields)
		{
			if (!first)
				block.Append(newline);
			first = false;
			block.Append(indent).Append("[FormerFindPath(").Append(SymbolDisplay.FormatLiteral(path, quote: true)).Append(")]").Append(newline);
			block.Append(indent).Append("[SerializeField]").Append(newline);
			block.Append(indent).Append("private ").Append(type).Append(' ').Append(name).Append(';').Append(newline);
		}
		var list = Changes(changes, tree);
		list.Add(new TextChange(new TextSpan(position, 0), block.ToString()));
		foreach (var ns in new[] { "UnityEngine", "RiseAndSwine.Core" })
		{
			if (Using(declaration, ns) is { } change)
				list.Add(change);
		}
	}

	// A `using ns;` when neither a using directive nor an enclosing namespace brings ns in.
	private static TextChange? Using(TypeDeclarationSyntax declaration, string ns)
	{
		foreach (var enclosing in declaration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>())
		{
			var name = enclosing.Name.ToString();
			if (name == ns || name.StartsWith(ns + ".", StringComparison.Ordinal))
				return null;
			if (enclosing.Usings.Any(u => u.Alias == null && u.StaticKeyword.RawKind == 0 && u.Name?.ToString() == ns))
				return null;
		}
		var unit = (CompilationUnitSyntax)declaration.SyntaxTree.GetRoot();
		var plain = unit.Usings.Where(u => u.Alias == null && u.StaticKeyword.RawKind == 0 && u.GlobalKeyword.RawKind == 0).ToList();
		if (plain.Any(u => u.Name?.ToString() == ns))
			return null;
		var text = declaration.SyntaxTree.GetText().ToString();
		var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
		var line = $"using {ns};{newline}";
		var after = plain.FirstOrDefault(u => string.CompareOrdinal(u.Name?.ToString(), ns) > 0);
		if (after != null)
			return new TextChange(new TextSpan(after.SpanStart, 0), line);
		if (plain.Count > 0)
			return new TextChange(new TextSpan(plain[^1].FullSpan.End, 0), line);
		return new TextChange(new TextSpan(unit.Members.First().FullSpan.Start, 0), line + newline);
	}

	private static string Indent(string text, int position)
	{
		var start = LineStart(text, position);
		var end = start;
		while (end < text.Length && text[end] is ' ' or '\t')
			end++;
		return text[start..end];
	}

	private static int LineStart(string text, int position)
	{
		var start = position;
		while (start > 0 && text[start - 1] != '\n')
			start--;
		return start;
	}

	// The rewritten files must bind as the originals did: compiled against
	// the Unity stub, no diagnostic may appear that the original did not have.
	private static List<string> Verify(Code code, Dictionary<string, string> edits)
	{
		var errors = new List<string>();
		var (before, after) = code.CompileWith(edits);
		foreach (var file in edits.Keys)
		{
			var old = Diagnostics(before, file);
			foreach (var diagnostic in Diagnostics(after, file))
			{
				if (!old.Remove(diagnostic))
					errors.Add($"{file}: the rewrite adds a compiler diagnostic: {diagnostic}");
			}
		}
		return errors;
	}

	private static List<string> Diagnostics(CSharpCompilation compilation, string file)
	{
		var tree = compilation.SyntaxTrees.First(t => t.FilePath == file);
		return compilation.GetSemanticModel(tree).GetDiagnostics()
			.Where(d => d.Severity == DiagnosticSeverity.Error)
			.Select(d => $"{d.Id} {d.GetMessage()}")
			.ToList();
	}

	// Keeps the file's encoding: a UTF-8 BOM stays if it was there.
	private static void Write(string path, string text)
	{
		var bytes = File.ReadAllBytes(path);
		var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
		File.WriteAllText(path, text, new UTF8Encoding(bom));
	}

	/// <summary>The manifest line of each field the batch adds, as FindMigration writes it from the FieldInfo.</summary>
	public static IEnumerable<string> ManifestLines(List<Migrated> migrated) =>
		migrated.Select(m => $"{Code.MetadataName(m.Result.Site.Script!)}\t{m.Field}\t{m.Result.Site.FullPath}").Distinct();

	private static string Where(Result result) => $"{result.Site.File[Code.GameFolder.Length..]}:{result.Site.Line}:{result.Site.Column}";

	public static string Table(List<Migrated> migrated)
	{
		var text = new StringBuilder();
		text.AppendLine("| Site | Member | Path | Result used as | Field |");
		text.AppendLine("|---|---|---|---|---|");
		foreach (var m in migrated)
		{
			var site = m.Result.Site;
			text.AppendLine($"| `{Where(m.Result)}` | `{site.Type}.{site.Method}` | `{site.FullPath}` | {site.Use} | `{m.FieldType} {m.Field}` |");
		}
		return text.ToString();
	}

	private sealed class SiteKey : IEqualityComparer<(INamedTypeSymbol Type, string Path)>
	{
		public bool Equals((INamedTypeSymbol Type, string Path) x, (INamedTypeSymbol Type, string Path) y) =>
			SymbolEqualityComparer.Default.Equals(x.Type, y.Type) && x.Path == y.Path;

		public int GetHashCode((INamedTypeSymbol Type, string Path) obj) =>
			HashCode.Combine(SymbolEqualityComparer.Default.GetHashCode(obj.Type), obj.Path);
	}
}
