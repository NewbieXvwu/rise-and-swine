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

	// A call on a struct value read through a property works on a copy. Any
	// non-readonly method declared in first-party code counts: marking a
	// method that does not write `readonly` is cheaper than proving it here.
	// Engine and BCL methods have no source, so only the known engine
	// mutators count, except interface methods: on a struct-constrained type
	// parameter the call reaches whatever the struct implements (a
	// first-party `MoveNext` behind `IEnumerator<int>`), so it counts unless
	// the receiver's own implementation is readonly.
	public static bool MutatesCopy(IInvocationOperation invocation)
	{
		var method = invocation.TargetMethod;
		var contract = method.ContainingType.TypeKind == TypeKind.Interface;
		if (method.IsReadOnly || method.IsStatic
			|| (!contract && method.DeclaringSyntaxReferences.All(reference => reference.SyntaxTree.FilePath == "<StyleUnityApi>") && !KnownUnityMutator(method)))
		{
			return false;
		}
		for (var receiver = invocation.Instance; receiver?.Type?.IsValueType == true;)
		{
			switch (receiver)
			{
				case IPropertyReferenceOperation { Property.ReturnsByRef: false }:
					return !contract || invocation.Instance!.Type!.FindImplementationForInterfaceMember(method) is not IMethodSymbol { IsReadOnly: true };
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

	private static bool KnownUnityMutator(IMethodSymbol method) => (method.ContainingType.ToDisplayString(), method.Name) switch
	{
		("UnityEngine.Bounds", "Encapsulate" or "SetMinMax" or "Expand") => true,
		("UnityEngine.Vector2" or "UnityEngine.Vector3" or "UnityEngine.Vector4", "Normalize" or "Set") => true,
		("UnityEngine.Quaternion", "Normalize" or "Set" or "SetLookRotation" or "SetFromToRotation") => true,
		("UnityEngine.Rect", "Set") => true,
		_ => false,
	};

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
