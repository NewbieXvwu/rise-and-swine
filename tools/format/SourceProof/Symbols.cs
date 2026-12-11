using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SourceProof;

// The preprocessor symbols that `#if` and `#elif` test in the given files,
// one per line. Directives inside inactive branches are parsed too, so the
// list does not depend on any defines.
internal static class Symbols
{
	public static int Run(string root, List<string> files)
	{
		var found = new SortedSet<string>(StringComparer.Ordinal);
		var options = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.None);
		foreach (var file in files)
			found.UnionWith(Tested(CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file)), options)));
		foreach (var symbol in found)
			Console.WriteLine(symbol);
		return 0;
	}

	// The symbols one file's #if and #elif directives test.
	public static SortedSet<string> Tested(SyntaxTree tree)
	{
		var found = new SortedSet<string>(StringComparer.Ordinal);
		foreach (var trivia in tree.GetRoot().DescendantTrivia(descendIntoTrivia: true))
		{
			var condition = trivia.GetStructure() switch
			{
				IfDirectiveTriviaSyntax directive => directive.Condition,
				ElifDirectiveTriviaSyntax directive => directive.Condition,
				_ => null,
			};
			if (condition == null)
				continue;
			foreach (var name in condition.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
				found.Add(name.Identifier.ValueText);
		}
		return found;
	}

	// Few enough tested symbols to try every combination of them.
	private const int MaxCombinedSymbols = 10;

	// Define sets that together make every branch of a file's #if, #elif and
	// #else active at least once: every combination of the symbols it tests,
	// or, with more than MaxCombinedSymbols of them, none, all, each alone and
	// all but each (the name checker's PhysicsQueryChecks.SymbolSets).
	public static IEnumerable<string[]> Sets(SyntaxTree tree)
	{
		var symbols = Tested(tree).ToArray();
		if (symbols.Length <= MaxCombinedSymbols)
		{
			for (var mask = 0; mask < 1 << symbols.Length; mask++)
				yield return symbols.Where((_, i) => (mask & (1 << i)) != 0).ToArray();
			yield break;
		}
		yield return Array.Empty<string>();
		yield return symbols;
		foreach (var symbol in symbols)
		{
			yield return new[] { symbol };
			yield return symbols.Where(s => s != symbol).ToArray();
		}
	}
}
