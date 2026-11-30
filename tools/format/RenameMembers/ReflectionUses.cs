using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace RenameMembers;

// Every way the code of all assemblies may find a member by a string, worked
// out once with the compilers' semantic models:
//
// - Constants: every compile-time constant string (a literal, a constant
//   concatenation such as "O" + "ld", a constant interpolated string, nameof),
//   which may name a member through a helper that passes it on.
// - Lookups: the constant names given to a call that finds members by name
//   (reflection, Unity messages, Invoke and string coroutines, serialized
//   property paths, expression trees) or to an attribute.
// - Sites: those calls whose name is not a constant, with the types they can
//   search: typeof(X) searches X and its base types, x.GetType() also every
//   type derived from x's static type, a Unity message every MonoBehaviour.
//   A call that lists members (GetFields, GetMethods ...) is such a site too:
//   whoever reads the list sees the names. A site whose types are unknown,
//   or that reaches a type of the game, must be listed in
//   reflection-sites.txt with where its names come from; otherwise it refuses
//   renames there (or everywhere when unknown).
public sealed class ReflectionUses
{
	// A call by a name that is not a constant. Call is the receiver, the called
	// method and the text of those name arguments
	// (`component.GetType().GetField(propertyData.name)`), which with Member
	// identifies the site in reflection-sites.txt.
	public sealed record Site(string Where, string Member, string Call, IReadOnlyList<INamedTypeSymbol>? Reach, bool MethodsOnly);

	public Dictionary<string, string> Constants { get; } = new(StringComparer.Ordinal);
	public Dictionary<string, string> Lookups { get; } = new(StringComparer.Ordinal);
	// Constant names given to a reflection call whose BindingFlags may hold
	// IgnoreCase (a constant with it, or flags that are not a constant).
	public Dictionary<string, string> CaseInsensitiveLookups { get; } = new(StringComparer.OrdinalIgnoreCase);
	public List<Site> Sites { get; } = new();

	// The containing types and names of the calls that find members by name.
	private static readonly Dictionary<string, string[]> ByName = new(StringComparer.Ordinal)
	{
		["System.Type"] = new[] { "GetField", "GetProperty", "GetMethod", "GetMember", "GetEvent", "GetNestedType", "InvokeMember",
			"GetFields", "GetProperties", "GetMethods", "GetMembers", "GetEvents", "GetNestedTypes" },
		["System.Reflection.TypeInfo"] = new[] { "GetField", "GetProperty", "GetMethod", "GetMember", "GetEvent", "GetNestedType", "GetDeclaredField",
			"GetDeclaredProperty", "GetDeclaredMethod", "GetDeclaredMethods", "GetDeclaredEvent", "GetDeclaredNestedType",
			"GetFields", "GetProperties", "GetMethods", "GetMembers", "GetEvents", "GetNestedTypes" },
		["System.Reflection.IReflect"] = new[] { "GetField", "GetProperty", "GetMethod", "GetMember", "InvokeMember",
			"GetFields", "GetProperties", "GetMethods", "GetMembers" },
		["System.Reflection.RuntimeReflectionExtensions"] = new[] { "GetRuntimeField", "GetRuntimeProperty", "GetRuntimeMethod", "GetRuntimeEvent",
			"GetRuntimeFields", "GetRuntimeProperties", "GetRuntimeMethods", "GetRuntimeEvents" },
		["System.Delegate"] = new[] { "CreateDelegate" },
		["System.Linq.Expressions.Expression"] = new[] { "Property", "Field", "PropertyOrField", "Call" },
		["UnityEngine.Component"] = new[] { "SendMessage", "SendMessageUpwards", "BroadcastMessage" },
		["UnityEngine.GameObject"] = new[] { "SendMessage", "SendMessageUpwards", "BroadcastMessage" },
		["UnityEngine.MonoBehaviour"] = new[] { "Invoke", "InvokeRepeating", "CancelInvoke", "IsInvoking", "StartCoroutine", "StopCoroutine" },
		["UnityEditor.SerializedObject"] = new[] { "FindProperty" },
		["UnityEditor.SerializedProperty"] = new[] { "FindPropertyRelative" },
	};

	private static readonly HashSet<string> Names = ByName.Values.SelectMany(n => n).ToHashSet(StringComparer.Ordinal);

	private const int IgnoreCase = 1; // BindingFlags.IgnoreCase

