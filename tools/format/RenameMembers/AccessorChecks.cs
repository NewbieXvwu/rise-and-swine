using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace RenameMembers;

// `RenameMembers check-accessors` (H5 step 4c): whether each entry of a
// mapping that turns members into properties or makes fields private
// (MemberRename.Becomes) can be made without changing what the code does,
// checked on the sources before the change. `apply` (AccessorRewriter) runs
// these checks and makes the change; compare_il.py --member-renames then
// proves the IL (SourceProof IlAccessors). A refusal here is something that
// proof would fail on, or could not see: a name that is data, or reflection.
//
// A method that becomes a getter or a setter is refused when:
// - it is not an ordinary method, is generic, extern, partial, an extension
//   method or an explicit interface implementation; a getter takes
//   parameters, returns nothing or returns by reference; a setter does not
//   take exactly one parameter by value without a default, or returns a
//   value; a setter's getter is of another type, or differs in `static`,
//   `virtual`, `abstract`, `override` or `sealed`, or is less accessible;
// - it overrides, is overridden by, implements or is implemented by a
//   method that is not declared in the game's sources, or not mapped to the
//   same kind of accessor of a property of the same name;
// - the property's name, or its accessors' names, are already used on the
//   type, a base type or a derived type by anything but the methods mapped
//   to that property, or by a member of an interface one of them implements;
// - it is used other than by calling it (a method group, a delegate, nameof,
//   an expression tree ...), or a setter's call is not a statement (or the
//   body of a lambda or `=>` member) that can become an assignment, or is
//   made through `?.` (C# 9 has no `?.` assignment), or a getter's call
//   throws its value away (a property read cannot stand alone);
// - NameGuards.CheckAccessor refuses it (names that are data, strings,
//   reflection, Unity messages, the batch's scope).
//
// A field that becomes a property's private backing field is refused when:
// - it is a constant, volatile, a fixed-size buffer, or a struct's field;
// - the property's or the field's new name is already used on the type, a
//   base type or a derived type, or by a member of an interface one of them
//   implements (the property may take the field's own name when the entry
//   renames the field);
// - code outside the type passes it by `ref`, `out` or `in` (also an `in`
//   parameter given the field without the keyword), takes its address or a
//   `ref` to it, or, when its type may be a struct (a struct, or a type
//   parameter not constrained to a class), uses it as anything but a value
//   to read or a field of it to read (a method call, a write, an indexer,
//   `?.`, `foreach`, `using`, `fixed` or `await` would act on a copy), or
//   names it in nameof;
// - NameGuards.CheckAccessor refuses it.
//
// A field that only becomes private ("private", with --allow-access) is
// refused when it is a constant, private already, used outside its type
// (and the types nested in it), its new name is taken, or
// NameGuards.CheckAccessor refuses it.
//
// Every entry is refused when its old or new names (with get_X and set_X)
// appear in an inactive `#if` branch, which no compiler checks, or in a
// `dynamic` member access, which binds by name at run time. The report says
// where a field needs [SerializeField] (a public field Unity serializes that
// does not have it already) and where code outside the type writes it (the
// property then needs a setter).
public static class AccessorChecks
{
	// SerializeField: the entries whose field Unity serialized, which takes
	// [SerializeField]; Written: the "property" entries whose field code
	// outside its type writes, whose property needs a setter; Symbols: each
	// entry's member, in Compilations (for `apply`).
	public sealed record Result(List<string> Problems, List<string> Notes)
	{
		public HashSet<MemberRename> SerializeField { get; } = new();
		public HashSet<MemberRename> Written { get; } = new();
		public Dictionary<MemberRename, ISymbol> Symbols { get; init; } = new();
		public Dictionary<string, CSharpCompilation> Compilations { get; init; } = new();
	}

