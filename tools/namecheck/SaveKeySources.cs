using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Where save keys come from (save DTOs note, H3e, checks 1 and 2).
///
/// Check 1, `save-key-source`: every argument passed to a `[SaveKey]`
/// parameter (bound with Roslyn, constructors and named arguments included),
/// and the `key` of every PlayerPrefs call, must be trusted: a constant of a
/// key catalogue, a call of a catalogue key family, a `[SaveKey]` parameter
/// of the calling method, the result of a `[SaveKeySource]` method or an
/// element of it, a game property or method whose every return is itself a
/// catalogue constant or key family call, or a local or private field whose every write is one of these (a
/// symbol with no write the check can see is not trusted). A key
/// family's `string` and `object` arguments may be run-time data (a
/// parameter, a mutable instance field, a property or method whose returns
/// are run-time data) but no literal, concatenation, `nameof`, enum value,
/// enum `ToString()`, static string field or other expression the check does
/// not know: the text belongs in the catalogue, and an enum name changes with
/// a rename. Anything the check cannot follow is a
/// finding, counted per file in the style baseline until the migration ends.
/// SettingsData.LoadXml is the one exemption: it stores the keys it reads
/// from the file. The save tests' own keys, which the game never saves, come
/// from the fixture catalogue (SaveFixtureKeys): its constants are trusted in
/// a TestSupport folder only, where the catalogue must live, and none may
/// repeat the text of a game catalogue's constant. TestSupport code can ship
/// in a player, so the catalogue and every name of it must be Editor-only:
/// inside `#if UNITY_EDITOR` or in an Editor folder.
///
/// Check 2, `save-key-catalogue`: a catalogue holds only `public const
/// string` fields set to one string literal and expression-bodied key
/// families built from literals, parameters, `+`, string.Format and
/// string.Concat, with `string`, `int`, `object` or `SaveName` parameters. A
/// family may also use a constant of its own catalogue. The value catalogue
/// (LootCrateSlotValues, the text of a loot crate slot's value) follows the
/// same rules and its string arguments are checked like a key family's, but
/// its results are values, not keys. A call that could reach a `[SaveKey]`
/// parameter but does not bind to one method is an error too
/// (`save-key-binding`): the check must not skip it.
/// </summary>
internal static class SaveKeySources
{
	public const string SourceRule = "save-key-source";
	public const string BindingRule = "save-key-binding";
	public const string CatalogueRule = "save-key-catalogue";

	private const string SavesNamespace = "RiseAndSwine.Saves";
	private const string SaveKeyAttribute = SavesNamespace + ".SaveKeyAttribute";
	private const string SaveKeySourceAttribute = SavesNamespace + ".SaveKeySourceAttribute";
	private const string SaveNameType = SavesNamespace + ".SaveName";

	/// <summary>The key catalogues, by full name.</summary>
	public static readonly string[] Catalogues =
	[
		SavesNamespace + ".ProgressKeys",
		SavesNamespace + ".SettingsKeys",
		SavesNamespace + ".PrefsKeys",
		SavesNamespace + ".ProgressTimerIds",
	];

	/// <summary>
	/// The keys the save tests invent to exercise the storage (TestSupport's
	/// SaveFixtureKeys): not part of the save format, so not in a game
	/// catalogue or a snapshot, and trusted only in TestSupport code.
	/// </summary>
	public const string FixtureCatalogue = "RiseAndSwine.TestSupport.SaveFixtureKeys";

	/// <summary>The catalogues of saved values, by full name.</summary>
	public static readonly string[] ValueCatalogues =
	[
		SavesNamespace + ".LootCrateSlotValues",
	];

	// Unity's PlayerPrefs (in the style compilation's Unity stub) takes its
	// key in a parameter named `key`, which counts as [SaveKey].
	private const string PlayerPrefsType = "UnityEngine.PlayerPrefs";

	/// <summary>
	/// The catalogue problems that need the whole compilation: a catalogue
	/// that no longer exists while `[SaveKey]` does.
	/// </summary>
	public static IEnumerable<string> MissingCatalogues(Compilation compilation)
	{
		if (compilation.GetTypeByMetadataName(SaveKeyAttribute) == null)
		{
			yield break;
		}
		foreach (var name in Catalogues.Concat(ValueCatalogues))
		{
			if (compilation.GetTypeByMetadataName(name) == null)
			{
				yield return $"key catalogue {name} not found; update {nameof(SaveKeySources)}.{nameof(Catalogues)} if it moved";
			}
		}
	}

	public static void Collect(string root, SemanticModel semantic, Action<SyntaxNode, string, string> add)
	{
		var walker = new Walker(root, semantic, add);
		foreach (var node in semantic.SyntaxTree.GetRoot().DescendantNodes())
		{
			switch (node)
			{
				case ClassDeclarationSyntax type when semantic.GetDeclaredSymbol(type) is { } symbol && IsAnyCatalogue(symbol):
					walker.CheckCatalogue(type);
					break;
				case ClassDeclarationSyntax type when semantic.GetDeclaredSymbol(type) is { } symbol && IsFixtureCatalogue(symbol):
					walker.CheckFixtureCatalogue(type);
					break;
				case IdentifierNameSyntax name when semantic.GetSymbolInfo(name).Symbol is { } named &&
												(IsFixtureCatalogue(named as ITypeSymbol) || IsFixtureCatalogue(named.ContainingType)):
					walker.CheckFixtureName(name);
					break;
				case InvocationExpressionSyntax invocation:
					walker.CheckInvocation(invocation);
					break;
				case BaseObjectCreationExpressionSyntax { ArgumentList: { } arguments } creation:
					walker.CheckCall(creation, arguments);
					break;
				case ConstructorInitializerSyntax initializer:
					walker.CheckCall(initializer, initializer.ArgumentList);
					break;
			}
		}
	}

	/// <summary>
	/// The method a call binds to and the arguments it passes to its
	/// `[SaveKey]` parameters (by name or position), for the save key site
	/// listing; empty when the call binds to no one method with such a
	/// parameter. Overloads that fail on a type the model cannot see are
	/// narrowed as check 1 does.
	/// </summary>
	public static List<(IMethodSymbol Method, IParameterSymbol Parameter, ExpressionSyntax Key)> KeyArguments(SemanticModel semantic, SyntaxNode call)
	{
		var keys = new List<(IMethodSymbol, IParameterSymbol, ExpressionSyntax)>();
		if (Walker.ArgumentsOf(call) is not { } arguments)
		{
			return keys;
		}
		var info = semantic.GetSymbolInfo(call);
		var method = info.Symbol as IMethodSymbol;
		if (method == null)
		{
			var candidates = info.CandidateSymbols.OfType<IMethodSymbol>()
				.Where(candidate => HasSaveKeyParameter(candidate) && Walker.Accepts(candidate, arguments)).ToList();
			method = candidates.Count == 1 ? candidates[0] : null;
		}
		if (method == null)
		{
			return keys;
		}
		if (ReducedReceiverKey(method, call) is { } receiver)
		{
			keys.Add((method, method.ReducedFrom!.Parameters[0], receiver));
		}
		for (var index = 0; index < arguments.Arguments.Count; index++)
		{
			if (Walker.Parameter(method, arguments.Arguments[index], index) is { } parameter && IsSaveKey(parameter))
			{
				keys.Add((method, parameter, arguments.Arguments[index].Expression));
			}
		}
		return keys;
	}

