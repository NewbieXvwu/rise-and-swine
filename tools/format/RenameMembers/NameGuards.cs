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

	// namecheck's check names (tools/namecheck/Program.cs, CheckAll).
	public const string LevelData = "level data";
	public const string Yaml = "prefab, scene and asset YAML";
	public const string Animation = "animation clips";

	// The methods Unity calls by name on a MonoBehaviour, ScriptableObject,
	// Editor or EditorWindow. Renaming one stops the call; renaming to one
	// starts it.
	private static readonly HashSet<string> UnityMessages = new(StringComparer.Ordinal)
	{
		"Awake", "Start", "Update", "FixedUpdate", "LateUpdate", "OnEnable", "OnDisable", "OnDestroy", "OnValidate", "Reset",
		"OnApplicationFocus", "OnApplicationPause", "OnApplicationQuit", "OnLevelWasLoaded",
		"OnTriggerEnter", "OnTriggerExit", "OnTriggerStay", "OnCollisionEnter", "OnCollisionExit", "OnCollisionStay",
		"OnTriggerEnter2D", "OnTriggerExit2D", "OnTriggerStay2D", "OnCollisionEnter2D", "OnCollisionExit2D", "OnCollisionStay2D",
		"OnControllerColliderHit", "OnJointBreak", "OnJointBreak2D", "OnParticleCollision", "OnParticleTrigger", "OnParticleSystemStopped",
		"OnParticleUpdateJobScheduled", "OnBecameVisible", "OnBecameInvisible", "OnWillRenderObject", "OnPreCull", "OnPreRender",
		"OnPostRender", "OnRenderObject", "OnRenderImage", "OnGUI", "OnDrawGizmos", "OnDrawGizmosSelected",
		"OnMouseDown", "OnMouseDrag", "OnMouseEnter", "OnMouseExit", "OnMouseOver", "OnMouseUp", "OnMouseUpAsButton",
		"OnAnimatorIK", "OnAnimatorMove", "OnAudioFilterRead", "OnTransformChildrenChanged", "OnTransformParentChanged",
		"OnBeforeTransformParentChanged", "OnRectTransformDimensionsChange", "OnCanvasGroupChanged", "OnCanvasHierarchyChanged",
		"OnDidApplyAnimationProperties", "OnServerInitialized", "OnConnectedToServer", "OnDisconnectedFromServer",
		"OnInspectorGUI", "OnSceneGUI", "OnHeaderGUI", "OnPreviewGUI", "HasPreviewGUI", "OnFocus", "OnLostFocus",
		"OnHierarchyChange", "OnProjectChange", "OnSelectionChange", "OnInspectorUpdate", "CreateGUI", "OnBeforeSerialize",
		"OnAfterDeserialize", "OnStateEnter", "OnStateExit", "OnStateUpdate", "OnStateMove", "OnStateIK",
		"OnStateMachineEnter", "OnStateMachineExit",
	};

	// Calls that find a member by a string: reflection, Unity's messages,
	// Invoke and string coroutines.
	private static readonly HashSet<string> ByName = new(StringComparer.Ordinal)
	{
		"GetField", "GetProperty", "GetMethod", "GetMember", "GetEvent", "GetNestedType", "InvokeMember", "GetRuntimeField",
		"GetRuntimeProperty", "GetRuntimeMethod", "GetRuntimeEvent", "SendMessage", "SendMessageUpwards", "BroadcastMessage",
		"Invoke", "InvokeRepeating", "CancelInvoke", "IsInvoking", "StartCoroutine", "StopCoroutine", "FindProperty",
		"FindPropertyRelative", "SetMethod",
	};

	// Serializers that write member names: their roots and every type their
	// members reach are left alone.
	private static readonly HashSet<string> Serializers = new(StringComparer.Ordinal)
	{
		"UnityEngine.JsonUtility", "UnityEditor.EditorJsonUtility", "Newtonsoft.Json.JsonConvert", "Newtonsoft.Json.JsonSerializer",
		"System.Xml.Serialization.XmlSerializer", "System.Runtime.Serialization.Formatters.Binary.BinaryFormatter",
		"System.Runtime.Serialization.DataContractSerializer", "System.Runtime.Serialization.Json.DataContractJsonSerializer",
	};

	// Worked out once per set of compilations.
	private (CSharpCompilation For, Dictionary<INamedTypeSymbol, string> Types)? _serialized;
	private (object For, List<INamedTypeSymbol> Types)? _allTypes;

	// Why the member cannot be renamed as asked, or null. compilations are
	// all the projects before the renames; root is where paths are shown from.
	// With probe (RenameMembers list), New is a placeholder and only what the
	// old name decides is checked.
	public string? Check(MemberRename rename, ISymbol symbol, IReadOnlyDictionary<string, CSharpCompilation> compilations, string root, bool probe = false)
	{
		return Scope(symbol)
			?? Kind(symbol)
			?? Unity(rename, symbol, probe)
			?? Serialization(symbol, compilations[rename.Assembly], root)
			?? Data(rename, symbol, compilations, probe)
			?? Strings(rename, compilations, root, probe);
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

	private static string? Unity(MemberRename rename, ISymbol symbol, bool probe)
	{
		var unityObject = DerivesFrom(symbol.ContainingType, "UnityEngine.Object");
		if (symbol is IMethodSymbol && unityObject)
		{
			if (UnityMessages.Contains(rename.Old))
				return $"Unity calls {rename.Old} by its name on {symbol.ContainingType.Name}";
			if (!probe && UnityMessages.Contains(rename.New))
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
		if (HasAttribute(field, "System.NonSerializedAttribute"))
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
	private string? Serialization(ISymbol symbol, CSharpCompilation compilation, string root)
	{
		if (symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ContainingNamespace?.ToDisplayString() is
			"System.Xml.Serialization" or "Newtonsoft.Json" or "System.Runtime.Serialization") is { } attribute)
			return $"[{attribute.AttributeClass!.Name}] gives a serializer its name";
		if (symbol is not (IFieldSymbol or IPropertySymbol))
			return null;
		if (_serialized?.For != compilation)
			_serialized = (compilation, SerializedTypes(compilation, root));
		return _serialized.Value.Types.TryGetValue(symbol.ContainingType.OriginalDefinition, out var where)
			? $"a serializer writes {symbol.ContainingType.Name}'s members by name ({where})" : null;
	}

	// The source types a serializer call reaches: the types it is given
	// (type arguments, typeof, the static type of the object) and the types of
	// their fields and properties, recursively.
	private static Dictionary<INamedTypeSymbol, string> SerializedTypes(CSharpCompilation compilation, string root)
	{
		var found = new Dictionary<INamedTypeSymbol, string>(SymbolEqualityComparer.Default);
		var queue = new Queue<(ITypeSymbol Type, string Where)>();
		foreach (var tree in compilation.SyntaxTrees)
		{
			var text = tree.GetText().ToString();
			if (!Serializers.Any(s => text.Contains(s[(s.LastIndexOf('.') + 1)..], StringComparison.Ordinal)))
				continue;
			var model = compilation.GetSemanticModel(tree);
			foreach (var node in tree.GetRoot().DescendantNodes().Where(n => n is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax))
			{
				var operation = model.GetOperation(node);
				var (method, arguments) = operation switch
				{
					IInvocationOperation invocation => (invocation.TargetMethod, invocation.Arguments),
					IObjectCreationOperation creation => (creation.Constructor, creation.Arguments),
					_ => (null, default),
				};
				if (method == null || !Serializers.Contains(method.ContainingType.ToDisplayString()))
					continue;
				var where = $"{Relative(root, tree.FilePath)}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
				foreach (var argument in method.TypeArguments)
					queue.Enqueue((argument, where));
				foreach (var argument in arguments)
				{
					var value = argument.Value is IConversionOperation conversion ? conversion.Operand : argument.Value;
					if (value is ITypeOfOperation typeOf)
						queue.Enqueue((typeOf.TypeOperand, where));
					else if (value.Type != null)
						queue.Enqueue((value.Type, where));
				}
			}
		}
		while (queue.Count > 0)
		{
			var (type, where) = queue.Dequeue();
			switch (type)
			{
				case IArrayTypeSymbol array:
					queue.Enqueue((array.ElementType, where));
					continue;
				case INamedTypeSymbol named:
					foreach (var argument in named.TypeArguments)
						queue.Enqueue((argument, where));
					var definition = named.OriginalDefinition;
					if (!definition.Locations.Any(l => l.IsInSource) || !found.TryAdd(definition, where))
						continue;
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
		return found;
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
		bool Here((string Check, string Type, string Name) lookup) =>
			family.Contains(lookup.Type) || (lookup.Type.Length == 0 && symbol is IMethodSymbol);
		var checks = Lookups.Where(l => l.Name == rename.Old && Here(l)).Select(l => l.Check).Distinct().ToList();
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
		if (probe)
			return null;
		var taken = Lookups.FirstOrDefault(l => l.Name == rename.New && (family.Contains(l.Type) || l.Type.Length == 0));
		if (taken.Name != null)
			return $"namecheck looks up `{rename.New}` on {(taken.Type.Length == 0 ? "any type" : taken.Type)} in {taken.Check}; data would find the member under its new name";
		return null;
	}

	// The type, its base types and the types derived from it, in namecheck's naming.
	private HashSet<string> Family(INamedTypeSymbol type, IReadOnlyDictionary<string, CSharpCompilation> compilations)
	{
		var family = new HashSet<string>(StringComparer.Ordinal);
		for (var current = type; current != null; current = current.BaseType)
			family.Add(ModelName(current.OriginalDefinition));
		if (_allTypes?.For != compilations)
			_allTypes = (compilations, compilations.Values.SelectMany(c => AllTypes(c.Assembly.GlobalNamespace)).ToList());
		foreach (var other in _allTypes.Value.Types)
		{
			for (var current = other.BaseType; current != null; current = current.BaseType)
			{
				if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, type.OriginalDefinition))
					family.Add(ModelName(other));
			}
		}
		return family;
	}

	// A string that may name the member: the old name as any string literal
	// in any assembly (reflection, Invoke, SendMessage and tests reach private
	// members that way), or the new name given to a call that finds members by
	// name or to an attribute.
	private static string? Strings(MemberRename rename, IReadOnlyDictionary<string, CSharpCompilation> compilations, string root, bool probe)
	{
		foreach (var tree in compilations.Values.SelectMany(c => c.SyntaxTrees).Distinct())
		{
			var text = tree.GetText().ToString();
			if (!text.Contains(rename.Old, StringComparison.Ordinal) && !text.Contains(rename.New, StringComparison.Ordinal))
				continue;
			foreach (var literal in tree.GetRoot().DescendantNodes().OfType<LiteralExpressionSyntax>().Where(l => l.IsKind(SyntaxKind.StringLiteralExpression)))
			{
				var value = literal.Token.ValueText;
				var where = $"{Relative(root, tree.FilePath)}:{literal.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
				if (value == rename.Old)
					return $"the string \"{value}\" at {where} may name it (reflection, Invoke, SendMessage or a test)";
				if (!probe && value == rename.New && (literal.Ancestors().Any(a => a is AttributeSyntax)
					|| literal.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault() is { } call && ByName.Contains(CalledName(call))))
					return $"the string \"{value}\" at {where} looks a member up by the new name";
			}
		}
		return null;
	}

	private static string CalledName(InvocationExpressionSyntax call) => call.Expression switch
	{
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		SimpleNameSyntax name => name.Identifier.ValueText,
		MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
		_ => "",
	};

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