	public static ReflectionUses Find(IReadOnlyDictionary<string, CSharpCompilation> compilations, IReadOnlyList<INamedTypeSymbol> allTypes, string root)
	{
		var uses = new ReflectionUses();
		var behaviours = allTypes.Where(t => DerivesFrom(t, "UnityEngine.MonoBehaviour")).ToList();
		foreach (var compilation in compilations.Values)
		{
			foreach (var tree in compilation.SyntaxTrees)
			{
				var model = compilation.GetSemanticModel(tree);
				string Where(SyntaxNode node) => $"{NameGuards.Relative(root, tree.FilePath)}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
				foreach (var node in tree.GetRoot().DescendantNodes())
				{
					switch (node)
					{
						case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
							uses.Constants.TryAdd(literal.Token.ValueText, Where(literal));
							break;
						case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression) && binary.Parent is not BinaryExpressionSyntax:
						case InterpolatedStringExpressionSyntax:
						case InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } }:
							if (model.GetConstantValue(node) is { HasValue: true, Value: string value })
								uses.Constants.TryAdd(value, Where(node));
							break;
						case AttributeArgumentSyntax argument:
							if (model.GetConstantValue(argument.Expression) is { HasValue: true, Value: string named })
								uses.Lookups.TryAdd(named, Where(argument));
							break;
					}
					if (node is InvocationExpressionSyntax call && Names.Contains(CalledName(call)))
						uses.Call(call, model, Where(call), allTypes, behaviours);
				}
			}
		}
		return uses;
	}

	private void Call(InvocationExpressionSyntax call, SemanticModel model, string where, IReadOnlyList<INamedTypeSymbol> allTypes,
		List<INamedTypeSymbol> behaviours)
	{
		if (model.GetOperation(call) is not IInvocationOperation invocation)
			return;
		var method = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
		var owner = method.ContainingType.OriginalDefinition.ToDisplayString();
		if (!ByName.TryGetValue(owner, out var names) || !names.Contains(method.Name))
			return;
		var named = invocation.Arguments.Where(a => a.Parameter?.Type.SpecialType == SpecialType.System_String).ToList();
		var lists = method.ReturnType is IArrayTypeSymbol || method.ReturnType.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T;
		if (named.Count == 0 && !lists)
			return;
		var dynamic = lists;
		var flags = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Type.ToDisplayString() == "System.Reflection.BindingFlags");
		var ignoreCase = flags != null && flags.ArgumentKind != ArgumentKind.DefaultValue
			&& (flags.Value.ConstantValue is not { HasValue: true, Value: int value } || (value & IgnoreCase) != 0);
		var texts = new List<string>();
		foreach (var argument in named)
		{
			if (argument.Value.ConstantValue is { HasValue: true, Value: string name })
			{
				Lookups.TryAdd(name, where);
				if (ignoreCase)
					CaseInsensitiveLookups.TryAdd(name, where);
			}
			else if (argument.ArgumentKind != ArgumentKind.DefaultValue)
			{
				dynamic = true;
				texts.Add(Compact(argument.Syntax.ToString()));
			}
		}
		if (!dynamic)
			return;
		IReadOnlyList<INamedTypeSymbol>? reach;
		var methodsOnly = false;
		switch (owner)
		{
			case "System.Type" or "System.Reflection.TypeInfo" or "System.Reflection.IReflect":
				reach = Searched(invocation.Instance, allTypes);
				break;
			case "System.Reflection.RuntimeReflectionExtensions" or "System.Delegate":
				reach = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Type.ToDisplayString() == "System.Type") is { } type
					? Searched(type.Value, allTypes) : null;
				methodsOnly = owner == "System.Delegate";
				break;
			case "UnityEngine.Component" or "UnityEngine.GameObject":
				reach = behaviours;
				methodsOnly = true;
				break;
			case "UnityEngine.MonoBehaviour":
				var receiver = invocation.Instance?.Type as INamedTypeSymbol;
				reach = receiver == null ? null : Family(receiver, allTypes);
				methodsOnly = true;
				break;
			default:
				reach = null;
				break;
		}
		var member = model.GetEnclosingSymbol(call.SpanStart);
		while (member is IMethodSymbol { MethodKind: MethodKind.LocalFunction or MethodKind.AnonymousFunction } inner)
			member = inner.ContainingSymbol;
		if (reach != null && !reach.Any(t => t.Locations.Any(l => l.IsInSource)))
			return;
		// The receiver is part of the call: typeof(W).GetField(name) and
		// typeof(V).GetField(name) in one member are two different sites.
		var target = call.Expression switch
		{
			MemberAccessExpressionSyntax access => Compact(access.Expression.ToString()) + ".",
			MemberBindingExpressionSyntax when call.Parent is ConditionalAccessExpressionSyntax conditional => Compact(conditional.Expression.ToString()) + "?.",
			_ => "",
		};
		Sites.Add(new Site(where, member?.GetDocumentationCommentId() ?? "?", $"{target}{method.Name}({string.Join(", ", texts)})",
			reach, methodsOnly));
	}

	// The types a Type value searches: typeof(X) is X and its base types;
	// x.GetType() is also every type derived from x's static type; anything
	// else, or an object, is unknown.
	private static IReadOnlyList<INamedTypeSymbol>? Searched(IOperation? value, IReadOnlyList<INamedTypeSymbol> allTypes)
	{
		while (value is IConversionOperation conversion)
			value = conversion.Operand;
		switch (value)
		{
			case ITypeOfOperation { TypeOperand: INamedTypeSymbol type }:
				return Bases(type).ToList();
			case IInvocationOperation { TargetMethod.Name: "GetType", TargetMethod.Parameters.Length: 0, Instance.Type: INamedTypeSymbol type }
				when type.SpecialType != SpecialType.System_Object && type.TypeKind != TypeKind.Interface:
				return Family(type, allTypes);
			default:
				return null;
		}
	}

	private static List<INamedTypeSymbol> Family(INamedTypeSymbol type, IReadOnlyList<INamedTypeSymbol> allTypes) =>
		Bases(type).Concat(allTypes.Where(t => Bases(t).Skip(1).Any(b => SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, type.OriginalDefinition)))).ToList();

	private static IEnumerable<INamedTypeSymbol> Bases(INamedTypeSymbol type)
	{
		for (var current = type; current != null; current = current.BaseType)
			yield return current.OriginalDefinition;
	}

	private static bool DerivesFrom(INamedTypeSymbol type, string name) => Bases(type).Any(t => t.ToDisplayString() == name);

	private static string Compact(string text) => string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

	private static string CalledName(InvocationExpressionSyntax call) => call.Expression switch
	{
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		SimpleNameSyntax name => name.Identifier.ValueText,
		MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
		_ => "",
	};
}
