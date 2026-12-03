using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace NameCheck;

internal sealed class StyleSemantics
{
	private readonly Compilation m_compilation;
	private readonly INamedTypeSymbol m_unityObject;
	private readonly INamedTypeSymbol m_monoBehaviour;
	private readonly INamedTypeSymbol m_scriptableObject;
	private readonly ILookup<ISymbol, INamedTypeSymbol> m_implementers;

	public StyleSemantics(Compilation compilation, HashSet<string> firstParty)
	{
		m_compilation = compilation;
		m_unityObject = compilation.GetTypeByMetadataName("UnityEngine.Object")!;
		m_monoBehaviour = compilation.GetTypeByMetadataName("UnityEngine.MonoBehaviour")!;
		m_scriptableObject = compilation.GetTypeByMetadataName("UnityEngine.ScriptableObject")!;
		m_implementers = compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type).OfType<INamedTypeSymbol>()
			.Where(type => type.TypeKind is TypeKind.Class or TypeKind.Struct
				&& type.DeclaringSyntaxReferences.Any(reference => firstParty.Contains(reference.SyntaxTree.FilePath)))
			.SelectMany(type => type.AllInterfaces.Select(contract => (contract.OriginalDefinition, Type: type)))
			.ToLookup(implementation => (ISymbol)implementation.OriginalDefinition, implementation => implementation.Type, SymbolEqualityComparer.Default);
	}

	public bool UnityType(ITypeSymbol type, bool field, out string? unresolved)
	{
		unresolved = null;
		foreach (var candidate in UnityCandidates(type, includeInterfaces: !field))
		{
			for (var current = candidate; current != null; current = current.BaseType)
			{
				if (current.TypeKind == TypeKind.Error)
				{
					unresolved ??= current.ToDisplayString();
				}
				if (field ? Same(current, m_monoBehaviour) || Same(current, m_scriptableObject) : Same(current, m_unityObject))
				{
					return true;
				}
			}
		}
		return false;
	}

	private IEnumerable<ITypeSymbol> UnityCandidates(ITypeSymbol type, bool includeInterfaces) => type switch
	{
		ITypeParameterSymbol parameter => parameter.ConstraintTypes.SelectMany(constraint => UnityCandidates(constraint, includeInterfaces)),
		INamedTypeSymbol { TypeKind: TypeKind.Interface } contract when includeInterfaces => Implementers(contract),
		_ => new[] { type },
	};

	private IEnumerable<INamedTypeSymbol> Implementers(INamedTypeSymbol contract) => m_implementers[contract.OriginalDefinition]
		.Where(type => type.AllInterfaces.Any(candidate => Same(candidate, contract)
			|| Same(candidate.OriginalDefinition, contract.OriginalDefinition)
				&& candidate.TypeArguments.Any(argument => argument.TypeKind == TypeKind.TypeParameter)));

	public bool MutatesCopy(IInvocationOperation invocation)
	{
		for (var receiver = invocation.Instance; receiver?.Type?.IsValueType == true;)
		{
			switch (receiver)
			{
				case IPropertyReferenceOperation { Property.ReturnsByRef: false }:
					return Mutates(invocation.TargetMethod, new HashSet<ISymbol>(SymbolEqualityComparer.Default));
				case IFieldReferenceOperation field:
					receiver = field.Instance;
					break;
				case IParenthesizedOperation parenthesized:
					receiver = parenthesized.Operand;
					break;
				default:
					return false;
			}
		}
		return false;
	}

	private bool Mutates(IMethodSymbol method, HashSet<ISymbol> active)
	{
		if (method.IsReadOnly || method.IsStatic || !active.Add(method.OriginalDefinition))
		{
			return false;
		}
		try
		{
			if (method.ContainingType.TypeKind == TypeKind.Interface)
			{
				return Implementers(method.ContainingType).Any(type => type.IsValueType
					&& type.FindImplementationForInterfaceMember(method) is IMethodSymbol implementation
					&& Mutates(implementation, active));
			}
			if (method.DeclaringSyntaxReferences.Length == 0 || method.DeclaringSyntaxReferences.Any(reference => reference.SyntaxTree.FilePath == "<StyleUnityApi>"))
			{
				return KnownUnityMutator(method);
			}
			return Body(method).Any(operation =>
				Writes(operation).Any(target => OwnState(target) || target is IPropertyReferenceOperation property && SetterWrites(property, active))
				|| operation is IInvocationOperation { Instance: { } instance } nested && OwnState(instance) && Mutates(nested.TargetMethod, active));
		}
		finally
		{
			active.Remove(method.OriginalDefinition);
		}
	}

	private static bool KnownUnityMutator(IMethodSymbol method) => (method.ContainingType.ToDisplayString(), method.Name) switch
	{
		("UnityEngine.Bounds", "Encapsulate" or "SetMinMax" or "Expand") => true,
		("UnityEngine.Vector2" or "UnityEngine.Vector3" or "UnityEngine.Vector4", "Normalize" or "Set") => true,
		("UnityEngine.Quaternion", "Normalize" or "Set" or "SetLookRotation" or "SetFromToRotation") => true,
		("UnityEngine.Rect", "Set") => true,
		_ => false,
	};

	private static bool OwnState(IOperation target) => target switch
	{
		IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance, Type.IsValueType: true } => true,
		IFieldReferenceOperation { Instance: { Type.IsValueType: true } instance } => OwnState(instance),
		IPropertyReferenceOperation { Property.ReturnsByRef: true, Instance: { Type.IsValueType: true } instance } => OwnState(instance),
		IParenthesizedOperation parenthesized => OwnState(parenthesized.Operand),
		_ => false,
	};

	private bool SetterWrites(IPropertyReferenceOperation property, HashSet<ISymbol> active) =>
		property.Instance is { } instance && OwnState(instance) && property.Property.SetMethod is { } setter
		&& (Mutates(setter, active) || property.Property.ContainingType.GetMembers().OfType<IFieldSymbol>()
			.Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property.Property)));

	public bool WrittenInStaticConstructor(IFieldSymbol field) => field.ContainingType.StaticConstructors.SelectMany(Body)
		.SelectMany(Writes).OfType<IFieldReferenceOperation>().Any(target => Same(target.Field, field));

	private IEnumerable<IOperation> Body(IMethodSymbol method) => method.DeclaringSyntaxReferences.SelectMany(reference =>
		m_compilation.GetSemanticModel(reference.SyntaxTree).GetOperation(reference.GetSyntax())?.DescendantsAndSelf() ?? []);

	private static IEnumerable<IOperation> Writes(IOperation operation) => operation switch
	{
		ISimpleAssignmentOperation { IsRef: true } assignment => Targets(assignment.Value),
		IAssignmentOperation assignment => Targets(assignment.Target),
		IIncrementOrDecrementOperation increment => Targets(increment.Target),
		IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out } argument => Targets(argument.Value),
		IVariableDeclaratorOperation { Symbol.RefKind: RefKind.Ref, Initializer.Value: { } value } => Targets(value),
		_ => [],
	};

	private static IEnumerable<IOperation> Targets(IOperation target) => target switch
	{
		ITupleOperation tuple => tuple.Elements.SelectMany(Targets),
		IParenthesizedOperation parenthesized => Targets(parenthesized.Operand),
		IConversionOperation conversion => Targets(conversion.Operand),
		_ => new[] { target },
	};

	private static bool Same(ISymbol left, ISymbol right) => SymbolEqualityComparer.Default.Equals(left, right);
}
