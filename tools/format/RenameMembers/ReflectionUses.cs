using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace RenameMembers;

// Every way the code of all assemblies may find a member by a string, worked
// out once with the compilers' semantic models:
//
// - Constants: every compile-time constant string (a literal, a constant
//   concatenation such as "O" + "ld", a constant interpolated string, nameof),
//   which may name a member through a helper that passes it on.
// - Lookups: the constant names given to a call that finds members by name
//   (reflection, Unity messages, Invoke and string coroutines, serialized
//   property paths, expression trees) or to an attribute.
// - Sites: those calls whose name is not a constant, with the types they can
//   search: typeof(X) searches X and its base types, x.GetType() also every
//   type derived from x's static type, a Unity message every MonoBehaviour.
//   A call that lists members (GetFields, GetMethods ...) is such a site too:
//   whoever reads the list sees the names. A site whose types are unknown,
//   or that reaches a type of the game, must be listed in
//   reflection-sites.txt with where its names come from; otherwise it refuses
//   renames there (or everywhere when unknown). A value of type object (or
//   an interface, or a type parameter) whose GetType() is searched is
//   followed one call back: when it is a parameter of a method that is not
//   public, not virtual and never used as a delegate, the types are those of
//   the arguments its callers pass (an interface reaches every type that
//   implements it, a type parameter its constraints), up to three calls deep.
//   Each site also records which kinds of member it can return (Kinds) and
//   which visibilities and static or instance members (Flags, the
//   BindingFlags it searches with; null when they are not a constant), so
//   that a field that becomes private, or a type that gains a property, can
//   be refused where a call filtered by visibility would see the difference
//   (NameGuards.CheckAccessor), even at a listed site. Besides calls, the
//   TypeInfo properties that list declared members (DeclaredFields ...) are
//   such sites, and so are System.ComponentModel.TypeDescriptor's
//   GetProperties and GetEvents, which list public members.
public sealed class ReflectionUses
{
	// The kinds of member a call can return.
	[Flags]
	public enum MemberKinds
	{
		Field = 1,
		Property = 2,
		Method = 4,
		Event = 8,
		NestedType = 16,
		All = Field | Property | Method | Event | NestedType,
	}

	// System.Reflection.BindingFlags.
	public const int InstanceFlag = 4;
	public const int StaticFlag = 8;
	public const int PublicFlag = 16;
	public const int NonPublicFlag = 32;
	private const int EveryMember = InstanceFlag | StaticFlag | PublicFlag | NonPublicFlag;
	private const int PublicMembers = InstanceFlag | StaticFlag | PublicFlag;

	// A call by a name that is not a constant, or one that lists members.
	// Member and Call name it as reflection-sites.txt does
	// (NameCheck.ReflectionSites.Key).
	// Assembly is the one whose code makes the call.
	public sealed record Site(string Where, string Member, string Call, IReadOnlyList<INamedTypeSymbol>? Reach, MemberKinds Kinds, bool Lists, int? Flags,
		IAssemblySymbol? Assembly = null)
	{
		public bool MethodsOnly => Kinds == MemberKinds.Method;

		// Whether it can return a member of this visibility (public or not)
		// and staticness.
		public bool Sees(bool isPublic, bool isStatic) => Flags is not { } flags
			|| ((flags & (isPublic ? PublicFlag : NonPublicFlag)) != 0 && (flags & (isStatic ? StaticFlag : InstanceFlag)) != 0);

		// Whether what it returns depends on visibility: it searches public or
		// non-public members but not both, or its flags are not a constant.
		public bool ByVisibility(bool isStatic) => Sees(true, isStatic) != Sees(false, isStatic) || (Flags == null);
	}

	// A constant SerializedObject.FindProperty or
	// SerializedProperty.FindPropertyRelative path, and the types it is
	// resolved against (null when the code does not bound them).
	public sealed record SerializedPath(string Name, IReadOnlyList<INamedTypeSymbol>? Types, string Where);

	public Dictionary<string, string> Constants { get; } = new(StringComparer.Ordinal);
	public Dictionary<string, string> Lookups { get; } = new(StringComparer.Ordinal);
	// The constant names given to a call that finds members by name, without
	// the attribute arguments Lookups also holds.
	public Dictionary<string, string> CallLookups { get; } = new(StringComparer.Ordinal);
	// Constant names given to a reflection call whose BindingFlags may hold
	// IgnoreCase (a constant with it, or flags that are not a constant).
	public Dictionary<string, string> CaseInsensitiveLookups { get; } = new(StringComparer.OrdinalIgnoreCase);
	public List<Site> Sites { get; } = new();

