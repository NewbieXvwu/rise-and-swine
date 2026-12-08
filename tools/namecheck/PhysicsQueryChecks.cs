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
/// vendored code included (GameCode), wherever it lives, except code inside
/// the classes GamePhysics and PhysicsReplay (one each, in any namespace):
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
	// Code inside these classes is exempt, wherever their files are; any other
	// type in the same file, and any other branch, is still checked.
	private static readonly string[] Exempt = { "GamePhysics", "PhysicsReplay" };

	public static void Run(string root, List<string> problems)
	{
		var parses = new List<(string Relative, CompilationUnitSyntax Unit)>();
		foreach (var file in GameCode.Files(root, problems, includeVendored: true))
		{
			var relative = CodeModel.Relative(root, file);
			var text = Sources.Read(file);
			foreach (var symbols in SymbolSets(text))
			{
				var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);
				parses.Add((relative, Sources.Parse(text, options, file).GetCompilationUnitRoot()));
			}
		}
		var exempt = Exempt.Select(name => (Name: name, Namespace: GameCode.OnlyClass(name, parses.Select(p => (SyntaxNode)p.Unit), problems, "the physics query check"))).ToList();
		foreach (var group in parses.GroupBy(p => p.Relative))
		{
			var found = new SortedSet<(int Line, string Message)>();
			foreach (var (_, unit) in group)
			{
				Collect(unit, found, node => exempt.Any(e => GameCode.InsideClass(node, e.Name, e.Namespace)));
			}
			foreach (var (line, message) in found)
			{
				problems.Add($"{group.Key}:{line}: {message}; {Advice}");
			}
		}
	}

	private static void Collect(CompilationUnitSyntax unit, SortedSet<(int, string)> found, Func<SyntaxNode, bool> exempt)
	{
		foreach (var directive in unit.DescendantNodes().OfType<UsingDirectiveSyntax>())
		{
			if (!IsPhysicsName(directive.NamespaceOrType) || exempt(directive))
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
			if (!IsPhysicsName(access.Expression) || exempt(access))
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

	// SymbolSets by file text. Two checks ask for every game file, and the
	// self-test asks again for each case, which changes one or two files.
	private static readonly Dictionary<string, IReadOnlyList<string[]>> s_symbolSets = new(StringComparer.Ordinal);

	/// <summary>The symbol sets that together make every #if branch active at least once.</summary>
	internal static IReadOnlyList<string[]> SymbolSets(string text)
	{
		lock (s_symbolSets)
		{
			if (!s_symbolSets.TryGetValue(text, out var sets))
			{
				sets = ComputeSymbolSets(text).ToList();
				s_symbolSets[text] = sets;
			}
			return sets;
		}
	}

	private static IEnumerable<string[]> ComputeSymbolSets(string text)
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
