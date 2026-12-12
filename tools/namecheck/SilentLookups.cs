using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// The style rule `silent-lookup`: a lookup by a key or a name whose miss the
/// code swallows. AGENTS.md: "Any lookup that fails must log an error, never
/// skip silently." The lookups are those data drives: `Resources.Load`,
/// `AssetBundle.LoadAsset`, `GameObject.Find`, `Transform.Find` and
/// `Shader.Find` by name, a dictionary's `TryGetValue` and a registry's
/// `TryGet` by key. `GetComponent` is not counted: whether a prefab must have
/// a component is not in the code.
///
/// A miss is swallowed when the code that runs for it neither logs
/// (`Debug.Log*`, `Debug.Assert`) nor throws, nor says in a comment why a miss
/// is normal there:
///
/// - the result is tested, directly or through the local it is stored in,
///   by the first `if` or `?:` after it that tests it (`== null`, `!= null`,
///   `is null`, `!x`, a bare `x`, a `TryGetValue` call, also inside `&&` and
///   `||`), and the branch a miss takes (the `else` that is not there
///   included) is silent;
/// - the result is used through `?.`, or `??` that does not throw;
/// - a `TryGetValue`'s result is dropped.
///
/// A miss inside a Try-pattern method (named `Try…`, returning `bool`) whose
/// miss path returns `false` is not swallowed either: the method's contract
/// hands the miss to its caller, who decides what it means.
///
/// A result that is not tested is not swallowed: using it throws. A test
/// the rule cannot read (the result passed on, returned, a `switch`) is
/// left to review. Comments are read from the syntax tree's trivia, so a
/// comment on the `if`, in the miss branch, or on the statement with the
/// `?.` acknowledges the site. Each site is debt in the style baseline:
/// new code logs, throws or says why.
/// </summary>
internal static class SilentLookups
{
	public const string Rule = "silent-lookup";

	private static readonly HashSet<string> s_logs = new(StringComparer.Ordinal)
	{
		"Log", "LogError", "LogWarning", "LogException", "LogFormat", "LogErrorFormat", "LogWarningFormat", "LogAssertion",
		"LogAssertionFormat", "Assert",
	};

