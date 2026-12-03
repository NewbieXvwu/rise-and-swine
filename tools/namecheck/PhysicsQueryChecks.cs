using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Game code makes scene queries through GamePhysics. The physics replay runs
/// each attempt in its own physics scene, and a direct Physics query would look
/// in the default scene, where the level's colliders are not.
///
/// Rejected in every file Assembly-CSharp compiles under Assets/Scripts,
/// vendored code included (GameCode), wherever it lives:
/// - Physics.&lt;query&gt;(...) and UnityEngine.Physics.&lt;query&gt;(...);
/// - any use of Physics.defaultPhysicsScene, which reaches the same scene
///   through PhysicsScene's queries;
/// - `using static UnityEngine.Physics` and aliases of UnityEngine.Physics,
///   which would make the queries callable without the type name.
/// Every preprocessor branch is checked: a file is parsed once for each
/// combination of the symbols its #if and #elif directives test.
/// Physics2D is not covered: the game has no 2D physics and the replay only
/// gives each attempt its own 3D physics scene.
/// </summary>
internal static class PhysicsQueryChecks
{
	private const string Advice = "call GamePhysics so physics replays query their own scene";

	// More symbols than this are checked all-defined, none-defined and one at a
	// time instead of in every combination.
	private const int MaxCombinedSymbols = 8;

	private static readonly HashSet<string> Queries = new(StringComparer.Ordinal)
	{
		"Raycast", "RaycastAll", "RaycastNonAlloc", "Linecast",
		"SphereCast", "SphereCastAll", "SphereCastNonAlloc",
		"CapsuleCast", "CapsuleCastAll", "CapsuleCastNonAlloc",
		"BoxCast", "BoxCastAll", "BoxCastNonAlloc",
		"OverlapSphere", "OverlapSphereNonAlloc", "OverlapBox", "OverlapBoxNonAlloc",
		"OverlapCapsule", "OverlapCapsuleNonAlloc",
		"CheckSphere", "CheckBox", "CheckCapsule",
	};

	// GamePhysics wraps the queries. The replay harness simulates scenes itself.
	// A file that declares either type is exempt, wherever it is.
	private static readonly HashSet<string> Exempt = new(StringComparer.Ordinal) { "GamePhysics", "PhysicsReplay" };

	public static void Run(string root, List<string> problems)
	{
		foreach (var file in GameCode.Files(root, includeVendored: true))
		{
			var relative = CodeModel.Relative(root, file);
			var text = Sources.Read(file);
			// Declared in any branch (PhysicsReplay is inside #if UNITY_EDITOR).
			if (SymbolSets(text).Any(symbols => GameCode.DeclaredTypes(CSharpSyntaxTree.ParseText(text,
				new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols)).GetRoot()).Any(Exempt.Contains)))
			{
				continue;
			}
			var found = new SortedSet<(int Line, string Message)>();
			foreach (var symbols in SymbolSets(text))
			{
				var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);
				var unit = CSharpSyntaxTree.ParseText(text, options, path: file).GetCompilationUnitRoot();
				Collect(unit, found);
			}
			foreach (var (line, message) in found)
			{
				problems.Add($"{relative}:{line}: {message}; {Advice}");
			}
		}
	}

	private static void Collect(CompilationUnitSyntax unit, SortedSet<(int, string)> found)
	{
		foreach (var directive in unit.DescendantNodes().OfType<UsingDirectiveSyntax>())
		{
			if (!IsPhysicsName(directive.NamespaceOrType))
			{
				continue;
			}
			if (directive.StaticKeyword.IsKind(SyntaxKind.StaticKeyword))
			{
				found.Add((Line(directive), "using static UnityEngine.Physics makes the default-scene queries callable by name"));
			}
			else if (directive.Alias != null)
			{
				found.Add((Line(directive), $"the alias {directive.Alias.Name.Identifier.ValueText} names UnityEngine.Physics"));
			}
		}

		foreach (var access in unit.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
		{
			var member = access.Name.Identifier.ValueText;
			if (!IsPhysicsName(access.Expression))
			{
				continue;
			}
			if (member == "defaultPhysicsScene")
			{
				found.Add((Line(access), "Physics.defaultPhysicsScene is the default physics scene"));
			}
			else if (Queries.Contains(member) && access.Parent is InvocationExpressionSyntax)
			{
				found.Add((Line(access), $"Physics.{member} queries the default physics scene"));
			}
		}
	}

	private static bool IsPhysicsName(SyntaxNode node) => node switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText == "Physics",
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText == "Physics" && IsUnityEngine(qualified.Left),
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "Physics" && IsUnityEngine(access.Expression),
		AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText == "Physics",
		_ => false,
	};

	private static bool IsUnityEngine(SyntaxNode node) => node switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText == "UnityEngine",
		AliasQualifiedNameSyntax global => global.Name.Identifier.ValueText == "UnityEngine",
		_ => false,
	};

	private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

	/// <summary>The symbol sets that together make every #if branch active at least once.</summary>
	internal static IEnumerable<string[]> SymbolSets(string text)
	{
		var unit = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest)).GetCompilationUnitRoot();
		var symbols = unit.DescendantTrivia()
			.Select(trivia => trivia.GetStructure())
			.SelectMany(structure => structure switch
			{
				IfDirectiveTriviaSyntax ifDirective => Symbols(ifDirective.Condition),
				ElifDirectiveTriviaSyntax elif => Symbols(elif.Condition),
				_ => Enumerable.Empty<string>(),
			})
			.Distinct(StringComparer.Ordinal)
			.OrderBy(s => s, StringComparer.Ordinal)
			.ToArray();

		if (symbols.Length <= MaxCombinedSymbols)
		{
			for (var mask = 0; mask < 1 << symbols.Length; mask++)
			{
				yield return symbols.Where((_, i) => (mask & (1 << i)) != 0).ToArray();
			}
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

	private static IEnumerable<string> Symbols(ExpressionSyntax condition) =>
		condition.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Select(name => name.Identifier.ValueText);
}
