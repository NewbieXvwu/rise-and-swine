using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace RenameLocals;

// One assembly's compilation from a Bee compiler response file: its sources
// (read from the repository), references (from the Unity checkout), defines,
// language version and unsafe switch. It must compile without errors, or the
// semantic model the renames rely on is not the one Unity has.
internal static class UnityCompilation
{
	public static List<string> Sources(string rsp) => Read(rsp, ".").Sources;

	public static (CSharpCompilation Compilation, Dictionary<string, SyntaxTree> Trees) Build(string rsp, string root, string unityProject)
	{
		var (sources, references, defines, langVersion, unsafeCode) = Read(rsp, unityProject);
		var options = new CSharpParseOptions(
			LanguageVersionFacts.TryParse(langVersion ?? "default", out var version) ? version : LanguageVersion.Default,
			DocumentationMode.Parse, SourceCodeKind.Regular, defines);
		var trees = sources.ToDictionary(s => s, s => CSharpSyntaxTree.ParseText(
			File.ReadAllText(Path.Combine(root, s)), options, Path.Combine(root, s), Encoding.UTF8));
		var compilation = CSharpCompilation.Create(Path.GetFileNameWithoutExtension(rsp), trees.Values,
			references.Select(r => MetadataReference.CreateFromFile(r)),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: unsafeCode));
		var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
		if (errors.Count > 0)
			throw new InvalidOperationException($"{Path.GetFileName(rsp)} does not compile here ({errors.Count} errors, first: {errors[0]})");
		return (compilation, trees);
	}

	private static (List<string> Sources, List<string> References, List<string> Defines, string? LangVersion, bool Unsafe) Read(string path, string unityProject)
	{
		var sources = new List<string>();
		var references = new List<string>();
		var defines = new List<string>();
		string? langVersion = null;
		var unsafeCode = false;
		foreach (var raw in File.ReadAllLines(path))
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
		return (sources, references, defines, langVersion, unsafeCode);
	}
}
