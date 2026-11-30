using Microsoft.CodeAnalysis;

namespace SourceProof;

// Which files Roslyn treats as generated through `generated_code = true` in
// the .editorconfig files from ROOT down to each file, the way the compiler
// and dotnet format read them. first_party_files.py reads the same sections
// with its own glob matcher; run_format.py checks that the two agree.
internal static class Generated
{
	public static int Run(string root, List<string> files)
	{
		root = Path.GetFullPath(root);
		var configs = Directory.EnumerateFiles(root, ".editorconfig", SearchOption.AllDirectories)
			.Where(p => !p.Split(Path.DirectorySeparatorChar).Any(part => part is "Library" or "Temp" or "obj" or "bin" or ".git"))
			.Select(p => AnalyzerConfig.Parse(File.ReadAllText(p), p))
			.ToList();
		var set = AnalyzerConfigSet.Create(configs);
		foreach (var file in files)
		{
			var options = set.GetOptionsForSourcePath(Path.Combine(root, file));
			if (options.AnalyzerOptions.TryGetValue("generated_code", out var value) && value.Equals("true", StringComparison.OrdinalIgnoreCase))
				Console.WriteLine(file);
		}
		return 0;
	}
}