	public static Result Check(IReadOnlyList<Project> projects, IReadOnlyList<MemberRename> entries, NameGuards? guards = null, string root = "")
	{
		var problems = new List<string>();
		var notes = new List<string>();
		var compilations = MemberRenamer.Compile(projects);
		var symbols = new Dictionary<MemberRename, ISymbol>();
		var result = new Result(problems, notes) { Symbols = symbols, Compilations = compilations };
		foreach (var (name, compilation) in compilations)
		{
			foreach (var error in compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(5))
				problems.Add($"{name} does not compile: {error}");
		}
		if (problems.Count > 0)
			return result;
		foreach (var entry in entries)
		{
			if (entry.Becomes == null)
			{
				problems.Add($"{entry.Member}: a plain rename; check and apply it with `apply`, in a mapping of its own");
				continue;
			}
			var problem = MemberRenameMapping.Check(entry)
				?? (entry.Becomes == MemberRename.Private && guards is { AllowAccess: false }
					? "it only makes a field private, which needs --allow-access" : null);
			ISymbol? symbol = null;
			if (problem == null && !compilations.TryGetValue(entry.Assembly, out var compilation))
				problem = $"no project is called {entry.Assembly}";
			else if (problem == null)
			{
				symbol = DocumentationCommentId.GetFirstSymbolForDeclarationId(entry.Member, compilations[entry.Assembly]);
				if (symbol == null || !SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, compilations[entry.Assembly].Assembly))
					problem = $"{entry.Assembly} declares no such member";
			}
			if (problem == null)
				symbols[entry] = symbol!;
			else
				problems.Add($"{entry.Member}: {problem}");
		}
		if (problems.Count > 0)
			return result;

