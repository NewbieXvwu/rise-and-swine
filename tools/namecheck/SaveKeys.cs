using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// The keys a save call can use, written as patterns: literal text, with
/// `{}` for a value the checker cannot know (a level name, an index) and
/// `{Type}` for an enum value, whose ToString() is its member name. The
/// argument is followed through constants, concatenation, string.Format,
/// interpolation and the initializer and assignments of a local, so
/// `levelName + "_part_" + part.ToString()` becomes `{}_part_{LegacyPartType}`.
/// The semantic model (corlib only, so game symbols bind and Unity's do not)
/// follows `string.Concat`, a static field of another type
/// (`CompactEpisodeSelector.CurrentEpisodeKey`), a constructor parameter to
/// the `new` expressions that pass it (`GraphicsOptions.Option<T>`) and the
/// type of an enum member (`LootCrateSlot.State.Locked.ToString()`).
/// The enums seen are collected so their member names can be snapshotted:
/// renaming a member changes every key of the family. A save name table's
/// text (`LootCrateSaveNames.Of(type)`) is `{LootCrateSaveNames}` instead, and
/// its literals are snapshotted by SaveNameTables; a part's save name
/// (`LegacyPartIds.SaveName(id)`) is `{LegacyPartType}`, with the member names
/// of LegacyPartType snapshotted as an enum's; a key family's SaveName
/// parameter is `{SaveName}`.
/// </summary>
internal sealed class SaveKeys
{
	private const int MaxDepth = 6;

	private readonly Dictionary<(string Type, string Field), string> _constants;
	private readonly ExpressionTypes _types;
	private readonly CodeModel _model;
	private readonly List<SyntaxNode> _roots;
	private readonly Dictionary<ISymbol, List<ExpressionSyntax>> _symbolValues = new(SymbolEqualityComparer.Default);
	private int _enumPlaceholders;
	// The save key site listing (StringChecks.KeySites) names each run-time
	// value by its expression, `{week:0000}` rather than `{:0000}`, so swapping
	// two arguments or passing another value changes the listing.
	private readonly bool _identities;
	// The arguments of the call being followed into a wrapper (PatternsThrough).
	private Dictionary<IParameterSymbol, ExpressionSyntax?>? _bindings;
	private int _bindingUses;
	// The arguments of the key family calls being followed (ProgressKeys and
	// the other catalogues, see SaveKeySources), so a family call gives the
	// same patterns its expression gave at the call site.
	private Dictionary<IParameterSymbol, ExpressionSyntax?> _familyBindings = new(SymbolEqualityComparer.Default);
	// For the listing only: the arguments of the key helpers being followed
	// (`GetSlotIdentifier(index + 1)` lists `LootCrateSlot_{index + 1}`). A
	// helper argument costs depth, so a recursive helper ends.
	private Dictionary<IParameterSymbol, ExpressionSyntax?> _helperBindings = new(SymbolEqualityComparer.Default);
	private readonly HashSet<ModelType> _enums = new();
	private readonly Dictionary<(string Type, string Method), List<MethodDeclarationSyntax>> _methods = new();

	public SaveKeys(
		Dictionary<(string Type, string Field), string> constants,
		ExpressionTypes types,
		CodeModel model,
		IEnumerable<CompilationUnitSyntax> units,
		bool identities = false)
	{
		_identities = identities;
		_constants = constants;
		_types = types;
		_model = model;
		_roots = units.Cast<SyntaxNode>().ToList();
		foreach (var method in _roots.SelectMany(u => u.DescendantNodes().OfType<MethodDeclarationSyntax>()))
		{
			if (method.Parent is BaseTypeDeclarationSyntax owner)
			{
				var key = (owner.Identifier.ValueText, method.Identifier.ValueText);
				if (!_methods.TryGetValue(key, out var list))
				{
					_methods[key] = list = new List<MethodDeclarationSyntax>();
				}
				list.Add(method);
			}
		}
	}

	public IReadOnlyCollection<ModelType> Enums => _enums;

	// Without the namespace: the key text holds member names, never the namespace.
	public static string Display(ModelType type) => type.NameWithoutNamespace.Replace('+', '.');

	/// <summary>
	/// The patterns that name something: those with literal text or an enum
	/// value. A key that is only `{}` (a parameter passed through) is left to
	/// the call that built it.
	/// </summary>
	public IEnumerable<string> Patterns(ExpressionSyntax expression)
	{
		foreach (var pattern in Build(expression, 0).Distinct(StringComparer.Ordinal))
		{
			if (pattern.Replace("{}", "", StringComparison.Ordinal).Length > 0)
			{
				yield return pattern;
			}
		}
	}

