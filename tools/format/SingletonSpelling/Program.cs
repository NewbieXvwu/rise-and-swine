using System.Text;
using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NameCheck;

namespace SingletonSpellingPass;

// H3g-1: writes `Singleton<T>.Instance` as `T.Instance` and
// `Singleton<T>.IsInstantiated()` as `T.IsInstantiated()` where the compiler
// emits the same IL (NameCheck.SingletonSpelling says where).
//
//   SingletonSpelling --root REPO [--inputs SNAPSHOT | --unity-project DIR] [--files-from LIST] [--write] [FILE...]
//   SingletonSpelling --self-test
//
// Each Editor response file of the compile-input snapshot (or Unity checkout)
// makes one compilation with its sources from REPO, its references and its
// defines; a compilation that does not compile here stops the tool, because
// its semantic model cannot be trusted. Only the files listed (the first-party
// ones, from first_party_files.py) are rewritten. Every site is printed with
// its verdict, then every mention of Singleton< in a branch the Editor's
// defines leave inactive: the Editor compilation cannot see those, so they
// are reported for review instead of rewritten. Without --write nothing is
// written.
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException)
		{
			Console.Error.WriteLine($"singletonspelling: {e.Message}");
			return 2;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		string? root = null, unityProject = null, inputs = null;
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
				case "--write": write = true; break;
				case "--files-from": files.UnionWith(File.ReadAllLines(Next()).Where(l => l.Length > 0)); break;
				default:
					if (args[i].StartsWith('-'))
						throw new ArgumentException($"unknown argument {args[i]}");
					files.Add(args[i].Replace('\\', '/'));
					break;
			}
		}
		if (root == null || files.Count == 0)
		{
			Console.Error.WriteLine("usage: SingletonSpelling --root REPO [--inputs SNAPSHOT | --unity-project DIR] [--files-from LIST] [--write] [FILE...]");
			return 2;
		}
		unityProject ??= CompileInputs.Resolve(inputs)
			?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one (tools/format/snapshot_inputs.py) or pass --unity-project");

		var sites = new List<(string File, SingletonSpelling.Site Site)>();
		var inactive = new List<string>();
		var outputs = new Dictionary<string, string>(StringComparer.Ordinal);
		var compiled = new HashSet<string>(StringComparer.Ordinal);
		foreach (var rsp in CompileInputs.Rsps(unityProject))
		{
			var (compilation, trees) = Compile(rsp, root);
			foreach (var (file, tree) in trees.Where(pair => files.Contains(pair.Key)))
			{
				if (!compiled.Add(file))
					throw new InvalidDataException($"{file} is compiled by more than one Editor assembly; the pass expects one");
				var found = SingletonSpelling.Find(compilation.GetSemanticModel(tree), tree.GetRoot());
				sites.AddRange(found.Select(site => (file, site)));
				inactive.AddRange(InactiveMentions(tree).Select(line => $"{file}:{line}"));
				if (found.Any(site => site.Reason == null))
					outputs[file] = SingletonSpelling.Rewrite(tree.GetRoot(), found).ToFullString();
			}
		}
		var notCompiled = files.Where(file => file.EndsWith(".cs", StringComparison.Ordinal) && !compiled.Contains(file)
			&& File.Exists(Path.Combine(root, file)) && File.ReadAllText(Path.Combine(root, file)).Contains(SingletonSpelling.TypeName + "<", StringComparison.Ordinal)).ToList();

		foreach (var (file, site) in sites.OrderBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Site.Line))
			Console.WriteLine($"{file}:{site.Line}\t{(site.Reason == null ? "rewritten" : "skipped: " + site.Reason)}\t{site.Written}{(site.Reason == null ? " → " + site.Shorter : "")}");
		foreach (var mention in inactive)
			Console.WriteLine($"{mention}\tinactive in the Editor: Singleton< in a disabled #if branch, review by hand");
		foreach (var file in notCompiled)
			Console.WriteLine($"{file}\tnot compiled by any Editor assembly but mentions Singleton<, review by hand");
		var rewritten = sites.Where(s => s.Site.Reason == null).ToList();
		Console.WriteLine($"{rewritten.Count} sites rewritten in {outputs.Count} files ({rewritten.Count(s => s.Site.Member == "Instance")} Instance, "
			+ $"{rewritten.Count(s => s.Site.Member == "IsInstantiated")} IsInstantiated); {sites.Count - rewritten.Count} skipped; "
			+ $"{inactive.Count} inactive mentions; {notCompiled.Count} files not compiled.");
		foreach (var group in sites.Where(s => s.Site.Reason != null).GroupBy(s => Reason(s.Site.Reason!)).OrderBy(g => g.Key, StringComparer.Ordinal))
			Console.WriteLine($"  skipped {group.Count()}: {group.Key}");
		if (write)
		{
			foreach (var (file, text) in outputs)
			{
				var path = Path.Combine(root, file);
				var original = File.ReadAllBytes(path);
				var bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
				var bytes = Encoding.UTF8.GetBytes(text);
				File.WriteAllBytes(path, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
			}
		}
		else
		{
			Console.WriteLine("Dry run: nothing was written (--write writes).");
		}
		return 0;
	}

	// A skip reason without the names in it, to group them.
	private static string Reason(string reason) =>
		reason.Contains("is a type parameter", StringComparison.Ordinal) ? "the type argument is a type parameter (CS0704)"
		: reason.Contains("contains a type parameter", StringComparison.Ordinal) ? "the type argument contains a type parameter"
		: reason.Contains("does not bind", StringComparison.Ordinal) ? "the type argument does not bind"
		: reason == "inside nameof" ? reason
		: reason.Contains(" here binds to ", StringComparison.Ordinal) ? "the type's name binds to a member there (Color Color)"
		: reason.Contains(" binds to nothing", StringComparison.Ordinal) ? "the short form binds to nothing (a member named like the type hides it)"
		: "the short form binds to another member (a hidden Instance)";

	// Lines of disabled #if text that mention Singleton<.
	private static IEnumerable<int> InactiveMentions(SyntaxTree tree) =>
		tree.GetRoot().DescendantTrivia(descendIntoTrivia: true)
			.Where(trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia) && trivia.ToString().Contains(SingletonSpelling.TypeName + "<", StringComparison.Ordinal))
			.SelectMany(trivia =>
			{
				var start = trivia.GetLocation().GetLineSpan().StartLinePosition.Line;
				return trivia.ToString().Split('\n').Select((line, index) => (line, index))
					.Where(pair => pair.line.Contains(SingletonSpelling.TypeName + "<", StringComparison.Ordinal))
					.Select(pair => start + pair.index + 1);
			});

	private static (CSharpCompilation Compilation, Dictionary<string, SyntaxTree> Trees) Compile(string rsp, string root)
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
		var options = new CSharpParseOptions(
			LanguageVersionFacts.TryParse(langVersion ?? "default", out var version) ? version : LanguageVersion.Default,
			DocumentationMode.Parse, SourceCodeKind.Regular, defines);
		var trees = sources.ToDictionary(s => s, s => CSharpSyntaxTree.ParseText(
			File.ReadAllText(Path.Combine(root, s)), options, Path.Combine(root, s), Encoding.UTF8), StringComparer.Ordinal);
		var compilation = CSharpCompilation.Create(Path.GetFileNameWithoutExtension(rsp), trees.Values,
			references.Select(r => MetadataReference.CreateFromFile(r)),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: unsafeCode));
		var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
		if (errors.Count > 0)
			throw new InvalidOperationException($"{Path.GetFileName(rsp)} does not compile here ({errors.Count} errors, first: {errors[0]}); the semantic model cannot be trusted");
		return (compilation, trees);
	}
}
