using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace NameCheck;

/// <summary>
/// After H3g-1 (tools/format/SingletonSpelling), a singleton is written
/// `T.Instance` and `T.IsInstantiated()`: every `Singleton&lt;T&gt;.Instance` or
/// `Singleton&lt;T&gt;.IsInstantiated()` where the short form binds to the same
/// member (SingletonSpelling) is an error. The sites the short form cannot
/// reach (a hidden Instance, a type parameter, a name that binds to a member)
/// stay as they are.
///
/// Scope: first-party C# under Assets/, vendored code excluded, every #if
/// branch (PhysicsQueryChecks.SymbolSets), against the engine stub the style
/// check uses. Off until the pass has run: the pass's own PR sets Enforced.
/// </summary>
internal static class SingletonSpellingChecks
{
	internal const bool Enforced = false;

	private const string Advice = "the same member; tools/format/SingletonSpelling writes it";

	public static void Run(string root, List<string> problems, bool enforced = Enforced)
	{
		if (!enforced)
		{
			return;
		}
		foreach (var (file, site) in Sites(root, problems).Where(found => found.Site.Reason == null))
		{
			problems.Add($"{file}:{site.Line}: write {site.Written} as {site.Shorter}: {Advice}");
		}
	}

	/// <summary>Every site in every #if variant of the first-party files, each
	/// once.</summary>
	public static List<(string File, SingletonSpelling.Site Site)> Sites(string root, List<string> problems)
	{
		List<string> files;
		List<(string Glob, System.Text.RegularExpressions.Regex Regex)> vendored;
		try
		{
			files = GameCode.ProjectFiles(root);
			vendored = GameCode.VendoredGlobs(root).Select(glob => (glob, GameCode.Glob(glob))).ToList();
		}
		catch (InvalidDataException e)
		{
			problems.Add(e.Message);
			return new();
		}
		var sources = files
			.Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal)
				&& File.Exists(Path.Combine(root, path)) && GameCode.ExclusionReason(root, path, vendored) == null)
			.Select(relative => (Relative: relative, Text: Sources.Read(Path.Combine(root, relative))))
			.ToList();
		var variants = sources.Select(source => (source.Relative, Trees: PhysicsQueryChecks.SymbolSets(source.Text)
			.Select(symbols => CSharpSyntaxTree.ParseText(source.Text, new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols), Path.Combine(root, source.Relative)))
			.ToList())).ToList();
		var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
		var references = new[] { "System.Private.CoreLib.dll", "System.Runtime.dll", "System.Linq.dll", "System.Collections.dll" }
			.Select(file => MetadataReference.CreateFromFile(Path.Combine(runtime, file)));
		var baseTrees = variants.Select(v => v.Trees[0]).ToList();
		var compilation = CSharpCompilation.Create("SingletonSpellingCheck",
			baseTrees.Append(CSharpSyntaxTree.ParseText(StyleUnityApi.Source, new CSharpParseOptions(LanguageVersion.Latest), "<StyleUnityApi>")),
			references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		var found = new List<(string File, SingletonSpelling.Site Site)>();
		foreach (var (relative, trees) in variants)
		{
			if (!trees.Any(tree => tree.GetText().ToString().Contains(SingletonSpelling.TypeName + "<", StringComparison.Ordinal)))
			{
				continue;
			}
			var seen = new HashSet<int>();
			foreach (var tree in trees)
			{
				var variant = tree == trees[0] ? compilation : compilation.ReplaceSyntaxTree(trees[0], tree);
				foreach (var site in SingletonSpelling.Find(variant.GetSemanticModel(tree), tree.GetRoot()))
				{
					// The text is the same in every variant, so a site keeps its position.
					if (seen.Add(site.Access.SpanStart))
					{
						found.Add((relative, site));
					}
				}
			}
		}
		return found;
	}
}