	public static void Collect(string file, SemanticModel semantic, Action<SyntaxNode, string, string> add)
	{
		// The game's own code: Editor tools, tests and test support may stop at
		// a miss without a word, their callers see it.
		if (!file.StartsWith("Assets/Scripts/", StringComparison.Ordinal) || GameCode.IsTestSupport(file))
		{
			return;
		}
		foreach (var call in semantic.SyntaxTree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
		{
			if (Kind(call, semantic) is not { } kind)
			{
				continue;
			}
			if (Swallowed(call, kind, semantic) is { } how)
			{
				add(call, Rule, $"{kind}, {how}: {ReflectionSites.Compact(call.ToString())}");
			}
		}
	}

	private static string? Kind(InvocationExpressionSyntax call, SemanticModel semantic)
	{
		var name = ReflectionSites.CalledName(call);
		var receiver = call.Expression switch
		{
			MemberAccessExpressionSyntax access => access.Expression,
			MemberBindingExpressionSyntax binding when binding.Parent?.Parent is ConditionalAccessExpressionSyntax conditional => conditional.Expression,
			_ => null,
		};
		var receiverText = receiver?.ToString();
		switch (name)
		{
			case "Load" when receiverText is "Resources" or "UnityEngine.Resources":
				return "Resources.Load";
			case "LoadAsset":
				return "AssetBundle.LoadAsset";
			case "Find" when receiverText is "GameObject" or "UnityEngine.GameObject":
				return "GameObject.Find";
			case "Find" when receiverText is "Shader" or "UnityEngine.Shader":
				return "Shader.Find";
			case "Find" when receiver == null ? IsTransform(semantic.GetEnclosingSymbol(call.SpanStart)?.ContainingType)
				: IsTransform(semantic.GetTypeInfo(receiver).Type as INamedTypeSymbol) || receiverText == "transform" || receiverText!.EndsWith(".transform", StringComparison.Ordinal):
				return "Transform.Find";
			case "TryGetValue" or "TryGet" when call.ArgumentList.Arguments.Count == 2
				&& call.ArgumentList.Arguments[1].RefKindKeyword.IsKind(SyntaxKind.OutKeyword):
				return name;
			default:
				return null;
		}
	}

	private static bool IsTransform(INamedTypeSymbol? type)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			if (current.Name == "Transform")
			{
				return true;
			}
		}
		return false;
	}

	// How a miss is swallowed, or null when it is not (or the rule cannot tell).
	private static string? Swallowed(InvocationExpressionSyntax call, string kind, SemanticModel semantic)
	{
		var isTry = kind is "TryGetValue" or "TryGet";
		var outer = Outer(call);
		if (isTry && outer.Parent is ExpressionStatementSyntax statement)
		{
			return LeadingComment(statement) ? null : "result dropped";
		}
		if (!isTry)
		{
			switch (outer.Parent)
			{
				case ConditionalAccessExpressionSyntax conditional when conditional.Expression == outer:
					return LeadingComment(Statement(conditional)) ? null : "used through ?.";
				case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.CoalesceExpression) && binary.Left == outer
					&& binary.Right is not ThrowExpressionSyntax:
					return LeadingComment(Statement(binary)) ? null : "?? default";
			}
		}
		// Tested where it is: `if (!d.TryGetValue(...))`, `if (Find(...) == null)`.
		if (Test(outer, node => node == outer || node == call, isTry) is { } direct)
		{
			return direct;
		}
		if (isTry)
		{
			return null;
		}
		// Stored in a local, then tested.
		var local = outer.Parent switch
		{
			EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator } => semantic.GetDeclaredSymbol(declarator) as ILocalSymbol,
			AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && assignment.Right == outer
				=> semantic.GetSymbolInfo(assignment.Left).Symbol as ILocalSymbol,
			_ => null,
		};
		if (local == null || Statement(outer) is not { Parent: BlockSyntax block } stored)
		{
			return null;
		}
		bool IsLocal(SyntaxNode node) => node is IdentifierNameSyntax identifier && identifier.Identifier.ValueText == local.Name
			&& SymbolEqualityComparer.Default.Equals(semantic.GetSymbolInfo(identifier).Symbol, local);
		foreach (var next in block.Statements.SkipWhile(s => s != stored).Skip(1))
		{
			foreach (var node in next.DescendantNodesAndSelf())
			{
				if (node is ConditionalAccessExpressionSyntax conditional && IsLocal(Strip(conditional.Expression)))
				{
					return LeadingComment(Statement(conditional)) ? null : "used through ?.";
				}
				if (node is BinaryExpressionSyntax binary && binary.IsKind(SyntaxKind.CoalesceExpression) && IsLocal(Strip(binary.Left)))
				{
					return binary.Right is ThrowExpressionSyntax || LeadingComment(Statement(binary)) ? null : "?? default";
				}
				if (node is IfStatementSyntax or ConditionalExpressionSyntax && Polarity(Condition(node), IsLocal, false) != 0)
				{
					return Test(Condition(node), IsLocal, false);
				}
			}
			if (next.DescendantNodesAndSelf().Any(IsLocal))
			{
				// Used before any test: a miss throws there.
				return null;
			}
		}
		return null;
	}

	private static ExpressionSyntax Condition(SyntaxNode node) => node switch
	{
		IfStatementSyntax statement => statement.Condition,
		ConditionalExpressionSyntax conditional => conditional.Condition,
		_ => throw new ArgumentException(node.Kind().ToString()),
	};

	// The call with what only wraps it: parentheses, a cast, `as`.
	private static ExpressionSyntax Outer(ExpressionSyntax expression)
	{
		var current = expression;
		while (current.Parent switch
			{
				ParenthesizedExpressionSyntax => true,
				CastExpressionSyntax cast => cast.Expression == current,
				BinaryExpressionSyntax binary => binary.IsKind(SyntaxKind.AsExpression) && binary.Left == current,
				PostfixUnaryExpressionSyntax postfix => postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression),
				_ => false,
			})
		{
			current = (ExpressionSyntax)current.Parent!;
		}
		return current;
	}

	private static SyntaxNode Strip(ExpressionSyntax expression)
	{
		while (expression is ParenthesizedExpressionSyntax parenthesized)
		{
			expression = parenthesized.Expression;
		}
		return expression;
	}

	// The if or ?: that tests the target, when the expression is (part of) its
	// condition: how its miss branch swallows the miss, or null.
	private static string? Test(ExpressionSyntax expression, Func<SyntaxNode, bool> isTarget, bool isTry)
	{
		SyntaxNode current = expression;
		while (current.Parent is ExpressionSyntax parent and (ParenthesizedExpressionSyntax or PrefixUnaryExpressionSyntax or BinaryExpressionSyntax
			or IsPatternExpressionSyntax))
		{
			current = parent;
		}
		var (condition, whenTrue, whenFalse, statement) = current.Parent switch
		{
			IfStatementSyntax ifStatement when ifStatement.Condition == current => (ifStatement.Condition, (SyntaxNode?)ifStatement.Statement,
				(SyntaxNode?)ifStatement.Else?.Statement, (SyntaxNode)ifStatement),
			ConditionalExpressionSyntax conditional when conditional.Condition == current => (conditional.Condition, conditional.WhenTrue,
				conditional.WhenFalse, Statement(conditional)),
			_ => (null, null, null, null),
		};
		if (condition == null)
		{
			return null;
		}
		var polarity = Polarity(condition, isTarget, isTry);
		if (polarity == 0)
		{
			return null;
		}
		var miss = polarity > 0 ? whenFalse : whenTrue;
		var found = polarity > 0 ? whenTrue : whenFalse;
		// A duplicate check: finding the key is the problem, and it is reported.
		if (found != null && Loud(found))
		{
			return null;
		}
		// A cache: a miss fills the entry it looked for.
		if (isTry && miss != null && Fills(miss, condition))
		{
			return null;
		}
		if (miss == null && polarity > 0 && statement is IfStatementSyntax { Parent: BlockSyntax block } test && Exits(whenTrue!))
		{
			// `if (found) { ...; return; }`: a miss goes on after the if.
			// Up to the statement that leaves the block: what a miss does instead.
			var after = block.Statements.SkipWhile(s => s != test).Skip(1).ToList();
			var end = after.FindIndex(s => Exits(s));
			var rest = end < 0 ? after : after.Take(end + 1).ToList();
			return rest.Any(Loud) || LeadingComment(test) || rest.Any(s => LeadingComment(s)) || isTry && rest.Any(s => Fills(s, condition))
				|| rest.Any(ReturnsFalse) && InTryPattern(test)
				? null : "silent after the if";
		}
		if (miss == null)
		{
			return LeadingComment(statement!) ? null : "no else for a miss";
		}
		return Loud(miss) || HasComment(miss) || LeadingComment(statement!) || ReturnsFalse(miss) && InTryPattern(statement!)
			? null : "silent miss branch";
	}

	// In a Try-pattern method or local function: named Try followed by an
	// upper-case letter, returning bool. A lambda in between has its own
	// contract, so it stops the search.
	private static bool InTryPattern(SyntaxNode node)
	{
		foreach (var ancestor in node.Ancestors())
		{
			switch (ancestor)
			{
				case AnonymousFunctionExpressionSyntax:
					return false;
				case LocalFunctionStatementSyntax local:
					return IsTryPattern(local.Identifier.ValueText, local.ReturnType);
				case MethodDeclarationSyntax method:
					return IsTryPattern(method.Identifier.ValueText, method.ReturnType);
				case MemberDeclarationSyntax:
					return false;
			}
		}
		return false;
	}

	private static bool IsTryPattern(string name, TypeSyntax returnType) =>
		name.Length > 3 && name.StartsWith("Try", StringComparison.Ordinal) && char.IsUpper(name[3])
		&& returnType is PredefinedTypeSyntax predefined && predefined.Keyword.IsKind(SyntaxKind.BoolKeyword);

	// Returns false here, not in a lambda or local function inside it.
	private static bool ReturnsFalse(SyntaxNode node) =>
		node.DescendantNodesAndSelf(child => child is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
			.OfType<ReturnStatementSyntax>().Any(statement => statement.Expression is { } value && Strip(value).IsKind(SyntaxKind.FalseLiteralExpression));

	// +1 when the condition being true means the lookup found something, -1
	// when it means a miss, 0 when the condition does not test it.
	private static int Polarity(ExpressionSyntax condition, Func<SyntaxNode, bool> isTarget, bool isTry)
	{
		var node = Strip(condition);
		switch (node)
		{
			case PrefixUnaryExpressionSyntax not when not.IsKind(SyntaxKind.LogicalNotExpression):
				return isTarget(Strip(not.Operand)) && !isTry ? -1 : -Polarity(not.Operand, isTarget, isTry);
			case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) || binary.IsKind(SyntaxKind.LogicalOrExpression):
				var left = Polarity(binary.Left, isTarget, isTry);
				return left != 0 ? left : Polarity(binary.Right, isTarget, isTry);
			case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression):
				var tested = binary.Right.IsKind(SyntaxKind.NullLiteralExpression) ? Strip(binary.Left)
					: binary.Left.IsKind(SyntaxKind.NullLiteralExpression) ? Strip(binary.Right) : null;
				if (tested != null && isTarget(tested))
				{
					return binary.IsKind(SyntaxKind.EqualsExpression) ? -1 : 1;
				}
				return 0;
			case IsPatternExpressionSyntax pattern when isTarget(Strip(pattern.Expression)):
				return pattern.Pattern switch
				{
					ConstantPatternSyntax constant when constant.Expression.IsKind(SyntaxKind.NullLiteralExpression) => -1,
					UnaryPatternSyntax { Pattern: ConstantPatternSyntax constant } when constant.Expression.IsKind(SyntaxKind.NullLiteralExpression) => 1,
					_ => 1,
				};
			default:
				return isTarget(node) ? 1 : 0;
		}
	}

	// The miss branch stores into the dictionary the lookup read (`d[k] = v`,
	// `d.Add(k, v)`, `d.TryAdd(k, v)`): a cache or a counter, whose miss is
	// how an entry starts.
	private static bool Fills(SyntaxNode miss, ExpressionSyntax condition)
	{
		var lookup = condition.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>()
			.FirstOrDefault(call => ReflectionSites.CalledName(call) is "TryGetValue" or "TryGet");
		if (lookup?.Expression is not MemberAccessExpressionSyntax { Expression: var dictionary })
		{
			return false;
		}
		var text = dictionary.ToString();
		return miss.DescendantNodesAndSelf().Any(node => node switch
		{
			AssignmentExpressionSyntax { Left: ElementAccessExpressionSyntax element } => element.Expression.ToString() == text,
			InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call =>
				ReflectionSites.CalledName(call) is "Add" or "TryAdd" && access.Expression.ToString() == text,
			_ => false,
		});
	}

	// Always leaves the block: its last statement returns, throws, breaks or continues.
	private static bool Exits(SyntaxNode node) => node switch
	{
		BlockSyntax block => block.Statements.LastOrDefault() is { } last && Exits(last),
		ReturnStatementSyntax or ThrowStatementSyntax or BreakStatementSyntax or ContinueStatementSyntax => true,
		_ => false,
	};

	// Logs or throws.
	private static bool Loud(SyntaxNode node) => node.DescendantNodesAndSelf().Any(child => child switch
	{
		ThrowStatementSyntax or ThrowExpressionSyntax => true,
		InvocationExpressionSyntax invocation => s_logs.Contains(ReflectionSites.CalledName(invocation))
			&& invocation.Expression is MemberAccessExpressionSyntax { Expression: var receiver }
			&& receiver.ToString() is "Debug" or "UnityEngine.Debug",
		_ => false,
	});

	// A comment in the node (the miss branch), or just before it.
	private static bool HasComment(SyntaxNode node) => node.DescendantTrivia(descendIntoTrivia: true).Concat(node.GetLeadingTrivia()).Any(IsComment);

	// A comment just before the statement.
	private static bool LeadingComment(SyntaxNode node) => node.GetLeadingTrivia().Any(IsComment);

	private static bool IsComment(SyntaxTrivia trivia) =>
		trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia);

	// The statement a node is in, or the member it is in when it has none (an
	// expression-bodied member), whose leading comment speaks for it.
	private static SyntaxNode Statement(SyntaxNode node) =>
		(SyntaxNode?)node.FirstAncestorOrSelf<StatementSyntax>() ?? node.FirstAncestorOrSelf<MemberDeclarationSyntax>() ?? node;
}
