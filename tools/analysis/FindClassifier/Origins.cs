using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FindClassifier;

// How far from a known prefab or scene an object can be.
internal enum Reach
{
	// No object, or one the code has just created.
	Fresh,
	// An edit-time object of a prefab or scene that has one of the anchor
	// scripts: the script's own object, or one its serialized fields name.
	Exact,
	// An Exact object or one of its children at run time. A child added at
	// run time is the root of an instantiated prefab, never an object
	// inside one, so a Find site's path objects are still Exact objects.
	Shallow,
	// Anything.
	Outside,
}

// Where an object (or, for a collection, its elements) can come from.
internal readonly record struct Origin(Reach Reach, ImmutableHashSet<string> Anchors)
{
	public static readonly Origin Fresh = new(Reach.Fresh, ImmutableHashSet<string>.Empty);
	public static readonly Origin Outside = new(Reach.Outside, ImmutableHashSet<string>.Empty);

	public static Origin In(string anchor) => new(Reach.Exact, ImmutableHashSet.Create(anchor));

	public Origin Merge(Origin other) =>
		Reach == Reach.Outside || other.Reach == Reach.Outside ? Outside
		: new((Reach)Math.Max((int)Reach, (int)other.Reach), Anchors.Union(other.Anchors));

	// One level down: a child of the object.
	public Origin Down() => Reach == Reach.Exact ? this with { Reach = Reach.Shallow } : Outside;

	public bool Equals(Origin other) => Reach == other.Reach && Anchors.SetEquals(other.Anchors);
	public override int GetHashCode() => (int)Reach;
}

/// <summary>
/// Where the object a change applies to can come from, followed through
/// locals, fields (with what prefabs and scenes put in serialized ones),
/// collections, parameters (every call site's argument) and return values.
/// An object that is only ever its script's own, one its serialized fields
/// name, or a child of those is bounded to the prefabs and scenes that have
/// the script (the anchors); anything the analysis cannot follow is Outside.
/// </summary>
internal sealed class Origins
{
	private const int MaxDepth = 16;

	private readonly List<CSharpCompilation> _compilations;
	// Calls of each method, by its documentation ID.
	private readonly Dictionary<string, List<(SemanticModel Model, SyntaxNode Call)>> _calls = new(StringComparer.Ordinal);
	// Methods used other than by a direct call (a delegate, an event handler).
	private readonly HashSet<string> _escaping = new(StringComparer.Ordinal);
	// The values stored in each field, property or local collection: assignments, Add, Insert, `[i] =`.
	private readonly Dictionary<string, List<(SemanticModel Model, ExpressionSyntax Value)>> _stores = new(StringComparer.Ordinal);
	// Fields and properties whose values are not all known: passed by ref,
	// changed by a compound assignment, or a collection other code can store into.
	private readonly HashSet<string> _unknown = new(StringComparer.Ordinal);
	private readonly Dictionary<string, Origin> _cache = new(StringComparer.Ordinal);
	private readonly HashSet<string> _active = new(StringComparer.Ordinal);

	public Origins(IEnumerable<CSharpCompilation> compilations)
	{
		_compilations = compilations.ToList();
		foreach (var compilation in _compilations)
		{
			foreach (var tree in compilation.SyntaxTrees.Where(t => !t.FilePath.StartsWith('<')))
				Index(compilation.GetSemanticModel(tree));
		}
	}

	private static string? Key(ISymbol? symbol) => symbol?.OriginalDefinition.GetDocumentationCommentId();

