using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SourceProof;

// The type declarations of the given files, one per line:
// FILE<TAB>FULL.NAME<TAB>partial|plain<TAB>top|nested. compare_il.py reads them to tell a
// part file of a split type from an unrelated file. Each file is parsed
// without symbols and with every symbol its #if directives test, so a type
// either branch of a plain `#if X` declares is listed.
internal static class Partials
{
	public static int Run(string root, List<string> files)
	{
		foreach (var file in files)
		{
			var text = File.ReadAllText(Path.Combine(root, file));
			var found = new SortedSet<(string Name, bool Partial, bool Nested)>();
			var symbols = Symbols.Tested(CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview)));
			foreach (var defines in new[] { Array.Empty<string>(), symbols.ToArray() })
			{
				var tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview).WithPreprocessorSymbols(defines));
				foreach (var member in tree.GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>()
					.Where(m => m is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax))
				{
					found.Add((FullName(member), member is TypeDeclarationSyntax type && type.Modifiers.Any(SyntaxKind.PartialKeyword),
						member.Ancestors().Any(a => a is BaseTypeDeclarationSyntax)));
				}
			}
			foreach (var (name, partial, nested) in found)
				Console.WriteLine($"{file}\t{name}\t{(partial ? "partial" : "plain")}\t{(nested ? "nested" : "top")}");
		}
		return 0;
	}

	private static string FullName(SyntaxNode node) =>
		string.Join(".", node.AncestorsAndSelf().Reverse().Select(n => n switch
		{
			BaseNamespaceDeclarationSyntax ns => ns.Name.ToString(),
			TypeDeclarationSyntax t => t.Identifier.ValueText + (t.TypeParameterList is { } list ? "`" + list.Parameters.Count : ""),
			BaseTypeDeclarationSyntax t => t.Identifier.ValueText,
			DelegateDeclarationSyntax d => d.Identifier.ValueText,
			_ => null,
		}).Where(n => n != null));
}
