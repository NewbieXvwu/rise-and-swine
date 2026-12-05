using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

internal static class LegacyTextChecks
{
	private const string TextMesh = "UnityEngine.TextMesh";

	// The editor converter, font measurement and their parity tests may use
	// temporary legacy components. Exact counts keep the exception from growing.
	private static readonly Dictionary<string, int> Probes = new(StringComparer.Ordinal)
	{
		["Assets/Editor/WorldText/WorldTextConverter.cs"] = 8,
		["Assets/Editor/WorldText/WorldTextFontBuilder.cs"] = 2,
		["Assets/Editor/WorldText/WorldTextParity.cs"] = 2,
		["Assets/Tests/WorldText/WorldTextLayoutTests.cs"] = 5,
	};

	public static void Run(string root, CodeModel model, List<string> problems)
	{
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var stub = CSharpSyntaxTree.ParseText("namespace UnityEngine { public class TextMesh {} }", options);
		var editorTrees = new[] { "Editor", "Tests" }
			.Select(dir => Path.Combine(root, "Assets", dir))
			.Where(Directory.Exists)
			.SelectMany(dir => Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
			.Select(path => CSharpSyntaxTree.ParseText(Sources.Read(path), options, path));
		var trees = model.SyntaxTrees.Concat(editorTrees).ToArray();
		var compilation = CSharpCompilation.Create("LegacyTextCheck", trees.Append(stub),
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		foreach (var tree in trees)
		{
			string path = CodeModel.Relative(root, tree.FilePath);
			string text = tree.GetText().ToString();
			if (text.Contains("TextMesh", StringComparison.Ordinal) || text.Contains(@"\u", StringComparison.Ordinal) ||
				text.Contains(@"\U", StringComparison.Ordinal) || Probes.ContainsKey(path))
			{
				Check(tree, text, path, compilation, options, problems);
			}
		}
	}

	private static void Check(SyntaxTree original, string text, string path, CSharpCompilation compilation,
		CSharpParseOptions options, List<string> problems)
	{
		var uses = new SortedSet<(int Line, int Column)>();
		foreach (var symbols in PhysicsQueryChecks.SymbolSets(text))
		{
			var tree = CSharpSyntaxTree.ParseText(text, options.WithPreprocessorSymbols(symbols), original.FilePath);
			var semantic = compilation.ReplaceSyntaxTree(original, tree).GetSemanticModel(tree);
			foreach (var node in tree.GetRoot().DescendantNodes())
			{
				switch (node)
				{
					case IdentifierNameSyntax name when name.Identifier.ValueText == "TextMesh" &&
						semantic.GetSymbolInfo(name).Symbol is INamedTypeSymbol type && type.ToDisplayString() == TextMesh:
						AddUse(name);
						break;
					case InvocationExpressionSyntax call:
						string? method = call.Expression switch
						{
							MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
							IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
							_ => null,
						};
						if (method is "GetComponent" or "AddComponent")
						{
							foreach (var literal in call.ArgumentList.Arguments.Select(argument => argument.Expression).OfType<LiteralExpressionSyntax>())
								if (literal.IsKind(SyntaxKind.StringLiteralExpression) && literal.Token.ValueText is "TextMesh" or TextMesh)
									AddUse(literal);
						}
						break;
				}
			}
		}
		if (Probes.TryGetValue(path, out int allowed))
		{
			if (uses.Count != allowed)
			{
				problems.Add($"{path}: expected {allowed} legacy TextMesh probe uses, found {uses.Count}");
			}
		}
		else
		{
			foreach (var (line, column) in uses)
			{
				problems.Add($"{path}:{line}:{column}: use TextMeshPro instead of UnityEngine.TextMesh");
			}
		}

		void AddUse(SyntaxNode node)
		{
			var position = node.GetLocation().GetLineSpan().StartLinePosition;
			uses.Add((position.Line + 1, position.Character + 1));
		}
	}
}
