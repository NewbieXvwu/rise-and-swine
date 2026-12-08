using System.Text;
using System.Text.Json;
using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MoveStatics;

// Moves static members to other types and points every use at them, from a
// plan (tools/format/moves/*.json; Mover says what it does and refuses).
//
//   MoveStatics --root REPO --plan PLAN [--inputs SNAPSHOT | --unity-project DIR] [--files-from LIST]
//               [--proof-mapping OUT] [--write] [FILE...]
//   MoveStatics --self-test
//
// Each Editor response file of the compile-input snapshot makes one
// compilation; one that does not compile stops the tool. Only the files
// listed (the first-party ones) are edited. Before anything is written, every
// compilation is built again from the edited sources and must have no errors,
// and every moved member must have exactly as many uses as before. Without
// --write it prints what it would do. --proof-mapping writes the mapping
// compare_il.py --member-moves reads.
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or IOException)
		{
			Console.Error.WriteLine($"movestatics: {e.Message}");
			return 2;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		string? root = null, unityProject = null, inputs = null, planPath = null, proofMapping = null;
		var files = new HashSet<string>(StringComparer.Ordinal);
		var write = false;
		for (var i = 0; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--unity-project": unityProject = Path.GetFullPath(Next()); break;
				case "--inputs": inputs = Next(); break;
				case "--plan": planPath = Next(); break;
				case "--proof-mapping": proofMapping = Next(); break;
				case "--write": write = true; break;
				case "--files-from": files.UnionWith(File.ReadAllLines(Next()).Where(l => l.Length > 0)); break;
				default:
					if (args[i].StartsWith('-'))
						throw new ArgumentException($"unknown argument {args[i]}");
					files.Add(args[i].Replace('\\', '/'));
					break;
			}
		}
		if (root == null || planPath == null || files.Count == 0)
		{
			Console.Error.WriteLine("usage: MoveStatics --root REPO --plan PLAN [--inputs SNAPSHOT | --unity-project DIR] [--files-from LIST] [--proof-mapping OUT] [--write] [FILE...]");
			return 2;
		}
		unityProject ??= CompileInputs.Resolve(inputs)
			?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one (tools/format/snapshot_inputs.py) or pass --unity-project");
		var plan = Plan.Load(planPath);
		var rsps = CompileInputs.Rsps(unityProject);
		var projects = rsps.Select(rsp => Compile(rsp, root, overlay: null)).ToList();
		var result = Mover.Apply(projects, plan, files, file => File.ReadAllText(Path.Combine(root, file)));
		if (result.Problems.Count == 0)
		{
			Verify(rsps, root, projects, plan, result);
		}

		foreach (var site in result.Sites.OrderBy(s => s, StringComparer.Ordinal))
			Console.WriteLine(site);
		foreach (var note in result.Notes)
			Console.WriteLine("note: " + note);
		foreach (var (old, count) in result.SitesByMember.OrderBy(p => p.Key, StringComparer.Ordinal))
			Console.WriteLine($"{count,5} uses of {old}");
		foreach (var difference in result.ExpectedDifferences)
			Console.WriteLine("expected IL difference: " + difference);
		foreach (var problem in result.Problems)
			Console.WriteLine("refused: " + problem);
		var edited = result.Outputs.Keys.Count(f => !result.NewFiles.Contains(f));
		Console.WriteLine($"{result.SitesByMember.Values.Sum()} uses rewritten and {result.ReflectionSites} reflection sites, {plan.Moves.Count} members moved, {plan.Delete.Count} deleted; "
			+ $"{edited} files edited, {result.NewFiles.Count} created; {result.Problems.Count} problems.");
		if (result.Problems.Count > 0)
		{
			Console.WriteLine("Nothing was written.");
			return 1;
		}
		if (proofMapping != null)
		{
			File.WriteAllText(proofMapping, JsonSerializer.Serialize(result.ProofMapping.Select(m => new { assembly = m.Assembly, old = m.Old, @new = m.New, access = m.Access }),
				new JsonSerializerOptions { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull }) + "\n");
		}
		if (!write)
		{
			Console.WriteLine("Dry run: nothing was written (--write writes).");
			return 0;
		}
		foreach (var (file, text) in result.Outputs)
		{
			var path = Path.Combine(root, file);
			if (result.NewFiles.Contains(file))
			{
				if (File.Exists(path) || File.Exists(path + ".meta"))
					throw new IOException($"{file} (or its .meta) already exists");
				File.WriteAllText(path, text, new UTF8Encoding(false));
				File.WriteAllText(path + ".meta", Meta(Guid.NewGuid()), new UTF8Encoding(false));
				continue;
			}
			var original = File.ReadAllBytes(path);
			var bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
			var bytes = Encoding.UTF8.GetBytes(text.TrimStart('﻿'));
			File.WriteAllBytes(path, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
		}
		return 0;
	}

	// Every compilation again from the edited sources: no errors, no old
	// member left, and each new member used exactly as often as the old one.
	private static void Verify(List<string> rsps, string root, List<Project> before, Plan plan, Result result)
	{
		var after = rsps.Select(rsp => Compile(rsp, root, result.Outputs, plan)).ToList();
		foreach (var project in after)
		{
			var errors = project.Compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
			foreach (var error in errors.Take(10))
				result.Problems.Add($"{project.Name} does not compile after the move: {error}");
		}
		if (result.Problems.Count > 0)
			return;
		foreach (var entry in plan.Moves)
		{
			var home = after.First(p => p.Name == entry.Assembly).Compilation;
			if (DocumentationCommentId.GetFirstSymbolForDeclarationId(entry.Old, home) != null)
				result.Problems.Add($"{entry.Old}: still declared after the move");
			if (DocumentationCommentId.GetFirstSymbolForDeclarationId(entry.New, home) == null)
				result.Problems.Add($"{entry.New}: not declared after the move");
			// Every use found before is rewritten (or deleted with a dead member),
			// and the new member has exactly the rewritten ones.
			var old = Uses(before, entry.Old) - result.UsesDeleted.GetValueOrDefault(entry.Old);
			var rewritten = result.SitesByMember.GetValueOrDefault(entry.Old);
			var moved = Uses(after, entry.New);
			if (old != rewritten || moved != rewritten)
				result.Problems.Add($"{entry.Old}: {old} uses before, {rewritten} rewritten, {moved} uses of {entry.New} after");
		}
	}

	private static int Uses(List<Project> projects, string id)
	{
		var count = 0;
		foreach (var project in projects)
		{
			// The symbol the ID names in this compilation (from source or metadata).
			var target = DocumentationCommentId.GetFirstSymbolForDeclarationId(id, project.Compilation);
			if (target == null)
				continue;
			foreach (var tree in project.Trees.Values)
			{
				if (!tree.GetText().ToString().Contains(Name(id), StringComparison.Ordinal))
					continue;
				var model = project.Compilation.GetSemanticModel(tree);
				count += tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.SimpleNameSyntax>()
					.Count(name => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name).Symbol?.OriginalDefinition, target));
			}
		}
		return count;
	}

	private static string Name(string id)
	{
		var body = id[2..];
		if (body.IndexOf('(') is var parameters and >= 0)
			body = body[..parameters];
		var name = body[(body.LastIndexOf('.') + 1)..];
		return name.Contains("``", StringComparison.Ordinal) ? name[..name.IndexOf("``", StringComparison.Ordinal)] : name;
	}

	// The .meta Unity writes for a new script, with a new random GUID.
	public static string Meta(Guid guid) =>
		"fileFormatVersion: 2\n"
		+ $"guid: {guid:N}\n"
		+ "MonoImporter:\n"
		+ "  externalObjects: {}\n"
		+ "  serializedVersion: 2\n"
		+ "  defaultReferences: []\n"
		+ "  executionOrder: 0\n"
		+ "  icon: {instanceID: 0}\n"
		+ "  userData: \n"
		+ "  assetBundleName: \n"
		+ "  assetBundleVariant: \n";

	// One compilation from a response file, its sources read from REPO or
	// from the edited texts; a new file of the plan joins the compilation
	// that compiles the other files of its folder.
	private static Project Compile(string rsp, string root, Dictionary<string, string>? overlay, Plan? plan = null)
	{
		var sources = new List<string>();
		var references = new List<string>();
		var defines = new List<string>();
		string? langVersion = null;
		var unsafeCode = false;
		var unityProject = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(rsp)!, "../../../.."));
		foreach (var raw in File.ReadAllLines(rsp))
		{
			var line = raw.Trim();
			var colon = line.IndexOf(':');
			var key = colon > 0 ? line[..colon].TrimStart('-', '/').ToLowerInvariant() : "";
			var value = colon > 0 ? line[(colon + 1)..].Trim('"') : "";
			if (key is "r" or "reference")
				references.Add(Path.IsPathRooted(value) ? value : Path.Combine(unityProject, value));
			else if (key is "define" or "d")
				defines.AddRange(value.Split(';', StringSplitOptions.RemoveEmptyEntries));
			else if (key == "langversion")
				langVersion = value;
			else if (line is "/unsafe+" or "-unsafe+" or "/unsafe" or "-unsafe")
				unsafeCode = true;
			else if (!line.StartsWith('-') && !line.StartsWith('/') && line.Trim('"').EndsWith(".cs", StringComparison.Ordinal))
				sources.Add(line.Trim('"'));
		}
		var missing = sources.Where(s => !File.Exists(Path.Combine(root, s))).ToList();
		if (missing.Count > 0)
			throw new InvalidDataException($"{Path.GetFileName(rsp)} lists files this checkout does not have ({missing[0]}); use the snapshot of this revision");
		foreach (var created in plan?.NewTypes ?? new())
		{
			var folder = Path.GetDirectoryName(created.File)!.Replace('\\', '/') + "/";
			if (sources.Any(s => s.StartsWith(folder, StringComparison.Ordinal) && !s[folder.Length..].Contains('/')))
				sources.Add(created.File);
		}
		var options = new CSharpParseOptions(
			LanguageVersionFacts.TryParse(langVersion ?? "default", out var version) ? version : LanguageVersion.Default,
			DocumentationMode.Parse, SourceCodeKind.Regular, defines);
		var trees = sources.ToDictionary(s => s, s => CSharpSyntaxTree.ParseText(
			overlay != null && overlay.TryGetValue(s, out var text) ? text.TrimStart('﻿') : File.ReadAllText(Path.Combine(root, s)),
			options, Path.Combine(root, s), Encoding.UTF8), StringComparer.Ordinal);
		var compilation = CSharpCompilation.Create(Path.GetFileNameWithoutExtension(rsp), trees.Values,
			references.Select(r => MetadataReference.CreateFromFile(r)),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: unsafeCode));
		if (overlay == null)
		{
			var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
			if (errors.Count > 0)
				throw new InvalidOperationException($"{Path.GetFileName(rsp)} does not compile here ({errors.Count} errors, first: {errors[0]}); the semantic model cannot be trusted");
		}
		return new Project(Path.GetFileNameWithoutExtension(rsp), compilation, trees);
	}
}
