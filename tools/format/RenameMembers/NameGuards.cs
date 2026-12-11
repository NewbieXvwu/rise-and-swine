using System.Collections.Immutable;
using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace RenameMembers;

// The H3 refusals: a member whose name is data (AGENTS.md, "Names are data")
// is not renamed, unless the mapping asks for the attribute that keeps the
// old name readable ([FormerlySerializedAs] for Unity's YAML,
// [LevelDataName] for level data), and only members the batch may touch are
// renamed at all. What data names is learned from tools/namecheck, which
// reads the data: Lookups holds every member name its checks look up, by
// type and check. Program runs namecheck again on the renamed sources before
// anything is written, so a guard namecheck has and this class does not
// still refuses.
public sealed class NameGuards
{
	// Lookups as namecheck records them: the check, the type in namecheck's
	// naming (Ns.Outer+Inner, "" for any type) and the member name.
	public IReadOnlyList<(string Check, string Type, string Name)> Lookups { get; init; } = Array.Empty<(string, string, string)>();

	// Public and protected members are renamed only with this (--allow-public):
	// H3 batches rename private and internal members.
	public bool AllowPublic { get; init; }

	// "private" entries (fields made private without a property) are checked
	// only with this (--allow-access).
	public bool AllowAccess { get; init; }

	// The calls that find members by a name that is not a constant, and where
	// those names come from (tools/format/RenameMembers/reflection-sites.txt):
	// the member that makes the call (documentation ID), the call as
	// ReflectionUses.Site writes it, and the reason. A line covers one call.
	public IReadOnlyList<(string Member, string Call, string Reason)>? ReflectionSites { get; init; }

	// namecheck's check names (tools/namecheck/Program.cs, CheckAll).
	public const string LevelData = "level data";
	public const string Yaml = "prefab, scene and asset YAML";
	public const string Animation = "animation clips";

	// Serializers that write member names: their roots and every type their
	// members reach are left alone. Of JsonConvert and the JToken family,
	// only the methods that serialize (JsonConvert.ToString formats one
	// value; `new JObject { ... }` writes the keys it is given).
	private static readonly HashSet<string> Serializers = new(StringComparer.Ordinal)
	{
		"UnityEngine.JsonUtility", "UnityEditor.EditorJsonUtility", "Newtonsoft.Json.JsonConvert", "Newtonsoft.Json.JsonSerializer",
		"Newtonsoft.Json.Linq.JToken", "Newtonsoft.Json.Linq.JObject", "Newtonsoft.Json.Linq.JArray", "System.Xml.Serialization.XmlSerializer",
		"System.Runtime.Serialization.Formatters.Binary.BinaryFormatter", "System.Runtime.Serialization.DataContractSerializer",
		"System.Runtime.Serialization.Json.DataContractJsonSerializer", "System.Text.Json.JsonSerializer",
	};

	private static bool Serializes(IMethodSymbol method) => method.ContainingType.ToDisplayString() switch
	{
		"Newtonsoft.Json.JsonConvert" => method.Name.StartsWith("Serialize", StringComparison.Ordinal) || method.Name.StartsWith("Deserialize", StringComparison.Ordinal)
			|| method.Name == "PopulateObject",
		"Newtonsoft.Json.Linq.JToken" or "Newtonsoft.Json.Linq.JObject" or "Newtonsoft.Json.Linq.JArray" => method.Name is "FromObject" or "ToObject",
		var type => Serializers.Contains(type),
	};

	// Serializers whose instances are made for a type (`new XmlSerializer(typeof(T))`):
	// the object their methods are given does not choose what they write.
	private static readonly HashSet<string> TypedSerializers = new(StringComparer.Ordinal)
	{
		"System.Xml.Serialization.XmlSerializer", "System.Runtime.Serialization.DataContractSerializer",
		"System.Runtime.Serialization.Json.DataContractJsonSerializer",
	};

	// The player configurations (RenameMembers' --player-dag): their name
	// and their compilations, the projects a player includes, compiled with
	// its defines. Code under `#if !UNITY_EDITOR` (or a define a build script
	// adds) is inactive text in the Editor's compilations; the checks that
	// read the code (serializers, reflection, strings) also run on each of
	// these, on the member as that player declares it.
	public IReadOnlyList<(string Name, IReadOnlyDictionary<string, CSharpCompilation> Compilations)> Players { get; init; }
		= Array.Empty<(string, IReadOnlyDictionary<string, CSharpCompilation>)>();

	// Worked out once per set of compilations. Unknown says where a
	// serializer is given a Type or an object whose types cannot be told.
	private readonly Dictionary<object, (Dictionary<INamedTypeSymbol, string> Types, string? Unknown)> m_serialized = new(ReferenceEqualityComparer.Instance);
	private readonly Dictionary<object, List<INamedTypeSymbol>> m_allTypes = new(ReferenceEqualityComparer.Instance);
	private readonly Dictionary<object, ReflectionUses> m_reflection = new(ReferenceEqualityComparer.Instance);

	// Why the member cannot be renamed as asked, or null. compilations are
	// all the projects before the renames; root is where paths are shown from.
	// With probe (RenameMembers list), New is a placeholder and only what the
	// old name decides is checked.
	public string? Check(MemberRename rename, ISymbol symbol, IReadOnlyDictionary<string, CSharpCompilation> compilations, string root, bool probe = false)
	{
		return Scope(symbol)
			?? Kind(symbol)
			?? Unity(rename, symbol, probe)
			?? Serialization(symbol, compilations, root)
			?? Data(rename, symbol, compilations, probe)
			?? Strings(rename, symbol, compilations, root, probe)
			?? InPlayers(symbol, compilations, (player, compilation) => Serialization(player, compilation, root)
				?? Strings(rename, player, compilation, root, probe));
	}

