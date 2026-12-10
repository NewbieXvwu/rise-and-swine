using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Owner-scoped event subscriptions (owner-scoped event subscriptions note,
/// "检查"): a Unity object connects its EventManager handlers with an owner,
/// `EventManager.Connect(this, handler)`, so a destroyed object stops
/// answering events even when its Disconnect never ran.
///
/// `event-owner` counts each call bound to the one-parameter
/// `EventManager.Connect` whose caller (the method, lambda or local function
/// containing the call) is declared in a type deriving from
/// `UnityEngine.Object`, judged by the semantic model, not by names. It is
/// style debt counted per file and may only shrink. A plain C# or static
/// type's plain Connect is not counted: whether it has an owner depends on
/// what it is, which review decides.
///
/// `event-owner-null` is an error: an owner argument that is the constant
/// null (`null`, `default`, a cast of either) would only log at run time.
///
/// A Connect call that does not bind to one method still counts by its
/// argument count when every candidate is EventManager.Connect, so the check
/// never skips a call it cannot resolve.
/// </summary>
internal static class EventOwners
{
	public const string Rule = "event-owner";
	public const string NullRule = "event-owner-null";

	private const string EventManagerType = "RiseAndSwine.Core.EventManager";
	private const string OwnerParameter = "owner";

	/// <summary>
	/// The rule a call falls under, with the type whose code makes it, or
	/// null when the call is no EventManager.Connect or is an owned one with
	/// a real owner. The caller decides from the type whether `event-owner`
	/// applies.
	/// </summary>
	public static (string Rule, INamedTypeSymbol? Caller)? Classify(InvocationExpressionSyntax call, SemanticModel semantic)
	{
		var info = semantic.GetSymbolInfo(call);
		var candidates = info.Symbol is IMethodSymbol bound ? [bound] : info.CandidateSymbols.OfType<IMethodSymbol>().ToArray();
		if (candidates.Length == 0 || !candidates.All(IsConnect))
		{
			return null;
		}
		var arguments = call.ArgumentList.Arguments;
		var owned = info.Symbol is IMethodSymbol method ? method.Parameters.Length == 2 : arguments.Count == 2;
		if (!owned)
		{
			return (Rule, Caller(call, semantic));
		}
		var owner = arguments.FirstOrDefault(argument => argument.NameColon?.Name.Identifier.ValueText == OwnerParameter)
			?? arguments.FirstOrDefault(argument => argument.NameColon == null);
		return owner != null && semantic.GetConstantValue(owner.Expression) is { HasValue: true, Value: null }
			? (NullRule, Caller(call, semantic)) : null;
	}

	private static bool IsConnect(IMethodSymbol method) =>
		method.Name == "Connect" && method.ContainingType?.ToDisplayString() == EventManagerType;

	// The type whose code runs the call: a lambda's or local function's
	// containing type, a field initializer's type.
	private static INamedTypeSymbol? Caller(InvocationExpressionSyntax call, SemanticModel semantic)
	{
		for (var symbol = semantic.GetEnclosingSymbol(call.SpanStart); symbol != null; symbol = symbol.ContainingSymbol)
		{
			if (symbol is INamedTypeSymbol type)
			{
				return type;
			}
		}
		return null;
	}
}
