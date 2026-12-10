using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NamespacePass;

namespace AssemblySplit;

// Compiles Assembly-CSharp's files as the planned assemblies, in every
// configuration, each with exactly the references its asmdef declares
// (Plan): the first-party assemblies it names, the assemblies Unity compiles
// from asmdefs (packages) that it names, and what every asmdef gets without
// naming it: engine modules, the class library and auto-referenced
// precompiled DLLs. Assembly-CSharp's response file is the source of those
// references: a `.ref.dll` there is an asmdef output, kept only when named.
// Unity compiles an asmdef with the same global defines as Assembly-CSharp
// (no versionDefines are planned), so an error here is one Unity would
// report. Not modelled: an asmdef's overrideReferences or
// precompiledReferences (none is planned), and Editor-only packages Game code
// might use under #if UNITY_EDITOR (it must then name them, and this run says so).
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
		var firstParty = groups.Plan.Select(p => p.Name).Concat(project.ProjectReferences).ToHashSet(StringComparer.Ordinal);
		var asmdefOutputs = project.References.OfType<PortableExecutableReference>()
			.Where(r => r.FilePath?.EndsWith(".ref.dll", StringComparison.Ordinal) == true)
			.ToDictionary(r => Path.GetFileName(r.FilePath!)[..^8], r => (MetadataReference)r, StringComparer.Ordinal);
		foreach (var planned in groups.Plan)
		{
			var unknown = planned.References.Where(r => !firstParty.Contains(r) && !asmdefOutputs.ContainsKey(r)).ToList();
			if (unknown.Count > 0)
				throw new InvalidDataException($"{planned.Source}: {planned.Name} references {string.Join(", ", unknown)}, which Assembly-CSharp does not see");
			Console.WriteLine($"{planned.Name} ({planned.Source}): {string.Join(", ", planned.References)}");
		}
		var always = project.References.Where(r => !asmdefOutputs.ContainsValue(r)).ToList();
		foreach (var configuration in workspace.Configurations)
		{
			if (!configuration.Defines.TryGetValue("Assembly-CSharp", out var defines))
				continue;
			var compilations = workspace.Compile(configuration, texts);
			var built = project.ProjectReferences.Where(compilations.ContainsKey)
				.ToDictionary(r => r, r => compilations[r].ToMetadataReference(), StringComparer.Ordinal);
			var options = new CSharpParseOptions(project.Language, DocumentationMode.Parse, SourceCodeKind.Regular, defines);
			foreach (var planned in groups.Plan)
			{
				var sources = byGroup.TryGetValue(planned.Name, out var list) ? list : new List<string>();
				CSharpCompilation compilation;
				string what;
				if (sources.Count == 0 && compilations.TryGetValue(planned.Name, out var split))
				{
					// Already split out (the third-party assemblies, H4f): Unity
					// compiles it from its own asmdef, with the references and
					// sources of its response file, so that compilation is the one
					// the others reference. An empty one in its place would hide
					// every type it declares.
					compilation = split;
					what = $"{split.SyntaxTrees.Count()} files, compiled by Unity from its asmdef";
				}
				else
				{
					var trees = sources.Select(s => CSharpSyntaxTree.ParseText(texts[s], options, Path.Combine(workspace.Root, s))).ToList();
					var references = always.Concat(planned.References.Select(r => built.TryGetValue(r, out var own) ? own : asmdefOutputs[r]));
					// An asmdef allows unsafe code only when it says so; none of these does.
					compilation = CSharpCompilation.Create(planned.Name, trees, references, project.Options.WithAllowUnsafe(false));
					what = $"{sources.Count} files";
				}
				var diagnostics = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
				Console.WriteLine($"{configuration.Name}: {planned.Name} ({what}): {diagnostics.Count} errors"
					+ (diagnostics.Count > 0 ? " (" + string.Join(", ", diagnostics.GroupBy(d => d.Id).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")) + ")" : ""));
				foreach (var diagnostic in diagnostics.OrderBy(d => d.Location.SourceTree?.FilePath, StringComparer.Ordinal).ThenBy(d => d.Location.SourceSpan.Start))
				{
					var span = diagnostic.Location.GetLineSpan();
					Console.WriteLine($"  {Graph.Relative(workspace.Root, span.Path)}:{span.StartLinePosition.Line + 1}: {diagnostic.Id} {diagnostic.GetMessage()}");
				}
				errors += diagnostics.Count;
				built[planned.Name] = compilation.ToMetadataReference();
			}
		}
		Console.WriteLine(errors == 0 ? "no errors" : $"{errors} errors");
		return errors == 0 ? 0 : 1;
	}
}
