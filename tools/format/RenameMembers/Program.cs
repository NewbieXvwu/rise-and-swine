using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace RenameMembers;

// Renames members from a mapping file across every assembly Unity compiles,
// with the semantic model of the exact Unity compilations (see MemberRenamer
// for what it refuses).
//
//   RenameMembers list  --root REPO [--inputs SNAPSHOT | --unity-project DIR] [--allow-public] FILE...
//   RenameMembers apply --root REPO [--inputs SNAPSHOT | --unity-project DIR] [--allow-public] --mapping JSON [--write]
//   RenameMembers sites --root REPO [--inputs SNAPSHOT | --unity-project DIR]
//   RenameMembers strip-formerly-serialized-as --root REPO [--inputs SNAPSHOT | --unity-project DIR] [--write | --skip-data-check]
//   RenameMembers move-nested-type --root REPO [--inputs SNAPSHOT | --unity-project DIR] [--unlisted PATH=ASSEMBLY ...] --type NS.OUTER+INNER --new NAME [--write]
//   RenameMembers --self-test
//
// `list` prints the members declared in the given files that a batch may
// rename, as a JSON array in the mapping format with "new" empty, with
// "formerlySerializedAs" and "levelDataName" set where Unity or level data
// needs them, and a "note" (which the mapping reader ignores) on each member
// the tool would refuse whatever its new name. `apply` checks every rename in
// the mapping and, with --write and only if none is refused, edits the files.
// Before anything else both run tools/namecheck, which must pass, to learn
// which names data looks up (NameGuards); `apply` runs it again on the
// renamed sources and refuses anything it reports that it did not before.
// Without --allow-public, only private and internal members are renamed.
// `sites` prints every call that finds members by a name that is not a
// constant (ReflectionUses), the types it searches, and whether
// reflection-sites.txt lists it. The compiler inputs come from a
// compile-input snapshot (tools/format/snapshot_inputs.py): --inputs, or by
// default the one for the checkout in the current directory. Every Editor
// response file becomes a project; a reference to another response file's
// assembly becomes a reference to that project, so a member of
// Assembly-CSharp is renamed in Assembly-CSharp-Editor too.
// `strip-formerly-serialized-as` is the last step of H3c: it deletes every
// [FormerlySerializedAs] (AttributeStripper), and refuses while NameCheck
// --former-names still finds an old key in Unity's data.
// `move-nested-type` moves a nested type to the top level of its namespace
// under a new name and rewrites every use (NestedTypeMover). --unlisted adds a
// C# file the snapshot's response file of ASSEMBLY does not compile yet, such
// as one a branch stacked on unmerged work adds (compare_il.py --unlisted).
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
		{
			Console.Error.WriteLine($"renamemembers: {e.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		if (args.Length == 0 || args[0] is not ("apply" or "list" or "sites" or "strip-formerly-serialized-as" or "move-nested-type"))
			return Usage();
		string? root = null, unityProject = null, mapping = null, inputs = null, type = null, newName = null;
		var unlisted = new List<(string Path, string Assembly)>();
		var write = false;
		var allowPublic = false;
		var skipDataCheck = false;
		var files = new List<string>();
		for (var i = 1; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new InvalidDataException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--unity-project": unityProject = Path.GetFullPath(Next()); break;
				case "--mapping": mapping = Next(); break;
				case "--inputs": inputs = Next(); break;
				case "--write": write = true; break;
				case "--allow-public": allowPublic = true; break;
				case "--skip-data-check" when args[0] == "strip-formerly-serialized-as": skipDataCheck = true; break;
				case "--type" when args[0] == "move-nested-type": type = Next(); break;
				case "--new" when args[0] == "move-nested-type": newName = Next(); break;
				case "--unlisted" when args[0] == "move-nested-type":
					var value = Next();
					var equals = value.IndexOf('=');
					if (equals <= 0 || !value[..equals].EndsWith(".cs", StringComparison.Ordinal) || equals == value.Length - 1)
						throw new InvalidDataException($"--unlisted {value}: expected PATH.cs=ASSEMBLY");
					unlisted.Add((value[..equals].Replace('\\', '/'), value[(equals + 1)..]));
					break;
				default:
					if (args[0] != "list" || args[i].StartsWith('-'))
						return Usage();
					files.Add(args[i].Replace('\\', '/'));
					break;
			}
		}
		unityProject ??= CompileInputs.Resolve(inputs)
			?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one (tools/format/snapshot_inputs.py) or pass --unity-project");
		if (args[0] == "move-nested-type")
			return root == null || type == null || newName == null || mapping != null ? Usage() : MoveNestedType(root, Projects(root, unityProject, unlisted), type, newName, write);
		if (root == null || (mapping == null) == (args[0] == "apply"))
			return Usage();
		if (args[0] == "strip-formerly-serialized-as")
			return skipDataCheck && write ? Usage() : StripFormerlySerializedAs(root, Projects(root, unityProject), write, skipDataCheck);
		var sites = NameCheck.ReflectionSites.Read(root);
		if (args[0] == "sites")
			return Sites(root, Projects(root, unityProject), sites);

		var lookups = new List<(string Check, string Type, string Name)>();
		var baseline = NameCheck.Program.CheckAll(root, lookups: lookups);
		if (baseline.Count > 0)
			throw new InvalidDataException($"namecheck does not pass before the renames ({baseline.Count} problems, first: {baseline[0]}); fix that first");
		var guards = new NameGuards { Lookups = lookups, AllowPublic = allowPublic, ReflectionSites = sites };
		var projects = Projects(root, unityProject);
		if (args[0] == "list")
			return List(root, projects, guards, files);

		var renames = MemberRenameMapping.Load(mapping!);
		var result = MemberRenamer.Apply(projects, renames, guards, root);
		if (result.Problems.Count == 0)
		{
			// The data checks on the renamed sources, before anything is written.
			NameCheck.Sources.Overlay = result.Outputs.ToDictionary(o => Path.GetFullPath(o.Key), o => o.Value);
			var problems = NameCheck.Program.CheckAll(root);
			NameCheck.Sources.Overlay = null;
			result.Problems.AddRange(problems.Except(baseline).Select(p => "namecheck after the renames: " + p));
		}
		foreach (var line in result.Applied)
			Console.WriteLine(line);
		foreach (var problem in result.Problems)
			Console.WriteLine("refused: " + problem);
		Console.WriteLine($"{renames.Count} renames; {result.Outputs.Count} files changed; {result.Problems.Count} problems.");
		if (result.Problems.Count > 0)
		{
			Console.WriteLine("Nothing was written.");
			return 1;
		}
		if (write)
		{
			Write(result.Outputs);
			Console.WriteLine($"Wrote {result.Outputs.Count} files.");
		}
		return 0;
	}

	private static int Sites(string root, List<Project> projects, List<(string Member, string Call, string Reason)> listed)
	{
		var compilations = MemberRenamer.Compile(projects);
		var all = compilations.Values.SelectMany(c => NameGuards.AllTypes(c.Assembly.GlobalNamespace)).ToList();
		var uses = ReflectionUses.Find(compilations, all, root);
		var left = listed.ToList();
		foreach (var site in uses.Sites.OrderBy(s => s.Where, StringComparer.Ordinal))
		{
			var reach = site.Reach == null ? "unknown types"
				: $"{site.Reach.Count(t => t.Locations.Any(l => l.IsInSource))} game types ({string.Join(", ", site.Reach.Where(t => t.Locations.Any(l => l.IsInSource)).Take(3).Select(t => t.Name))}{(site.Reach.Count > 3 ? ", ..." : "")})";
			var entry = left.FindIndex(l => l.Member == site.Member && l.Call == site.Call);
			var status = entry < 0 ? "NOT LISTED" : "listed: " + left[entry].Reason;
			if (entry >= 0)
				left.RemoveAt(entry);
			Console.WriteLine($"{site.Member}\t{site.Call}\t{site.Where}\t{reach}\t{status}");
		}
		foreach (var stale in left)
			Console.WriteLine($"stale entry in reflection-sites.txt: {stale.Member}\t{stale.Call}");
		return 0;
	}

	// --skip-data-check (never with --write) shows what would be deleted
	// while the data still has old keys: a dry run.
	private static int StripFormerlySerializedAs(string root, List<Project> projects, bool write, bool skipDataCheck)
	{
		var problems = new List<string>();
		var model = NameCheck.FormerNames.LoadModel(root, problems);
		var remaining = NameCheck.FormerNames.Find(root, model, problems);
		if (skipDataCheck)
			Console.WriteLine($"dry run: Unity's data still holds {remaining.Hits.Count} old keys; not checked");
		else if (problems.Count > 0 || remaining.Hits.Count > 0 || remaining.Unresolved.Count > 0)
		{
			Console.WriteLine($"refused: Unity's data still holds {remaining.Hits.Count} old keys ({remaining.Unresolved.Count} prefab modifications unresolved, "
				+ $"{problems.Count} problems); run NameCheck --former-names, and reserialize first");
			return 1;
		}
		var modelled = NameCheck.FormerNames.ModelledSources(root, model);
		var result = AttributeStripper.Strip(projects, path => modelled.Contains(NameCheck.CodeModel.Relative(root, path)));
		// The verifier and this tool must agree on each attribute (file, line,
		// name), not only on how many there are.
		result.Problems.AddRange(AttributeStripper.Disagreements(
			NameCheck.FormerNames.Attributes(root, model).Select(a => (a.File, a.Line, a.Old)),
			result.Found.Select(f => (NameCheck.CodeModel.Relative(root, f.File), f.Line, f.Old))));
		foreach (var problem in result.Problems)
			Console.WriteLine("refused: " + problem);
		Console.WriteLine($"{result.Attributes} attributes and {result.Usings} usings in {result.Outputs.Count} files.");
		if (result.Problems.Count > 0)
		{
			Console.WriteLine("Nothing was written.");
			return 1;
		}
		if (write)
		{
			Write(result.Outputs);
			Console.WriteLine($"Wrote {result.Outputs.Count} files.");
		}
		return 0;
	}

	private static int MoveNestedType(string root, List<Project> projects, string type, string newName, bool write)
	{
		var result = NestedTypeMover.Apply(projects, type, newName);
		foreach (var line in result.Applied)
			Console.WriteLine(line);
		foreach (var problem in result.Problems)
			Console.WriteLine("refused: " + problem);
		foreach (var path in result.Outputs.Keys.Order(StringComparer.Ordinal))
			Console.WriteLine("changes " + Path.GetRelativePath(root, path).Replace('\\', '/'));
		Console.WriteLine($"{result.Outputs.Count} files changed; {result.Problems.Count} problems.");
		if (result.Problems.Count > 0)
		{
			Console.WriteLine("Nothing was written.");
			return 1;
		}
		if (write)
		{
			Write(result.Outputs);
			Console.WriteLine($"Wrote {result.Outputs.Count} files.");
		}
		return 0;
	}

	private static void Write(Dictionary<string, string> outputs)
	{
		foreach (var (path, text) in outputs)
		{
			var original = File.ReadAllBytes(path);
			var bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
			var bytes = Encoding.UTF8.GetBytes(text);
			File.WriteAllBytes(path, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
		}
	}

	private static int Usage()
	{
		Console.Error.WriteLine("usage: RenameMembers list  --root REPO [--inputs SNAPSHOT | --unity-project DIR] [--allow-public] FILE...");
		Console.Error.WriteLine("       RenameMembers apply --root REPO [--inputs SNAPSHOT | --unity-project DIR] [--allow-public] --mapping JSON [--write]");
		Console.Error.WriteLine("       RenameMembers sites --root REPO [--inputs SNAPSHOT | --unity-project DIR]");
		Console.Error.WriteLine("       RenameMembers strip-formerly-serialized-as --root REPO [--inputs SNAPSHOT | --unity-project DIR] [--write | --skip-data-check]");
		Console.Error.WriteLine("       RenameMembers move-nested-type --root REPO [--inputs SNAPSHOT | --unity-project DIR] [--unlisted PATH=ASSEMBLY ...] --type NS.OUTER+INNER --new NAME [--write]");
		Console.Error.WriteLine("       RenameMembers --self-test");
		return 2;
	}

	// A mapping entry for every field, property, method and event declared in
	// the files, in declaration order.
	private static int List(string root, List<Project> projects, NameGuards guards, List<string> files)
	{
		var compilations = MemberRenamer.Compile(projects);
		var entries = new List<ListedMember>();
		foreach (var project in projects)
		{
			var compilation = compilations[project.Name];
			foreach (var tree in project.Trees.Where(t => files.Contains(Path.GetRelativePath(root, t.FilePath).Replace('\\', '/'))))
			{
				var model = compilation.GetSemanticModel(tree);
				foreach (var node in tree.GetRoot().DescendantNodes())
				{
					var symbol = node switch
					{
						VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } variable => model.GetDeclaredSymbol(variable),
						PropertyDeclarationSyntax or MethodDeclarationSyntax or EventDeclarationSyntax => model.GetDeclaredSymbol(node),
						_ => null,
					};
					if (symbol == null || symbol.ContainingType.TypeKind == TypeKind.Enum || symbol is IMethodSymbol { MethodKind: not MethodKind.Ordinary }
						|| (!guards.AllowPublic && symbol.DeclaredAccessibility is not (Accessibility.Private or Accessibility.Internal or Accessibility.ProtectedAndInternal)))
						continue;
					var serialized = symbol is IFieldSymbol field && NameGuards.IsUnitySerialized(field);
					var level = symbol is IFieldSymbol or IPropertySymbol && guards.LevelDataNames(symbol, compilations);
					var entry = new MemberRename(project.Name, symbol.GetDocumentationCommentId()!, "", serialized, level);
					var note = MemberRenamer.CheckMember(compilations, entry, out _)
						?? guards.Check(entry with { New = entry.Old + "\u0001" }, symbol, compilations, root, probe: true);
					entries.Add(new ListedMember(entry.Assembly, entry.Member, "", serialized, level, note));
				}
			}
		}
		Console.WriteLine(JsonSerializer.Serialize(entries, new JsonSerializerOptions
		{
			WriteIndented = true,
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
			Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		}));
		return 0;
	}

	// A member as `list` prints it; Note says why it would be refused.
	private sealed record ListedMember(string Assembly, string Member, string New, bool FormerlySerializedAs, bool LevelDataName, string? Note);

	// One project per Editor response file, with the sources read from the
	// repository, and the unlisted files added to their assemblies'.
	private static List<Project> Projects(string root, string unityProject, IReadOnlyList<(string Path, string Assembly)>? unlisted = null)
	{
		unlisted ??= Array.Empty<(string, string)>();
		var rsps = CompileInputs.Rsps(unityProject);
		var names = rsps.Select(r => Path.GetFileNameWithoutExtension(r)).ToHashSet(StringComparer.Ordinal);
		var projects = new List<Project>();
		foreach (var rsp in rsps)
		{
			var sources = new List<string>();
			var references = new List<MetadataReference>();
			var projectReferences = new List<string>();
			var defines = new List<string>();
			var nowarn = new List<string>();
			string? langVersion = null;
			var unsafeCode = false;
			foreach (var raw in File.ReadAllLines(rsp))
			{
				var line = raw.Trim();
				var colon = line.IndexOf(':');
				var key = colon > 0 ? line[..colon].TrimStart('-', '/').ToLowerInvariant() : "";
				var value = colon > 0 ? line[(colon + 1)..].Trim('"') : "";
				if (key is "r" or "reference")
				{
					var path = Path.IsPathRooted(value) ? value : Path.Combine(unityProject, value);
					var assembly = Path.GetFileName(path);
					assembly = assembly.EndsWith(".ref.dll", StringComparison.Ordinal) ? assembly[..^8] : Path.GetFileNameWithoutExtension(assembly);
					if (names.Contains(assembly))
						projectReferences.Add(assembly);
					else
						references.Add(MetadataReference.CreateFromFile(path));
				}
				else if (key is "define" or "d")
					defines.AddRange(value.Split(';', StringSplitOptions.RemoveEmptyEntries));
				else if (key == "nowarn")
					nowarn.AddRange(value.Split(',', ';').Select(v => v.Trim()).Where(v => v.Length > 0).Select(v => v.All(char.IsDigit) ? "CS" + v.PadLeft(4, '0') : v));
				else if (key == "langversion")
					langVersion = value;
				else if (line is "/unsafe+" or "-unsafe+" or "/unsafe" or "-unsafe")
					unsafeCode = true;
				else if (!line.StartsWith('-') && !line.StartsWith('/') && line.Trim('"').EndsWith(".cs", StringComparison.Ordinal))
					sources.Add(line.Trim('"'));
			}
			var assemblyName = Path.GetFileNameWithoutExtension(rsp);
			foreach (var (path, _) in unlisted.Where(u => u.Assembly == assemblyName))
			{
				if (sources.Contains(path))
					throw new InvalidDataException($"--unlisted {path}: {assemblyName}.rsp already compiles it");
				sources.Add(path);
			}
			var missing = sources.Where(s => !File.Exists(Path.Combine(root, s))).ToList();
			if (missing.Count > 0)
				throw new InvalidDataException($"{Path.GetFileName(rsp)} lists files this checkout does not have ({missing[0]}); use the snapshot of this revision");
			var options = new CSharpParseOptions(
				LanguageVersionFacts.TryParse(langVersion ?? "default", out var version) ? version : LanguageVersion.Default,
				DocumentationMode.Parse, SourceCodeKind.Regular, defines);
			var trees = sources.Select(s => CSharpSyntaxTree.ParseText(
				File.ReadAllText(Path.Combine(root, s)), options, Path.Combine(root, s), Encoding.UTF8)).ToList();
			var compilationOptions = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: unsafeCode)
				.WithSpecificDiagnosticOptions(nowarn.Select(id => KeyValuePair.Create(id, ReportDiagnostic.Suppress)));
			projects.Add(new Project(Path.GetFileNameWithoutExtension(rsp), trees, references, projectReferences, compilationOptions));
		}
		foreach (var (path, assembly) in unlisted.Where(u => !names.Contains(u.Assembly)))
			throw new InvalidDataException($"--unlisted {path}: no response file builds {assembly}");
		var tracked = projects.SelectMany(p => p.Trees).Select(t => Path.GetRelativePath(root, t.FilePath).Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
		foreach (var file in TrackedSources(root).Where(f => !tracked.Contains(f)))
			throw new InvalidDataException($"no response file compiles {file}; use the snapshot of this revision");
		return projects;
	}

	private static IEnumerable<string> TrackedSources(string root)
	{
		var start = new System.Diagnostics.ProcessStartInfo("git", "ls-files -z -- Assets/*.cs")
		{
			WorkingDirectory = root,
			RedirectStandardOutput = true,
		};
		using var process = System.Diagnostics.Process.Start(start)!;
		var output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		return output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
	}
}
