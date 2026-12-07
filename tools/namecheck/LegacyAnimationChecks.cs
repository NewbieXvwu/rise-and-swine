using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// A ratchet on the legacy UnityEngine.Animation type. The hard-case batches
/// are converging on AnimationPlayback; this check refuses new C# uses and new
/// prefab/scene owners. The allowlists record exact use counts/file IDs, so an
/// increase and a stale entry both fail. The code allowlist names a file by
/// its file name and the types it declares (without namespaces), which a move
/// into another folder or namespace keeps; the check covers
/// every file Assembly-CSharp compiles under Assets/Scripts (GameCode).
/// </summary>
internal static class LegacyAnimationChecks
{
	private const string CodeAllowlist = "tools/namecheck/known-legacy-animation-code.txt";
	private const string AssetAllowlist = "tools/namecheck/known-legacy-animation-assets.txt";
	private const string UnityStub = @"
namespace UnityEngine
{
	public class Object { }
	public class Component : Object { }
	public class Behaviour : Component { public bool enabled; }
	public class Animation : Behaviour { }
	public class MonoBehaviour : Behaviour { }
}";

	public static void Run(string root, CodeModel model, List<string> problems)
	{
		Dictionary<string, int> code = LoadCodeAllowlist(root, problems);
		Dictionary<string, SortedSet<long>> assets = LoadAssetAllowlist(root, problems);
		CheckCode(root, model, code, problems);
		CheckAssets(root, assets, problems);
	}