	/// <summary>
	/// Every pattern of a key, those that are only `{}` included (the save key
	/// site listing, StringChecks.KeySites).
	/// </summary>
	public IEnumerable<string> AllPatterns(ExpressionSyntax expression)
	{
		return Build(expression, 0).Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal);
	}

	/// <summary>
	/// The patterns of a stored value that holds an enum's ToString(), such as
	/// `{LootCrateSlot.State},{LootCrateType}`; nothing for any other value.
	/// </summary>
	public IEnumerable<string> EnumValuePatterns(ExpressionSyntax expression)
	{
		var before = _enumPlaceholders;
		var patterns = Build(expression, 0).Distinct(StringComparer.Ordinal).ToList();
		return _enumPlaceholders > before ? patterns : Enumerable.Empty<string>();
	}

	/// <summary>
	/// The timer id of a TimeManager call. TimeManager saves its timers in
	/// Progress.dat: the ids in `TimerIds` and each timer's time under
	/// `{id}_date`, so the id is a save key.
	/// </summary>
	public ExpressionSyntax? TimerId(InvocationExpressionSyntax invocation)
	{
		if (invocation.ArgumentList.Arguments.Count == 0 ||
			invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: var name } ||
			!TimerMethods.Contains(name) ||
			Bound(invocation) is not IMethodSymbol method ||
			_model.FromSymbol(method.ContainingType)?.NameWithoutNamespace != TimeManagerName)
		{
			return null;
		}
		return invocation.ArgumentList.Arguments[0].Expression;
	}

	private const string TimeManagerName = "TimeManager";

	private static readonly HashSet<string> TimerMethods = new(StringComparer.Ordinal)
	{
		"CreateTimer", "HasTimer", "Subscribe", "Unsubscribe", "RemoveTimer", "TimeLeft",
	};

	private List<string> Build(ExpressionSyntax expression, int depth)
	{
		while (expression is ParenthesizedExpressionSyntax parenthesized)
		{
			expression = parenthesized.Expression;
		}
		if (depth > MaxDepth)
		{
			return new List<string> { "{}" };
		}
		switch (expression)
		{
			case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) ||
													 literal.IsKind(SyntaxKind.NumericLiteralExpression) ||
													 literal.IsKind(SyntaxKind.CharacterLiteralExpression):
				return new List<string> { literal.Token.ValueText };
			case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
				return Concat(Build(binary.Left, depth + 1), Build(binary.Right, depth + 1));
			// Either branch can be the key.
			case ConditionalExpressionSyntax conditional:
				return Build(conditional.WhenTrue, depth + 1).Concat(Build(conditional.WhenFalse, depth + 1)).ToList();
			case BinaryExpressionSyntax coalesce when coalesce.IsKind(SyntaxKind.CoalesceExpression):
				return Build(coalesce.Left, depth + 1).Concat(Build(coalesce.Right, depth + 1)).ToList();
			case InterpolatedStringExpressionSyntax interpolated:
				var parts = new List<string> { "" };
				foreach (var content in interpolated.Contents)
				{
					parts = Concat(parts, content switch
					{
						InterpolatedStringTextSyntax text => new List<string> { text.TextToken.ValueText },
						// `{x:D4}` and `{x,5}` change the text, so they are kept.
						InterpolationSyntax { FormatClause: null, AlignmentClause: null } interpolation => Build(interpolation.Expression, depth + 1),
						InterpolationSyntax interpolation => FormattedValue(interpolation.Expression,
							interpolation.AlignmentClause?.Value.ToString(), interpolation.FormatClause?.FormatStringToken.ValueText, depth),
						_ => new List<string> { "{}" },
					});
				}
				return parts;
			case InvocationExpressionSyntax invocation:
				return BuildInvocation(invocation, depth);
		}
		if (expression is IdentifierNameSyntax && _familyBindings.Count > 0 && Bound(expression) is IParameterSymbol familyParameter &&
			_familyBindings.TryGetValue(familyParameter.OriginalDefinition, out var familyArgument))
		{
			return familyArgument == null ? new List<string> { "{}" } : Build(familyArgument, depth);
		}
		if (expression is IdentifierNameSyntax && _helperBindings.Count > 0 && Bound(expression) is IParameterSymbol helperParameter &&
			_helperBindings.TryGetValue(helperParameter.OriginalDefinition, out var helperArgument))
		{
			return helperArgument == null ? new List<string> { "{}" } : Build(helperArgument, depth + 1);
		}
		if (StringChecks.ConstantValue(expression, _constants) is { } constant)
		{
			return new List<string> { constant };
		}
		if (expression is IdentifierNameSyntax identifier && LocalValues(identifier) is { Count: > 0 } values)
		{
			return values.SelectMany(v => Build(v, depth + 1)).ToList();
		}
		if (FieldName(expression) is { } field && FieldValues(expression, field) is { Count: > 0 } fieldValues)
		{
			return fieldValues.SelectMany(v => Build(v, depth + 1)).ToList();
		}
		if (SymbolValues(expression) is { Count: > 0 } symbolValues)
		{
			return symbolValues.SelectMany(v => Build(v, depth + 1)).ToList();
		}
		if (GetterValues(expression) is { Count: > 0 } getterValues)
		{
			return getterValues.SelectMany(v => Build(v, depth + 1)).ToList();
		}
		return new List<string> { Placeholder(expression) };
	}

	private List<string> BuildInvocation(InvocationExpressionSyntax invocation, int depth)
	{
		var arguments = invocation.ArgumentList.Arguments;
		if (invocation.Expression is MemberAccessExpressionSyntax access)
		{
			var method = access.Name.Identifier.ValueText;
			if (method == "ToString" && arguments.Count == 0)
			{
				return new List<string> { Placeholder(access.Expression) };
			}
			if (method == "ToString" && StringChecks.ConstantValue(arguments[0].Expression, _constants) is { } toStringFormat)
			{
				return FormattedValue(access.Expression, null, toStringFormat, depth);
			}
			if (method == "Format" && access.Expression.ToString() is "string" or "String" or "System.String" &&
				arguments.Count > 0 && StringChecks.ConstantValue(arguments[0].Expression, _constants) is { } format)
			{
				return Format(format, arguments.Skip(1).Select(a => a.Expression).ToList(), depth);
			}
		}
		// string.Concat(a, b, ...) and string.Concat(new object[] { a, b, ... })
		// (GameProgress's star_effect_ep_{}_row_{}).
		if (Bound(invocation) is IMethodSymbol { Name: "Concat", ContainingType.SpecialType: SpecialType.System_String })
		{
			var parts = arguments.Count == 1 && ArrayElements(arguments[0].Expression) is { } elements
				? elements
				: arguments.Select(a => a.Expression).ToList();
			return parts.Aggregate(new List<string> { "" }, (result, part) => Concat(result, Build(part, depth + 1)));
		}
		// A name table's text for an enum value (LootCrateSaveNames.Of): the
		// table stands where the enum's ToString() stood, and its literals are
		// snapshotted by SaveNameTables.
		if (Bound(invocation) is IMethodSymbol table && SaveNameTables.IsOf(table))
		{
			_enumPlaceholders++;
			return new List<string> { "{" + table.ContainingType.Name + (_identities && arguments.Count > 0 ? "=" + Text(arguments[0].Expression) : "") + "}" };
		}
		// A part's save name (LegacyPartIds.SaveName, the resource IDs note,
		// I2-5d): the LegacyPartType member name the part keys were built
		// from with ToString(), so the enum's member names stay in the
		// snapshot with the others.
		if (Bound(invocation) is IMethodSymbol partName && SaveNameTables.IsPartSaveName(partName))
		{
			_enumPlaceholders++;
			if (_model.ByNameWithoutNamespace(PartTypeName) is { IsEnum: true } partType)
			{
				_enums.Add(partType);
			}
			return new List<string> { "{" + LegacyPartTypePlaceholder + "}" };
		}
		// A key family of a catalogue, or a value of the value catalogue: its
		// expression with the call's arguments.
		if (Bound(invocation) is IMethodSymbol family && SaveKeySources.IsAnyCatalogue(family.ContainingType) &&
			Callee(invocation) is { ExpressionBody: { } body })
		{
			var outer = _familyBindings;
			_familyBindings = new Dictionary<IParameterSymbol, ExpressionSyntax?>(outer, SymbolEqualityComparer.Default);
			foreach (var parameter in family.Parameters)
			{
				_familyBindings[parameter.OriginalDefinition] = ArgumentFor(arguments, parameter)?.Expression;
			}
			// The family stands for the expression its call sites used to
			// write, so following it costs no depth.
			try
			{
				return Build(body.Expression, depth);
			}
			finally
			{
				_familyBindings = outer;
			}
		}
		// A helper that builds the key (LootCrateSlot.GetSlotIdentifier):
		// the values it returns, with its parameters as `{}` or `{Enum}`.
		var returns = Callees(invocation).SelectMany(ReturnValues).ToList();
		if (returns.Count > 0 && _identities && Bound(invocation) is IMethodSymbol helper)
		{
			var outer = _helperBindings;
			_helperBindings = new Dictionary<IParameterSymbol, ExpressionSyntax?>(outer, SymbolEqualityComparer.Default);
			foreach (var parameter in helper.Parameters)
			{
				_helperBindings[parameter.OriginalDefinition] = ArgumentFor(arguments, parameter)?.Expression;
			}
			try
			{
				return returns.SelectMany(r => Build(r, depth + 1)).ToList();
			}
			finally
			{
				_helperBindings = outer;
			}
		}
		if (returns.Count > 0)
		{
			return returns.SelectMany(r => Build(r, depth + 1)).ToList();
		}
		return new List<string> { _identities ? "{" + Text(invocation) + "}" : "{}" };
	}

	// The game methods an invocation can call, matched by owner type and name
	// and argument count: `Type.Method(...)`, `this.Method(...)`, `Method(...)`,
	// `field.Method(...)` and `this.field.Method(...)`.
	private IEnumerable<MethodDeclarationSyntax> Callees(InvocationExpressionSyntax invocation)
	{
		// The method it binds to, however it is qualified
		// (`global::CompactEpisodeSelector.Key()`); the name match below is
		// for calls that do not bind.
		if (Callee(invocation) is { } bound)
		{
			return new[] { bound };
		}
		var count = invocation.ArgumentList.Arguments.Count;
		IEnumerable<string> owners;
		string name;
		switch (invocation.Expression)
		{
			case IdentifierNameSyntax identifier:
				name = identifier.Identifier.ValueText;
				owners = invocation.Ancestors().OfType<BaseTypeDeclarationSyntax>().Select(t => t.Identifier.ValueText);
				break;
			case MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access:
				name = access.Name.Identifier.ValueText;
				owners = invocation.Ancestors().OfType<BaseTypeDeclarationSyntax>().Select(t => t.Identifier.ValueText).Take(1);
				break;
			case MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax owner } access:
				name = access.Name.Identifier.ValueText;
				owners = new[] { _types.TypeOf(owner)?.SimpleName ?? owner.Identifier.ValueText };
				break;
			// `this.field.Method(...)` is `field.Method(...)`; the keys must not
			// depend on a redundant qualifier.
			case MemberAccessExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } owner } access:
				name = access.Name.Identifier.ValueText;
				owners = _types.TypeOf(owner) is { } ownerType ? new[] { ownerType.SimpleName } : Array.Empty<string>();
				break;
			default:
				return Array.Empty<MethodDeclarationSyntax>();
		}
		foreach (var owner in owners)
		{
			if (_methods.TryGetValue((owner, name), out var methods))
			{
				return methods.Where(m => m.ParameterList.Parameters.Count == count);
			}
		}
		return Array.Empty<MethodDeclarationSyntax>();
	}

	private static IEnumerable<ExpressionSyntax> ReturnValues(MethodDeclarationSyntax method)
	{
		if (method.ExpressionBody != null)
		{
			return new[] { method.ExpressionBody.Expression };
		}
		if (method.Body == null)
		{
			return Array.Empty<ExpressionSyntax>();
		}
		return method.Body.DescendantNodes(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
			.OfType<ReturnStatementSyntax>()
			.Where(r => r.Expression != null)
			.Select(r => r.Expression!);
	}

	// `name` or `this.name` when it is not a local.
	private static string? FieldName(ExpressionSyntax expression)
	{
		return expression switch
		{
			IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
			MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access => access.Name.Identifier.ValueText,
			_ => null,
		};
	}

	// The initializer and every plain assignment of a field of the type the
	// expression is in (LootCrateSlot.identifier is set from a helper). The
	// parts of a partial type are one type, so the field and its assignments
	// may be in any part (H3g P slices).
	private List<ExpressionSyntax>? FieldValues(ExpressionSyntax expression, string name)
	{
		var part = expression.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
		if (part == null)
		{
			return null;
		}
		var parts = PartsOf(part).ToList();
		// A serialized field's value comes from the prefab, not its initializer.
		var field = parts.SelectMany(type => type.Members.OfType<FieldDeclarationSyntax>())
			.Where(f => !f.Modifiers.Any(SyntaxKind.ConstKeyword) &&
						(f.Modifiers.Any(SyntaxKind.StaticKeyword) ||
						 (!f.Modifiers.Any(SyntaxKind.PublicKeyword) &&
						  !f.AttributeLists.SelectMany(l => l.Attributes).Any(a => CodeModel.IsAttribute(a, "SerializeField")))))
			.SelectMany(f => f.Declaration.Variables)
			.FirstOrDefault(v => v.Identifier.ValueText == name);
		if (field == null)
		{
			return null;
		}
		// Bind the field when the model can, so an assignment to a same-named
		// local is not the field's; the syntax match below is the fallback for
		// a declaration the model cannot bind (a Unity type's, say).
		var boundField = Bound(expression) as IFieldSymbol;
		var values = new List<ExpressionSyntax>();
		if (field.Initializer != null)
		{
			values.Add(field.Initializer.Value);
		}
		foreach (var assignment in parts.SelectMany(type => type.DescendantNodes().OfType<AssignmentExpressionSyntax>()))
		{
			if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
			{
				continue;
			}
			var matches = boundField != null && Bound(assignment.Left) is { } assigned
				? SymbolEqualityComparer.Default.Equals(assigned.OriginalDefinition, boundField.OriginalDefinition)
				: FieldName(assignment.Left) == name && (assignment.Left is not IdentifierNameSyntax left || LocalValues(left) == null);
			if (matches)
			{
				values.AddRange(SetterArguments(part, assignment.Right) ?? new List<ExpressionSyntax> { assignment.Right });
			}
		}
		return values;
	}

	// A field set from a parameter of a private method of its own type (a
	// setter such as GameManager.SetCurrentLevelName) takes the arguments
	// that method is called with, wherever the call is in the type's parts.
	private List<ExpressionSyntax>? SetterArguments(TypeDeclarationSyntax part, ExpressionSyntax value)
	{
		if (value is not IdentifierNameSyntax identifier)
		{
			return null;
		}
		// The parameter's symbol names the setter however the call is
		// qualified; binding it also knows the merged type's parts.
		if (Bound(identifier) is IParameterSymbol parameter &&
			parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Private } method &&
			Semantics(part)?.GetDeclaredSymbol(part) is INamedTypeSymbol owner &&
			SymbolEqualityComparer.Default.Equals(method.ContainingType.OriginalDefinition, owner.OriginalDefinition))
		{
			var arguments = new List<ExpressionSyntax>();
			foreach (var call in _roots.SelectMany(root => root.DescendantNodes().OfType<InvocationExpressionSyntax>()))
			{
				if (SymbolEqualityComparer.Default.Equals(Bound(call)?.OriginalDefinition, method.OriginalDefinition) &&
					ArgumentFor(call.ArgumentList.Arguments, parameter.OriginalDefinition) is { } argument)
				{
					arguments.Add(argument.Expression);
				}
			}
			return arguments;
		}
		if (identifier.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault() is not { } syntaxMethod ||
			!syntaxMethod.Modifiers.Any(SyntaxKind.PrivateKeyword) ||
			syntaxMethod.ParameterList.Parameters.IndexOf(p => p.Identifier.ValueText == identifier.Identifier.ValueText) is var index && index < 0)
		{
			return null;
		}
		var values = new List<ExpressionSyntax>();
		foreach (var type in PartsOf(part))
		{
			values.AddRange(type.DescendantNodes().OfType<InvocationExpressionSyntax>()
				.Where(call => call.Expression switch
				{
					IdentifierNameSyntax callee => callee.Identifier.ValueText == syntaxMethod.Identifier.ValueText,
					MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: var callee } => callee.Identifier.ValueText == syntaxMethod.Identifier.ValueText,
					_ => false,
				} && call.ArgumentList.Arguments.Count == syntaxMethod.ParameterList.Parameters.Count)
				.Select(call => call.ArgumentList.Arguments[index].Expression));
		}
		return values;
	}

	// The declarations of the partial type `part` belongs to, which the
	// semantic model merges. A type it cannot bind has only that declaration.
	private IEnumerable<TypeDeclarationSyntax> PartsOf(TypeDeclarationSyntax part)
	{
		if (Semantics(part)?.GetDeclaredSymbol(part) is INamedTypeSymbol type)
		{
			return type.DeclaringSyntaxReferences
				.Select(reference => reference.GetSyntax())
				.OfType<TypeDeclarationSyntax>();
		}
		return new[] { part };
	}

	// string.Format with {n} and {n:format} items and {{ }} escapes.
	private List<string> Format(string format, List<ExpressionSyntax> arguments, int depth)
	{
		var result = new List<string> { "" };
		var text = new StringBuilder();
		for (var i = 0; i < format.Length; i++)
		{
			var c = format[i];
			if ((c == '{' || c == '}') && i + 1 < format.Length && format[i + 1] == c)
			{
				text.Append(c);
				i++;
				continue;
			}
			if (c != '{')
			{
				text.Append(c);
				continue;
			}
			var end = format.IndexOf('}', i);
			if (end < 0)
			{
				return new List<string> { "{}" };
			}
			// {index[,alignment][:format]}
			var item = format[(i + 1)..end];
			var colon = item.IndexOf(':');
			var head = colon < 0 ? item : item[..colon];
			var comma = head.IndexOf(',');
			var number = comma < 0 ? head : head[..comma];
			result = Concat(result, new List<string> { text.ToString() });
			text.Clear();
			result = Concat(result,
				comma >= 0 || colon >= 0
					? int.TryParse(number.Trim(), out var formattedIndex) && formattedIndex < arguments.Count
						? FormattedValue(arguments[formattedIndex], comma < 0 ? null : head[(comma + 1)..], colon < 0 ? null : item[(colon + 1)..], depth)
						: new List<string> { Formatted(comma < 0 ? null : head[(comma + 1)..], colon < 0 ? null : item[(colon + 1)..]) }
				: int.TryParse(number.Trim(), out var index) && index < arguments.Count ? Build(arguments[index], depth + 1)
				: new List<string> { "{}" });
			i = end;
		}
		return Concat(result, new List<string> { text.ToString() });
	}

	// The initializer and every plain assignment of a local in its method.
	private static List<ExpressionSyntax>? LocalValues(IdentifierNameSyntax identifier)
	{
		var name = identifier.Identifier.ValueText;
		foreach (var block in identifier.Ancestors().OfType<BlockSyntax>())
		{
			var declarator = block.Statements.OfType<LocalDeclarationStatementSyntax>()
				.Where(d => d.SpanStart < identifier.SpanStart)
				.SelectMany(d => d.Declaration.Variables)
				.FirstOrDefault(v => v.Identifier.ValueText == name);
			if (declarator == null)
			{
				continue;
			}
			var values = new List<ExpressionSyntax>();
			if (declarator.Initializer != null)
			{
				values.Add(declarator.Initializer.Value);
			}
			values.AddRange(block.DescendantNodes().OfType<AssignmentExpressionSyntax>()
				.Where(a => a.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
							a.Left is IdentifierNameSyntax left && left.Identifier.ValueText == name)
				.Select(a => a.Right));
			return values;
		}
		return null;
	}

	private string Placeholder(ExpressionSyntax expression)
	{
		var type = _types.TypeOf(expression) ?? _model.FromSymbol(Semantics(expression)?.GetTypeInfo(expression).Type);
		var identity = _identities ? Text(expression) : "";
		if (type is { IsEnum: true })
		{
			_enums.Add(type);
			_enumPlaceholders++;
			return "{" + Display(type) + (_identities ? "=" + identity : "") + "}";
		}
		// A key family's SaveName parameter: some name table's text.
		if (type?.FullName == SaveNameType)
		{
			return "{SaveName" + (_identities ? "=" + identity : "") + "}";
		}
		return "{" + identity + "}";
	}

	// An expression's source text on one line, naming a run-time value.
	private static string Text(SyntaxNode expression) =>
		string.Join(" ", expression.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

	private const string SaveNameType = "RiseAndSwine.Saves.SaveName";

	private const string PartTypeName = PartTypeUses.EnumName;

	// What a part's save name stands for: the enum's member name.
	private const string LegacyPartTypePlaceholder = PartTypeUses.EnumName;

	private SemanticModel? Semantics(SyntaxNode node) => _model.Semantics(node.SyntaxTree);

	// A value with a format or alignment: `{:D4}` for the snapshots, or with
	// the value's own patterns for the listing (`{week:0000}`).
	private List<string> FormattedValue(ExpressionSyntax value, string? alignment, string? format, int depth)
	{
		var formatted = Formatted(alignment, format);
		if (!_identities)
		{
			return new List<string> { formatted };
		}
		return Build(value, depth + 1).Select(pattern =>
			"{" + (pattern.Length > 1 && pattern[0] == '{' && pattern[^1] == '}' ? pattern[1..^1] : pattern) + formatted[1..]).ToList();
	}

	// `{,5}` / `{:D4}`: a value whose text a format or alignment changes.
	private static string Formatted(string? alignment, string? format) =>
		"{" + (string.IsNullOrWhiteSpace(alignment) ? "" : "," + alignment.Trim()) + (format == null ? "" : ":" + format) + "}";

	/// <summary>The game method with a body an invocation binds to.</summary>
	public MethodDeclarationSyntax? Callee(InvocationExpressionSyntax invocation) =>
		Bound(invocation) is IMethodSymbol method
			? method.OriginalDefinition.DeclaringSyntaxReferences.Select(r => r.GetSyntax())
				.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Body != null || m.ExpressionBody != null)
			: null;

	/// <summary>
	/// The patterns of a key built inside a wrapper method from its
	/// parameters (`GameProgress.SetTimerData(id, "date", value)` saves
	/// `{}_date`), with the arguments of one call to it; nothing when the key
	/// does not use a parameter, because the wrapper's own call records it.
	/// </summary>
	public IEnumerable<string> PatternsThrough(InvocationExpressionSyntax call, MethodDeclarationSyntax wrapper, ExpressionSyntax key)
	{
		if (Semantics(wrapper)?.GetDeclaredSymbol(wrapper) is not { } method)
		{
			return Enumerable.Empty<string>();
		}
		var arguments = call.ArgumentList.Arguments;
		_bindings = new Dictionary<IParameterSymbol, ExpressionSyntax?>(SymbolEqualityComparer.Default);
		foreach (var parameter in method.Parameters)
		{
			var argument = arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == parameter.Name) ??
						   (!parameter.IsParams && parameter.Ordinal < arguments.Count && arguments[parameter.Ordinal].NameColon == null ? arguments[parameter.Ordinal] : null);
			_bindings[parameter] = argument?.Expression;
		}
		_bindingUses = 0;
		try
		{
			var patterns = Patterns(key).ToList();
			return _bindingUses > 0 ? patterns : Enumerable.Empty<string>();
		}
		finally
		{
			_bindings = null;
		}
	}

	/// <summary>
	/// The separators of each `Split` of a value read from the save, as `','`
	/// or `","`: called on the read itself
	/// (`GameProgress.GetString(key, "").Split(',')`) or on a local the read is
	/// stored in (`GameProgress.GetTimerIds`).
	/// </summary>
	public IEnumerable<string> SplitSeparators(InvocationExpressionSyntax read)
	{
		var receivers = new List<ExpressionSyntax> { read };
		ISymbol? local = read.Parent switch
		{
			EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator } => Semantics(declarator)?.GetDeclaredSymbol(declarator),
			AssignmentExpressionSyntax assignment when assignment.Right == read => Bound(assignment.Left),
			_ => null,
		};
		if (local is ILocalSymbol && read.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member)
		{
			receivers.AddRange(member.DescendantNodes().OfType<IdentifierNameSyntax>()
				.Where(i => i.Identifier.ValueText == local.Name && SymbolEqualityComparer.Default.Equals(Bound(i), local)));
		}
		foreach (var receiver in receivers)
		{
			if (receiver.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Split" } access &&
				access.Expression == receiver && access.Parent is InvocationExpressionSyntax split)
			{
				yield return Separators(split);
			}
		}
	}

	private string Separators(InvocationExpressionSyntax split)
	{
		var separators = new List<string>();
		foreach (var argument in split.ArgumentList.Arguments)
		{
			foreach (var element in ArrayElements(argument.Expression) ?? new List<ExpressionSyntax> { argument.Expression })
			{
				var constant = Semantics(element)?.GetConstantValue(element);
				separators.Add(constant is { HasValue: true, Value: char c } ? $"'{c}'"
					: constant is { HasValue: true, Value: string text } ? $"\"{text}\""
					: Semantics(element)?.GetTypeInfo(element).Type?.TypeKind == TypeKind.Enum ? ""
					: "{}");
			}
		}
		return string.Join(" ", separators.Where(t => t.Length > 0));
	}

	// The symbol an expression binds to, or the only candidate when binding
	// fails on a Unity type in an argument.
	private ISymbol? Bound(SyntaxNode expression)
	{
		if (Semantics(expression) is not { } semantics)
		{
			return null;
		}
		var info = semantics.GetSymbolInfo(expression);
		return info.Symbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] : null);
	}

	private static List<ExpressionSyntax>? ArrayElements(ExpressionSyntax expression) => expression switch
	{
		ArrayCreationExpressionSyntax { Initializer: { } initializer } => initializer.Expressions.ToList(),
		ImplicitArrayCreationExpressionSyntax creation => creation.Initializer.Expressions.ToList(),
		_ => null,
	};

	// What the syntax-only lookups above miss: a static field that is not a
	// constant, with its initializer and every plain assignment in the game
	// (`CompactEpisodeSelector.CurrentEpisodeKey`), and a constructor
	// parameter, with the argument every `new` of that constructor passes
	// (`new Option<int>("rs_gfx_msaa", 4)`). Other parameters stay `{}`: the
	// call that passes them is a save call of its own.
	private List<ExpressionSyntax>? SymbolValues(ExpressionSyntax expression)
	{
		var symbol = Bound(expression);
		switch (symbol)
		{
			case IFieldSymbol { IsStatic: true, IsConst: false } field when field.Locations.Any(l => l.IsInSource):
				symbol = field.OriginalDefinition;
				break;
			case IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } } parameter:
				symbol = parameter.OriginalDefinition;
				break;
			case IParameterSymbol parameter when _bindings != null && _bindings.TryGetValue(parameter.OriginalDefinition, out var argument):
				_bindingUses++;
				return argument == null ? null : new List<ExpressionSyntax> { argument };
			default:
				return null;
		}
		if (!_symbolValues.TryGetValue(symbol, out var values))
		{
			_symbolValues[symbol] = values = symbol is IFieldSymbol staticField
				? FieldValues(staticField)
				: ArgumentValues((IParameterSymbol)symbol);
		}
		return values;
	}

	// A game property with a getter body: the values it returns
	// (`PartBox.TutorialShownKey` is `IsPartTutorialShown_{LegacyPartType}`).
	// An auto-property has no body and stays `{}`.
	private List<ExpressionSyntax>? GetterValues(ExpressionSyntax expression)
	{
		if (expression is not (IdentifierNameSyntax or MemberAccessExpressionSyntax) ||
			Bound(expression) is not IPropertySymbol { GetMethod: { } getter })
		{
			return null;
		}
		var values = new List<ExpressionSyntax>();
		foreach (var syntax in getter.OriginalDefinition.DeclaringSyntaxReferences.Select(r => r.GetSyntax()))
		{
			switch (syntax)
			{
				// `string Key => ...;`
				case ArrowExpressionClauseSyntax arrow:
					values.Add(arrow.Expression);
					break;
				case AccessorDeclarationSyntax { ExpressionBody: { } body }:
					values.Add(body.Expression);
					break;
				case AccessorDeclarationSyntax { Body: { } block }:
					values.AddRange(block.DescendantNodes(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
						.OfType<ReturnStatementSyntax>()
						.Where(r => r.Expression != null)
						.Select(r => r.Expression!));
					break;
			}
		}
		return values;
	}

	private List<ExpressionSyntax> FieldValues(IFieldSymbol field)
	{
		var values = field.DeclaringSyntaxReferences
			.Select(r => r.GetSyntax())
			.OfType<VariableDeclaratorSyntax>()
			.Where(v => v.Initializer != null)
			.Select(v => v.Initializer!.Value)
			.ToList();
		foreach (var assignment in _roots.SelectMany(r => r.DescendantNodes().OfType<AssignmentExpressionSyntax>()))
		{
			if (assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
				assignment.Left is IdentifierNameSyntax or MemberAccessExpressionSyntax &&
				LastName(assignment.Left) == field.Name &&
				SymbolEqualityComparer.Default.Equals(Bound(assignment.Left)?.OriginalDefinition, field))
			{
				values.Add(assignment.Right);
			}
		}
		return values;
	}

	private List<ExpressionSyntax> ArgumentValues(IParameterSymbol parameter)
	{
		var constructor = (IMethodSymbol)parameter.ContainingSymbol;
		var values = new List<ExpressionSyntax>();
		foreach (var creation in _roots.SelectMany(r => r.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>()))
		{
			if (creation is ObjectCreationExpressionSyntax { Type: var type } && LastName(type) != constructor.ContainingType.Name ||
				creation.ArgumentList == null ||
				!SymbolEqualityComparer.Default.Equals(Bound(creation)?.OriginalDefinition, constructor))
			{
				continue;
			}
			AddArgument(creation.ArgumentList.Arguments, parameter, values);
		}
		// A derived class's `: base(...)` and a `: this(...)` call it too.
		foreach (var initializer in _roots.SelectMany(r => r.DescendantNodes().OfType<ConstructorInitializerSyntax>()))
		{
			if (SymbolEqualityComparer.Default.Equals(Bound(initializer)?.OriginalDefinition, constructor))
			{
				AddArgument(initializer.ArgumentList.Arguments, parameter, values);
			}
		}
		return values;
	}

	private static ArgumentSyntax? ArgumentFor(SeparatedSyntaxList<ArgumentSyntax> arguments, IParameterSymbol parameter) =>
		arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == parameter.Name) ??
		(parameter.Ordinal < arguments.Count && arguments[parameter.Ordinal].NameColon == null ? arguments[parameter.Ordinal] : null);

	private static void AddArgument(SeparatedSyntaxList<ArgumentSyntax> arguments, IParameterSymbol parameter, List<ExpressionSyntax> values)
	{
		var argument = ArgumentFor(arguments, parameter);
		if (argument != null)
		{
			values.Add(argument.Expression);
		}
	}

	private static string? LastName(SyntaxNode node) => node switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		GenericNameSyntax generic => generic.Identifier.ValueText,
		QualifiedNameSyntax qualified => LastName(qualified.Right),
		AliasQualifiedNameSyntax alias => LastName(alias.Name),
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		_ => null,
	};

	private static List<string> Concat(List<string> left, List<string> right)
	{
		var result = new List<string>(left.Count * right.Count);
		foreach (var a in left)
		{
			foreach (var b in right)
			{
				result.Add(a + b);
			}
		}
		return result;
	}
}
