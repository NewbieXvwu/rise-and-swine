using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace RenameMembers;

// What a SerializedObject or SerializedProperty in an Editor test or tool is
// known to point at, for RenameMembers' string guard: the types a
// `SerializedObject.FindProperty` or `SerializedProperty.FindPropertyRelative`
// path is resolved against at run time, or null when the code does not bound
// them. The cases are the ones namecheck check 23 follows
// (tools/namecheck/SerializedPropertyPaths.cs): `new SerializedObject(x)` of
// a typed x, `GetComponent<T>()`, `GetComponent(typeof(T))`,
// `GetComponent("T")`, `AddComponent`, a custom editor's `serializedObject`,
// a cast, a conditional and a local assigned once. Unlike the check, an
// `AddComponent(Type)` whose Type comes from `Type.GetType("...")` is
// followed, so a test that adds a component by name still bounds the object
// it serializes.
//
// The types returned include every type derived from a bounded type in the
// sources: a component or asset can be a subclass at run time, and a field
// serialized on the base is found through the subclass's SerializedObject
// too. Null means the target cannot be bounded; callers stay conservative
// then.
internal sealed class SerializedPropertyTargets
{
	// A value a path step produces: a class or struct value (one of several
	// possible runtime types), or an array or List to step into with
	// `Array.data[i]`.
	private abstract record Value;

	private sealed record TypesValue(IReadOnlyList<INamedTypeSymbol> Types) : Value;

	private sealed record ElementValue(ITypeSymbol Type) : Value;

	private readonly SemanticModel m_model;
	private readonly IReadOnlyList<INamedTypeSymbol> m_allTypes;

	// The expressions on the current chain, so a local that refers to itself
	// cannot recurse forever.
	private readonly HashSet<SyntaxNode> m_visiting = new();

	public SerializedPropertyTargets(SemanticModel model, IReadOnlyList<INamedTypeSymbol> allTypes)
	{
		m_model = model;
		m_allTypes = allTypes;
	}

	// The runtime types of the object a SerializedObject was made for, with
	// every type derived from them, or null.
	public IReadOnlyList<INamedTypeSymbol>? Objects(ExpressionSyntax expression) =>
		RootOf(expression) is { Count: > 0 } types ? Expand(types) : null;

	// The runtime types a property path from this SerializedProperty starts
	// at, or null. TypesValue holds the family already (FromType expands it),
	// so it must not be expanded again: a family contains System.Object, and
	// expanding that would add every type.
	public IReadOnlyList<INamedTypeSymbol>? Properties(ExpressionSyntax expression) =>
		PropertyOf(expression) switch
		{
			TypesValue types => types.Types,
			ElementValue element => Expand(new[] { element.Type }),
			_ => null,
		};

	// The object a SerializedObject expression serializes: `new
	// SerializedObject(x)` (or a local assigned once from one), a conditional,
	// or an Editor's `serializedObject` from its [CustomEditor(typeof(T))].
	private IReadOnlyList<INamedTypeSymbol>? RootOf(ExpressionSyntax expression)
	{
		expression = Strip(expression);
		if (!m_visiting.Add(expression))
			return null;
		try
		{
			switch (expression)
			{
				case BaseObjectCreationExpressionSyntax creation when IsSerializedObject(creation):
					return creation.ArgumentList is { Arguments.Count: > 0 } arguments ? ObjectOf(arguments.Arguments[0].Expression) : null;
				case IdentifierNameSyntax or MemberAccessExpressionSyntax:
					var symbol = m_model.GetSymbolInfo(expression).Symbol;
					if (symbol is ILocalSymbol local && AssignedOnce(local) is { } assigned)
						return RootOf(assigned);
					if (symbol is IPropertySymbol { Name: "serializedObject" } property && DerivesFrom(property.ContainingType, "UnityEditor.Editor"))
						return EditedType(expression);
					break;
				case ConditionalExpressionSyntax conditional:
					return Same(RootOf(conditional.WhenTrue), RootOf(conditional.WhenFalse));
			}
			return null;
		}
		finally
		{
			m_visiting.Remove(expression);
		}
	}

