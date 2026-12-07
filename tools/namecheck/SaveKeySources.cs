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
/// element of it, or a local or private field whose every write is one of
/// these (a symbol with no write the check can see is not trusted). A key
/// family's `string` and `object` arguments may be run-time data (a
/// parameter, a mutable instance field, a property or method whose returns
/// are run-time data) but no literal, concatenation, `nameof`, enum value,
/// enum `ToString()`, static string field or other expression the check does
/// not know: the text belongs in the catalogue, and an enum name changes with
/// a rename. Anything the check cannot follow is a
/// finding, counted per file in the style baseline until the migration ends.
/// SettingsData.LoadXml is the one exemption: it stores the keys it reads
/// from the file.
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

	public static void Collect(SemanticModel semantic, Action<SyntaxNode, string, string> add)
	{
		var walker = new Walker(semantic, add);
		foreach (var node in semantic.SyntaxTree.GetRoot().DescendantNodes())
		{
			switch (node)
			{
				case ClassDeclarationSyntax type when semantic.GetDeclaredSymbol(type) is { } symbol && IsAnyCatalogue(symbol):
					walker.CheckCatalogue(type);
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

	public static bool IsCatalogue(ITypeSymbol? type) =>
		type != null && Catalogues.Contains(type.OriginalDefinition.ToDisplayString(), StringComparer.Ordinal);

	/// <summary>A key catalogue or a value catalogue: the classes held to the catalogue rules.</summary>
	public static bool IsAnyCatalogue(ITypeSymbol? type) =>
		IsCatalogue(type) || type != null && ValueCatalogues.Contains(type.OriginalDefinition.ToDisplayString(), StringComparer.Ordinal);

	private static bool HasAttribute(ISymbol symbol, string name) =>
		symbol.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == name);

	private static bool IsSaveKey(IParameterSymbol parameter) =>
		HasAttribute(parameter.OriginalDefinition, SaveKeyAttribute) ||
		parameter is { Name: "key", ContainingSymbol: IMethodSymbol { ContainingType: var owner } } && owner.ToDisplayString() == PlayerPrefsType;

	private static bool HasSaveKeyParameter(IMethodSymbol method) => method.Parameters.Any(IsSaveKey);

	private sealed class Walker(SemanticModel semantic, Action<SyntaxNode, string, string> add)
	{
		private readonly SemanticModel m_semantic = semantic;
		private readonly Action<SyntaxNode, string, string> m_add = add;
		// Symbols being followed, so a write that reads the symbol itself
		// (`key = key`) does not recurse; it adds nothing untrusted.
		private readonly HashSet<ISymbol> m_following = new(SymbolEqualityComparer.Default);
		private readonly Dictionary<SyntaxTree, SemanticModel> m_models = new();

		public void CheckInvocation(InvocationExpressionSyntax invocation) => CheckCall(invocation, invocation.ArgumentList);

		public void CheckCall(SyntaxNode call, ArgumentListSyntax arguments)
		{
			if (Bind(call) is not { } method || Exempt(call))
			{
				return;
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
			if (!Trusted(key))
			{
				m_add(key, SourceRule, $"save key `{Text(key)}`");
			}
		}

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

		private static ArgumentListSyntax? ArgumentsOf(SyntaxNode call) => call switch
		{
			InvocationExpressionSyntax invocation => invocation.ArgumentList,
			BaseObjectCreationExpressionSyntax creation => creation.ArgumentList,
			ConstructorInitializerSyntax initializer => initializer.ArgumentList,
			_ => null,
		};

		private static bool Accepts(IMethodSymbol method, ArgumentListSyntax arguments)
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

		private static IParameterSymbol? Parameter(IMethodSymbol method, ArgumentSyntax argument, int index)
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
				case InvocationExpressionSyntax invocation:
					return TrustedCall(invocation);
				// A new collection that starts empty or with trusted elements.
				case BaseObjectCreationExpressionSyntax creation:
					return creation.Initializer == null &&
						   (creation.ArgumentList == null || creation.ArgumentList.Arguments.All(argument => Trusted(argument.Expression) ||
							   Model(argument.Expression).GetTypeInfo(argument.Expression).Type?.SpecialType == SpecialType.System_Int32));
				case ArrayCreationExpressionSyntax array:
					return array.Initializer == null || array.Initializer.Expressions.All(Trusted);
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
				IFieldSymbol { IsConst: true } constant => IsCatalogue(constant.ContainingType),
				IParameterSymbol parameter => IsSaveKey(parameter),
				ILocalSymbol local => Follow(local, Trusted),
				IFieldSymbol field when field.DeclaredAccessibility == Accessibility.Private && !Serialized(field) => Follow(field, Trusted),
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
			if (IsCatalogue(method.ContainingType) || HasAttribute(method.OriginalDefinition, SaveKeySourceAttribute))
			{
				return true;
			}
			// A copy of a trusted collection: `ids.ToArray()`, `ids.ToList()`.
			return method.Name is "ToArray" or "ToList" && invocation.ArgumentList.Arguments.Count == 0 &&
				   invocation.Expression is MemberAccessExpressionSyntax access && Trusted(access.Expression);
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
				case LiteralExpressionSyntax literal:
					return literal.IsKind(SyntaxKind.NumericLiteralExpression);
				case InterpolatedStringExpressionSyntax or BinaryExpressionSyntax:
					return false;
				case InvocationExpressionSyntax invocation:
					return FamilyCall(invocation);
				case IdentifierNameSyntax or MemberAccessExpressionSyntax or ElementAccessExpressionSyntax:
					break;
				// A switch expression, `?.`, `default` and anything else the
				// check does not know.
				default:
					return false;
			}
			if (expression is ElementAccessExpressionSyntax indexed)
			{
				return indexed.Expression is not (ArrayCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax or CollectionExpressionSyntax);
			}
			return Model(expression).GetSymbolInfo(expression).Symbol switch
			{
				IFieldSymbol { IsConst: true } constant => IsCatalogue(constant.ContainingType) || constant.Type.SpecialType != SpecialType.System_String,
				// A static string field (`string.Empty`, `public static string Key
				// = "..."`) is text in disguise.
				IFieldSymbol { IsStatic: true } field => field.Type.SpecialType != SpecialType.System_String,
				IFieldSymbol { IsReadOnly: true } field => field.DeclaredAccessibility == Accessibility.Private && !Serialized(field) && Follow(field, FamilyArgument),
				ILocalSymbol local => Follow(local, FamilyArgument),
				IPropertySymbol { GetMethod: { } getter } => Returns(getter, FamilyArgument),
				// Parameters, mutable instance fields (`m_currentEpisode`) and
				// names of types the check cannot see are run-time data.
				_ => true,
			};
		}

		// The values a game method or property getter returns all pass the
		// test; one without source (the BCL, Unity) or with no body (an
		// auto-property) gives run-time data.
		private bool Returns(IMethodSymbol method, Func<ExpressionSyntax, bool> test)
		{
			var definition = method.OriginalDefinition;
			if (!m_following.Add(definition))
			{
				return true;
			}
			try
			{
				foreach (var syntax in definition.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax()))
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
			}
			finally
			{
				m_following.Remove(definition);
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
			if (invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ToString" } access)
			{
				return Model(access.Expression).GetTypeInfo(access.Expression).Type is { } receiver &&
					   receiver.TypeKind is not (TypeKind.Enum or TypeKind.Error) && receiver.SpecialType != SpecialType.System_Enum;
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
			// A game method's returns are checked like a property getter's.
			return Returns(method, FamilyArgument);
		}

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
			// A local declared by a pattern, a deconstruction, `out var` or a
			// catch clause gets a value no assignment shows.
			if (symbol is ILocalSymbol declared && declared.DeclaringSyntaxReferences.Any(reference =>
					reference.GetSyntax() is not (VariableDeclaratorSyntax or ForEachStatementSyntax)))
			{
				return null;
			}
			var scopes = symbol switch
			{
				ILocalSymbol local => local.DeclaringSyntaxReferences
					.Select(reference => (SyntaxNode?)reference.GetSyntax().FirstAncestorOrSelf<MemberDeclarationSyntax>()),
				IFieldSymbol field => field.ContainingType.DeclaringSyntaxReferences.Select(reference => (SyntaxNode?)reference.GetSyntax()),
				_ => Enumerable.Empty<SyntaxNode?>(),
			};
			var writes = new List<ExpressionSyntax>();
			var dictionary = symbol switch
			{
				ILocalSymbol local => IsDictionary(local.Type),
				IFieldSymbol field => IsDictionary(field.Type),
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
								writes.Add(dictionary ? element.ArgumentList.Arguments[0].Expression : assignment.Right);
							}
							break;
						case ArgumentSyntax { RefKindKeyword.RawKind: not (int)SyntaxKind.None } byReference
							when Same(semantic.GetSymbolInfo(byReference.Expression).Symbol, symbol):
							return null;
						case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: var name } access } invocation
							when Same(semantic.GetSymbolInfo(access.Expression).Symbol, symbol):
							var arguments = invocation.ArgumentList.Arguments;
							switch (name)
							{
								case "Add" or "TryAdd" or "Enqueue" or "Push" when arguments.Count > 0:
									writes.Add(arguments[0].Expression);
									break;
								case "Insert" when arguments.Count > 1:
									writes.Add(arguments[1].Expression);
									break;
								case "AddRange" when arguments.Count > 0:
									writes.Add(arguments[0].Expression);
									break;
							}
							break;
					}
				}
			}
			return writes;
		}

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
							if (!field.Modifiers.Any(SyntaxKind.ConstKeyword) || !field.Modifiers.Any(SyntaxKind.PublicKeyword) ||
								m_semantic.GetDeclaredSymbol(variable) is not IFieldSymbol { Type.SpecialType: SpecialType.System_String } ||
								variable.Initializer?.Value is not LiteralExpressionSyntax literal || !literal.IsKind(SyntaxKind.StringLiteralExpression))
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
