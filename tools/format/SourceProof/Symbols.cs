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
}