	// The receiver of a reduced extension call whose `this` parameter is a
	// [SaveKey] parameter.
	private static ExpressionSyntax? ReducedReceiverKey(IMethodSymbol method, SyntaxNode call) =>
		method.ReducedFrom is { Parameters: [var self, ..] } && IsSaveKey(self) &&
		call is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } ? access.Expression : null;

	public static bool IsCatalogue(ITypeSymbol? type) =>
		type != null && Catalogues.Contains(type.OriginalDefinition.ToDisplayString(), StringComparer.Ordinal);

	/// <summary>A key catalogue or a value catalogue: the classes held to the catalogue rules.</summary>
	public static bool IsAnyCatalogue(ITypeSymbol? type) =>
		IsCatalogue(type) || type != null && ValueCatalogues.Contains(type.OriginalDefinition.ToDisplayString(), StringComparer.Ordinal);

	public static bool IsFixtureCatalogue(ITypeSymbol? type) =>
		type != null && type.OriginalDefinition.ToDisplayString() == FixtureCatalogue;

	private static bool HasAttribute(ISymbol symbol, string name) =>
		symbol.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == name);

	private static bool IsSaveKey(IParameterSymbol parameter) =>
		HasAttribute(parameter.OriginalDefinition, SaveKeyAttribute) ||
		parameter is { Name: "key", ContainingSymbol: IMethodSymbol { ContainingType: var owner } } && owner.ToDisplayString() == PlayerPrefsType;

	private static bool HasSaveKeyParameter(IMethodSymbol method) => method.Parameters.Any(IsSaveKey);

	private sealed class Walker(string root, SemanticModel semantic, Action<SyntaxNode, string, string> add)
	{
		private readonly string m_root = root;
		private readonly SemanticModel m_semantic = semantic;
		private readonly Action<SyntaxNode, string, string> m_add = add;
		// Symbols being followed, so a write that reads the symbol itself
		// (`key = key`) does not recurse; it adds nothing untrusted.
		private readonly HashSet<ISymbol> m_following = new(SymbolEqualityComparer.Default);
		private readonly Dictionary<SyntaxTree, SemanticModel> m_models = new();
		// While a game method is followed by its returns (or by what it
		// writes to an `out` parameter), whether the caller's argument for
		// each of its text parameters passes the test, so `Id(string s) => s`
		// stands for what the caller passed. The arguments are judged in the
		// caller, so a parameter never stands for an expression of another
		// call of the same method.
		private Dictionary<IParameterSymbol, bool> m_bindings = new(SymbolEqualityComparer.Default);
		// Results of following a method with given argument results, and the
		// ones being followed: a call graph is walked once per method and
		// argument result, and a recursive call assumes success.
		private readonly Dictionary<string, bool> m_methodResults = new(StringComparer.Ordinal);
		private readonly HashSet<string> m_methodsFollowed = new(StringComparer.Ordinal);
		// Calls that write a followed local through an `out` argument, with
		// the argument: the local's value is what the callee writes there.
		private readonly Dictionary<ExpressionSyntax, ArgumentSyntax> m_outWrites = new();

		public void CheckInvocation(InvocationExpressionSyntax invocation) => CheckCall(invocation, invocation.ArgumentList);

		public void CheckCall(SyntaxNode call, ArgumentListSyntax arguments)
		{
			if (Bind(call) is not { } method || Exempt(call))
			{
				return;
			}
			// `key.Save()` of an extension `Save([SaveKey] this string key)`
			// passes the key as the receiver, not as an argument.
			if (ReducedReceiverKey(method, call) is { } receiver)
			{
				CheckKey(receiver);
			}
			var family = IsAnyCatalogue(method.ContainingType);
			for (var index = 0; index < arguments.Arguments.Count; index++)
			{
				var argument = arguments.Arguments[index];
				if (Parameter(method, argument, index) is not { } parameter)
				{
					continue;
				}
				if (IsSaveKey(parameter))
				{
					CheckKey(argument.Expression);
				}
				else if (family && parameter.Type.SpecialType is SpecialType.System_String or SpecialType.System_Object &&
						 !FamilyArgument(argument.Expression))
				{
					m_add(argument, SourceRule, $"key family argument `{Text(argument.Expression)}` of {method.ContainingType.Name}.{method.Name}");
				}
			}
		}

		private void CheckKey(ExpressionSyntax key)
		{
			if (Trusted(key))
			{
				return;
			}
			if (Model(key).GetSymbolInfo(key).Symbol is IFieldSymbol { IsConst: true } constant && IsFixtureCatalogue(constant.ContainingType))
			{
				m_add(key, SourceRule, $"save fixture key `{Text(key)}` outside a TestSupport folder");
				return;
			}
			m_add(key, SourceRule, $"save key `{Text(key)}`");
		}

		// A file in a TestSupport folder: code the tests call, which may use
		// the fixture catalogue's keys.
		private bool InTestSupport(SyntaxNode node) => GameCode.IsTestSupport(CodeModel.Relative(m_root, node.SyntaxTree.FilePath));

		// The player parse of each tree checked for Editor-only code: the same
		// text without UNITY_EDITOR, where code inside `#if UNITY_EDITOR` is
		// disabled text.
		private readonly Dictionary<SyntaxTree, SyntaxNode> m_playerRoots = new();

		// Whether a player build leaves the node out: it is in an Editor
		// folder, or the tree is parsed for the Editor and the node falls in
		// disabled text once UNITY_EDITOR is gone. A tree parsed without
		// UNITY_EDITOR is a player's view, so a node in it is compiled there.
		private bool EditorOnly(SyntaxNode node)
		{
			if (CodeModel.Relative(m_root, node.SyntaxTree.FilePath).Split('/').Contains("Editor"))
			{
				return true;
			}
			var options = (CSharpParseOptions)node.SyntaxTree.Options;
			if (!options.PreprocessorSymbolNames.Contains("UNITY_EDITOR"))
			{
				return false;
			}
			if (!m_playerRoots.TryGetValue(node.SyntaxTree, out var player))
			{
				var symbols = options.PreprocessorSymbolNames.Where(symbol => symbol != "UNITY_EDITOR");
				player = CSharpSyntaxTree.ParseText(node.SyntaxTree.GetText(), options.WithPreprocessorSymbols(symbols)).GetRoot();
				m_playerRoots[node.SyntaxTree] = player;
			}
			return player.FindTrivia(node.SpanStart).IsKind(SyntaxKind.DisabledTextTrivia);
		}

		// A name of the fixture catalogue or one of its keys, reported once
		// per use (`SaveFixtureKeys.Volume` at the catalogue's name).
		public void CheckFixtureName(IdentifierNameSyntax name)
		{
			if (name.Parent is MemberAccessExpressionSyntax access && access.Name == name &&
				m_semantic.GetSymbolInfo(access.Expression).Symbol is ITypeSymbol owner && IsFixtureCatalogue(owner))
			{
				return;
			}
			if (!EditorOnly(name))
			{
				// The whole use: the qualified type name and the key read from it.
				SyntaxNode use = name;
				if (use.Parent is MemberAccessExpressionSyntax qualifiedType && qualifiedType.Name == use)
				{
					use = qualifiedType;
				}
				while (use.Parent is MemberAccessExpressionSyntax member && member.Expression == use)
				{
					use = member;
				}
				m_add(name, CatalogueRule, $"`{use}` names SaveFixtureKeys outside `#if UNITY_EDITOR`; TestSupport code can ship in a player");
			}
		}

		// A fixture key is trusted where it is written and where it is used
		// as a key only in TestSupport: a value set there would otherwise
		// reach a key elsewhere through an `out` argument or a partial
		// class's private field.
		private bool FixtureKey(IFieldSymbol constant, ExpressionSyntax expression) =>
			IsFixtureCatalogue(constant.ContainingType) && InTestSupport(expression) && InTestSupport(m_semantic.SyntaxTree.GetRoot());

		// The one method a call binds to; null for a call that cannot reach a
		// [SaveKey] parameter. A call whose candidates include one that can,
		// but that does not bind to exactly one, is reported, not skipped.
		private IMethodSymbol? Bind(SyntaxNode call)
		{
			var info = Model(call).GetSymbolInfo(call);
			if (info.Symbol is IMethodSymbol bound)
			{
				return bound;
			}
			var candidates = info.CandidateSymbols.OfType<IMethodSymbol>().ToList();
			if (!candidates.Any(candidate => HasSaveKeyParameter(candidate) || IsAnyCatalogue(candidate.ContainingType)))
			{
				return null;
			}
			// An argument of a type the check cannot see fails overload
			// resolution; the overloads that take this many arguments by these
			// names may still leave one.
			if (candidates.Count > 1 && ArgumentsOf(call) is { } arguments)
			{
				candidates = candidates.Where(candidate => Accepts(candidate, arguments)).ToList();
			}
			if (candidates.Count == 1)
			{
				return candidates[0];
			}
			m_add(call, BindingRule, $"cannot bind `{Text(call)}` to one method ({info.CandidateReason}); a candidate has a [SaveKey] parameter or belongs to a catalogue");
			return null;
		}

		internal static ArgumentListSyntax? ArgumentsOf(SyntaxNode call) => call switch
		{
			InvocationExpressionSyntax invocation => invocation.ArgumentList,
			BaseObjectCreationExpressionSyntax creation => creation.ArgumentList,
			ConstructorInitializerSyntax initializer => initializer.ArgumentList,
			_ => null,
		};

		internal static bool Accepts(IMethodSymbol method, ArgumentListSyntax arguments)
		{
			var bound = new HashSet<IParameterSymbol>(SymbolEqualityComparer.Default);
			for (var index = 0; index < arguments.Arguments.Count; index++)
			{
				if (Parameter(method, arguments.Arguments[index], index) is not { } parameter)
				{
					return false;
				}
				bound.Add(parameter);
			}
			return method.Parameters.All(parameter => bound.Contains(parameter) || parameter.IsOptional || parameter.IsParams);
		}

		// The method a call binds to, or the one candidate left when an
		// argument the check cannot see fails overload resolution; null when
		// none or several are left.
		private IMethodSymbol? Callee(InvocationExpressionSyntax invocation)
		{
			var info = Model(invocation).GetSymbolInfo(invocation);
			if (info.Symbol is IMethodSymbol bound)
			{
				return bound;
			}
			var candidates = info.CandidateSymbols.OfType<IMethodSymbol>().Where(candidate => Accepts(candidate, invocation.ArgumentList)).ToList();
			return candidates.Count == 1 ? candidates[0] : null;
		}

		internal static IParameterSymbol? Parameter(IMethodSymbol method, ArgumentSyntax argument, int index)
		{
			if (argument.NameColon is { } name)
			{
				return method.Parameters.FirstOrDefault(parameter => parameter.Name == name.Name.Identifier.ValueText);
			}
			if (index < method.Parameters.Length)
			{
				return method.Parameters[index];
			}
			return method.Parameters.LastOrDefault(parameter => parameter.IsParams);
		}

		// SettingsData.LoadXml stores the keys it reads from the file.
		private bool Exempt(SyntaxNode call) =>
			call.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } method &&
			m_semantic.GetDeclaredSymbol(method) is { Name: "LoadXml" } symbol &&
			symbol.ContainingType.ToDisplayString() == SavesNamespace + ".SettingsData";

		// A value that is a save key, or a collection whose every element is one.
		private bool Trusted(ExpressionSyntax expression)
		{
			switch (expression)
			{
				case ParenthesizedExpressionSyntax parenthesized:
					return Trusted(parenthesized.Expression);
				case CastExpressionSyntax cast:
					return Trusted(cast.Expression);
				case ConditionalExpressionSyntax conditional:
					return Trusted(conditional.WhenTrue) && Trusted(conditional.WhenFalse);
				case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.CoalesceExpression):
					return Trusted(binary.Left) && Trusted(binary.Right);
				// An element of a trusted array or list: `ids[i]`. A dictionary's
				// indexer reads a value, and only its keys are tracked.
				case ElementAccessExpressionSyntax element:
					return Model(element.Expression).GetTypeInfo(element.Expression).Type is { } indexed && !IsDictionary(indexed) &&
						   Trusted(element.Expression);
				case InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax when m_outWrites.TryGetValue(expression, out var output):
					return OutValue(expression, output, Trusted);
				case InvocationExpressionSyntax invocation:
					return TrustedCall(invocation);
				// A new collection that starts empty or with trusted elements,
				// a dictionary's elements by their keys.
				case BaseObjectCreationExpressionSyntax creation:
					return Elements(creation.Initializer, Trusted, keysOnly: true) &&
						   (creation.ArgumentList == null || creation.ArgumentList.Arguments.All(argument => Trusted(argument.Expression) ||
							   Model(argument.Expression).GetTypeInfo(argument.Expression).Type?.SpecialType == SpecialType.System_Int32));
				// `string[] ids = { ... }`.
				case InitializerExpressionSyntax initializer when initializer.IsKind(SyntaxKind.ArrayInitializerExpression):
					return initializer.Expressions.All(Trusted);
				case ArrayCreationExpressionSyntax array:
					return array.Initializer == null ? Empty(array) : array.Initializer.Expressions.All(Trusted);
				case ImplicitArrayCreationExpressionSyntax implicitArray:
					return implicitArray.Initializer.Expressions.All(Trusted);
				case CollectionExpressionSyntax collection:
					return collection.Elements.All(element => element is ExpressionElementSyntax { Expression: var value } && Trusted(value));
			}
			if (expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Keys" } keys &&
				Model(keys).GetSymbolInfo(keys).Symbol is IPropertySymbol { ContainingType: var owner } && IsDictionary(owner))
			{
				return Trusted(keys.Expression);
			}
			return Model(expression).GetSymbolInfo(expression).Symbol switch
			{
				IFieldSymbol { IsConst: true } constant => IsCatalogue(constant.ContainingType) || FixtureKey(constant, expression),
				IParameterSymbol parameter => IsSaveKey(parameter) || m_bindings.TryGetValue(parameter.OriginalDefinition, out var bound) && bound,
				ILocalSymbol local => Follow(local, Trusted),
				IFieldSymbol field when field.DeclaredAccessibility == Accessibility.Private && !Serialized(field) => Follow(field, Trusted),
				IPropertySymbol { GetMethod: { } getter } => ReturnsKeys(getter),
				_ => false,
			};
		}

		// Unity writes a serialized field from the asset, which no write in
		// the code shows.
		private static bool Serialized(IFieldSymbol field) =>
			field.GetAttributes().Any(attribute => attribute.AttributeClass?.Name is "SerializeField" or "SerializeFieldAttribute" or "SerializeReference" or "SerializeReferenceAttribute");

		private bool TrustedCall(InvocationExpressionSyntax invocation)
		{
			if (Callee(invocation) is not { } method)
			{
				return false;
			}
			if (IsCatalogue(method.ContainingType) || HasAttribute(method.OriginalDefinition, SaveKeySourceAttribute) ||
				ReturnsKeys(method))
			{
				return true;
			}
			// A copy of a trusted collection: `ids.ToArray()`, `ids.ToList()`.
			return method.Name is "ToArray" or "ToList" && invocation.ArgumentList.Arguments.Count == 0 &&
				   invocation.Expression is MemberAccessExpressionSyntax access && Trusted(access.Expression);
		}

		// A game property getter or method that returns a key itself: each of
		// its returns is a key catalogue constant or key family call, or a
		// `?:` of them (SchematicButton.LastLoadedSlotKey picks one of two
		// families). The family's arguments are checked where it is called,
		// in the body, where a text parameter counts as run-time data; so no
		// member may take a parameter other than an `int` (the caller's text
		// would reach the key unchecked, through a local, a field or a reduced
		// extension's receiver). Nothing else is followed: no local,
		// field, other method or recursion. It must return `string` (not an
		// iterator), and the check must read the one body a call runs, so not
		// an abstract, virtual, override, extern or interface member, an
		// auto-property or a partial method without its body.
		private bool ReturnsKeys(IMethodSymbol method)
		{
			var definition = (method.ReducedFrom ?? method).OriginalDefinition;
			if (definition.Parameters.Any(parameter => parameter.Type.SpecialType != SpecialType.System_Int32 || parameter.RefKind != RefKind.None ||
					parameter.IsParams) ||
				definition.ReturnType.SpecialType != SpecialType.System_String || definition.IsAbstract || definition.IsVirtual ||
				definition.IsOverride || definition.IsExtern || definition.ContainingType.TypeKind == TypeKind.Interface || !HasSource(definition))
			{
				return false;
			}
			var bodies = definition.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax())
				.Where(syntax => m_semantic.Compilation.ContainsSyntaxTree(syntax.SyntaxTree) && syntax.SyntaxTree.FilePath != "<StyleUnityApi>").ToList();
			if (bodies.Count != 1)
			{
				return false;
			}
			var returns = bodies[0] switch
			{
				ArrowExpressionClauseSyntax arrow => [arrow.Expression],
				AccessorDeclarationSyntax { ExpressionBody: { } body } => [body.Expression],
				BaseMethodDeclarationSyntax { ExpressionBody: { } body } => [body.Expression],
				AccessorDeclarationSyntax { Body: { } block } => ReturnValues(block),
				BaseMethodDeclarationSyntax { Body: { } block } => ReturnValues(block),
				_ => new List<ExpressionSyntax>(),
			};
			return returns.Count > 0 && returns.All(DirectKey);
		}

		private bool DirectKey(ExpressionSyntax value)
		{
			switch (value)
			{
				case ParenthesizedExpressionSyntax parenthesized:
					return DirectKey(parenthesized.Expression);
				case ConditionalExpressionSyntax conditional:
					return DirectKey(conditional.WhenTrue) && DirectKey(conditional.WhenFalse);
				// Its arguments are checked where it is called, like any family
				// call's; the member has no text parameter to pass in.
				case InvocationExpressionSyntax invocation:
					return Callee(invocation) is { } family && IsCatalogue(family.ContainingType);
			}
			return Model(value).GetSymbolInfo(value).Symbol is IFieldSymbol { IsConst: true } constant && IsCatalogue(constant.ContainingType);
		}

		// A key family's string or object argument: run-time data, a
		// catalogue key, or a number, but no text or enum name of its own.
		private bool FamilyArgument(ExpressionSyntax expression)
		{
			if (Model(expression).GetTypeInfo(expression).Type is { TypeKind: TypeKind.Enum })
			{
				return false;
			}
			switch (expression)
			{
				case ParenthesizedExpressionSyntax parenthesized:
					return FamilyArgument(parenthesized.Expression);
				case CastExpressionSyntax cast:
					return FamilyArgument(cast.Expression);
				case ConditionalExpressionSyntax conditional:
					return FamilyArgument(conditional.WhenTrue) && FamilyArgument(conditional.WhenFalse);
				case BinaryExpressionSyntax coalesce when coalesce.IsKind(SyntaxKind.CoalesceExpression):
					return FamilyArgument(coalesce.Left) && FamilyArgument(coalesce.Right);
				case LiteralExpressionSyntax literal:
					return literal.IsKind(SyntaxKind.NumericLiteralExpression);
				case InterpolatedStringExpressionSyntax or BinaryExpressionSyntax:
					return false;
				case InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax when m_outWrites.TryGetValue(expression, out var output):
					return OutValue(expression, output, FamilyArgument);
				case InvocationExpressionSyntax invocation:
					return FamilyCall(invocation);
				// The collections a local or field holds, followed through their
				// writes: their elements are the values an indexer reads.
				case ArrayCreationExpressionSyntax array:
					return array.Initializer == null ? Empty(array) : array.Initializer.Expressions.All(FamilyArgument);
				case ImplicitArrayCreationExpressionSyntax implicitArray:
					return implicitArray.Initializer.Expressions.All(FamilyArgument);
				case CollectionExpressionSyntax collection:
					return collection.Elements.All(element => element is ExpressionElementSyntax { Expression: var value } && FamilyArgument(value));
				case BaseObjectCreationExpressionSyntax creation:
					return Elements(creation.Initializer, FamilyArgument, keysOnly: false) && (creation.ArgumentList == null || creation.ArgumentList.Arguments.All(argument =>
						Model(argument.Expression).GetTypeInfo(argument.Expression).Type?.SpecialType == SpecialType.System_Int32 || FamilyArgument(argument.Expression)));
				case InitializerExpressionSyntax initializer when initializer.IsKind(SyntaxKind.ArrayInitializerExpression):
					return initializer.Expressions.All(FamilyArgument);
				// A dictionary's values are not followed, only its keys.
				case ElementAccessExpressionSyntax element:
					return Model(element.Expression).GetTypeInfo(element.Expression).Type is { } indexed && !IsDictionary(indexed) &&
						   FamilyArgument(element.Expression);
				case IdentifierNameSyntax or MemberAccessExpressionSyntax:
					break;
				// A switch expression, `?.`, `default` and anything else the
				// check does not know.
				default:
					return false;
			}
			return Model(expression).GetSymbolInfo(expression).Symbol switch
			{
				IFieldSymbol { IsConst: true } constant => IsCatalogue(constant.ContainingType) || constant.Type.SpecialType != SpecialType.System_String,
				// A parameter of a game method being followed stands for the
				// caller's argument.
				IParameterSymbol parameter when m_bindings.TryGetValue(parameter.OriginalDefinition, out var bound) => bound,
				// A static field of text (`string.Empty`, `s_names = { "..." }`)
				// is text in disguise unless every write the check can see is
				// run-time data.
				IFieldSymbol { IsStatic: true } field => !IsText(field.Type) ||
					field.DeclaredAccessibility == Accessibility.Private && !Serialized(field) && Follow(field, FamilyArgument),
				IFieldSymbol { IsReadOnly: true } field => field.DeclaredAccessibility == Accessibility.Private && !Serialized(field) && Follow(field, FamilyArgument),
				ILocalSymbol local => Follow(local, FamilyArgument),
				IPropertySymbol property => PropertyValue(property),
				// Parameters, mutable instance fields (`m_currentEpisode`) and
				// names of types the check cannot see are run-time data.
				_ => true,
			};
		}

		// A property's value as a key family argument: an auto-property is a
		// field (a static or get-only one is followed through its initializer
		// and assignments), any other getter through its returns.
		private bool PropertyValue(IPropertySymbol property)
		{
			var declarations = property.OriginalDefinition.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax())
				.OfType<PropertyDeclarationSyntax>().Where(declaration => m_semantic.Compilation.ContainsSyntaxTree(declaration.SyntaxTree) &&
					declaration.SyntaxTree.FilePath != "<StyleUnityApi>").ToList();
			if (declarations.Count == 0)
			{
				return true;
			}
			var automatic = declarations.All(declaration => declaration.ExpressionBody == null && declaration.AccessorList != null &&
				declaration.AccessorList.Accessors.All(accessor => accessor.Body == null && accessor.ExpressionBody == null));
			if (!automatic)
			{
				return property.GetMethod == null || Returns(property.GetMethod, FamilyArgument, null);
			}
			if (property.IsStatic)
			{
				return !IsText(property.Type) ||
					   property.DeclaredAccessibility == Accessibility.Private && Follow(property, FamilyArgument);
			}
			// A setter only the type itself or an object initializer can call
			// (`private set`, `init`) leaves the value the type gives it; a plain
			// setter is run-time data like a mutable field.
			var restricted = declarations.Any(declaration => declaration.AccessorList!.Accessors.Any(accessor =>
				accessor.Keyword.IsKind(SyntaxKind.InitKeyword) || accessor.Keyword.IsKind(SyntaxKind.SetKeyword) && accessor.Modifiers.Count > 0));
			return property.SetMethod != null && !restricted || Follow(property, FamilyArgument);
		}

		// A collection initializer's elements pass the test: `{ "a", b }`, or a
		// dictionary's `{ key, value }` pairs by their key when only keys are
		// followed (otherwise by both). An object initializer sets members the
		// check does not follow.
		private static bool Elements(InitializerExpressionSyntax? initializer, Func<ExpressionSyntax, bool> test, bool keysOnly) =>
			initializer == null || initializer.IsKind(SyntaxKind.CollectionInitializerExpression) && initializer.Expressions.All(element =>
				element is InitializerExpressionSyntax { RawKind: (int)SyntaxKind.ComplexElementInitializerExpression } pair
					? pair.Expressions.Count > 0 && (keysOnly ? test(pair.Expressions[0]) : pair.Expressions.All(test))
					: test(element));

		// Text, or a collection of text.
		private static bool IsText(ITypeSymbol type) => type.SpecialType == SpecialType.System_String ||
			type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_String } ||
			type is INamedTypeSymbol named && named.AllInterfaces.Append(named).Any(contract =>
				contract.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T &&
				contract.TypeArguments[0].SpecialType == SpecialType.System_String);

		// `new string[0]`: a sized array without an initializer holds nulls.
		private bool Empty(ArrayCreationExpressionSyntax array) =>
			array.Type.RankSpecifiers.SelectMany(rank => rank.Sizes).All(size =>
				size is OmittedArraySizeExpressionSyntax || Model(size).GetConstantValue(size) is { HasValue: true, Value: 0 });

		// The values a game method or property getter returns all pass the
		// test; one without source (the BCL, Unity) or with no body (an
		// auto-property) gives run-time data.
		private bool Returns(IMethodSymbol method, Func<ExpressionSyntax, bool> test, ArgumentListSyntax? arguments) =>
			FollowMethod(method, test, arguments, null, "returns", () =>
			{
				foreach (var syntax in method.OriginalDefinition.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax()))
				{
					if (!m_semantic.Compilation.ContainsSyntaxTree(syntax.SyntaxTree) || syntax.SyntaxTree.FilePath == "<StyleUnityApi>")
					{
						continue;
					}
					var returns = syntax switch
					{
						ArrowExpressionClauseSyntax arrow => [arrow.Expression],
						AccessorDeclarationSyntax { ExpressionBody: { } body } => [body.Expression],
						BaseMethodDeclarationSyntax { ExpressionBody: { } body } => [body.Expression],
						AccessorDeclarationSyntax { Body: { } block } => ReturnValues(block),
						BaseMethodDeclarationSyntax { Body: { } block } => ReturnValues(block),
						_ => new List<ExpressionSyntax>(),
					};
					if (!returns.All(test))
					{
						return false;
					}
				}
				return true;
			});

		// Follows a game method with its parameters bound to whether the
		// caller's arguments pass the test (judged here, in the caller), once
		// per method, part followed and argument result.
		private bool FollowMethod(IMethodSymbol method, Func<ExpressionSyntax, bool> test, ArgumentListSyntax? arguments, ArgumentSyntax? skip,
			string part, Func<bool> follow)
		{
			var bindings = new Dictionary<IParameterSymbol, bool>(SymbolEqualityComparer.Default);
			if (arguments != null)
			{
				foreach (var parameter in method.Parameters)
				{
					// A parameter left to its default value: text is text.
					bindings[parameter.OriginalDefinition] = !(parameter.HasExplicitDefaultValue && parameter.ExplicitDefaultValue is string);
				}
				for (var index = 0; index < arguments.Arguments.Count; index++)
				{
					var argument = arguments.Arguments[index];
					if (argument != skip && Parameter(method, argument, index) is { } parameter)
					{
						bindings[parameter.OriginalDefinition] = !IsText(parameter.Type) && parameter.Type.SpecialType != SpecialType.System_Object ||
																 test(argument.Expression);
					}
				}
			}
			var key = $"{method.OriginalDefinition.ToDisplayString()}|{method.OriginalDefinition.Locations.FirstOrDefault()}|{part}|{test.Method.Name}|" +
					  string.Concat(method.Parameters.Select(parameter => bindings.TryGetValue(parameter.OriginalDefinition, out var bound) ? (bound ? '1' : '0') : '-'));
			if (m_methodResults.TryGetValue(key, out var known))
			{
				return known;
			}
			if (!m_methodsFollowed.Add(key))
			{
				return true;
			}
			var outer = m_bindings;
			m_bindings = bindings;
			try
			{
				var result = follow();
				m_methodResults[key] = result;
				return result;
			}
			finally
			{
				m_bindings = outer;
				m_methodsFollowed.Remove(key);
			}
		}

		private static List<ExpressionSyntax> ReturnValues(BlockSyntax block) =>
			block.DescendantNodes(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
				.OfType<ReturnStatementSyntax>().Where(statement => statement.Expression != null).Select(statement => statement.Expression!).ToList();

		private bool FamilyCall(InvocationExpressionSyntax invocation)
		{
			var method = Callee(invocation);
			if (invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" } && method == null)
			{
				return false;
			}
			// `value.ToString()` names an enum value, or a value of a type the
			// check cannot see (a Unity type may be an enum too).
			if (invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ToString" } access &&
				Model(access.Expression).GetTypeInfo(access.Expression).Type is not { TypeKind: not (TypeKind.Enum or TypeKind.Error), SpecialType: not SpecialType.System_Enum })
			{
				return false;
			}
			// A call the check cannot bind passes only without text of its own.
			if (method == null)
			{
				return !invocation.DescendantNodesAndSelf().Any(node => node is InterpolatedStringExpressionSyntax ||
					node is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression));
			}
			if (IsCatalogue(method.ContainingType))
			{
				return true;
			}
			if (method.ContainingType.SpecialType is SpecialType.System_String && method.Name is "Format" or "Concat" or "Join" ||
				method.ContainingType.SpecialType is SpecialType.System_Enum)
			{
				return false;
			}
			if (HasSource(method))
			{
				// A game method's returns are checked like a property getter's,
				// with this call's arguments for its parameters.
				return Returns(method, FamilyArgument, invocation.ArgumentList);
			}
			// The BCL and the engine: the receiver and every text argument must
			// be run-time data (`sceneName.Trim()`, `i.ToString()`), not text
			// (`"Level".Trim()`, `string.Intern("Level")`, `i.ToString("D4")`).
			if (!method.IsStatic && invocation.Expression is MemberAccessExpressionSyntax { Expression: var receiver } &&
				(Model(receiver).GetTypeInfo(receiver).Type is { } receiverType && IsDictionary(receiverType) || !FamilyArgument(receiver)))
			{
				return false;
			}
			return BclArguments(invocation.ArgumentList);
		}

		// The text arguments of a BCL or engine call are run-time data; `out`
		// and `ref` arguments are what the call writes, not what it reads.
		private bool BclArguments(ArgumentListSyntax? arguments) =>
			arguments == null || arguments.Arguments.All(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None) ||
				Model(argument.Expression).GetTypeInfo(argument.Expression).Type?.SpecialType is not (SpecialType.System_String or SpecialType.System_Object or SpecialType.System_Char) &&
				Model(argument.Expression).GetTypeInfo(argument.Expression).Type is not IArrayTypeSymbol ||
				FamilyArgument(argument.Expression));

		// What a call writes to an `out` argument as a key family argument: a
		// BCL or engine call gives run-time data when its receiver and text
		// arguments are (not a dictionary, whose values are not followed); a
		// game method gives every value it assigns to that parameter, with
		// the call's arguments for its other parameters.
		private bool OutValue(ExpressionSyntax call, ArgumentSyntax output, Func<ExpressionSyntax, bool> test)
		{
			var info = Model(call).GetSymbolInfo(call);
			var arguments = (call as InvocationExpressionSyntax)?.ArgumentList ?? (call as BaseObjectCreationExpressionSyntax)?.ArgumentList;
			if ((info.Symbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] : null)) is not IMethodSymbol method || arguments == null ||
				Parameter(method, output, arguments.Arguments.IndexOf(output)) is not { } parameter)
			{
				return false;
			}
			if (!HasSource(method))
			{
				// The BCL and the engine never write a save key.
				if (test != FamilyArgument)
				{
					return false;
				}
				return (method.IsStatic || call is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: var receiver } } ||
						Model(receiver).GetTypeInfo(receiver).Type is not { } receiverType || !IsDictionary(receiverType) && FamilyArgument(receiver)) &&
					   BclArguments(arguments);
			}
			var assigned = method.OriginalDefinition.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax())
				.SelectMany(body => body.DescendantNodes().OfType<AssignmentExpressionSyntax>())
				.Where(assignment => Same(Model(assignment).GetSymbolInfo(assignment.Left).Symbol, parameter))
				.ToList();
			if (assigned.Count == 0 || assigned.Any(assignment => !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)))
			{
				return false;
			}
			return FollowMethod(method, test, arguments, output, "out " + parameter.Ordinal, () => assigned.All(assignment => test(assignment.Right)));
		}

		private bool HasSource(ISymbol symbol) => symbol.OriginalDefinition.DeclaringSyntaxReferences.Any(reference =>
			m_semantic.Compilation.ContainsSyntaxTree(reference.SyntaxTree) && reference.SyntaxTree.FilePath != "<StyleUnityApi>");

		// Every value a local or private field can hold passes the test: its
		// initializer, its assignments, the collection a foreach variable
		// walks, and for a collection each element added or stored.
		private bool Follow(ISymbol symbol, Func<ExpressionSyntax, bool> test)
		{
			if (!m_following.Add(symbol))
			{
				return true;
			}
			try
			{
				// No write the check can see (an unassigned field, a pattern or
				// deconstruction variable) is not a known value.
				var writes = Writes(symbol);
				return writes is { Count: > 0 } && writes.All(test);
			}
			finally
			{
				m_following.Remove(symbol);
			}
		}

		// The expressions written to a symbol, or null when one cannot be
		// followed: `+=`, a ref or out argument, or a write in code the
		// semantic model cannot see.
		private List<ExpressionSyntax>? Writes(ISymbol symbol)
		{
			// A local declared by a pattern, a deconstruction or a catch clause
			// gets a value no assignment shows; `out var` is the call's write.
			if (symbol is ILocalSymbol declared && declared.DeclaringSyntaxReferences.Any(reference =>
					reference.GetSyntax() is not (VariableDeclaratorSyntax or ForEachStatementSyntax) && OutCall(reference.GetSyntax()) == null))
			{
				return null;
			}
			var scopes = symbol switch
			{
				ILocalSymbol local => local.DeclaringSyntaxReferences
					.Select(reference => (SyntaxNode?)reference.GetSyntax().FirstAncestorOrSelf<MemberDeclarationSyntax>()),
				IFieldSymbol or IPropertySymbol => symbol.ContainingType.DeclaringSyntaxReferences.Select(reference => (SyntaxNode?)reference.GetSyntax()),
				_ => Enumerable.Empty<SyntaxNode?>(),
			};
			var writes = new List<ExpressionSyntax>();
			var dictionary = symbol switch
			{
				ILocalSymbol local => IsDictionary(local.Type),
				IFieldSymbol field => IsDictionary(field.Type),
				IPropertySymbol property => IsDictionary(property.Type),
				_ => false,
			};
			foreach (var scope in scopes)
			{
				if (scope == null || !m_semantic.Compilation.ContainsSyntaxTree(scope.SyntaxTree))
				{
					return null;
				}
				var semantic = Semantics(scope.SyntaxTree);
				foreach (var node in scope.DescendantNodesAndSelf())
				{
					switch (node)
					{
						case VariableDeclaratorSyntax declarator when Same(semantic.GetDeclaredSymbol(declarator), symbol):
							if (declarator.Initializer != null)
							{
								writes.Add(declarator.Initializer.Value);
							}
							break;
						case ForEachStatementSyntax loop when Same(semantic.GetDeclaredSymbol(loop), symbol):
							writes.Add(loop.Expression);
							break;
						// An auto-property's initializer.
						case PropertyDeclarationSyntax { Initializer: { } initializer } property when Same(semantic.GetDeclaredSymbol(property), symbol):
							writes.Add(initializer.Value);
							break;
						// `(key, other) = (a, b)` writes `a`; a deconstruction of
						// anything but a tuple literal cannot be followed.
						case AssignmentExpressionSyntax { Left: TupleExpressionSyntax tuple } deconstruction:
							if (!Deconstructed(semantic, tuple, deconstruction.Right, symbol, writes))
							{
								return null;
							}
							break;
						case AssignmentExpressionSyntax assignment:
							if (Same(semantic.GetSymbolInfo(assignment.Left).Symbol, symbol))
							{
								if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && !assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression))
								{
									return null;
								}
								writes.Add(assignment.Right);
							}
							// `ids[key] = value` stores the key in a dictionary, the value in a list.
							else if (assignment.Left is ElementAccessExpressionSyntax element &&
									 Same(semantic.GetSymbolInfo(element.Expression).Symbol, symbol))
							{
								// `list[0] += text` builds an element the check cannot follow.
								if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && !assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression))
								{
									return null;
								}
								writes.Add(dictionary ? element.ArgumentList.Arguments[0].Expression : assignment.Right);
							}
							break;
						// `out key` and `out var key` take what the call writes; a
						// `ref` argument can be changed in ways the check cannot see.
						case ArgumentSyntax { RefKindKeyword.RawKind: not (int)SyntaxKind.None } byReference
							when Same(byReference.Expression is DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax designation }
								? semantic.GetDeclaredSymbol(designation) : semantic.GetSymbolInfo(byReference.Expression).Symbol, symbol):
							if (byReference.RefKindKeyword.IsKind(SyntaxKind.InKeyword))
							{
								break;
							}
							if (!byReference.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) || OutCall(byReference) is not { } call)
							{
								return null;
							}
							m_outWrites[call] = byReference;
							writes.Add(call);
							break;
						case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: var name } access } invocation
							when Same(semantic.GetSymbolInfo(access.Expression).Symbol, symbol):
							// The stored element by parameter, so named arguments count:
							// the first parameter (`item`, `key`, `collection`), or the
							// second of Insert (`index`, `item`).
							var ordinal = name switch
							{
								"Add" or "TryAdd" or "Enqueue" or "Push" or "AddRange" => 0,
								"Insert" => 1,
								_ => -1,
							};
							if (ordinal < 0)
							{
								break;
							}
							if (StoredArgument(semantic, invocation, ordinal) is not { } stored)
							{
								return null;
							}
							writes.Add(stored);
							break;
					}
				}
			}
			return writes;
		}

		// The values a deconstruction writes to a symbol, nested tuples
		// included: `((key, a), b) = ((x, y), z)` writes `x`. False when the
		// symbol is written from something other than a tuple literal.
		private static bool Deconstructed(SemanticModel semantic, TupleExpressionSyntax left, ExpressionSyntax? right, ISymbol symbol, List<ExpressionSyntax> writes)
		{
			while (right is ParenthesizedExpressionSyntax parenthesized)
			{
				right = parenthesized.Expression;
			}
			var values = right is TupleExpressionSyntax tuple && tuple.Arguments.Count == left.Arguments.Count ? tuple : null;
			for (var index = 0; index < left.Arguments.Count; index++)
			{
				var target = left.Arguments[index].Expression;
				var value = values?.Arguments[index].Expression;
				if (target is TupleExpressionSyntax nested)
				{
					if (!Deconstructed(semantic, nested, value, symbol, writes))
					{
						return false;
					}
				}
				else if (Same(semantic.GetSymbolInfo(target).Symbol, symbol))
				{
					if (value == null)
					{
						return false;
					}
					writes.Add(value);
				}
			}
			return true;
		}

		// The argument a collection method stores, by its parameter's
		// position; null when the call does not bind or has no such argument.
		private static ExpressionSyntax? StoredArgument(SemanticModel semantic, InvocationExpressionSyntax invocation, int ordinal)
		{
			var info = semantic.GetSymbolInfo(invocation);
			var method = info.Symbol as IMethodSymbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] as IMethodSymbol : null);
			if (method == null)
			{
				return null;
			}
			var arguments = invocation.ArgumentList.Arguments;
			for (var index = 0; index < arguments.Count; index++)
			{
				if (Parameter(method, arguments[index], index) is { } parameter && parameter.Ordinal == ordinal)
				{
					return arguments[index].Expression;
				}
			}
			return null;
		}

		// The call an `out` argument (or the `out var` designation in it)
		// belongs to.
		private static ExpressionSyntax? OutCall(SyntaxNode node) =>
			node.FirstAncestorOrSelf<ArgumentSyntax>() is { RefKindKeyword.RawKind: (int)SyntaxKind.OutKeyword } argument &&
			(node == argument || node.Parent is DeclarationExpressionSyntax { Parent: ArgumentSyntax }) &&
			argument.Parent?.Parent is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax
				? (ExpressionSyntax)argument.Parent.Parent
				: null;

		// Expressions followed into other methods and partial declarations
		// can be in another file.
		private SemanticModel Model(SyntaxNode node) => Semantics(node.SyntaxTree);

		private SemanticModel Semantics(SyntaxTree tree)
		{
			if (tree == m_semantic.SyntaxTree)
			{
				return m_semantic;
			}
			if (!m_models.TryGetValue(tree, out var model))
			{
				m_models[tree] = model = m_semantic.Compilation.GetSemanticModel(tree);
			}
			return model;
		}

		private static bool Same(ISymbol? a, ISymbol b) => SymbolEqualityComparer.Default.Equals(a?.OriginalDefinition, b.OriginalDefinition);

		private static bool IsDictionary(ITypeSymbol type) =>
			type is INamedTypeSymbol named && (Dictionary(named) || named.AllInterfaces.Any(Dictionary));

		private static bool Dictionary(INamedTypeSymbol type) =>
			type.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IDictionary<TKey, TValue>" or "System.Collections.Generic.Dictionary<TKey, TValue>";

		// The fixture catalogue: constants only, in a TestSupport folder, and
		// none with the text of a game key, which belongs to its own catalogue
		// (the fixtures then follow a change of it the way the game does).
		public void CheckFixtureCatalogue(ClassDeclarationSyntax type)
		{
			var name = type.Identifier.ValueText;
			if (!InTestSupport(type))
			{
				m_add(type, CatalogueRule, $"{name} must be in a TestSupport folder");
			}
			if (!EditorOnly(type))
			{
				m_add(type, CatalogueRule, $"{name} must be inside `#if UNITY_EDITOR`; TestSupport code can ship in a player");
			}
			if (!type.Modifiers.Any(SyntaxKind.StaticKeyword))
			{
				m_add(type, CatalogueRule, $"{name} must be a static class");
			}
			var gameKeys = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (var catalogue in Catalogues)
			{
				if (m_semantic.Compilation.GetTypeByMetadataName(catalogue) is not { } symbol)
				{
					continue;
				}
				foreach (var constant in symbol.GetMembers().OfType<IFieldSymbol>().Where(field => field.IsConst && field.ConstantValue is string))
				{
					gameKeys.TryAdd((string)constant.ConstantValue!, $"{symbol.Name}.{constant.Name}");
				}
			}
			foreach (var member in type.Members)
			{
				if (member is not FieldDeclarationSyntax field)
				{
					m_add(member, CatalogueRule, $"{name} may only hold key constants");
					continue;
				}
				foreach (var variable in field.Declaration.Variables)
				{
					if (!KeyConstant(field, variable, out var text))
					{
						m_add(variable, CatalogueRule, $"{name}.{variable.Identifier.ValueText} must be a public const string set to one string literal");
					}
					else if (gameKeys.TryGetValue(text, out var gameKey))
					{
						m_add(variable, CatalogueRule, $"{name}.{variable.Identifier.ValueText} is the game key {gameKey}; use it instead");
					}
				}
			}
		}

		private bool KeyConstant(FieldDeclarationSyntax field, VariableDeclaratorSyntax variable, out string text)
		{
			text = "";
			if (!field.Modifiers.Any(SyntaxKind.ConstKeyword) || !field.Modifiers.Any(SyntaxKind.PublicKeyword) ||
				m_semantic.GetDeclaredSymbol(variable) is not IFieldSymbol { Type.SpecialType: SpecialType.System_String } ||
				variable.Initializer?.Value is not LiteralExpressionSyntax literal || !literal.IsKind(SyntaxKind.StringLiteralExpression))
			{
				return false;
			}
			text = literal.Token.ValueText;
			return true;
		}

		public void CheckCatalogue(ClassDeclarationSyntax type)
		{
			if (!type.Modifiers.Any(SyntaxKind.StaticKeyword))
			{
				m_add(type, CatalogueRule, $"{type.Identifier.ValueText} must be a static class");
			}
			foreach (var member in type.Members)
			{
				switch (member)
				{
					case FieldDeclarationSyntax field:
						foreach (var variable in field.Declaration.Variables)
						{
							if (!KeyConstant(field, variable, out _))
							{
								m_add(variable, CatalogueRule, $"{type.Identifier.ValueText}.{variable.Identifier.ValueText} must be a public const string set to one string literal");
							}
						}
						break;
					case MethodDeclarationSyntax method:
						CheckFamily(type, method);
						break;
					default:
						m_add(member, CatalogueRule, $"{type.Identifier.ValueText} may only hold key constants and key families");
						break;
				}
			}
		}

		private void CheckFamily(ClassDeclarationSyntax type, MethodDeclarationSyntax method)
		{
			var name = $"{type.Identifier.ValueText}.{method.Identifier.ValueText}";
			if (m_semantic.GetDeclaredSymbol(method) is not { } symbol ||
				!symbol.IsStatic || symbol.DeclaredAccessibility != Accessibility.Public || symbol.ReturnType.SpecialType != SpecialType.System_String ||
				symbol.IsGenericMethod || method.ExpressionBody == null)
			{
				m_add(method, CatalogueRule, $"{name} must be a public static string method with an expression body");
				return;
			}
			foreach (var parameter in symbol.Parameters)
			{
				if (parameter.Type.SpecialType is not (SpecialType.System_String or SpecialType.System_Int32 or SpecialType.System_Object) &&
					parameter.Type.ToDisplayString() != SaveNameType || parameter.RefKind != RefKind.None || parameter.IsParams)
				{
					m_add(method, CatalogueRule, $"{name}: parameter {parameter.Name} must be a string, int, object or SaveName");
				}
				// A default value is key text the call site does not show.
				if (parameter.HasExplicitDefaultValue)
				{
					m_add(method, CatalogueRule, $"{name}: parameter {parameter.Name} must not have a default value");
				}
			}
			foreach (var part in Disallowed(method.ExpressionBody.Expression, symbol))
			{
				m_add(part, CatalogueRule, $"{name}: `{Text(part)}` is not a literal, a parameter, `+`, string.Format or string.Concat");
			}
		}

		// The parts of a family's body that are not text, a parameter or a
		// way to join them.
		private IEnumerable<ExpressionSyntax> Disallowed(ExpressionSyntax expression, IMethodSymbol family)
		{
			switch (expression)
			{
				case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
					return [];
				case ParenthesizedExpressionSyntax parenthesized:
					return Disallowed(parenthesized.Expression, family);
				case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
					return Disallowed(binary.Left, family).Concat(Disallowed(binary.Right, family));
				case IdentifierNameSyntax when Model(expression).GetSymbolInfo(expression).Symbol is IParameterSymbol parameter &&
											   SymbolEqualityComparer.Default.Equals(parameter.ContainingSymbol, family):
					return [];
				// A constant of the family's own catalogue (LootCrateSlotValues.NewMarker).
				case IdentifierNameSyntax when Model(expression).GetSymbolInfo(expression).Symbol is IFieldSymbol { IsConst: true } constant &&
											   SymbolEqualityComparer.Default.Equals(constant.ContainingType, family.ContainingType):
					return [];
				case InvocationExpressionSyntax invocation when Model(invocation).GetSymbolInfo(invocation).Symbol is IMethodSymbol
				{
					ContainingType.SpecialType: SpecialType.System_String, Name: "Format" or "Concat",
				}:
					return invocation.ArgumentList.Arguments.SelectMany(argument => argument.Expression switch
					{
						ArrayCreationExpressionSyntax { Initializer: { } items } => items.Expressions.SelectMany(item => Disallowed(item, family)),
						ImplicitArrayCreationExpressionSyntax implicitArray => implicitArray.Initializer.Expressions.SelectMany(item => Disallowed(item, family)),
						var value => Disallowed(value, family),
					});
				default:
					return [expression];
			}
		}

		private static string Text(SyntaxNode node) => node.NormalizeWhitespace(" ", " ").ToString().ReplaceLineEndings(" ");
	}
}