	// The possible run-time types of an object expression: a cast or a type
	// its static type names, `this`, a local assigned once, a component added
	// or got by type, a conditional, or the static type.
	private IReadOnlyList<INamedTypeSymbol>? ObjectOf(ExpressionSyntax expression)
	{
		expression = Strip(expression);
		if (!m_visiting.Add(expression))
			return null;
		try
		{
			switch (expression)
			{
				case CastExpressionSyntax cast when m_model.GetTypeInfo(cast.Type).Type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } target:
					return new[] { target };
				case ThisExpressionSyntax:
					return m_model.GetTypeInfo(expression).Type is INamedTypeSymbol self ? new[] { self } : null;
				case IdentifierNameSyntax or MemberAccessExpressionSyntax:
					var symbol = m_model.GetSymbolInfo(expression).Symbol;
					if (symbol is ILocalSymbol local && AssignedOnce(local) is { } assigned)
						return ObjectOf(assigned);
					break;
				case InvocationExpressionSyntax call when ComponentArgument(call) is { Count: > 0 } component:
					return component;
				case ConditionalExpressionSyntax conditional:
					return Same(ObjectOf(conditional.WhenTrue), ObjectOf(conditional.WhenFalse));
			}
			// A type parameter, an interface, object or dynamic could be
			// anything; a class or struct narrows it.
			return m_model.GetTypeInfo(expression).Type switch
			{
				INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct, SpecialType: not SpecialType.System_Object } type => new[] { type },
				_ => null,
			};
		}
		finally
		{
			m_visiting.Remove(expression);
		}
	}

	// The possible run-time types of a SerializedProperty expression: what a
	// FindProperty or FindPropertyRelative call resolves to from its receiver,
	// an element of an array or List property, a copy, a local assigned once,
	// or a conditional.
	private Value? PropertyOf(ExpressionSyntax expression)
	{
		expression = Strip(expression);
		if (!m_visiting.Add(expression))
			return null;
		try
		{
			switch (expression)
			{
				case IdentifierNameSyntax or MemberAccessExpressionSyntax:
					var symbol = m_model.GetSymbolInfo(expression).Symbol;
					if (symbol is ILocalSymbol local && AssignedOnce(local) is { } assigned)
						return PropertyOf(assigned);
					break;
				case InvocationExpressionSyntax call when Receiver(call) is { } receiver && m_model.GetOperation(call) is IInvocationOperation invocation:
					var method = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
					var owner = method.ContainingType.ToDisplayString();
					if (owner == "UnityEditor.SerializedObject" && method.Name == "FindProperty" && call.ArgumentList.Arguments.Count == 1)
						return StepPath(Path(call.ArgumentList.Arguments[0].Expression), TypesOf(RootOf(receiver)));
					if (owner == "UnityEditor.SerializedProperty" && method.Name == "FindPropertyRelative" && call.ArgumentList.Arguments.Count == 1)
						return StepPath(Path(call.ArgumentList.Arguments[0].Expression), PropertyOf(receiver));
					if (owner == "UnityEditor.SerializedProperty" && method.Name == "GetArrayElementAtIndex" && call.ArgumentList.Arguments.Count == 1)
						return Element(PropertyOf(receiver));
					if (owner == "UnityEditor.SerializedProperty" && method.Name == "Copy" && call.ArgumentList.Arguments.Count == 0)
						return PropertyOf(receiver);
					break;
				case ConditionalExpressionSyntax conditional:
					var whenTrue = PropertyOf(conditional.WhenTrue);
					return whenTrue != null && whenTrue.Equals(PropertyOf(conditional.WhenFalse)) ? whenTrue : null;
			}
			return null;
		}
		finally
		{
			m_visiting.Remove(expression);
		}
	}

	// The path of a FindProperty or FindPropertyRelative call when it is a
	// constant, else null.
	private string? Path(ExpressionSyntax argument)
	{
		var value = m_model.GetConstantValue(argument);
		return value.HasValue && value.Value is string path ? path : null;
	}

	private static TypesValue? TypesOf(IReadOnlyList<INamedTypeSymbol>? types) => types == null ? null : new TypesValue(types);

	// What a path leads to from a value, or null when a step does not resolve.
	private Value? StepPath(string? path, Value? value)
	{
		if (path == null || value == null)
			return null;
		var segments = path.Split('.');
		for (var i = 0; i < segments.Length; i++)
		{
			if (segments[i] == "Array" && i + 1 < segments.Length)
			{
				if (segments[i + 1] == "size")
					return null;
				if (!ArrayData(segments[i + 1]))
					return null;
				value = Element(value);
				i++;
			}
			else
			{
				value = Field(value, segments[i]);
			}
			if (value == null)
				return null;
		}
		return value;
	}

	private static bool ArrayData(string segment) =>
		segment.StartsWith("data[", StringComparison.Ordinal) && segment.EndsWith(']')
		&& segment.Length > 6 && segment[5..^1].All(char.IsDigit);

	private Value? Element(Value? value) => value switch
	{
		ElementValue element => FromType(element.Type),
		_ => null,
	};

	private Value? Field(Value? value, string name)
	{
		if (value is not TypesValue types)
			return null;
		ITypeSymbol? found = null;
		foreach (var type in types.Types)
		{
			var field = BaseChain(type).SelectMany(t => t.GetMembers(name).OfType<IFieldSymbol>()).FirstOrDefault();
			if (field == null || (found != null && !SymbolEqualityComparer.Default.Equals(found, field.Type)))
				return null;
			found = field.Type;
		}
		return found == null ? null : FromType(found);
	}

	// The value a field type holds: an array or List to step into, a class
	// or struct with fields, or nothing more to name.
	private Value? FromType(ITypeSymbol type) => type switch
	{
		IArrayTypeSymbol array => new ElementValue(array.ElementType),
		INamedTypeSymbol { IsGenericType: true } list when list.ConstructedFrom.ToDisplayString() == "System.Collections.Generic.List<T>"
			=> new ElementValue(list.TypeArguments[0]),
		INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } named => new TypesValue(Expand(new[] { named })),
		_ => null,
	};

	// The possible component types an AddComponent or GetComponent call adds
	// or gets: its type argument, a typeof or Type.GetType argument, or a
	// component's name.
	private IReadOnlyList<INamedTypeSymbol>? ComponentArgument(InvocationExpressionSyntax call)
	{
		if (m_model.GetOperation(call) is not IInvocationOperation invocation)
			return null;
		var method = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
		if (method.Name is not ("GetComponent" or "GetComponentInChildren" or "GetComponentInParent" or "AddComponent")
			|| (!DerivesFrom(method.ContainingType, "UnityEngine.Component") && !DerivesFrom(method.ContainingType, "UnityEngine.GameObject")))
			return null;
		if (method.TypeArguments.Length == 1 && method.TypeArguments[0] is INamedTypeSymbol generic)
			return new[] { generic };
		foreach (var argument in invocation.Arguments)
		{
			if (argument.ArgumentKind == ArgumentKind.DefaultValue)
				continue;
			if (argument.Parameter?.Type.ToDisplayString() == "System.Type")
				return TypeValue(argument.Value);
			if (argument.Parameter?.Type.SpecialType == SpecialType.System_String)
			{
				if (argument.Value.ConstantValue is not { HasValue: true, Value: string name })
					return null;
				return FindType(name) is { } named ? new[] { named } : null;
			}
		}
		return null;
	}

	// The possible types a value of type System.Type names: typeof, a
	// Type.GetType call with a constant name, x.GetType(), a local assigned
	// once, or a conditional.
	private IReadOnlyList<INamedTypeSymbol>? TypeValue(IOperation? value)
	{
		while (value is IConversionOperation conversion)
			value = conversion.Operand;
		switch (value)
		{
			case ITypeOfOperation { TypeOperand: INamedTypeSymbol type }:
				return new[] { type };
			case IInvocationOperation { TargetMethod: var method } invocation:
				if (method.Name == "GetType" && method.Parameters.Length == 0 && method.ContainingType.SpecialType == SpecialType.System_Object
					&& invocation.Instance is { } instance && instance.Syntax is ExpressionSyntax source)
					return ObjectOf(source);
				if (method.Name == "GetType" && method.IsStatic && method.ContainingType.ToDisplayString() == "System.Type"
					&& invocation.Arguments.FirstOrDefault()?.Value.ConstantValue is { HasValue: true, Value: string name })
					return FindType(name) is { } found ? new[] { found } : null;
				break;
			case ILocalReferenceOperation { Local: var local } when AssignedOnce(local) is { } assigned:
				return TypeValue(m_model.GetOperation(assigned));
			case IConditionalOperation conditional:
				return Same(TypeValue(conditional.WhenTrue), TypeValue(conditional.WhenFalse));
		}
		return null;
	}

	// The first-party type a name gives, by its full metadata name (which
	// Type.GetType takes), or a unique simple name; the assembly part, when
	// given, must be the type's. Null when the name is unknown or ambiguous.
	private INamedTypeSymbol? FindType(string name)
	{
		var parts = name.Split(',', 2);
		var typeName = parts[0].Trim();
		var assembly = parts.Length > 1 ? parts[1].Split(',')[0].Trim() : null;
		if (typeName.Length == 0)
			return null;
		var metadata = m_model.Compilation.GetTypeByMetadataName(typeName)
			?? m_model.Compilation.GetTypeByMetadataName(typeName.Replace('+', '.'));
		if (metadata != null)
			return assembly == null || string.Equals(metadata.ContainingAssembly?.Name, assembly, StringComparison.Ordinal) ? metadata : null;
		var matches = m_allTypes.Where(t => t.Name == typeName || t.ToDisplayString() == typeName
			|| NameGuards.ModelName(t) == typeName || t.ToDisplayString() == typeName.Replace('+', '.')).ToList();
		if (matches.Count != 1 || (assembly != null && !string.Equals(matches[0].ContainingAssembly?.Name, assembly, StringComparison.Ordinal)))
			return null;
		return matches[0];
	}

	// The types a type and its base types are, and every type in the sources
	// derived from it: the possible runtime types of a value declared as it.
	// An interface's are its implementers (AllInterfaces includes the ones
	// inherited through a base class, so a derived class is one too).
	private IReadOnlyList<INamedTypeSymbol> Expand(IEnumerable<ITypeSymbol> types)
	{
		var found = new List<INamedTypeSymbol>();
		var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
		void Add(INamedTypeSymbol type)
		{
			if (seen.Add(type))
				found.Add(type);
		}
		foreach (var seed in types.OfType<INamedTypeSymbol>().Select(t => t.OriginalDefinition))
		{
			foreach (var self in BaseChain(seed))
				Add(self);
			foreach (var other in m_allTypes)
			{
				if (seed.TypeKind == TypeKind.Interface)
				{
					if (other.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, seed)))
					{
						foreach (var self in BaseChain(other))
							Add(self);
					}
					continue;
				}
				if (BaseChain(other).Skip(1).Any(b => SymbolEqualityComparer.Default.Equals(b, seed)))
					Add(other);
			}
		}
		return found;
	}

	// The two results when they agree, else null.
	private static IReadOnlyList<INamedTypeSymbol>? Same(IReadOnlyList<INamedTypeSymbol>? a, IReadOnlyList<INamedTypeSymbol>? b) =>
		a != null && b != null && a.SequenceEqual(b, SymbolEqualityComparer.Default) ? a : null;

	// A type and its base types.
	private static IEnumerable<INamedTypeSymbol> BaseChain(INamedTypeSymbol? type)
	{
		for (var current = type; current != null; current = current.BaseType)
			yield return current.OriginalDefinition;
	}

	private static bool DerivesFrom(INamedTypeSymbol? type, string name) =>
		BaseChain(type).Any(t => t.ToDisplayString() == name);

	private bool IsSerializedObject(BaseObjectCreationExpressionSyntax creation) =>
		m_model.GetTypeInfo(creation).Type?.ToDisplayString() == "UnityEditor.SerializedObject";

	// The target of a custom editor's `serializedObject`: the type its
	// [CustomEditor(typeof(T))] names.
	private IReadOnlyList<INamedTypeSymbol>? EditedType(SyntaxNode node)
	{
		if (node.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault() is not { } declaration
			|| m_model.GetDeclaredSymbol(declaration) is not { } editor)
			return null;
		var targets = editor.GetAttributes()
			.Where(a => a.AttributeClass?.ToDisplayString() == "UnityEditor.CustomEditor")
			.Select(a => a.ConstructorArguments.FirstOrDefault().Value as ITypeSymbol)
			.OfType<INamedTypeSymbol>().ToList();
		return targets.Count == 1 ? new[] { targets[0] } : null;
	}

	// The value a local is assigned once at its declaration, or null when it
	// is written elsewhere (or another tree).
	private ExpressionSyntax? AssignedOnce(ILocalSymbol local)
	{
		if (local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not VariableDeclaratorSyntax { Initializer.Value: { } value } declarator
			|| declarator.SyntaxTree != m_model.SyntaxTree)
			return null;
		var scope = declarator.Ancestors().FirstOrDefault(a => a is BlockSyntax or ArrowExpressionClauseSyntax or SwitchSectionSyntax)
			?? declarator.SyntaxTree.GetRoot();
		foreach (var name in scope.DescendantNodes().OfType<IdentifierNameSyntax>().Where(n => n.Identifier.ValueText == local.Name))
		{
			if (Written(name) && SymbolEqualityComparer.Default.Equals(m_model.GetSymbolInfo(name).Symbol, local))
				return null;
		}
		return value;
	}

	// Whether an identifier is the target of a write: the whole left side of
	// an assignment (also a deconstruction's tuple element), a ref/out/in
	// argument, or an increment or decrement. `c.Field = 1` reads c and
	// writes the field, so it is not a write to c; the property of an object
	// a local holds is assigned all the time (objects[0].value = 1).
	private static bool Written(IdentifierNameSyntax name)
	{
		if (name.Parent is AssignmentExpressionSyntax direct
			&& (direct.Left == name || direct.Left is ParenthesizedExpressionSyntax { Expression: var inner } && inner == name))
			return true;
		if (name.Ancestors().OfType<AssignmentExpressionSyntax>().FirstOrDefault(a => a.Span.Contains(name.Span)) is { Left: TupleExpressionSyntax tuple }
			&& tuple.DescendantNodesAndSelf().OfType<ArgumentSyntax>().Any(a => a.Expression.Span.Contains(name.Span)))
			return true;
		return name.Parent switch
		{
			ArgumentSyntax argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None),
			PrefixUnaryExpressionSyntax prefix => prefix.IsKind(SyntaxKind.PreIncrementExpression) || prefix.IsKind(SyntaxKind.PreDecrementExpression),
			PostfixUnaryExpressionSyntax postfix => postfix.IsKind(SyntaxKind.PostIncrementExpression) || postfix.IsKind(SyntaxKind.PostDecrementExpression),
			_ => false,
		};
	}

	private static ExpressionSyntax Strip(ExpressionSyntax expression)
	{
		while (true)
		{
			switch (expression)
			{
				case ParenthesizedExpressionSyntax parenthesized:
					expression = parenthesized.Expression;
					continue;
				case CheckedExpressionSyntax checkedExpression:
					expression = checkedExpression.Expression;
					continue;
				default:
					return expression;
			}
		}
	}

	// The receiver of a method call, also through `?.`.
	private static ExpressionSyntax? Receiver(InvocationExpressionSyntax call) => call.Expression switch
	{
		MemberAccessExpressionSyntax access => access.Expression,
		MemberBindingExpressionSyntax binding when binding.Parent is ConditionalAccessExpressionSyntax conditional => conditional.Expression,
		_ => null,
	};
}
