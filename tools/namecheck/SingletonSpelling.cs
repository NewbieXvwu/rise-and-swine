using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Where `Singleton&lt;T&gt;.Instance` and `Singleton&lt;T&gt;.IsInstantiated()` can be
/// written `T.Instance` and `T.IsInstantiated()` (H3g-1, the H3g class-split
/// note). C# finds a static member of a base class through the derived type's
/// name, and the compiler emits the same reference to
/// `Singleton&lt;T&gt;::get_Instance()` for both spellings, so the IL is the same,
/// but only where `T.Instance` binds to that very member:
///
/// - T must be a closed, concrete type: a type parameter is CS0704, and a type
///   that contains one is left alone;
/// - `T` written as an expression at that place must bind to the type itself,
///   not to a field, property or local of the same name (Color Color);
/// - `T.Instance` must bind to `Singleton&lt;T&gt;.Instance`: CoroutineRunner
///   hides it with its own `new static Instance`, which creates an object
///   when none is found;
/// - nothing inside `nameof`.
///
/// The rewriter (tools/format/SingletonSpelling) rewrites the sites this
/// accepts and nothing else; the name checker (SingletonSpellingChecks)
/// rejects them once the pass has run. Both link this file.
/// </summary>
internal static class SingletonSpelling
{
	public const string TypeName = "Singleton";

	public static readonly string[] Members = { "Instance", "IsInstantiated" };

	/// <summary>One access: `Qualifier.Member`, where the qualifier names
	/// Singleton&lt;Argument&gt;; Reason is null when it may be written
	/// `Argument.Member`.</summary>
	public sealed record Site(MemberAccessExpressionSyntax Access, TypeSyntax Argument, string Member, int Line, string? Reason)
	{
		public string Written => $"{Access.Expression}.{Member}";

		public string Shorter => $"{Argument}.{Member}";
	}

	/// <summary>Every access to Singleton&lt;T&gt;.Instance or .IsInstantiated in
	/// the active code of a tree.</summary>
	public static List<Site> Find(SemanticModel model, SyntaxNode root)
	{
		var sites = new List<Site>();
		foreach (var access in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
		{
			var member = access.Name.Identifier.ValueText;
			if (!access.IsKind(SyntaxKind.SimpleMemberAccessExpression) || !Members.Contains(member)
				|| SingletonName(access.Expression) is not { } generic)
			{
				continue;
			}
			if (model.GetSymbolInfo(access).Symbol is not { IsStatic: true } symbol || !IsSingletonMember(symbol, member))
			{
				continue;
			}
			var argument = generic.TypeArgumentList.Arguments[0];
			var line = access.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
			sites.Add(new Site(access, argument, member, line, Check(model, access, argument, symbol)));
		}
		return sites;
	}

	/// <summary>The tree with every accepted site written the short way, the
	/// qualifier's trivia kept.</summary>
	public static SyntaxNode Rewrite(SyntaxNode root, IEnumerable<Site> sites)
	{
		var qualifiers = sites.Where(site => site.Reason == null).ToDictionary(site => (SyntaxNode)site.Access.Expression, site => site.Argument);
		return root.ReplaceNodes(qualifiers.Keys, (original, _) =>
			qualifiers[original].WithoutTrivia().WithLeadingTrivia(original.GetLeadingTrivia()).WithTrailingTrivia(original.GetTrailingTrivia()));
	}

	// `Singleton<X>`, `A.B.Singleton<X>` or `alias::Singleton<X>` with one type argument.
	private static GenericNameSyntax? SingletonName(ExpressionSyntax expression)
	{
		var name = expression switch
		{
			GenericNameSyntax generic => generic,
			MemberAccessExpressionSyntax { Name: GenericNameSyntax generic } => generic,
			QualifiedNameSyntax { Right: GenericNameSyntax generic } => generic,
			AliasQualifiedNameSyntax { Name: GenericNameSyntax generic } => generic,
			_ => null,
		};
		return name is { TypeArgumentList.Arguments.Count: 1 } && name.Identifier.ValueText == TypeName ? name : null;
	}

	private static bool IsSingletonMember(ISymbol symbol, string member) =>
		symbol.Name == member
		&& symbol.ContainingType is { Name: TypeName, Arity: 1 } type
		&& (symbol is IPropertySymbol || symbol is IMethodSymbol { Parameters.Length: 0 })
		&& SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, symbol.ContainingType.OriginalDefinition);

	private static string? Check(SemanticModel model, MemberAccessExpressionSyntax access, TypeSyntax argument, ISymbol symbol)
	{
		var type = ((INamedTypeSymbol)symbol.ContainingType).TypeArguments[0];
		if (type is ITypeParameterSymbol)
		{
			return $"the type argument {argument} is a type parameter (`{argument}.{access.Name}` is CS0704)";
		}
		if (type is not INamedTypeSymbol closed || closed.TypeKind == TypeKind.Error)
		{
			return $"the type argument {argument} does not bind to a named type";
		}
		if (ContainsTypeParameter(closed))
		{
			return $"the type argument {argument} contains a type parameter";
		}
		if (InsideNameof(access, model))
		{
			return "inside nameof";
		}
		var position = access.SpanStart;
		// A type name alone is not a value, so it comes back as the only candidate.
		var named = model.GetSpeculativeSymbolInfo(position, argument.WithoutTrivia(), SpeculativeBindingOption.BindAsExpression);
		var qualifier = named.Symbol ?? (named.CandidateSymbols.Length == 1 ? named.CandidateSymbols[0] : null);
		if (!SymbolEqualityComparer.Default.Equals(qualifier, type))
		{
			return $"`{argument}` here binds to {Describe(qualifier)}, not to the type";
		}
		ExpressionSyntax shorter = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, argument.WithoutTrivia(), access.Name.WithoutTrivia());
		var bound = model.GetSpeculativeSymbolInfo(position, shorter, SpeculativeBindingOption.BindAsExpression);
		var shorterSymbol = bound.Symbol ?? (bound.CandidateSymbols.Length == 1 ? bound.CandidateSymbols[0] : null);
		if (access.Parent is InvocationExpressionSyntax invocation && invocation.Expression == access)
		{
			// A method group binds through the call.
			var call = model.GetSpeculativeSymbolInfo(position, invocation.WithExpression(shorter).WithoutTrivia(), SpeculativeBindingOption.BindAsExpression);
			shorterSymbol = call.Symbol;
		}
		if (!SymbolEqualityComparer.Default.Equals(shorterSymbol, symbol))
		{
			return $"`{argument}.{access.Name}` binds to {Describe(shorterSymbol)}, not to {symbol.ContainingType.ToDisplayString()}.{symbol.Name}";
		}
		return null;
	}

	private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
	{
		ITypeParameterSymbol => true,
		INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType != null && ContainsTypeParameter(named.ContainingType)),
		IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
		_ => false,
	};

	private static bool InsideNameof(SyntaxNode node, SemanticModel model) =>
		node.Ancestors().OfType<InvocationExpressionSyntax>().Any(invocation =>
			invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" } && model.GetSymbolInfo(invocation).Symbol == null);

	private static string Describe(ISymbol? symbol) => symbol == null ? "nothing" : $"the {symbol.Kind.ToString().ToLowerInvariant()} {symbol.ToDisplayString()}";
}
