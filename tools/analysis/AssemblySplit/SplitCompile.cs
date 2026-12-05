using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NamespacePass;

namespace AssemblySplit;

// Compiles Assembly-CSharp's files as the planned assemblies, each with only
// the first-party references the plan gives it (Groups.Plan) and every other
// reference Assembly-CSharp has, in every configuration. Unity compiles an
// asmdef with the same global defines as Assembly-CSharp (no versionDefines
// are planned), so the result is what Unity would report, except for package
// assemblies the asmdef forgets to name: `graph` lists those.
internal static class SplitCompile
{
	public static int Run(Workspace workspace, Groups groups, IReadOnlyDictionary<string, string> texts)
	{
		var errors = 0;
		var project = workspace.Projects.SingleOrDefault(p => p.Name == "Assembly-CSharp")
			?? throw new InvalidDataException("Unity compiles no Assembly-CSharp: the split is done, and the compiler now enforces the graph");
		var byGroup = project.Sources.GroupBy(groups.Of).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
		if (byGroup.TryGetValue(Groups.Unplaced, out var unplaced))
		{
			foreach (var file in unplaced)
				Console.WriteLine($"unplaced: {file}");
			return 1;
		}
		foreach (var configuration in workspace.Configurations)
		{
			if (!configuration.Defines.TryGetValue("Assembly-CSharp", out var defines))
				continue;
			var compilations = workspace.Compile(configuration, texts);
			var built = new Dictionary<string, MetadataReference>(StringComparer.Ordinal)
			{
				[Groups.Messages] = compilations[Groups.Messages].ToMetadataReference(),
				[Groups.Modding] = compilations[Groups.Modding].ToMetadataReference(),
			};
			var options = new CSharpParseOptions(project.Language, DocumentationMode.Parse, SourceCodeKind.Regular, defines);
			foreach (var (name, references) in Groups.Plan)
			{
				var sources = byGroup.TryGetValue(name, out var list) ? list : new List<string>();
				var trees = sources.Select(s => CSharpSyntaxTree.ParseText(texts[s], options, Path.Combine(workspace.Root, s))).ToList();
				// An asmdef allows unsafe code only when it says so; none of these does.
				var compilation = CSharpCompilation.Create(name, trees,
					project.References.Concat(references.Select(r => built[r])), project.Options.WithAllowUnsafe(false));
				var diagnostics = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
				Console.WriteLine($"{configuration.Name}: {name} ({sources.Count} files): {diagnostics.Count} errors"
					+ (diagnostics.Count > 0 ? " (" + string.Join(", ", diagnostics.GroupBy(d => d.Id).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")) + ")" : ""));
				foreach (var diagnostic in diagnostics.OrderBy(d => d.Location.SourceTree?.FilePath, StringComparer.Ordinal).ThenBy(d => d.Location.SourceSpan.Start))
				{
					var span = diagnostic.Location.GetLineSpan();
					Console.WriteLine($"  {Graph.Relative(workspace.Root, span.Path)}:{span.StartLinePosition.Line + 1}: {diagnostic.Id} {diagnostic.GetMessage()}");
				}
				errors += diagnostics.Count;
				built[name] = compilation.ToMetadataReference();
			}
		}
		Console.WriteLine(errors == 0 ? "no errors" : $"{errors} errors");
		return errors == 0 ? 0 : 1;
	}
}
