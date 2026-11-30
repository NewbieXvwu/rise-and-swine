using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Game code makes scene queries through GamePhysics. The physics replay runs
/// each attempt in its own physics scene, and a direct Physics query would look
/// in the default scene, where the level's colliders are not.
/// </summary>
internal static class PhysicsQueryChecks
{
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
	private static readonly HashSet<string> Exempt = new(StringComparer.Ordinal)
	{
		"Assets/Scripts/Assembly-CSharp/GamePhysics.cs",
		"Assets/Scripts/Assembly-CSharp/PhysicsReplay.cs",
	};

	public static void Run(string root, List<string> problems)
	{
		var scripts = Path.Combine(root, "Assets", "Scripts", "Assembly-CSharp");
		if (!Directory.Exists(scripts))
		{
			return;
		}
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		foreach (var file in Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
					 .OrderBy(p => p, StringComparer.Ordinal))
		{
			var relative = CodeModel.Relative(root, file);
			if (Exempt.Contains(relative))
			{
				continue;
			}
			var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, path: file);
			foreach (var invocation in tree.GetCompilationUnitRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				if (invocation.Expression is not MemberAccessExpressionSyntax access ||
					!Queries.Contains(access.Name.Identifier.ValueText) ||
					!IsPhysicsType(access.Expression))
				{
					continue;
				}
				var line = invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
				problems.Add($"{relative}:{line}: Physics.{access.Name.Identifier.ValueText} queries the default physics scene; " +
					"call GamePhysics so physics replays query their own scene");
			}
		}
	}

	private static bool IsPhysicsType(ExpressionSyntax expression) => expression switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText == "Physics",
		MemberAccessExpressionSyntax qualified => qualified.Name.Identifier.ValueText == "Physics" &&
			qualified.Expression switch
			{
				IdentifierNameSyntax ns => ns.Identifier.ValueText == "UnityEngine",
				AliasQualifiedNameSyntax global => global.Name.Identifier.ValueText == "UnityEngine",
				_ => false,
			},
		_ => false,
	};
}