	private void Index(SemanticModel model)
	{
		void Store(ISymbol? target, ExpressionSyntax value)
		{
			if (target is IFieldSymbol or IPropertySymbol or ILocalSymbol && Key(target) is { } key)
				Add(_stores, key, (model, value));
		}
		foreach (var node in model.SyntaxTree.GetRoot().DescendantNodes())
		{
			switch (node)
			{
				case InvocationExpressionSyntax invocation:
					if (model.GetSymbolInfo(invocation).Symbol is IMethodSymbol method && Key(method.ReducedFrom ?? method) is { } called)
						Add(_calls, called, (model, (SyntaxNode)invocation));
					// Collection stores: list.Add(x), list.Insert(i, x), dictionary.Add(k, x).
					if (invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add" or "Insert" or "Push" or "Enqueue" or "AddRange" or "InsertRange" } store &&
						invocation.ArgumentList.Arguments.Count > 0)
					{
						Store(model.GetSymbolInfo(store.Expression).Symbol, invocation.ArgumentList.Arguments[^1].Expression);
					}
					break;
				case BaseObjectCreationExpressionSyntax creation when model.GetSymbolInfo(creation).Symbol is IMethodSymbol constructor && Key(constructor) is { } created:
					Add(_calls, created, (model, (SyntaxNode)creation));
					break;
				case ConstructorInitializerSyntax initializer when model.GetSymbolInfo(initializer).Symbol is IMethodSymbol chained && Key(chained) is { } chainedKey:
					Add(_calls, chainedKey, (model, (SyntaxNode)initializer));
					break;
				case AssignmentExpressionSyntax assignment:
					var left = Code.Strip(assignment.Left);
					// `x[i] = v` stores into x.
					var target = left is ElementAccessExpressionSyntax element ? model.GetSymbolInfo(element.Expression).Symbol : model.GetSymbolInfo(left).Symbol;
					if (assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) || assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression))
						Store(target, assignment.Right);
					else if (target is IFieldSymbol or IPropertySymbol && Key(target) is { } compound)
						_unknown.Add(compound);
					break;
				case VariableDeclaratorSyntax { Initializer: { } initializer } declarator:
					Store(model.GetDeclaredSymbol(declarator), initializer.Value);
					break;
				case PropertyDeclarationSyntax { Initializer: { } propertyInitializer } property:
					Store(model.GetDeclaredSymbol(property), propertyInitializer.Value);
					break;
				case ArgumentSyntax { RefKindKeyword.RawKind: not 0 } byRef when model.GetSymbolInfo(byRef.Expression).Symbol is IFieldSymbol field && Key(field) is { } fieldKey:
					_unknown.Add(fieldKey);
					break;
				case SimpleNameSyntax or MemberAccessExpressionSyntax:
					var bound = model.GetSymbolInfo(node);
					var referenced = bound.Symbol ?? (bound.CandidateSymbols.Length == 1 ? bound.CandidateSymbols[0] : null);
					// A method group: the method can be called from anywhere.
					if (referenced is IMethodSymbol { MethodKind: MethodKind.Ordinary } group && Key(group) is { } escaping)
					{
						var callee = node.Parent is MemberAccessExpressionSyntax access && access.Name == node ? access : node;
						if (!(callee.Parent is InvocationExpressionSyntax call && call.Expression == callee))
							_escaping.Add(escaping);
					}
					// A collection field used as a value (passed, returned, copied): code
					// this index does not see can store into it.
					else if (referenced is IFieldSymbol or IPropertySymbol && IsCollection((referenced as IFieldSymbol)?.Type ?? ((IPropertySymbol)referenced).Type) &&
						Key(referenced) is { } aliased && Aliases(node))
					{
						_unknown.Add(aliased);
					}
					break;
			}
		}
	}

	// Whether a reference to a collection lets other code store into it: it
	// is anything but the receiver of a member, indexed, enumerated or
	// assigned to.
	private static bool Aliases(SyntaxNode reference)
	{
		var node = reference.Parent is MemberAccessExpressionSyntax access && access.Name == reference ? access : reference;
		while (node.Parent is ParenthesizedExpressionSyntax)
			node = node.Parent;
		return node.Parent switch
		{
			MemberAccessExpressionSyntax receiver when receiver.Expression == node => false,
			ElementAccessExpressionSyntax element when element.Expression == node => false,
			ForEachStatementSyntax loop when loop.Expression == node => false,
			AssignmentExpressionSyntax assignment when assignment.Left == node => false,
			BinaryExpressionSyntax or PrefixUnaryExpressionSyntax or IsPatternExpressionSyntax => false,
			ConditionalAccessExpressionSyntax conditional when conditional.Expression == node => false,
			_ => true,
		};
	}

	// What code stores into a local collection in its method: Add, Insert, `[i] =`.
	private static List<ExpressionSyntax>? LocalStores(SemanticModel model, SyntaxNode use, ILocalSymbol local)
	{
		var method = use.Ancestors().FirstOrDefault(a => a is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or LocalFunctionStatementSyntax);
		if (method == null)
			return null;
		var stores = new List<ExpressionSyntax>();
		foreach (var node in method.DescendantNodes().OfType<IdentifierNameSyntax>())
		{
			if (!SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(node).Symbol, local))
				continue;
			if (node.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add" or "Insert" or "Push" or "Enqueue" or "AddRange" or "InsertRange" } store &&
				store.Expression == node && store.Parent is InvocationExpressionSyntax { ArgumentList.Arguments.Count: > 0 } call)
				stores.Add(call.ArgumentList.Arguments[^1].Expression);
			else if (node.Parent is ElementAccessExpressionSyntax element && element.Parent is AssignmentExpressionSyntax assignment && assignment.Left == element)
				stores.Add(assignment.Right);
			else if (node.Parent is not AssignmentExpressionSyntax && node.Parent is not VariableDeclaratorSyntax && Aliases(node))
				return null;
		}
		return stores;
	}

	private static void Add<T>(Dictionary<string, List<T>> map, string key, T value)
	{
		if (!map.TryGetValue(key, out var list))
			map[key] = list = new List<T>();
		list.Add(value);
	}

	public Origin Of(SemanticModel model, ExpressionSyntax expression, int depth = 0)
	{
		if (depth > MaxDepth)
			return Origin.Outside;
		expression = Code.Strip(expression);
		switch (expression)
		{
			case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NullLiteralExpression) || literal.IsKind(SyntaxKind.DefaultLiteralExpression):
				return Origin.Fresh;
			case CastExpressionSyntax cast:
				return Of(model, cast.Expression, depth + 1);
			case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression):
				return Of(model, binary.Left, depth + 1);
			case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.CoalesceExpression):
				return Of(model, binary.Left, depth + 1).Merge(Of(model, binary.Right, depth + 1));
			case PostfixUnaryExpressionSyntax suppress when suppress.IsKind(SyntaxKind.SuppressNullableWarningExpression):
				return Of(model, suppress.Operand, depth + 1);
			case ConditionalExpressionSyntax conditional:
				return Of(model, conditional.WhenTrue, depth + 1).Merge(Of(model, conditional.WhenFalse, depth + 1));
			// A new collection has no elements until something is stored in it,
			// except those of a collection it copies (`new List<T>(other)`); a
			// capacity is not an element.
			case BaseObjectCreationExpressionSyntax creation when creation.Initializer == null && model.GetTypeInfo(creation).Type?.ToDisplayString() != "UnityEngine.GameObject" && IsCollection(model.GetTypeInfo(creation).Type):
				return MergeAll((creation.ArgumentList?.Arguments ?? default)
					.Where(a => model.GetTypeInfo(a.Expression).Type?.SpecialType is not (SpecialType.System_Int32 or SpecialType.System_Int64))
					.Select(a => Of(model, a.Expression, depth + 1)));
			case ArrayCreationExpressionSyntax { Initializer: null }:
				return Origin.Fresh;
			case ArrayCreationExpressionSyntax { Initializer: { } elements }:
				return MergeAll(elements.Expressions.Select(e => Of(model, e, depth + 1)));
			case ImplicitArrayCreationExpressionSyntax implicitArray:
				return MergeAll(implicitArray.Initializer.Expressions.Select(e => Of(model, e, depth + 1)));
		}
		if (Code.IsFresh(model, expression))
			return Origin.Fresh;
		if (Code.IsOwn(model, expression))
			return Own(model, expression);
		switch (expression)
		{
			case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "transform" or "gameObject" } member when !IsSource(model.GetSymbolInfo(member).Symbol):
				return Of(model, member.Expression, depth + 1);
			// Members of a pair or a tuple hold what was stored in it.
			case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Key" or "Value" or "Item1" or "Item2" or "Item3" or "Current" } pair
				when model.GetSymbolInfo(pair).Symbol?.ContainingNamespace?.ToDisplayString() is "System" or "System.Collections.Generic":
				return Of(model, pair.Expression, depth + 1);
			case ElementAccessExpressionSyntax element:
				return Of(model, element.Expression, depth + 1);
			case InvocationExpressionSyntax invocation:
				return Call(model, invocation, depth);
			case IdentifierNameSyntax or MemberAccessExpressionSyntax:
				return Symbol(model, expression, model.GetSymbolInfo(expression).Symbol, depth);
			default:
				return Origin.Outside;
		}
	}

	private static Origin MergeAll(IEnumerable<Origin> origins) => origins.Aggregate(Origin.Fresh, (a, b) => a.Merge(b));

	private static bool IsSource(ISymbol? symbol) => symbol != null && symbol.DeclaringSyntaxReferences.Any(r => !r.SyntaxTree.FilePath.StartsWith('<'));

	private static bool IsCollection(ITypeSymbol? type) =>
		type is IArrayTypeSymbol || type is INamedTypeSymbol named && named.ContainingNamespace?.ToDisplayString() is "System.Collections.Generic" or "System.Collections";

	private static Origin Own(SemanticModel model, SyntaxNode node) =>
		Code.ContainingType(model, node) is { } type && Code.IsComponent(type, out _) ? Origin.In(Code.MetadataName(type)) : Origin.Outside;

	private Origin Call(SemanticModel model, InvocationExpressionSyntax invocation, int depth)
	{
		var name = invocation.Expression switch
		{
			MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
			SimpleNameSyntax n => n.Identifier.ValueText,
			_ => "",
		};
		var receiver = (invocation.Expression as MemberAccessExpressionSyntax)?.Expression;
		var symbol = model.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
		if (symbol == null || !IsSource(symbol))
		{
			switch (name)
			{
				// The same object.
				case "GetComponent" or "AddComponent":
					return receiver == null ? Own(model, invocation) : Of(model, receiver, depth + 1);
				// A child.
				case "GetChild" when receiver != null:
					return Of(model, receiver, depth + 1).Down();
				// One level per path segment.
				case "Find" when receiver != null && model.GetConstantValue(invocation.ArgumentList.Arguments[0].Expression) is { HasValue: true, Value: string path } &&
					symbol?.ContainingType.ToDisplayString() is "UnityEngine.Transform" or null:
					var origin = Of(model, receiver, depth + 1);
					foreach (var _ in path.Split('/'))
						origin = origin.Down();
					return origin;
				default:
					return Origin.Outside;
			}
		}
		// A game method: what it returns.
		if (symbol.IsVirtual || symbol.IsAbstract || symbol.IsOverride || symbol.ContainingType.TypeKind == TypeKind.Interface ||
			Key(symbol.OriginalDefinition) is not { } key)
			return Origin.Outside;
		return Cached("R:" + key, () =>
		{
			var result = Origin.Fresh;
			var any = false;
			foreach (var reference in symbol.OriginalDefinition.DeclaringSyntaxReferences)
			{
				if (reference.GetSyntax() is not BaseMethodDeclarationSyntax declaration || declaration.Modifiers.Any(SyntaxKind.AsyncKeyword))
					return Origin.Outside;
				var calleeModel = ModelFor(model, reference.SyntaxTree);
				if (declaration.ExpressionBody != null)
				{
					result = result.Merge(Of(calleeModel, declaration.ExpressionBody.Expression, depth + 1));
					any = true;
				}
				foreach (var node in declaration.Body?.DescendantNodes() ?? Enumerable.Empty<SyntaxNode>())
				{
					if (node is YieldStatementSyntax)
						return Origin.Outside;
					if (node is not ReturnStatementSyntax statement ||
						statement.Ancestors().First(a => a is BaseMethodDeclarationSyntax or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax) != declaration)
						continue;
					if (statement.Expression == null)
						return Origin.Outside;
					result = result.Merge(Of(calleeModel, statement.Expression, depth + 1));
					any = true;
				}
			}
			return any ? result : Origin.Outside;
		});
	}

	private Origin Symbol(SemanticModel model, ExpressionSyntax expression, ISymbol? symbol, int depth)
	{
		switch (symbol)
		{
			case ILocalSymbol local:
				var declaration = local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
				if (declaration is ForEachStatementSyntax loop)
				{
					// A foreach over a Transform enumerates its children; over a collection, its elements.
					var collection = model.GetTypeInfo(loop.Expression).Type;
					return collection?.ToDisplayString() is "UnityEngine.Transform" or "UnityEngine.RectTransform" || collection == null || collection.TypeKind == TypeKind.Error
						? Of(model, loop.Expression, depth + 1).Down()
						: Of(model, loop.Expression, depth + 1);
				}
				if (Code.LocalValues(model, expression, local) is not { } values)
					return Origin.Outside;
				// A local collection also holds what is stored into it.
				if (IsCollection(local.Type))
				{
					if (LocalStores(model, expression, local) is not { } stores)
						return Origin.Outside;
					values = values.Concat(stores).ToList();
				}
				return MergeAll(values.Select(v => Of(model, v, depth + 1)));
			case IParameterSymbol { RefKind: RefKind.Out } outParameter:
				return Code.LocalValues(model, expression, outParameter) is { } outValues ? MergeAll(outValues.Select(v => Of(model, v, depth + 1))) : Origin.Outside;
			case IParameterSymbol parameter:
				return Parameter(parameter, depth);
			case IFieldSymbol field:
				return Stored(field, depth);
			case IPropertySymbol property when IsSource(property):
				if (property.OriginalDefinition.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is PropertyDeclarationSyntax { AccessorList: { } accessors } &&
					accessors.Accessors.All(a => a.Body == null && a.ExpressionBody == null) && !property.IsVirtual && !property.IsOverride && !property.IsAbstract)
					return Stored(property, depth);
				return Getter(model, property, depth);
			default:
				return Origin.Outside;
		}
	}

	// A field or an auto-property: what a prefab or scene puts in it, if it
	// is serialized, and every value code stores in it.
	private Origin Stored(ISymbol member, int depth)
	{
		if (Key(member) is not { } key || !IsSource(member) || _unknown.Contains(key))
			return Origin.Outside;
		return Cached("S:" + key, () =>
		{
			var result = Origin.Fresh;
			if (member is IFieldSymbol field && IsSerialized(field))
			{
				// Unity fills it with references inside the same prefab or scene
				// (or to assets), in an object that has the field's script.
				if (!Code.IsComponent(field.ContainingType, out _))
					return Origin.Outside;
				result = Origin.In(Code.MetadataName(field.ContainingType));
			}
			if (_stores.TryGetValue(key, out var values))
			{
				foreach (var (valueModel, value) in values)
					result = result.Merge(Of(valueModel, value, depth + 1));
			}
			return result;
		});
	}

	private Origin Getter(SemanticModel model, IPropertySymbol property, int depth)
	{
		if (property.IsVirtual || property.IsOverride || property.IsAbstract || Key(property.OriginalDefinition) is not { } key)
			return Origin.Outside;
		return Cached("G:" + key, () =>
		{
			if (property.OriginalDefinition.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not PropertyDeclarationSyntax declaration)
				return Origin.Outside;
			var getterModel = ModelFor(model, declaration.SyntaxTree);
			if (declaration.ExpressionBody != null)
				return Of(getterModel, declaration.ExpressionBody.Expression, depth + 1);
			var getter = declaration.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
			if (getter?.ExpressionBody != null)
				return Of(getterModel, getter.ExpressionBody.Expression, depth + 1);
			var returns = getter?.Body?.DescendantNodes().OfType<ReturnStatementSyntax>().ToList();
			if (returns == null || returns.Count == 0 || returns.Any(r => r.Expression == null))
				return Origin.Outside;
			return MergeAll(returns.Select(r => Of(getterModel, r.Expression!, depth + 1)));
		});
	}

	// A parameter: the argument at every call. Methods Unity or a delegate
	// can call, and overridable ones, take anything.
	private Origin Parameter(IParameterSymbol parameter, int depth)
	{
		if (parameter.ContainingSymbol is not IMethodSymbol method || Key(method) is not { } key ||
			method.MethodKind is not (MethodKind.Ordinary or MethodKind.Constructor) || !IsSource(method) ||
			method.IsVirtual || method.IsOverride || method.IsAbstract || method.ContainingType.TypeKind == TypeKind.Interface ||
			method.ExplicitInterfaceImplementations.Length > 0 || ImplementsInterface(method) || _escaping.Contains(key) || parameter.IsParams || parameter.RefKind != RefKind.None)
			return Origin.Outside;
		if (!_calls.TryGetValue(key, out var calls))
		{
			// Never called from code: Unity may call a component's method by
			// name (a message, an animation event); anything else never runs.
			return Code.IsComponent(method.ContainingType, out _) ? Origin.Outside : Origin.Fresh;
		}
		return Cached("P:" + key + "#" + parameter.Ordinal, () =>
		{
			var result = Origin.Fresh;
			foreach (var (callModel, call) in calls)
			{
				var arguments = call switch
				{
					InvocationExpressionSyntax invocation => invocation.ArgumentList.Arguments,
					BaseObjectCreationExpressionSyntax creation => creation.ArgumentList?.Arguments ?? default,
					ConstructorInitializerSyntax initializer => initializer.ArgumentList.Arguments,
					_ => default,
				};
				var ordinal = parameter.Ordinal;
				// An extension method called on its receiver.
				if (method.IsExtensionMethod && call is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax receiverCall } &&
					callModel.GetSymbolInfo(call).Symbol is IMethodSymbol { ReducedFrom: not null })
				{
					if (ordinal == 0)
					{
						result = result.Merge(Of(callModel, receiverCall.Expression, depth + 1));
						continue;
					}
					ordinal--;
				}
				var named = arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == parameter.Name);
				var argument = named ?? (ordinal < arguments.Count && arguments[ordinal].NameColon == null ? arguments[ordinal] : null);
				if (argument == null)
				{
					// An optional parameter left out takes its constant default.
					if (!parameter.HasExplicitDefaultValue)
						return Origin.Outside;
					continue;
				}
				result = result.Merge(Of(callModel, argument.Expression, depth + 1));
			}
			return result;
		});
	}

	private static bool ImplementsInterface(IMethodSymbol method) =>
		method.ContainingType.AllInterfaces.SelectMany(i => i.GetMembers().OfType<IMethodSymbol>())
			.Any(m => SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(m), method));

	// What Unity serializes: an instance field that is public or
	// [SerializeField], not [NonSerialized], readonly or const.
	public static bool IsSerialized(IFieldSymbol field) =>
		!field.IsStatic && !field.IsConst && !field.IsReadOnly &&
		!field.GetAttributes().Any(a => a.AttributeClass?.Name is "NonSerialized" or "NonSerializedAttribute") &&
		(field.DeclaredAccessibility == Accessibility.Public ||
			field.GetAttributes().Any(a => a.AttributeClass?.Name is "SerializeField" or "SerializeFieldAttribute" or "SerializeReference" or "SerializeReferenceAttribute"));

	private SemanticModel ModelFor(SemanticModel near, SyntaxTree tree) =>
		near.SyntaxTree == tree ? near : _compilations.First(c => c.ContainsSyntaxTree(tree)).GetSemanticModel(tree);

	// A recursive value is not followed: it counts as Outside, and nothing
	// computed under that assumption is cached.
	private Origin Cached(string key, Func<Origin> compute)
	{
		if (_cache.TryGetValue(key, out var cached))
			return cached;
		if (!_active.Add(key))
		{
			_cycle = true;
			return Origin.Outside;
		}
		var outer = _cycle;
		_cycle = false;
		var result = compute();
		_active.Remove(key);
		if (!_cycle)
			_cache[key] = result;
		_cycle |= outer;
		return result;
	}

	private bool _cycle;
}