	// A constant path given to SerializedObject.FindProperty or
	// SerializedProperty.FindPropertyRelative, and the types the path is
	// resolved against (null when the code does not bound them). The guard
	// refuses a rename only when the path's types are the member's type or a
	// type derived from it; an unbound path still refuses every rename.
	public List<SerializedPath> SerializedPaths { get; } = new();

	// The FindProperty and FindPropertyRelative argument expressions whose
	// constant strings SerializedPaths holds: they are not plain strings
	// (Constants) any more.
	private readonly HashSet<SyntaxNode> m_serializedArguments = new();

	private bool IsSerializedArgument(SyntaxNode node) =>
		m_serializedArguments.Count > 0 && node.AncestorsAndSelf().Any(m_serializedArguments.Contains);

	// The containing types and names of the calls that find members by name.
	private static readonly Dictionary<string, string[]> ByName = new(StringComparer.Ordinal)
	{
		["System.Type"] = new[] { "GetField", "GetProperty", "GetMethod", "GetMember", "GetEvent", "GetNestedType", "InvokeMember",
			"GetFields", "GetProperties", "GetMethods", "GetMembers", "GetEvents", "GetNestedTypes" },
		["System.Reflection.TypeInfo"] = new[] { "GetField", "GetProperty", "GetMethod", "GetMember", "GetEvent", "GetNestedType", "GetDeclaredField",
			"GetDeclaredProperty", "GetDeclaredMethod", "GetDeclaredMethods", "GetDeclaredEvent", "GetDeclaredNestedType",
			"GetFields", "GetProperties", "GetMethods", "GetMembers", "GetEvents", "GetNestedTypes" },
		["System.Reflection.IReflect"] = new[] { "GetField", "GetProperty", "GetMethod", "GetMember", "InvokeMember",
			"GetFields", "GetProperties", "GetMethods", "GetMembers" },
		["System.Reflection.RuntimeReflectionExtensions"] = new[] { "GetRuntimeField", "GetRuntimeProperty", "GetRuntimeMethod", "GetRuntimeEvent",
			"GetRuntimeFields", "GetRuntimeProperties", "GetRuntimeMethods", "GetRuntimeEvents" },
		["System.Delegate"] = new[] { "CreateDelegate" },
		["System.Linq.Expressions.Expression"] = new[] { "Property", "Field", "PropertyOrField", "Call" },
		["UnityEngine.Component"] = new[] { "SendMessage", "SendMessageUpwards", "BroadcastMessage" },
		["UnityEngine.GameObject"] = new[] { "SendMessage", "SendMessageUpwards", "BroadcastMessage" },
		["UnityEngine.MonoBehaviour"] = new[] { "Invoke", "InvokeRepeating", "CancelInvoke", "IsInvoking", "StartCoroutine", "StopCoroutine" },
		["UnityEditor.SerializedObject"] = new[] { "FindProperty" },
		["UnityEditor.SerializedProperty"] = new[] { "FindPropertyRelative" },
		// Public properties and events, through type descriptors.
		["System.ComponentModel.TypeDescriptor"] = new[] { "GetProperties", "GetEvents" },
	};

	// TypeInfo's properties that list the members a type declares, of every
	// visibility, static and instance (NameCheck.ReflectionSites.ListProperties).
	private static readonly Dictionary<string, MemberKinds> DeclaredLists = new(StringComparer.Ordinal)
	{
		["DeclaredFields"] = MemberKinds.Field, ["DeclaredProperties"] = MemberKinds.Property, ["DeclaredMethods"] = MemberKinds.Method,
		["DeclaredMembers"] = MemberKinds.All, ["DeclaredEvents"] = MemberKinds.Event, ["DeclaredNestedTypes"] = MemberKinds.NestedType,
	};

	private static readonly HashSet<string> Names = ByName.Values.SelectMany(n => n).ToHashSet(StringComparer.Ordinal);

	private const int IgnoreCase = 1; // BindingFlags.IgnoreCase

	private const string FormerlySerializedAs = "UnityEngine.Serialization.FormerlySerializedAsAttribute";

	private IReadOnlyDictionary<string, CSharpCompilation> m_compilations = new Dictionary<string, CSharpCompilation>();
	private IReadOnlyList<INamedTypeSymbol> m_allTypes = Array.Empty<INamedTypeSymbol>();
	private IAssemblySymbol? m_assembly;
	private readonly Dictionary<IMethodSymbol, List<IOperation>?> m_callers = new(SymbolEqualityComparer.Default);