	private static void CheckCode(string root, CodeModel model, Dictionary<string, int> allowed, List<string> problems)
	{
		var stub = CSharpSyntaxTree.ParseText(UnityStub, path: "<LegacyAnimationStub>");
		var compilation = CSharpCompilation.Create(
			"LegacyAnimationCheck",
			model.SyntaxTrees.Append(stub),
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		var game = GameCode.Files(root, problems, includeVendored: true).Select(f => CodeModel.Relative(root, f)).ToHashSet(StringComparer.Ordinal);
		// A file is named by its file name and the types it declares, which a
		// move keeps; two files with the same key cannot be told apart.
		string Key(SyntaxTree tree) => Path.GetFileName(tree.FilePath) + "|" + string.Join(",",
			GameCode.DeclaredTypes(tree.GetRoot()).Select(t => t.Type.Identifier.ValueText).Distinct().OrderBy(n => n, StringComparer.Ordinal));
		var keys = model.SyntaxTrees.Where(t => game.Contains(CodeModel.Relative(root, t.FilePath))).GroupBy(Key)
			.Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
		var bound = FilesToBind(compilation, model.SyntaxTrees);
		foreach (SyntaxTree tree in model.SyntaxTrees)
		{
			string relative = CodeModel.Relative(root, tree.FilePath);
			if (!game.Contains(relative))
			{
				continue;
			}
			string fileName = Key(tree);
			SemanticModel semantic = compilation.GetSemanticModel(tree);
			int uses = 0;
			int lastTypeLine = 0;
			foreach (TypeSyntax syntax in bound(tree) ? tree.GetCompilationUnitRoot().DescendantNodes().OfType<TypeSyntax>() : [])
			{
				if (syntax.Parent is QualifiedNameSyntax || syntax.Parent is AliasQualifiedNameSyntax)
				{
					continue;
				}
				ITypeSymbol? type = semantic.GetTypeInfo(syntax).Type;
				if (type?.ToDisplayString() == "UnityEngine.Animation")
				{
					uses++;
					lastTypeLine = syntax.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
				}
			}
			foreach (InvocationExpressionSyntax invocation in tree.GetCompilationUnitRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				string methodName = invocation.Expression switch
				{
					MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
					IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
					_ => null,
				};
				if (methodName == null
					|| (!methodName.StartsWith("GetComponent", StringComparison.Ordinal)
						&& !methodName.StartsWith("AddComponent", StringComparison.Ordinal)))
				{
					continue;
				}
				if (invocation.ArgumentList.Arguments.Any(argument =>
						argument.Expression is LiteralExpressionSyntax literal
						&& literal.IsKind(SyntaxKind.StringLiteralExpression)
						&& literal.Token.ValueText == "Animation"))
				{
					uses++;
				}
			}
			if (keys.Contains(fileName) && (uses > 0 || allowed.ContainsKey(fileName)))
			{
				problems.Add($"{relative}: another game file has the same name and declares the same types ({fileName}), so {CodeAllowlist} cannot tell them apart");
			}
			if (allowed.TryGetValue(fileName, out int expected))
			{
				if (uses != expected)
				{
					problems.Add($"{relative}: uses UnityEngine.Animation {uses} time(s), allowlist says {expected}; update {CodeAllowlist}");
				}
				allowed.Remove(fileName);
			}
			else if (uses > 0)
			{
				problems.Add($"{relative}:{lastTypeLine}: uses UnityEngine.Animation {uses} time(s); use AnimationPlayback");
			}
		}
		foreach (string stale in allowed.Keys.OrderBy(path => path, StringComparer.Ordinal))
		{
			problems.Add($"{stale}: allowlist entry is stale; remove it from {CodeAllowlist}");
		}
	}

	/// <summary>
	/// The files whose names can bind to UnityEngine.Animation. Binding every
	/// name of every file is most of this check's time, and few files spell
	/// the type. A name has the type only through a type reference that
	/// spells `Animation` (an alias's target spells it too) or through
	/// symbols whose declared types involve it, and declared types are always
	/// written out: no field, property, parameter or return type is inferred.
	/// So when no `Animation` outside a body (a block, an expression body or
	/// an initializer) refers to UnityEngine.Animation, no symbol that another
	/// file can name involves the type, and a file without the token has no
	/// name of that type: only the files with the token are bound. Outside
	/// bodies, a declared name (`class Animation`, a property named Animation)
	/// refers to nothing; any other `Animation` there is bound, and when one
	/// refers to the type or does not bind, every file is bound, as before.
	/// </summary>
	private static Func<SyntaxTree, bool> FilesToBind(Compilation compilation, IEnumerable<SyntaxTree> trees)
	{
		var spelled = new HashSet<SyntaxTree>();
		foreach (SyntaxTree tree in trees)
		{
			// An identifier spells Animation as itself or with escapes
			// (`\u0041nimation`); a file with neither has no such token.
			string text = tree.GetText().ToString();
			if (!text.Contains("Animation", StringComparison.Ordinal) && !text.Contains(@"\u", StringComparison.Ordinal))
			{
				continue;
			}
			SemanticModel? semantic = null;
			foreach (SyntaxToken token in tree.GetRoot().DescendantTokens())
			{
				if (!token.IsKind(SyntaxKind.IdentifierToken) || token.ValueText != "Animation")
				{
					continue;
				}
				spelled.Add(tree);
				// An identifier that is no name declares one.
				if (token.Parent is not SimpleNameSyntax name
					|| name.AncestorsAndSelf().Any(node => node is BlockSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax))
				{
					continue;
				}
				semantic ??= compilation.GetSemanticModel(tree);
				SymbolInfo info = semantic.GetSymbolInfo(name);
				if ((info.Symbol == null && info.CandidateSymbols.IsEmpty)
					|| info.CandidateSymbols.Append(info.Symbol).Any(symbol => symbol is ITypeSymbol type && type.ToDisplayString() == "UnityEngine.Animation"))
				{
					return _ => true;
				}
			}
		}
		return spelled.Contains;
	}

	private static void CheckAssets(string root, Dictionary<string, SortedSet<long>> allowed, List<string> problems)
	{
		foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "Assets"), "*", SearchOption.AllDirectories)
					 .Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
					 .OrderBy(p => p, StringComparer.Ordinal))
		{
			string relative = CodeModel.Relative(root, file);
			var actual = new SortedSet<long>(UnityYaml.Read(file).Where(document => document.ClassId == 111).Select(document => document.FileId));
			if (allowed.TryGetValue(relative, out var expected))
			{
				if (!actual.SetEquals(expected))
				{
					problems.Add($"{relative}: legacy Animation file IDs are [{string.Join(", ", actual)}], allowlist says [{string.Join(", ", expected)}]");
				}
				allowed.Remove(relative);
			}
			else if (actual.Count > 0)
			{
				problems.Add($"{relative}: has {actual.Count} legacy Animation component(s); convert it or update {AssetAllowlist}");
			}
		}
		foreach (string stale in allowed.Keys.OrderBy(path => path, StringComparer.Ordinal))
		{
			problems.Add($"{stale}: allowlist entry is stale; remove it from {AssetAllowlist}");
		}
	}

	private static Dictionary<string, int> LoadCodeAllowlist(string root, List<string> problems)
	{
		var result = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (string line in ReadAllowlist(root, CodeAllowlist, problems))
		{
			string[] parts = line.Split('|');
			if (parts.Length != 3 || !int.TryParse(parts[2], out int count) || count <= 0)
			{
				problems.Add($"{CodeAllowlist}: expected file name|declared types|count, got '{line}'");
				continue;
			}
			result[parts[0] + "|" + parts[1]] = count;
		}
		return result;
	}

	private static Dictionary<string, SortedSet<long>> LoadAssetAllowlist(string root, List<string> problems)
	{
		var result = new Dictionary<string, SortedSet<long>>(StringComparer.Ordinal);
		foreach (string line in ReadAllowlist(root, AssetAllowlist, problems))
		{
			string[] parts = line.Split('|');
			if (parts.Length != 2)
			{
				problems.Add($"{AssetAllowlist}: expected path|fileID,..., got '{line}'");
				continue;
			}
			var ids = new SortedSet<long>();
			foreach (string text in parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries))
			{
				if (!long.TryParse(text, out long id))
				{
					problems.Add($"{AssetAllowlist}: bad file ID in '{line}'");
					continue;
				}
				ids.Add(id);
			}
			if (ids.Count == 0)
			{
				problems.Add($"{AssetAllowlist}: '{line}' has no file IDs");
				continue;
			}
			result[parts[0]] = ids;
		}
		return result;
	}

	private static IEnumerable<string> ReadAllowlist(string root, string relative, List<string> problems)
	{
		string path = Path.Combine(root, relative);
		if (!File.Exists(path))
		{
			problems.Add($"{relative}: missing allowlist");
			yield break;
		}
		foreach (string line in File.ReadLines(path))
		{
			string trimmed = line.Trim();
			if (trimmed.Length > 0 && !trimmed.StartsWith('#'))
			{
				yield return trimmed;
			}
		}
	}
}
