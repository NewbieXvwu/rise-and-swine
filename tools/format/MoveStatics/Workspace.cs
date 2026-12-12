using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MoveStatics;

// The assemblies a move works on, built in reference order: an assembly that
// uses another one compiles against that one's sources (before the move) or
// its edited sources (after), never against a stale reference assembly, so a
// use from another assembly binds to the member it uses on both sides.
internal sealed class Workspace
{
	public sealed record Assembly(string Name, List<string> Sources, List<MetadataReference> References, List<string> ProjectReferences,
		CSharpParseOptions ParseOptions, CSharpCompilationOptions CompilationOptions);

	public required List<Assembly> Assemblies { get; init; }

	// Reads a repository-relative file.
	public required Func<string, string> ReadFile { get; init; }

	// The assemblies compiled from the sources, with the edited texts in
	// `overlay`; a new file of the plan joins the assembly that compiles the
	// other files of its folder. The sources before the move must compile.
	public List<Project> Build(Dictionary<string, string>? overlay, Plan? plan)
	{
		var built = new Dictionary<string, Project>(StringComparer.Ordinal);
		var pending = Assemblies.ToList();
		while (pending.Count > 0)
		{
			var ready = pending.Where(a => a.ProjectReferences.All(built.ContainsKey)).ToList();
			if (ready.Count == 0)
				throw new InvalidDataException("the assemblies reference each other in a cycle: " + string.Join(", ", pending.Select(a => a.Name)));
			foreach (var assembly in ready)
			{
				var sources = assembly.Sources.ToList();
				foreach (var created in plan?.NewTypes ?? new())
				{
					var folder = Path.GetDirectoryName(created.File)!.Replace('\\', '/') + "/";
					if (sources.Any(s => s.StartsWith(folder, StringComparison.Ordinal) && !s[folder.Length..].Contains('/')))
						sources.Add(created.File);
				}
				var trees = sources.ToDictionary(s => s, s => CSharpSyntaxTree.ParseText(
					(overlay != null && overlay.TryGetValue(s, out var text) ? text : ReadFile(s)).TrimStart('﻿'),
					assembly.ParseOptions, s, Encoding.UTF8), StringComparer.Ordinal);
				var references = assembly.References.Concat(assembly.ProjectReferences.Select(r => built[r].Compilation.ToMetadataReference()));
				var compilation = CSharpCompilation.Create(assembly.Name, trees.Values, references, assembly.CompilationOptions);
				if (overlay == null)
				{
					var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
					if (errors.Count > 0)
						throw new InvalidOperationException($"{assembly.Name} does not compile here ({errors.Count} errors, first: {errors[0]}); the semantic model cannot be trusted");
				}
				built[assembly.Name] = new Project(assembly.Name, compilation, trees);
				pending.Remove(assembly);
			}
		}
		return Assemblies.Select(a => built[a.Name]).ToList();
	}

	// The Editor's assemblies from Unity's response files; a reference to
	// another of them becomes a project reference.
	public static Workspace FromResponseFiles(List<string> rsps, string root)
	{
		var names = rsps.Select(r => Path.GetFileNameWithoutExtension(r)).ToHashSet(StringComparer.Ordinal);
		var assemblies = new List<Assembly>();
		foreach (var rsp in rsps)
		{
			var sources = new List<string>();
			var references = new List<MetadataReference>();
			var projectReferences = new List<string>();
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
				{
					var path = Path.IsPathRooted(value) ? value : Path.Combine(unityProject, value);
					var file = Path.GetFileName(path);
					var assembly = file.EndsWith(".ref.dll", StringComparison.Ordinal) ? file[..^8] : Path.GetFileNameWithoutExtension(file);
					if (names.Contains(assembly))
						projectReferences.Add(assembly);
					else
						references.Add(MetadataReference.CreateFromFile(path));
				}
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
			var parse = new CSharpParseOptions(
				LanguageVersionFacts.TryParse(langVersion ?? "default", out var version) ? version : LanguageVersion.Default,
				DocumentationMode.Parse, SourceCodeKind.Regular, defines);
			assemblies.Add(new Assembly(Path.GetFileNameWithoutExtension(rsp), sources, references, projectReferences, parse,
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: unsafeCode)));
		}
		return new Workspace { Assemblies = assemblies, ReadFile = file => File.ReadAllText(Path.Combine(root, file)) };
	}
}

// What the tool does from a plan, the self-test included: build, move, and
// before anything is written, verify the edited sources.
internal static class Pipeline
{
	public static Result Run(Workspace workspace, Plan plan, HashSet<string> files)
	{
		var before = workspace.Build(overlay: null, plan: null);
		var result = Mover.Apply(before, plan, files, workspace.ReadFile);
		if (result.Problems.Count == 0)
			Verify(workspace, before, plan, result);
		return result;
	}

	// Every assembly again from the edited sources: no errors; no old or
	// deleted member left; every use of a moved member found before was
	// rewritten (or went with a deleted member), and the new member has
	// exactly the rewritten ones; a deleted member has no use anywhere. Uses
	// are counted in every assembly, by the symbol the documentation ID names
	// there.
	public static void Verify(Workspace workspace, List<Project> before, Plan plan, Result result)
	{
		var after = workspace.Build(result.Outputs, plan);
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
			var old = Uses(before, entry.Old) - result.UsesDeleted.GetValueOrDefault(entry.Old);
			var rewritten = result.SitesByMember.GetValueOrDefault(entry.Old);
			var moved = Uses(after, entry.New);
			if (old != rewritten || moved != rewritten)
				result.Problems.Add($"{entry.Old}: {old} uses before, {rewritten} rewritten, {moved} uses of {entry.New} after");
		}
		foreach (var id in plan.Delete)
		{
			if (after.Any(p => DocumentationCommentId.GetFirstSymbolForDeclarationId(id, p.Compilation) is { DeclaringSyntaxReferences.Length: > 0 }))
				result.Problems.Add($"{id}: still declared after the move");
			if (Uses(before, id) is var uses and > 0)
				result.Problems.Add($"{id}: deleted but used {uses} times");
		}
	}

	public static int Uses(List<Project> projects, string id)
	{
		var count = 0;
		foreach (var project in projects)
		{
			// The symbol the ID names in this compilation (its own, or another
			// assembly's through a reference).
			var target = DocumentationCommentId.GetFirstSymbolForDeclarationId(id, project.Compilation);
			if (target == null)
				continue;
			foreach (var tree in project.Trees.Values)
			{
				if (!tree.GetText().ToString().Contains(Name(id), StringComparison.Ordinal))
					continue;
				var model = project.Compilation.GetSemanticModel(tree);
				count += tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>()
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
}