	public static ReflectionUses Find(IReadOnlyDictionary<string, CSharpCompilation> compilations, IReadOnlyList<INamedTypeSymbol> allTypes, string root)
	{
		var uses = new ReflectionUses { m_compilations = compilations, m_allTypes = allTypes };
		var behaviours = allTypes.Where(t => DerivesFrom(t, "UnityEngine.MonoBehaviour")).ToList();
		foreach (var compilation in compilations.Values)
		{
			uses.m_assembly = compilation.Assembly;
			foreach (var tree in compilation.SyntaxTrees)
			{
				var model = compilation.GetSemanticModel(tree);
				string Where(SyntaxNode node) => $"{NameGuards.Relative(root, tree.FilePath)}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
				foreach (var node in tree.GetRoot().DescendantNodes())
				{
					switch (node)
					{
						// [FormerlySerializedAs("x")] names an old key of the field it is
						// on, for Unity's serializer; it finds no member.
						case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression)
							&& !IsFormerlySerializedAs(literal, model):
							// A constant path of a SerializedObject or SerializedProperty
							// call is not a plain string; its own rule follows (Call,
							// SerializedPaths).
							if (!uses.IsSerializedArgument(literal))
								uses.Constants.TryAdd(literal.Token.ValueText, Where(literal));
							break;
						case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression) && binary.Parent is not BinaryExpressionSyntax:
						case InterpolatedStringExpressionSyntax:
						case InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } }:
							if (!uses.IsSerializedArgument(node) && model.GetConstantValue(node) is { HasValue: true, Value: string value })
								uses.Constants.TryAdd(value, Where(node));
							break;
						case AttributeArgumentSyntax argument:
							if (model.GetConstantValue(argument.Expression) is { HasValue: true, Value: string named })
								uses.Lookups.TryAdd(named, Where(argument));
							break;
					}
					if (node is InvocationExpressionSyntax call && Names.Contains(CalledName(call)))
						uses.Call(call, model, Where(call), allTypes, behaviours);
					else if (node is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax && DeclaredLists.ContainsKey(ListedName(node)))
						uses.Declared((ExpressionSyntax)node, model, Where(node));
				}
			}
		}
		return uses;
	}

	private static string ListedName(SyntaxNode node) => node switch
	{
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
		_ => "",
	};

	// typeInfo.DeclaredFields and the others: every member the type declares.
	private void Declared(ExpressionSyntax access, SemanticModel model, string where)
	{
		if (model.GetOperation(access) is not IPropertyReferenceOperation { Property: var property } reference
			|| property.ContainingType.OriginalDefinition.ToDisplayString() != "System.Reflection.TypeInfo")
			return;
		var reach = Searched(reference.Instance, 0);
		if (reach != null && !reach.Any(t => t.Locations.Any(l => l.IsInSource)))
			return;
		var (member, text) = NameCheck.ReflectionSites.Key(access);
		Sites.Add(new Site(where, member, text, reach, DeclaredLists[property.Name], true, EveryMember, m_assembly));
	}

	private static bool IsFormerlySerializedAs(LiteralExpressionSyntax literal, SemanticModel model) =>
		literal.Parent is AttributeArgumentSyntax { Parent.Parent: AttributeSyntax attribute }
		&& model.GetSymbolInfo(attribute).Symbol?.ContainingType.ToDisplayString() == FormerlySerializedAs;

	private void Call(InvocationExpressionSyntax call, SemanticModel model, string where, IReadOnlyList<INamedTypeSymbol> allTypes,
		List<INamedTypeSymbol> behaviours)
	{
		if (model.GetOperation(call) is not IInvocationOperation invocation)
			return;
		var method = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
		var owner = method.ContainingType.OriginalDefinition.ToDisplayString();
		if (!ByName.TryGetValue(owner, out var names) || !names.Contains(method.Name))
			return;
		var named = invocation.Arguments.Where(a => a.Parameter?.Type.SpecialType == SpecialType.System_String).ToList();
		// A serialized property path is not a plain string: what it names is
		// bounded by the object or property it starts from (SerializedPaths).
		var serializedCall = (owner == "UnityEditor.SerializedObject" && method.Name == "FindProperty")
			|| (owner == "UnityEditor.SerializedProperty" && method.Name == "FindPropertyRelative");
		IReadOnlyList<INamedTypeSymbol>? serialized = null;
		if (serializedCall && Receiver(call) is { } root)
		{
			var targets = new SerializedPropertyTargets(model, allTypes);
			serialized = owner == "UnityEditor.SerializedObject" ? targets.Objects(root) : targets.Properties(root);
		}
		var lists = method.ReturnType is IArrayTypeSymbol || method.ReturnType.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T
			|| owner == "System.ComponentModel.TypeDescriptor";
		if (named.Count == 0 && !lists)
			return;
		var dynamic = lists;
		var flags = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Type.ToDisplayString() == "System.Reflection.BindingFlags");
		var ignoreCase = flags != null && flags.ArgumentKind != ArgumentKind.DefaultValue
			&& (flags.Value.ConstantValue is not { HasValue: true, Value: int value } || (value & IgnoreCase) != 0);
		// What it searches: the flags given, or what an overload without them
		// searches (Type's: public instance and static members; the runtime
		// extensions' lists and TypeInfo's declared members: every member).
		int? searched = flags != null ? (flags.Value.ConstantValue is { HasValue: true, Value: int given } ? given : null)
			: owner is "System.Type" or "System.Reflection.TypeInfo" && !method.Name.StartsWith("GetDeclared", StringComparison.Ordinal) ? PublicMembers
			: owner == "System.Reflection.RuntimeReflectionExtensions" && !lists ? PublicMembers
			// A type descriptor's properties and events are the public
			// instance ones.
			: owner == "System.ComponentModel.TypeDescriptor" ? InstanceFlag | PublicFlag
			: EveryMember;
		foreach (var argument in named)
		{
			if (serializedCall)
			{
				if (argument.Value.ConstantValue is { HasValue: true, Value: string path })
				{
					SerializedPaths.Add(new SerializedPath(path, serialized, where));
					m_serializedArguments.Add(argument.Syntax);
				}
				else if (argument.ArgumentKind != ArgumentKind.DefaultValue)
				{
					dynamic = true;
				}
				continue;
			}
			if (argument.Value.ConstantValue is { HasValue: true, Value: string name })
			{
				Lookups.TryAdd(name, where);
				CallLookups.TryAdd(name, where);
				if (ignoreCase)
					CaseInsensitiveLookups.TryAdd(name, where);
			}
			else if (argument.ArgumentKind != ArgumentKind.DefaultValue)
			{
				dynamic = true;
			}
		}
		if (!dynamic)
			return;
		IReadOnlyList<INamedTypeSymbol>? reach;
		var kinds = Kinds(method.Name);
		switch (owner)
		{
			case "System.Type" or "System.Reflection.TypeInfo" or "System.Reflection.IReflect":
				reach = Searched(invocation.Instance, 0);
				break;
			case "System.Reflection.RuntimeReflectionExtensions" or "System.Delegate":
				reach = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Type.ToDisplayString() == "System.Type") is { } type
					? Searched(type.Value, 0) : null;
				if (owner == "System.Delegate")
					(kinds, searched) = (MemberKinds.Method, EveryMember);
				break;
			case "System.ComponentModel.TypeDescriptor":
				// A Type, or the object whose run-time type it describes.
				var described = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == 0);
				reach = described == null ? null
					: described.Parameter!.Type.ToDisplayString() == "System.Type" ? Searched(described.Value, 0) : RuntimeTypes(described.Value, 0);
				break;
			case "UnityEngine.Component" or "UnityEngine.GameObject":
				reach = behaviours;
				(kinds, searched) = (MemberKinds.Method, EveryMember);
				break;
			case "UnityEngine.MonoBehaviour":
				var receiver = invocation.Instance?.Type as INamedTypeSymbol;
				reach = receiver == null ? null : Family(receiver, allTypes);
				(kinds, searched) = (MemberKinds.Method, EveryMember);
				break;
			default:
				// Expression trees, and Unity's serialized property paths, which
				// find a [SerializeField] private field as they found it public.
				reach = null;
				searched = EveryMember;
				break;
		}
		if (reach != null && !reach.Any(t => t.Locations.Any(l => l.IsInSource)))
			return;
		// Named as namecheck names it, so reflection-sites.txt has one form
		// that both read (NameCheck.ReflectionSites).
		var (member, text) = NameCheck.ReflectionSites.Key(call);
		Sites.Add(new Site(where, member, text, reach, kinds, lists, searched, m_assembly));
	}

	private static MemberKinds Kinds(string name) => name switch
	{
		_ when name.Contains("Field", StringComparison.Ordinal) || name is "FindProperty" or "FindPropertyRelative" => MemberKinds.Field,
		"PropertyOrField" => MemberKinds.Field | MemberKinds.Property,
		_ when name.Contains("Propert", StringComparison.Ordinal) => MemberKinds.Property,
		_ when name.Contains("Method", StringComparison.Ordinal) || name is "Call" or "CreateDelegate" => MemberKinds.Method,
		_ when name.Contains("Event", StringComparison.Ordinal) => MemberKinds.Event,
		_ when name.Contains("NestedType", StringComparison.Ordinal) => MemberKinds.NestedType,
		_ => MemberKinds.All,
	};

	// How many calls back a parameter is followed.
	private const int Depth = 3;

	// The types a Type value searches: typeof(X) is X and its base types;
	// x.GetType() is also every type derived from the static type of x
	// (RuntimeTypes); a parameter of type Type is what its callers pass;
	// anything else is unknown (null).
	private IReadOnlyList<INamedTypeSymbol>? Searched(IOperation? value, int depth)
	{
		while (value is IConversionOperation conversion)
			value = conversion.Operand;
		return value switch
		{
			ITypeOfOperation { TypeOperand: INamedTypeSymbol type } => Bases(type).ToList(),
			IInvocationOperation { TargetMethod.Name: "GetType", TargetMethod.Parameters.Length: 0, Instance: { } instance } => RuntimeTypes(instance, depth),
			// type.GetTypeInfo() is the same type.
			IInvocationOperation { TargetMethod.Name: "GetTypeInfo", TargetMethod.ContainingType: var owner, Arguments: [var type] }
				when owner.ToDisplayString() == "System.Reflection.IntrospectionExtensions" => Searched(type.Value, depth),
			IParameterReferenceOperation parameter when parameter.Type?.ToDisplayString() == "System.Type" => Flow(parameter.Parameter, depth, Searched),
			_ => null,
		};
	}

	// The types a value can be at run time, by its static type: a class and
	// every type derived from it, an interface's implementations, a type
	// parameter's constraints; an object parameter is what its callers pass.
	private IReadOnlyList<INamedTypeSymbol>? RuntimeTypes(IOperation value, int depth)
	{
		while (value is IConversionOperation { IsImplicit: true } conversion)
			value = conversion.Operand;
		var type = value.Type;
		if (type is ITypeParameterSymbol parameter)
		{
			var constraints = parameter.ConstraintTypes.OfType<INamedTypeSymbol>().ToList();
			if (constraints.Count > 0)
				return constraints.SelectMany(c => OfStaticType(c) ?? Enumerable.Empty<INamedTypeSymbol>()).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).ToList();
		}
		else if (type is INamedTypeSymbol named && named.SpecialType != SpecialType.System_Object)
		{
			return OfStaticType(named);
		}
		return value is IParameterReferenceOperation reference ? Flow(reference.Parameter, depth, RuntimeTypes) : null;
	}

	private List<INamedTypeSymbol>? OfStaticType(INamedTypeSymbol type)
	{
		if (type.SpecialType == SpecialType.System_Object)
			return null;
		if (type.TypeKind != TypeKind.Interface)
			return Family(type, m_allTypes);
		return m_allTypes.Where(t => t.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, type.OriginalDefinition)))
			.SelectMany(t => Family(t, m_allTypes)).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).ToList();
	}

	// What a parameter receives, by of: the union over every caller's
	// argument, or null when one is unknown or the method can be called from
	// where this cannot see (public, virtual, an interface's, a delegate).
	private IReadOnlyList<INamedTypeSymbol>? Flow(IParameterSymbol parameter, int depth, Func<IOperation, int, IReadOnlyList<INamedTypeSymbol>?> of)
	{
		if (depth >= Depth || parameter.IsParams || parameter.ContainingSymbol is not IMethodSymbol method)
			return null;
		// No caller in the sources: dead, or called by reflection (test support).
		var callers = Callers(method);
		if (callers is not { Count: > 0 })
			return null;
		var found = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
		foreach (var caller in callers)
		{
			var arguments = caller switch
			{
				IInvocationOperation invocation => invocation.Arguments,
				IObjectCreationOperation creation => creation.Arguments,
				_ => default,
			};
			var argument = arguments.IsDefault ? null : arguments.FirstOrDefault(a => a.Parameter?.Ordinal == parameter.Ordinal);
			if (argument == null)
				return null;
			if (argument.ArgumentKind == ArgumentKind.DefaultValue)
				continue;
			var types = of(argument.Value, depth + 1);
			if (types == null)
				return null;
			found.UnionWith(types);
		}
		return found.ToList();
	}

	// Every call of a method in any assembly, or null when it can be called
	// some other way: it is public (or in a public type's protected API),
	// virtual, abstract, an override, implements an interface, is a lambda or
	// local function, or is used other than by a call.
	private List<IOperation>? Callers(IMethodSymbol method)
	{
		method = method.OriginalDefinition;
		if (m_callers.TryGetValue(method, out var known))
			return known;
		m_callers[method] = null;
		if (method.MethodKind is not (MethodKind.Ordinary or MethodKind.Constructor) || method.IsVirtual || method.IsAbstract || method.IsOverride
			|| !method.Locations.Any(l => l.IsInSource) || Visible(method)
			|| method.ContainingType.AllInterfaces.SelectMany(i => i.GetMembers()).Any(m =>
				SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(m)?.OriginalDefinition, method)))
			return null;
		var callers = new List<IOperation>();
		foreach (var compilation in m_compilations.Values)
		{
			foreach (var tree in compilation.SyntaxTrees)
			{
				var model = compilation.GetSemanticModel(tree);
				if (method.MethodKind == MethodKind.Constructor)
				{
					// `new T(...)`, `new(...)`, `this(...)` and `base(...)`; a
					// target-typed `new(...)` need not name the type in the file.
					foreach (var node in tree.GetRoot().DescendantNodes().Where(n => n is BaseObjectCreationExpressionSyntax or ConstructorInitializerSyntax))
					{
						var operation = model.GetOperation(node);
						var target = operation switch
						{
							IObjectCreationOperation created => created.Constructor,
							IInvocationOperation chained => chained.TargetMethod,
							_ => null,
						};
						if (SymbolEqualityComparer.Default.Equals(target?.OriginalDefinition, method))
							callers.Add(operation!);
					}
					continue;
				}
				if (!tree.GetText().ToString().Contains(method.Name, StringComparison.Ordinal))
					continue;
				foreach (var node in tree.GetRoot().DescendantNodes(descendIntoTrivia: false).OfType<SimpleNameSyntax>().Where(n => n.Identifier.ValueText == method.Name))
				{
					if (!SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(node).Symbol?.OriginalDefinition, method))
						continue;
					SyntaxNode called = node.Parent is MemberAccessExpressionSyntax access && access.Name == node ? access
						: node.Parent is MemberBindingExpressionSyntax binding ? binding : node;
					if (called.Parent is InvocationExpressionSyntax invocation && invocation.Expression == called
						&& model.GetOperation(invocation) is IInvocationOperation operation)
						callers.Add(operation);
					else
						return null;
				}
			}
		}
		return m_callers[method] = callers;
	}

	// Whether code outside the repository could call it: public or protected
	// in types that are all public.
	private static bool Visible(ISymbol symbol)
	{
		for (var current = symbol; current != null && current is not INamespaceSymbol; current = current.ContainingSymbol)
		{
			if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal))
				return false;
		}
		return true;
	}

	private static List<INamedTypeSymbol> Family(INamedTypeSymbol type, IReadOnlyList<INamedTypeSymbol> allTypes) =>
		Bases(type).Concat(allTypes.Where(t => Bases(t).Skip(1).Any(b => SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, type.OriginalDefinition)))).ToList();

	private static IEnumerable<INamedTypeSymbol> Bases(INamedTypeSymbol type)
	{
		for (var current = type; current != null; current = current.BaseType)
			yield return current.OriginalDefinition;
	}

	private static bool DerivesFrom(INamedTypeSymbol type, string name) => Bases(type).Any(t => t.ToDisplayString() == name);

	private static string CalledName(InvocationExpressionSyntax call) => call.Expression switch
	{
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		SimpleNameSyntax name => name.Identifier.ValueText,
		MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
		_ => "",
	};

	// The receiver of a call, also through `?.`; null for an unqualified call.
	private static ExpressionSyntax? Receiver(InvocationExpressionSyntax call) => call.Expression switch
	{
		MemberAccessExpressionSyntax access => access.Expression,
		MemberBindingExpressionSyntax binding when binding.Parent is ConditionalAccessExpressionSyntax conditional => conditional.Expression,
		_ => null,
	};
}