	// The first refusal of check on the member as each player declares it,
	// or null. A member a player does not compile (an Editor-only one) has
	// nothing there to refuse.
	private string? InPlayers(ISymbol symbol, IReadOnlyDictionary<string, CSharpCompilation> editor,
		Func<ISymbol, IReadOnlyDictionary<string, CSharpCompilation>, string?> check)
	{
		if (Players.Count == 0 || Players.Any(p => ReferenceEquals(p.Compilations, editor)))
			return null;
		var id = symbol.OriginalDefinition.GetDocumentationCommentId();
		var assembly = symbol.ContainingAssembly.Name;
		foreach (var (name, compilations) in Players)
		{
			if (id == null || !compilations.TryGetValue(assembly, out var compilation))
				continue;
			var player = DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation);
			if (player == null || !SymbolEqualityComparer.Default.Equals(player.ContainingAssembly, compilation.Assembly))
				continue;
			if (check(player, compilations) is { } problem)
				return $"in the {name} player: {problem}";
		}
		return null;
	}

	// Whether level data looks the member's name up on its type family, for
	// RenameMembers list to fill in "levelDataName".
	public bool LevelDataNames(ISymbol symbol, IReadOnlyDictionary<string, CSharpCompilation> compilations)
	{
		var family = Family(symbol.ContainingType, compilations);
		return Lookups.Any(l => l.Check == LevelData && l.Name == symbol.Name && family.Contains(l.Type));
	}

	private string? Scope(ISymbol symbol)
	{
		if (AllowPublic || symbol.DeclaredAccessibility is Accessibility.Private or Accessibility.Internal or Accessibility.ProtectedAndInternal)
			return null;
		return $"it is {symbol.DeclaredAccessibility.ToString().ToLowerInvariant()}; H3 batches rename private and internal members "
			+ "(--allow-public is for reviewed renames of the others with their callers)";
	}

	private static string? Kind(ISymbol symbol)
	{
		if (symbol.ContainingType.TypeKind == TypeKind.Enum)
			return "it is an enum member: its name is ToString(), Enum.Parse and save-key text";
		if (symbol.IsImplicitlyDeclared)
			return "the compiler declares it";
		if (symbol.IsExtern)
			return "it is extern: a P/Invoke entry point defaults to the method's name";
		if (symbol is IMethodSymbol method && (method.MethodKind != MethodKind.Ordinary || method.PartialDefinitionPart != null || method.PartialImplementationPart != null))
			return $"only ordinary methods are renamed, not {(method.MethodKind == MethodKind.Ordinary ? "partial" : method.MethodKind.ToString())} methods";
		return null;
	}

	public static string? Unity(MemberRename rename, ISymbol symbol, bool probe)
	{
		var unityObject = DerivesFrom(symbol.ContainingType, "UnityEngine.Object");
		// Renaming a method Unity calls by name stops the call; renaming one to
		// such a name starts it. The list is namecheck's, shared with its check 25.
		if (symbol is IMethodSymbol && unityObject)
		{
			if (NameCheck.UnityMessages.Names.Contains(rename.Old))
				return $"Unity calls {rename.Old} by its name on {symbol.ContainingType.Name}";
			if (!probe && NameCheck.UnityMessages.Names.Contains(rename.New))
				return $"Unity would call {rename.New} by its name on {symbol.ContainingType.Name}";
		}
		if (symbol is IPropertySymbol property && FieldTargeted(property) > 0)
			return "Unity serializes its backing field ([field: ...]); rename it as a field by hand";
		if (symbol is not IFieldSymbol field)
			return rename.FormerlySerializedAs ? "[FormerlySerializedAs] is for fields" : null;
		var serialized = IsUnitySerialized(field);
		if (serialized && !rename.FormerlySerializedAs)
			return "Unity serializes it by name; ask for \"formerlySerializedAs\": true to keep the old name readable";
		if (!serialized && rename.FormerlySerializedAs)
			return "Unity does not serialize it, so [FormerlySerializedAs] would keep nothing";
		if (rename.FormerlySerializedAs)
		{
			var declaration = field.DeclaringSyntaxReferences.Single().GetSyntax().Parent as VariableDeclarationSyntax;
			if (declaration?.Variables.Count != 1)
				return "its declaration declares other fields too, and the attribute would apply to all of them; split it first";
			if (field.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "UnityEngine.Serialization.FormerlySerializedAsAttribute"
				&& a.ConstructorArguments.FirstOrDefault().Value as string == rename.Old))
				return $"it already has [FormerlySerializedAs(\"{rename.Old}\")]";
		}
		return null;
	}

	private static int FieldTargeted(IPropertySymbol property) =>
		property.DeclaringSyntaxReferences.Select(r => r.GetSyntax()).OfType<PropertyDeclarationSyntax>()
			.SelectMany(p => p.AttributeLists).Count(l => l.Target?.Identifier.ValueText == "field");

	// A field Unity's serializer writes: an instance field, not readonly or
	// const, public or [SerializeField]/[SerializeReference], not
	// [NonSerialized], of a UnityEngine.Object or a [Serializable] type.
	public static bool IsUnitySerialized(IFieldSymbol field)
	{
		if (field.IsStatic || field.IsConst || field.IsReadOnly || field.ContainingType.TypeKind == TypeKind.Enum)
			return false;
		var type = field.ContainingType;
		if (!DerivesFrom(type, "UnityEngine.Object") && !type.IsSerializable && !HasAttribute(type, "System.SerializableAttribute"))
			return false;
		if (HasAttribute(field, "System.NonSerializedAttribute") || field.Type.TypeKind == TypeKind.Delegate)
			return false;
		return field.DeclaredAccessibility == Accessibility.Public
			|| HasAttribute(field, "UnityEngine.SerializeField") || HasAttribute(field, "UnityEngine.SerializeReference");
	}

	private static bool HasAttribute(ISymbol symbol, string name) =>
		symbol.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == name);

	private static bool DerivesFrom(INamedTypeSymbol? type, string name)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			if (current.ToDisplayString() == name)
				return true;
		}
		return false;
	}

	// A member a serializer writes by name: of a type a serializer call
	// reaches, or carrying a serializer's attribute.
	public string? Serialization(ISymbol symbol, IReadOnlyDictionary<string, CSharpCompilation> compilations, string root)
	{
		if (symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ContainingNamespace?.ToDisplayString() is
			"System.Xml.Serialization" or "Newtonsoft.Json" or "System.Runtime.Serialization") is { } attribute)
			return $"[{attribute.AttributeClass!.Name}] gives a serializer its name";
		if (symbol is not (IFieldSymbol or IPropertySymbol))
			return null;
		return SerializedType(symbol.ContainingType, compilations, root);
	}

	// Whether a serializer can write the type's members: why, or null.
	private string? SerializedType(INamedTypeSymbol type, IReadOnlyDictionary<string, CSharpCompilation> compilations, string root)
	{
		if (!m_serialized.TryGetValue(compilations, out var serialized))
			m_serialized[compilations] = serialized = SerializedTypes(compilations, AllTypes(compilations), root);
		if (serialized.Unknown is { } somewhere)
			return $"a serializer at {somewhere} is given a Type or an object whose types cannot be told, so it may write any type's members";
		return serialized.Types.TryGetValue(type.OriginalDefinition, out var where)
			? $"a serializer writes {type.Name}'s members by name ({where})" : null;
	}

	// The source types a serializer call in any assembly reaches: the types it
	// is given (type arguments, typeof, the static type of an object and the
	// types derived from it, which it may be at run time, and for a type
	// parameter every type argument given for it), their base classes (a
	// serializer writes inherited members too), and the types of their fields
	// and properties, recursively. A Type that is not typeof(X), or a value
	// typed object or dynamic (other than the value a typed serializer such as
	// XmlSerializer is given), or a serializer method used as a delegate,
	// makes the types unknown: where is returned.
	private static (Dictionary<INamedTypeSymbol, string> Types, string? Unknown) SerializedTypes(IReadOnlyDictionary<string, CSharpCompilation> compilations,
		IReadOnlyList<INamedTypeSymbol> allTypes, string root)
	{
		string? unknown = null;
		var found = new Dictionary<INamedTypeSymbol, string>(SymbolEqualityComparer.Default);
		var queue = new Queue<(ITypeSymbol Type, string Where)>();
		foreach (var compilation in compilations.Values)
		{
			foreach (var tree in compilation.SyntaxTrees)
			{
				var text = tree.GetText().ToString();
				if (!Serializers.Any(s => text.Contains(s[(s.LastIndexOf('.') + 1)..], StringComparison.Ordinal)))
					continue;
				var model = compilation.GetSemanticModel(tree);
				foreach (var node in tree.GetRoot().DescendantNodes().Where(n => n is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax
					or MemberAccessExpressionSyntax or IdentifierNameSyntax))
				{
					var operation = model.GetOperation(node);
					// A serializer used as a method group (`Func<object, string> f =
					// JsonConvert.SerializeObject;`): whoever calls the delegate
					// chooses the values, so only its type arguments and the types
					// of its parameters bound what it writes; a parameter of type
					// object or Type does not (unless an XmlSerializer made for a
					// type is the receiver).
					if (node is MemberAccessExpressionSyntax or IdentifierNameSyntax)
					{
						if (operation is not IMethodReferenceOperation { Method: var target } || !Serializes(target.ReducedFrom ?? target))
							continue;
						var at = $"{Relative(root, tree.FilePath)}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
						foreach (var argument in target.TypeArguments)
							queue.Enqueue((argument, at));
						if (TypedSerializers.Contains(target.ContainingType.ToDisplayString()))
							continue;
						foreach (var parameter in target.Parameters)
						{
							if (parameter.Type.ToDisplayString() == "System.Type" || parameter.Type is { SpecialType: SpecialType.System_Object } or IDynamicTypeSymbol)
								unknown ??= at + " (a method group)";
							else if (parameter.Type is { SpecialType: SpecialType.None } type)
							{
								queue.Enqueue((type, at));
								foreach (var derived in allTypes.Where(t => Inherits(t, type)))
									queue.Enqueue((derived, at));
							}
						}
						continue;
					}
					var (method, arguments) = operation switch
					{
						IInvocationOperation invocation => (invocation.TargetMethod, invocation.Arguments),
						IObjectCreationOperation creation => (creation.Constructor, creation.Arguments),
						_ => (null, default),
					};
					if (method == null || !Serializes(method))
						continue;
					var where = $"{Relative(root, tree.FilePath)}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
					foreach (var argument in method.TypeArguments)
						queue.Enqueue((argument, where));
					var typed = TypedSerializers.Contains(method.ContainingType.ToDisplayString()) && method.MethodKind != MethodKind.Constructor;
					foreach (var argument in arguments)
					{
						var value = argument.Value is IConversionOperation conversion ? conversion.Operand : argument.Value;
						if (value is ITypeOfOperation typeOf)
						{
							queue.Enqueue((typeOf.TypeOperand, where));
						}
						else if (argument.ArgumentKind != ArgumentKind.DefaultValue && !typed
							&& (value.Type?.ToDisplayString() == "System.Type" || value.Type is null or { SpecialType: SpecialType.System_Object } or IDynamicTypeSymbol))
						{
							unknown ??= where;
						}
						else if (value.Type is { SpecialType: SpecialType.None } type)
						{
							queue.Enqueue((type, where));
							foreach (var derived in allTypes.Where(t => Inherits(t, type)))
								queue.Enqueue((derived, where));
						}
					}
				}
			}
		}
		Dictionary<ISymbol, List<ImmutableArray<ITypeSymbol>>>? generics = null;
		var followed = new HashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);
		while (queue.Count > 0)
		{
			var (type, where) = queue.Dequeue();
			switch (type)
			{
				case ITypeParameterSymbol parameter when followed.Add(parameter):
					// A serializer over a type parameter (a generic factory,
					// For<Report>() => new XmlSerializer(typeof(T))) writes
					// every type given for it: follow the type arguments of
					// every use of the generic method or type.
					generics ??= TypeArguments(compilations, allTypes);
					var owner = (ISymbol?)parameter.DeclaringMethod?.OriginalDefinition ?? parameter.DeclaringType?.OriginalDefinition;
					if (owner != null && generics.TryGetValue(owner, out var uses))
					{
						foreach (var use in uses.Where(u => parameter.Ordinal < u.Length))
							queue.Enqueue((use[parameter.Ordinal], $"{where}, through {owner.Name}<{parameter.Name}>"));
					}
					continue;
				case IArrayTypeSymbol array:
					queue.Enqueue((array.ElementType, where));
					continue;
				case INamedTypeSymbol named:
					foreach (var argument in named.TypeArguments)
						queue.Enqueue((argument, where));
					var definition = named.OriginalDefinition;
					if (!definition.Locations.Any(l => l.IsInSource) || !found.TryAdd(definition, where))
						continue;
					if (definition.BaseType != null)
						queue.Enqueue((definition.BaseType, where));
					foreach (var member in definition.GetMembers().Where(m => !m.IsStatic))
					{
						if (member is IFieldSymbol field)
							queue.Enqueue((field.Type, where));
						else if (member is IPropertySymbol property)
							queue.Enqueue((property.Type, where));
					}
					continue;
			}
		}
		return (found, unknown);
	}

	// The type arguments every generic method and type is used with, in any
	// assembly, by its definition: calls (also with inferred arguments),
	// generic names (method groups, types in declarations and creations) and
	// base types.
	private static Dictionary<ISymbol, List<ImmutableArray<ITypeSymbol>>> TypeArguments(IReadOnlyDictionary<string, CSharpCompilation> compilations,
		IReadOnlyList<INamedTypeSymbol> allTypes)
	{
		var found = new Dictionary<ISymbol, List<ImmutableArray<ITypeSymbol>>>(SymbolEqualityComparer.Default);
		void Add(ISymbol? symbol)
		{
			var (definition, list) = symbol switch
			{
				IMethodSymbol { IsGenericMethod: true } method => ((ISymbol)(method.ReducedFrom ?? method).OriginalDefinition, method.TypeArguments),
				INamedTypeSymbol { IsGenericType: true } named => (named.OriginalDefinition, named.TypeArguments),
				_ => (null, default),
			};
			if (definition == null)
				return;
			if (!found.TryGetValue(definition, out var uses))
				found[definition] = uses = new List<ImmutableArray<ITypeSymbol>>();
			uses.Add(list);
		}
		foreach (var compilation in compilations.Values)
		{
			foreach (var tree in compilation.SyntaxTrees)
			{
				var model = compilation.GetSemanticModel(tree);
				foreach (var node in tree.GetRoot().DescendantNodes().Where(n => n is InvocationExpressionSyntax or GenericNameSyntax))
					Add(model.GetSymbolInfo(node).Symbol);
			}
		}
		foreach (var type in allTypes)
		{
			for (var current = type.BaseType; current != null; current = current.BaseType)
				Add(current);
		}
		return found;
	}

	// Whether type derives from (or implements) other, compared by definition.
	private static bool Inherits(INamedTypeSymbol type, ITypeSymbol other)
	{
		for (var current = type.BaseType; current != null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, other.OriginalDefinition))
				return true;
		}
		return type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, other.OriginalDefinition));
	}

	private IReadOnlyList<INamedTypeSymbol> AllTypes(IReadOnlyDictionary<string, CSharpCompilation> compilations)
	{
		if (!m_allTypes.TryGetValue(compilations, out var types))
			m_allTypes[compilations] = types = compilations.Values.SelectMany(c => AllTypes(c.Assembly.GlobalNamespace)).ToList();
		return types;
	}

	// The type in namecheck's naming: Ns.Outer+Inner.
	public static string ModelName(INamedTypeSymbol type) =>
		type.ContainingType != null ? ModelName(type.ContainingType) + "+" + type.Name
		: type.ContainingNamespace.IsGlobalNamespace ? type.Name : type.ContainingNamespace.ToDisplayString() + "." + type.Name;

	// What data names, from namecheck's lookups on the member's type, its base
	// types and the types derived from it: the old name must be looked up only
	// where the requested attribute keeps it readable, and the new name not at
	// all, or data would find the member under it.
	private string? Data(MemberRename rename, ISymbol symbol, IReadOnlyDictionary<string, CSharpCompilation> compilations, bool probe)
	{
		var type = symbol.ContainingType;
		var family = Family(type, compilations);
		var checks = DataChecks(rename.Old, family);
		foreach (var check in checks)
		{
			if (check == LevelData && rename.LevelDataName)
				continue;
			if (check == Yaml && rename.FormerlySerializedAs)
				continue;
			var keep = check switch
			{
				LevelData => "; ask for \"levelDataName\": true to keep the old name readable",
				Yaml when symbol is IFieldSymbol => "; ask for \"formerlySerializedAs\": true to keep the old name readable",
				Animation => " (animation curves and events bind by the current name; no attribute keeps the old one)",
				_ => "",
			};
			return $"namecheck finds `{rename.Old}` on {type.Name} or a related type in {check}{keep}";
		}
		if (rename.LevelDataName && !checks.Contains(LevelData))
			return "no level data names it, so [LevelDataName] would keep nothing";
		return probe ? null : NewNameLookup(rename.New, family);
	}

	// A name data looks up on a type of family: data would find the member
	// that takes it.
	private string? NewNameLookup(string name, HashSet<string> family, bool skipYaml = false)
	{
		var taken = Lookups.FirstOrDefault(l => l.Name == name && (family.Contains(l.Type) || l.Type.Length == 0) && !(skipYaml && l.Check == Yaml));
		if (taken.Name != null)
			return $"namecheck looks up `{name}` on {(taken.Type.Length == 0 ? "any type" : taken.Type)} in {taken.Check}; data would find the member under its new name";
		return null;
	}

	// The H5 step 4c refusals for an entry that turns a member into a
	// property or makes a field private (MemberRename.Becomes; AccessorChecks
	// has the rest).
	//
	// A method that becomes an accessor is refused as a rename of the method
	// to the property's name would be (data or a string that names the
	// method, a Unity message, reflection that can reach its type), and also
	// when a serializer can write its type (XmlSerializer and Newtonsoft write
	// public properties, so the new property would be written) or the names
	// follow a serializer's convention (ShouldSerializeX, XSpecified).
	//
	// A field that becomes a property's private backing field, or private
	// with no property, keeps its name unless the entry renames it (refused
	// as that rename would be); it is refused when a serializer that only
	// writes public members reaches its type, when a string names it
	// (reflection with BindingFlags.Public would stop finding it), when level
	// data looks it up on a type derived from its own (GetField finds no
	// private field of a base class).
	//
	// For both, the property's name and its accessors' names (get_X, set_X)
	// must not be looked up by data or by a constant string, and a call that
	// lists members filtered by visibility (ReflectionUses.Site.ByVisibility)
	// and can reach the type is refused even when reflection-sites.txt lists
	// it: one that lists fields, for a public field that becomes private (it
	// would stop or start listing it); one that lists properties, for a type
	// that gains a property it can see. A listed call whose reason starts with
	// ShapeNeutral is exempt: its reason says why neither change reaches what
	// it does. A listed call that finds one member by a name is left to its
	// listing, which says where its names come from: a constant string that
	// names the field is refused above, and level data searches public and
	// non-public members alike.
	//
	// The checks that read the code run on the Editor's compilations and on
	// each player's (Players). A field the replay lists by name
	// (FieldNamesOut) may be renamed: ReplayKeyChanges reports it.
	public string? CheckAccessor(MemberRename entry, ISymbol symbol, IReadOnlyDictionary<string, CSharpCompilation> compilations, string root)
	{
		var type = symbol.ContainingType;
		var family = Family(type, compilations);
		if (entry.Becomes is MemberRename.Getter or MemberRename.Setter)
		{
			return Check(new MemberRename(entry.Assembly, entry.Member, entry.New), symbol, compilations, root)
				?? (entry.Old.StartsWith("ShouldSerialize", StringComparison.Ordinal) || entry.New.StartsWith("ShouldSerialize", StringComparison.Ordinal)
					|| entry.Old.EndsWith("Specified", StringComparison.Ordinal) || entry.New.EndsWith("Specified", StringComparison.Ordinal)
					? "XmlSerializer and Newtonsoft call ShouldSerializeX and read XSpecified by name" : null)
				?? AccessorNames(entry, family)
				?? MethodCode(symbol, compilations)
				?? InPlayers(symbol, compilations, MethodCode);
		}
		string? MethodCode(ISymbol member, IReadOnlyDictionary<string, CSharpCompilation> code) =>
			(SerializedType(member.ContainingType, code, root) is { } serialized ? serialized + "; it would gain the property " + entry.New : null)
			?? AccessorStrings(entry, code, root)
			?? Visibility(entry, member, code, root);

		var fieldName = entry.FieldName;
		if (fieldName != entry.Old
			&& Check(new MemberRename(entry.Assembly, entry.Member, fieldName, entry.FormerlySerializedAs, entry.LevelDataName), symbol, compilations, root) is { } renamed)
			return renamed;
		var derived = AllTypes(compilations).Where(t => BaseTypes(t).Skip(1).Any(b => SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, type.OriginalDefinition)))
			.Select(ModelName).ToHashSet(StringComparer.Ordinal);
		var property = entry.Becomes == MemberRename.Property;
		string? FieldCode(ISymbol member, IReadOnlyDictionary<string, CSharpCompilation> code) =>
			Serialization(member, code, root)
			?? Strings(new MemberRename(entry.Assembly, entry.Member, property ? entry.New : fieldName), member, code, root, probe: false)
			?? (property ? AccessorStrings(entry, code, root) : null)
			?? Visibility(entry, member, code, root);
		return Scope(symbol)
			?? Kind(symbol)
			// Unity's YAML binds fields, not properties: a property that takes
			// its renamed field's old name is not found by it.
			?? (property ? NewNameLookup(entry.New, family, skipYaml: entry.New == entry.Old) : null)
			?? (property ? AccessorNames(entry, family) : null)
			?? (Lookups.FirstOrDefault(l => l.Check == LevelData && (l.Name == fieldName || l.Name == symbol.Name) && derived.Contains(l.Type)) is { Name: not null } lookup
				? $"level data looks `{lookup.Name}` up on {lookup.Type}, a type derived from {type.Name}, and GetField finds no private field of a base class"
				: null)
			?? FieldCode(symbol, compilations)
			?? InPlayers(symbol, compilations, FieldCode);
	}

	// A listed reflection site whose reason starts with this lists fields and
	// writes their names out: the replay's describe and get output and its
	// event log use them as JSON keys (SimIds.Fields, SimAttempt.EventData),
	// and SimWorld.Member finds a field by the path segment a `get` gives.
	// Those names are diagnostic output that follows the current field names,
	// as a debugger's would, not stored data (H5 4c/4d note): renaming a field
	// such a site lists is allowed, and ReplayKeyChanges lists the keys that
	// change so the change says so. A field made private keeps its name; the
	// visibility check (CheckAccessor) still covers a site that lists public
	// fields only.
	public const string FieldNamesOut = "[field-names]";

	// One line for every [field-names] site that can list the field of each
	// entry that renames a field, in the Editor's compilations or a player's:
	// the replay key that changes, and the site. An auto-property entry counts
	// too: such a site lists its compiler-generated backing field, and
	// SimIds.FieldName writes that field as the property's name. compilations
	// are all the projects before the change; an entry with a problem (one
	// that starts with its member) is left out, as it changes nothing.
	public List<string> ReplayKeyChanges(IReadOnlyList<MemberRename> entries, IReadOnlyCollection<string> problems,
		IReadOnlyDictionary<string, CSharpCompilation> compilations, string root)
	{
		var lines = new List<string>();
		foreach (var entry in entries)
		{
			var newName = entry.Becomes == null ? entry.New : entry.FieldName;
			if (newName == entry.Old || entry.Becomes is MemberRename.Getter or MemberRename.Setter
				|| problems.Any(p => p.StartsWith(entry.Member + ":", StringComparison.Ordinal))
				|| !compilations.TryGetValue(entry.Assembly, out var compilation)
				|| ReplayField(compilation, entry.Member) is not { } field)
				continue;
			var sites = FieldNames(field, compilations, root).ToList();
			foreach (var (_, players) in Players.Where(p => !ReferenceEquals(p.Compilations, compilations)))
			{
				if (players.TryGetValue(entry.Assembly, out var player)
					&& ReplayField(player, entry.Member) is { } inPlayer
					&& SymbolEqualityComparer.Default.Equals(inPlayer.ContainingAssembly, player.Assembly))
					sites.AddRange(FieldNames(inPlayer, players, root));
			}
			foreach (var site in sites.Distinct())
				lines.Add($"{entry.Assembly} {field.ContainingType.ToDisplayString()}.{entry.Old} -> {newName}: {site}");
		}
		return lines;
	}

	// The field whose name a [field-names] site writes for a member: the field
	// itself, or the compiler-generated backing field of an auto-property
	// (SimIds.FieldName writes it as the property's name). A property with a
	// body has no backing field, so renaming it changes no replay key.
	private static IFieldSymbol? ReplayField(Compilation compilation, string member) =>
		DocumentationCommentId.GetFirstSymbolForDeclarationId(member, compilation) switch
		{
			IFieldSymbol field => field,
			IPropertySymbol property => property.ContainingType.GetMembers().OfType<IFieldSymbol>()
				.FirstOrDefault(f => f.IsImplicitlyDeclared && SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, property)),
			_ => null,
		};

	// The [field-names] sites that can list the field: a site whose types
	// cannot be told lists the fields of any type its own assembly or the
	// assemblies it references declare (the replay walks the level's objects
	// and their values).
	private IEnumerable<string> FieldNames(IFieldSymbol field, IReadOnlyDictionary<string, CSharpCompilation> compilations, string root)
	{
		if (field.IsConst)
			yield break;
		var listed = (ReflectionSites ?? Array.Empty<(string Member, string Call, string Reason)>())
			.Where(l => l.Reason.StartsWith(FieldNamesOut, StringComparison.Ordinal)).Select(l => (l.Member, l.Call)).ToHashSet();
		if (listed.Count == 0)
			yield break;
		var type = field.ContainingType.OriginalDefinition;
		foreach (var site in Reflection(compilations, root).Sites)
		{
			if (!listed.Contains((site.Member, site.Call)) || !site.Lists || (site.Kinds & ReflectionUses.MemberKinds.Field) == 0
				|| !site.Sees(field.DeclaredAccessibility == Accessibility.Public, field.IsStatic))
				continue;
			var reaches = site.Reach != null
				? site.Reach.Any(t => SymbolEqualityComparer.Default.Equals(t, type))
				: site.Assembly == null || Visible(site.Assembly, field.ContainingAssembly);
			if (reaches)
				yield return $"{site.Call} in {site.Member} ({site.Where}) lists {(site.Reach == null ? "the fields of any type" : $"{field.ContainingType.Name}'s fields")}";
		}
	}

	// Whether code of from can see the types of assembly: it is that assembly
	// or references it, directly or not.
	private static bool Visible(IAssemblySymbol from, IAssemblySymbol assembly)
	{
		var seen = new HashSet<IAssemblySymbol>(SymbolEqualityComparer.Default);
		var queue = new Queue<IAssemblySymbol>(new[] { from });
		while (queue.Count > 0)
		{
			var current = queue.Dequeue();
			if (!seen.Add(current))
				continue;
			if (current.Name == assembly.Name)
				return true;
			foreach (var module in current.Modules)
			{
				foreach (var referenced in module.ReferencedAssemblySymbols)
					queue.Enqueue(referenced);
			}
		}
		return false;
	}

	// A listed reflection site whose reason starts with this does not depend on
	// a field's visibility or on the properties a type has (an Editor check of
	// engine types only, for example); its reason says why.
	public const string ShapeNeutral = "[shape-neutral]";

	// get_X and set_X: data that names them would find the new accessors.
	private string? AccessorNames(MemberRename entry, HashSet<string> family)
	{
		foreach (var name in new[] { "get_" + entry.New, "set_" + entry.New })
		{
			if (NewNameLookup(name, family) is { } data)
				return data;
		}
		return null;
	}

	// get_X and set_X in a constant string of the code, which may name the
	// new accessors.
	private string? AccessorStrings(MemberRename entry, IReadOnlyDictionary<string, CSharpCompilation> compilations, string root)
	{
		var uses = Reflection(compilations, root);
		foreach (var name in new[] { "get_" + entry.New, "set_" + entry.New })
		{
			if (uses.Constants.TryGetValue(name, out var where))
				return $"the string \"{name}\" at {where} may name the new accessor";
			if (uses.CaseInsensitiveLookups.TryGetValue(name, out where))
				return $"the reflection call at {where} may ignore case, and its name matches {name} in another case";
		}
		return null;
	}

	// The reflection sites, listed or not, whose result a field made private
	// or a property added would change (see CheckAccessor).
	private string? Visibility(MemberRename entry, ISymbol symbol, IReadOnlyDictionary<string, CSharpCompilation> compilations, string root)
	{
		var type = symbol.ContainingType.OriginalDefinition;
		var isStatic = symbol.IsStatic;
		var hidden = symbol is IFieldSymbol && symbol.DeclaredAccessibility == Accessibility.Public;
		var gains = entry.Becomes is MemberRename.Getter or MemberRename.Setter or MemberRename.Property;
		// The property is as accessible as the getter, or as the field was.
		var accessibility = symbol is IMethodSymbol && entry.Becomes == MemberRename.Setter ? Accessibility.NotApplicable : symbol.DeclaredAccessibility;
		var listed = (ReflectionSites ?? Array.Empty<(string Member, string Call, string Reason)>())
			.Where(l => l.Reason.StartsWith(ShapeNeutral, StringComparison.Ordinal)).Select(l => (l.Member, l.Call)).ToHashSet();
		foreach (var site in Reflection(compilations, root).Sites)
		{
			if (listed.Contains((site.Member, site.Call)) || (site.Reach != null && !site.Reach.Any(t => SymbolEqualityComparer.Default.Equals(t, type))))
				continue;
			if (hidden && site.Lists && (site.Kinds & ReflectionUses.MemberKinds.Field) != 0 && site.ByVisibility(isStatic))
				return $"{site.Call} at {site.Where} ({site.Member}) lists {(site.Flags == null ? "members by flags that are not a constant" : "fields by visibility")} "
					+ $"and can reach {symbol.ContainingType.Name}: it would {(site.Sees(true, isStatic) ? "stop listing" : "start listing")} {symbol.Name}";
			if (gains && accessibility != Accessibility.NotApplicable && site.Lists && (site.Kinds & ReflectionUses.MemberKinds.Property) != 0
				&& site.ByVisibility(isStatic) && site.Sees(accessibility == Accessibility.Public, isStatic))
				return $"{site.Call} at {site.Where} ({site.Member}) lists {(site.Flags == null ? "members by flags that are not a constant" : "properties by visibility")} "
					+ $"and can reach {symbol.ContainingType.Name}: it would list {entry.New}";
		}
		return null;
	}

	private ReflectionUses Reflection(IReadOnlyDictionary<string, CSharpCompilation> compilations, string root)
	{
		if (!m_reflection.TryGetValue(compilations, out var uses))
			m_reflection[compilations] = uses = ReflectionUses.Find(compilations, AllTypes(compilations), root);
		return uses;
	}

	private static IEnumerable<INamedTypeSymbol> BaseTypes(INamedTypeSymbol? type)
	{
		for (var current = type; current != null; current = current.BaseType)
			yield return current;
	}

	// The namecheck checks that look name up on a type of family, in the
	// order they recorded it. A lookup on any type ("": a message or
	// coroutine name, or a curve path past a type namecheck cannot resolve)
	// counts on every type.
	public List<string> DataChecks(string name, HashSet<string> family) =>
		Lookups.Where(l => l.Name == name && (family.Contains(l.Type) || l.Type.Length == 0)).Select(l => l.Check).Distinct().ToList();

	// The type, its base types and the types derived from it, in namecheck's naming.
	public HashSet<string> Family(INamedTypeSymbol type, IReadOnlyDictionary<string, CSharpCompilation> compilations)
	{
		var family = new HashSet<string>(StringComparer.Ordinal);
		for (var current = type; current != null; current = current.BaseType)
			family.Add(ModelName(current.OriginalDefinition));
		foreach (var other in AllTypes(compilations))
		{
			for (var current = other.BaseType; current != null; current = current.BaseType)
			{
				if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, type.OriginalDefinition))
					family.Add(ModelName(other));
			}
		}
		return family;
	}

	// A string that may name the member (ReflectionUses): the old name as any
	// constant string in any assembly (reflection, Invoke, SendMessage and
	// tests reach private members that way, also through helpers), or the new
	// name given to a call that finds members by name or to an attribute; and
	// a call that finds members by a name that is not a constant, where the
	// member's type is among those it searches, or the types are unknown,
	// unless reflection-sites.txt (ReflectionSites) lists that call with
	// where its names come from. A constant name given to a call that may
	// ignore case is compared ignoring case.
	private string? Strings(MemberRename rename, ISymbol symbol, IReadOnlyDictionary<string, CSharpCompilation> compilations, string root, bool probe)
	{
		var uses = Reflection(compilations, root);
		if (uses.Constants.TryGetValue(rename.Old, out var where))
			return $"the string \"{rename.Old}\" at {where} may name it (reflection, Invoke, SendMessage or a test)";
		var declaring = symbol.ContainingType.OriginalDefinition;
		if (SerializedPath(uses, rename.Old, declaring, newName: false) is { } serializedOld)
			return serializedOld;
		if (!probe && uses.Lookups.TryGetValue(rename.New, out where))
			return $"the string \"{rename.New}\" at {where} looks a member up by the new name";
		if (!probe && SerializedPath(uses, rename.New, declaring, newName: true) is { } serializedNew)
			return serializedNew;
		if (uses.CaseInsensitiveLookups.TryGetValue(rename.Old, out where) || (!probe && uses.CaseInsensitiveLookups.TryGetValue(rename.New, out where)))
			return $"the reflection call at {where} may ignore case (BindingFlags.IgnoreCase), and its name matches the old or new name in another case";
		// Each listed site covers one call; a call listed twice in a member is
		// listed on two lines.
		var listed = (ReflectionSites ?? Array.Empty<(string Member, string Call, string Reason)>())
			.GroupBy(l => (l.Member, l.Call)).ToDictionary(g => g.Key, g => g.Count());
		var found = uses.Sites.GroupBy(s => (s.Member, s.Call)).ToDictionary(g => g.Key, g => g.ToList());
		// A stale line is namecheck's to report (tools/check.py): it lists
		// what namecheck finds from syntax, which is at least what the
		// compiler shows here.
		var type = symbol.ContainingType.OriginalDefinition;
		foreach (var ((member, call), sites) in found)
		{
			foreach (var site in sites.Skip(listed.GetValueOrDefault((member, call))))
			{
				if (site.Reach == null)
					return $"{site.Call} at {site.Where} ({site.Member}) finds members by a name that is not a constant in types it cannot tell; "
						+ "list the call in tools/format/RenameMembers/reflection-sites.txt with where its names come from, or name the member with nameof";
				if ((!site.MethodsOnly || symbol is IMethodSymbol) && site.Reach.Any(t => SymbolEqualityComparer.Default.Equals(t, type)))
					return $"{site.Call} at {site.Where} ({site.Member}) finds members of {symbol.ContainingType.Name} by a name that is not a constant";
			}
		}
		return null;
	}

	// A SerializedObject path names the member only when the type the path is
	// resolved against is the member's type or a type derived from it (a
	// SerializedObject of a subclass serializes the base field too). A path
	// on another type does not; one whose type the code does not bound keeps
	// the old refusal.
	private static string? SerializedPath(ReflectionUses uses, string name, INamedTypeSymbol type, bool newName)
	{
		foreach (var path in uses.SerializedPaths.Where(p => p.Name == name))
		{
			if (path.Types == null)
				return $"the serialized property path \"{name}\" at {path.Where} is resolved on a type that cannot be told, "
					+ (newName ? "so it may find the member under its new name" : "so it may name it");
			if (path.Types.Any(bound => BaseTypes(bound).Any(t => SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, type))))
				return $"the serialized property path \"{name}\" at {path.Where} names a field of {type.Name} or a type derived from it"
					+ (newName ? ", so it would find the member under its new name" : "");
		}
		return null;
	}

	public static string Relative(string root, string path) =>
		root.Length > 0 && Path.IsPathRooted(path) ? Path.GetRelativePath(root, path).Replace('\\', '/') : path;

	public static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
	{
		foreach (var type in ns.GetTypeMembers())
		{
			yield return type;
			foreach (var nested in Nested(type))
				yield return nested;
		}
		foreach (var child in ns.GetNamespaceMembers())
		{
			foreach (var type in AllTypes(child))
				yield return type;
		}
	}

	private static IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol type)
	{
		foreach (var nested in type.GetTypeMembers())
		{
			yield return nested;
			foreach (var deeper in Nested(nested))
				yield return deeper;
		}
	}
}