		foreach (var (entry, symbol) in symbols)
		{
			var problem = symbol switch
			{
				IMethodSymbol method => Method(compilations, entry, method, symbols),
				IFieldSymbol field when entry.Becomes == MemberRename.Private => Private(compilations, entry, field, result),
				IFieldSymbol field => Field(compilations, entry, field, result),
				_ => "only a method or a field becomes part of a property",
			} ?? guards?.CheckAccessor(entry, symbol, compilations, root);
			if (problem != null)
				problems.Add($"{entry.Member}: {problem}");
		}
		problems.AddRange(Inactive(compilations, symbols.Keys));
		problems.AddRange(Dynamic(compilations, symbols.Keys));
		return result;
	}

	// The names an entry brings in or takes away.
	private static IEnumerable<string> Names(MemberRename entry) => entry.Becomes == MemberRename.Private
		? new[] { entry.Old, entry.New }
		: new[] { entry.Old, entry.New, entry.FieldName, "get_" + entry.New, "set_" + entry.New };

	private static string? Method(IReadOnlyDictionary<string, CSharpCompilation> compilations, MemberRename entry, IMethodSymbol method,
		Dictionary<MemberRename, ISymbol> symbols)
	{
		if (method.MethodKind != MethodKind.Ordinary || method.IsGenericMethod || method.IsExtern || method.IsExtensionMethod
			|| method.PartialDefinitionPart != null || method.PartialImplementationPart != null)
			return "only an ordinary method that is not generic, extern, partial or an extension method becomes an accessor";
		if (method.ExplicitInterfaceImplementations.Length > 0)
			return "an explicit interface implementation keeps its interface's name; map the interface's method instead and write its accessor by hand";
		if (entry.Becomes == MemberRename.Getter && (method.Parameters.Length != 0 || method.ReturnsVoid || method.ReturnsByRef || method.ReturnsByRefReadonly))
			return "a getter takes no parameters and returns a value by value";
		if (entry.Becomes == MemberRename.Setter)
		{
			if (method.Parameters.Length != 1 || !method.ReturnsVoid || method.Parameters[0] is { RefKind: not RefKind.None } or { IsParams: true }
				or { HasExplicitDefaultValue: true })
				return "a setter returns nothing and takes one parameter by value, without a default";
			var getter = symbols.FirstOrDefault(s => s.Key.Becomes == MemberRename.Getter && s.Key.Assembly == entry.Assembly && s.Key.Type == entry.Type
				&& s.Key.New == entry.New).Value as IMethodSymbol;
			if (getter == null)
				return $"no getter is mapped to {entry.New}";
			if (!SymbolEqualityComparer.Default.Equals(getter.ReturnType, method.Parameters[0].Type))
				return $"the getter returns {getter.ReturnType.ToDisplayString()}, the setter takes {method.Parameters[0].Type.ToDisplayString()}";
			if (getter.IsStatic != method.IsStatic || getter.IsVirtual != method.IsVirtual || getter.IsAbstract != method.IsAbstract
				|| getter.IsOverride != method.IsOverride || getter.IsSealed != method.IsSealed)
				return "the getter and the setter differ in static, virtual, abstract, override or sealed";
			if (Rank(method.DeclaredAccessibility) > Rank(getter.DeclaredAccessibility))
				return $"the setter is more accessible than the getter ({method.DeclaredAccessibility} and {getter.DeclaredAccessibility})";
		}
		foreach (var related in Related(compilations, method))
		{
			var mapped = symbols.FirstOrDefault(s => SymbolEqualityComparer.Default.Equals(s.Value, related.OriginalDefinition)).Key;
			if (!related.Locations.Any(l => l.IsInSource) || !compilations.ContainsKey(related.ContainingAssembly.Name))
				return $"it overrides or implements {related.ToDisplayString()}, which is not in the game's sources";
			if (mapped == null || mapped.Becomes != entry.Becomes || mapped.New != entry.New)
				return $"{related.ToDisplayString()} overrides, implements or is overridden by it, and is not mapped to the {entry.Becomes} of {entry.New} too";
		}
		return NameTaken(compilations, method.ContainingType, new[] { entry.New, "get_" + entry.New, "set_" + entry.New },
			(member, _) => symbols.Any(s => s.Key.New == entry.New && s.Key.Becomes is MemberRename.Getter or MemberRename.Setter
				&& SymbolEqualityComparer.Default.Equals(s.Value, member.OriginalDefinition)))
			?? Uses(compilations, method, use =>
			{
				SyntaxNode expression = use.Parent is MemberAccessExpressionSyntax access && access.Name == use ? access
					: use.Parent is MemberBindingExpressionSyntax binding ? binding : use;
				if (expression.Parent is not InvocationExpressionSyntax invocation || invocation.Expression != expression)
					return "is not a call (a method group or a delegate cannot become a property)";
				if (entry.Becomes != MemberRename.Setter)
					return DiscardsValue(invocation, Model(compilations, invocation))
						? "is a getter call whose value is discarded (a statement, or the body of a lambda or member that returns nothing); a property read cannot stand alone"
						: null;
				if (invocation.Parent is ConditionalAccessExpressionSyntax)
					return "is a setter call through `?.`, which has no assignment form before C# 14";
				return invocation.Parent is ExpressionStatementSyntax or ArrowExpressionClauseSyntax or LambdaExpressionSyntax ? null
					: "is a setter call that is not a statement, so it cannot become an assignment";
			});
	}

	private static string? Field(IReadOnlyDictionary<string, CSharpCompilation> compilations, MemberRename entry, IFieldSymbol field, Result result)
	{
		if (field.IsConst || field.IsVolatile || field.IsFixedSizeBuffer || field.IsImplicitlyDeclared)
			return "a constant, a volatile or compiler-declared field or a fixed-size buffer cannot become a property's backing field";
		if (field.ContainingType.TypeKind != TypeKind.Class)
			return "only a class's field becomes a property's backing field (a struct's is used through its address)";
		var names = new List<string> { entry.New, "get_" + entry.New, "set_" + entry.New };
		if (entry.Field != null)
			names.Add(entry.Field);
		// A property may take the name of the field the entry renames, and
		// only that name.
		var taken = NameTaken(compilations, field.ContainingType, names,
			(member, name) => entry.Field != null && name == entry.New && name == field.Name
				&& SymbolEqualityComparer.Default.Equals(member.OriginalDefinition, field.OriginalDefinition));
		if (taken != null)
			return taken;
		var writes = new List<string>();
		var problem = Uses(compilations, field, use =>
		{
			if (Inside(use, field.ContainingType, compilations))
				return null;
			SyntaxNode expression = use.Parent is MemberAccessExpressionSyntax access && access.Name == use ? access
				: use.Parent is MemberBindingExpressionSyntax binding ? binding : use;
			while (expression.Parent is ParenthesizedExpressionSyntax)
				expression = expression.Parent;
			if (expression.Parent is ArgumentSyntax { RefKindKeyword.RawKind: not 0 } || expression.Parent is RefExpressionSyntax
				|| expression.Parent is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.AddressOfExpression })
				return "is passed by reference or its address is taken outside its type";
			// An `in` parameter takes the field by reference without the keyword.
			var model = Model(compilations, use);
			if (model.GetOperation(expression)?.Parent is IArgumentOperation { Parameter.RefKind: RefKind.In or RefKind.RefReadOnlyParameter })
				return "is given to an `in` parameter outside its type, which takes it by reference";
			// A value that may be a struct (a type parameter not constrained to
			// a class too) is used in place through the field, and on a copy
			// through a property.
			if (!field.Type.IsReferenceType)
			{
				if (expression.Parent is MemberAccessExpressionSyntax receiver && receiver.Expression == expression
					&& (model.GetSymbolInfo(receiver).Symbol is not IFieldSymbol || IsWritten(receiver)))
					return "is a struct used outside its type for more than reading one of its fields; through a property that would act on a copy";
				if (InPlace(expression))
					return "is a value that may be a struct, used outside its type by an indexer, `?.`, `foreach`, `using`, `fixed` or `await`; "
						+ "through a property that would act on a copy";
			}
			if (IsWritten(expression))
				writes.Add(MemberRenamer.Where(use.Identifier));
			return null;
		});
		if (problem != null)
			return problem;
		SerializeField(entry, field, result);
		if (writes.Count > 0)
		{
			result.Notes.Add($"{entry.Member}: written outside its type, so {entry.New} needs a setter: {string.Join(", ", writes)}");
			result.Written.Add(entry);
		}
		return null;
	}

	// A field that becomes private and keeps every use as it is: used only in
	// its type and the types nested in it.
	private static string? Private(IReadOnlyDictionary<string, CSharpCompilation> compilations, MemberRename entry, IFieldSymbol field, Result result)
	{
		if (field.IsConst || field.IsFixedSizeBuffer || field.IsImplicitlyDeclared)
			return "a constant, compiler-declared field or fixed-size buffer is left as it is";
		if (field.DeclaredAccessibility == Accessibility.Private)
			return "it is private already";
		if (field.ContainingType.TypeKind is not (TypeKind.Class or TypeKind.Struct))
			return "only a class's or a struct's field becomes private";
		if (entry.New != entry.Old && NameTaken(compilations, field.ContainingType, new[] { entry.New }, (_, _) => false) is { } taken)
			return taken;
		var problem = Uses(compilations, field, use => Inside(use, field.ContainingType, compilations) ? null : "is used outside its type",
			observable: entry.New != entry.Old);
		if (problem != null)
			return problem;
		SerializeField(entry, field, result);
		return null;
	}

	// A public field Unity serializes keeps being serialized as a private
	// one with [SerializeField], unless it has the attribute already.
	private static void SerializeField(MemberRename entry, IFieldSymbol field, Result result)
	{
		if (!NameGuards.IsUnitySerialized(field) || field.DeclaredAccessibility != Accessibility.Public)
			return;
		if (field.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "UnityEngine.SerializeField"))
		{
			result.Notes.Add($"{entry.Member}: Unity serializes it, and it has [SerializeField] already");
			return;
		}
		result.Notes.Add($"{entry.Member}: Unity serializes it; the private field takes [SerializeField]");
		result.SerializeField.Add(entry);
	}

	private static SemanticModel Model(IReadOnlyDictionary<string, CSharpCompilation> compilations, SyntaxNode node) =>
		compilations.Values.First(c => c.SyntaxTrees.Contains(node.SyntaxTree)).GetSemanticModel(node.SyntaxTree);

	// Whether a call's value is thrown away: the call (through any `?.`) is a
	// statement, or the body of a lambda, local function or method that
	// returns nothing.
	private static bool DiscardsValue(SyntaxNode call, SemanticModel model)
	{
		while (call.Parent is ConditionalAccessExpressionSyntax conditional)
			call = conditional;
		return call.Parent switch
		{
			ExpressionStatementSyntax => true,
			LambdaExpressionSyntax lambda => model.GetSymbolInfo(lambda).Symbol is IMethodSymbol { ReturnsVoid: true },
			ArrowExpressionClauseSyntax arrow => model.GetDeclaredSymbol(arrow.Parent!) is IMethodSymbol { ReturnsVoid: true },
			_ => false,
		};
	}

	// Whether a value is used where the compiler works on its storage, not a
	// copy: an indexer or `?.` on it, `foreach` over it, `using`, `fixed` or
	// `await` of it.
	private static bool InPlace(SyntaxNode expression) => expression.Parent switch
	{
		ElementAccessExpressionSyntax element => element.Expression == expression,
		ConditionalAccessExpressionSyntax conditional => conditional.Expression == expression,
		CommonForEachStatementSyntax loop => loop.Expression == expression,
		UsingStatementSyntax @using => @using.Expression == expression,
		AwaitExpressionSyntax => true,
		_ => expression.Ancestors().OfType<StatementSyntax>().FirstOrDefault() is FixedStatementSyntax @fixed && @fixed.Declaration.Span.Contains(expression.Span),
	};

	// Whether an expression is assigned to, or incremented or decremented.
	private static bool IsWritten(SyntaxNode expression) => expression.Parent switch
	{
		AssignmentExpressionSyntax assignment => assignment.Left == expression,
		PrefixUnaryExpressionSyntax prefix => prefix.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression,
		PostfixUnaryExpressionSyntax postfix => postfix.Kind() is SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression,
		_ => false,
	};

	// Whether a use is inside the field's type or a type nested in it, where
	// it may stay a field access.
	private static bool Inside(SyntaxNode use, INamedTypeSymbol type, IReadOnlyDictionary<string, CSharpCompilation> compilations)
	{
		var model = compilations.Values.First(c => c.SyntaxTrees.Contains(use.SyntaxTree)).GetSemanticModel(use.SyntaxTree);
		return use.Ancestors().OfType<BaseTypeDeclarationSyntax>().Any(t =>
			SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(t)?.OriginalDefinition, type.OriginalDefinition));
	}

	// The methods a method must change with: the one it overrides (and so on
	// up), the ones that override it, the interface members it implements and
	// their other implementations, in any project.
	private static List<IMethodSymbol> Related(IReadOnlyDictionary<string, CSharpCompilation> compilations, IMethodSymbol method)
	{
		var all = compilations.Values.SelectMany(c => NameGuards.AllTypes(c.Assembly.GlobalNamespace)).ToList();
		var found = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default) { method.OriginalDefinition };
		var queue = new Queue<IMethodSymbol>(found);
		void Add(IMethodSymbol? other)
		{
			if (other != null && found.Add(other.OriginalDefinition))
				queue.Enqueue(other.OriginalDefinition);
		}
		while (queue.Count > 0)
		{
			var current = queue.Dequeue();
			Add(current.OverriddenMethod);
			foreach (var type in all)
			{
				foreach (var candidate in type.GetMembers(current.Name).OfType<IMethodSymbol>())
				{
					for (var overridden = candidate.OverriddenMethod; overridden != null; overridden = overridden.OverriddenMethod)
					{
						if (SymbolEqualityComparer.Default.Equals(overridden.OriginalDefinition, current))
							Add(candidate);
					}
				}
				foreach (var member in type.AllInterfaces.SelectMany(i => i.GetMembers()).OfType<IMethodSymbol>())
				{
					var implementation = type.FindImplementationForInterfaceMember(member) as IMethodSymbol;
					if (SymbolEqualityComparer.Default.Equals(implementation?.OriginalDefinition, current))
						Add(member);
					if (SymbolEqualityComparer.Default.Equals(member.OriginalDefinition, current))
						Add(implementation);
				}
			}
		}
		found.Remove(method.OriginalDefinition);
		return found.ToList();
	}

	// A name already used on the type, a base type or a derived type (or the
	// type's own name), other than by the members allowed to keep it, or by a
	// member of an interface one of them implements: a new public member of
	// that name could become the interface member's implicit implementation
	// (on a derived type that implements the interface again), and an
	// explicit implementation of it would sit next to the new member.
	private static string? NameTaken(IReadOnlyDictionary<string, CSharpCompilation> compilations, INamedTypeSymbol type, IEnumerable<string> names,
		Func<ISymbol, string, bool> allowed)
	{
		var types = MemberRenamer.BaseChain(type).Concat(MemberRenamer.Derived(compilations, type)).ToList();
		var interfaces = types.SelectMany(t => t.AllInterfaces).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).ToList();
		foreach (var name in names)
		{
			if (type.Name == name)
				return $"`{name}` is the name of {type.ToDisplayString()}";
			var clash = types.SelectMany(t => t.GetMembers(name)).FirstOrDefault(m => !allowed(m, name));
			if (clash != null)
				return $"`{name}` is already {clash.ToDisplayString()}";
			var member = interfaces.SelectMany(i => i.GetMembers(name)).FirstOrDefault(m => !allowed(m, name));
			if (member != null)
				return $"`{name}` is {member.ToDisplayString()}, a member of an interface the type, a base type or a derived type implements";
		}
		return null;
	}

	// Every use of the member in any project, with the problem check finds
	// in it, if any; a use in a documentation comment is left for the
	// author to rewrite. A use whose spelling is observable (nameof ...) is
	// refused unless observable is false (the name does not change).
	private static string? Uses(IReadOnlyDictionary<string, CSharpCompilation> compilations, ISymbol member, Func<SimpleNameSyntax, string?> check,
		bool observable = true)
	{
		foreach (var compilation in compilations.Values)
		{
			foreach (var tree in compilation.SyntaxTrees)
			{
				var model = compilation.GetSemanticModel(tree);
				foreach (var use in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>().Where(n => n.Identifier.ValueText == member.Name))
				{
					var info = model.GetSymbolInfo(use);
					if (info.Symbol == null && info.CandidateSymbols.Any(c => SymbolEqualityComparer.Default.Equals(c.OriginalDefinition, member)))
						return $"{MemberRenamer.Where(use.Identifier)}: `{use.Identifier.ValueText}` "
							+ (MemberRenamer.Observable(use, model) is { } named ? named + ", so its spelling is observable" : $"binds to candidates only ({info.CandidateReason})");
					if (!SymbolEqualityComparer.Default.Equals(info.Symbol?.OriginalDefinition, member))
						continue;
					var problem = observable && MemberRenamer.Observable(use, model) is { } spelled ? spelled + ", so its spelling is observable" : check(use);
					if (problem != null)
						return $"{MemberRenamer.Where(use.Identifier)}: `{use.Identifier.ValueText}` {problem}";
				}
			}
		}
		return null;
	}

	// The names of each entry in inactive `#if` code: identifiers, and strings.
	private static IEnumerable<string> Inactive(IReadOnlyDictionary<string, CSharpCompilation> compilations, IEnumerable<MemberRename> entries)
	{
		var names = entries.SelectMany(Names).ToHashSet(StringComparer.Ordinal);
		foreach (var tree in compilations.Values.SelectMany(c => c.SyntaxTrees).Distinct())
		{
			foreach (var trivia in tree.GetRoot().DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
			{
				var line = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
				foreach (var name in SyntaxFactory.ParseTokens(trivia.ToString()).SelectMany(MemberRenamer.InactiveNames).Where(names.Contains).Distinct())
					yield return $"{tree.FilePath}: `{name}` appears in an inactive #if branch (from line {line}); check it by hand with that branch active";
			}
		}
	}

	// A member access on a `dynamic` value with one of the entries' names:
	// it binds by name at run time, so it may find the member as it was and
	// miss it as it is (or the reverse). No compiler checks it.
	private static IEnumerable<string> Dynamic(IReadOnlyDictionary<string, CSharpCompilation> compilations, IEnumerable<MemberRename> entries)
	{
		var names = entries.SelectMany(Names).ToHashSet(StringComparer.Ordinal);
		foreach (var compilation in compilations.Values)
		{
			foreach (var tree in compilation.SyntaxTrees)
			{
				SemanticModel? model = null;
				foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>().Where(n => names.Contains(n.Identifier.ValueText)))
				{
					model ??= compilation.GetSemanticModel(tree);
					SyntaxNode access = name.Parent is MemberAccessExpressionSyntax member && member.Name == name ? member
						: name.Parent is MemberBindingExpressionSyntax binding ? binding : name;
					if (model.GetSymbolInfo(name).CandidateReason == CandidateReason.LateBound
						|| model.GetOperation(access) is IDynamicMemberReferenceOperation
						|| (access is MemberAccessExpressionSyntax { Expression: var receiver } && model.GetTypeInfo(receiver).Type?.TypeKind == TypeKind.Dynamic))
						yield return $"{MemberRenamer.Where(name.Identifier)}: `{name.Identifier.ValueText}` is a member access on a dynamic value, which binds by name at run time";
				}
			}
		}
	}

	private static int Rank(Accessibility accessibility) => accessibility switch
	{
		Accessibility.Private => 0,
		Accessibility.ProtectedAndInternal => 1,
		Accessibility.Protected or Accessibility.Internal => 2,
		Accessibility.ProtectedOrInternal => 3,
		_ => 4,
	};
}
