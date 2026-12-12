using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

internal enum ModelTypeKind
{
	Class,
	Struct,
	Interface,
	Enum,
	Record,
}

internal sealed class ModelField
{
	public required string Name { get; init; }
	public required string TypeName { get; init; }
	public required string Access { get; init; }
	public bool IsStatic { get; init; }
	public bool IsConst { get; init; }
	public bool IsReadOnly { get; init; }
	public bool HasSerializeField { get; init; }
	public bool HasSerializeReference { get; init; }
	public bool HasNonSerialized { get; init; }
	public List<string> FormerNames { get; } = new();
	public string FilePath { get; init; } = "";
	public int Line { get; init; }
	public ModelType? DeclaringType { get; init; }
	public TypeSyntax? TypeSyntax { get; init; }

	public bool IsSerializedField => IsSerialized(IsStatic, IsConst, IsReadOnly, HasNonSerialized, Access == "public", HasSerializeField || HasSerializeReference);

	/// <summary>Unity's rule for a field it serializes; the modding API snapshot uses it too.</summary>
	public static bool IsSerialized(bool isStatic, bool isConst, bool isReadOnly, bool nonSerialized, bool isPublic, bool serializeField) =>
		!isStatic && !isConst && !isReadOnly && !nonSerialized && (isPublic || serializeField);
}

internal sealed class ModelProperty
{
	public required string Name { get; init; }
	public required string TypeName { get; init; }
	public required string Access { get; init; }
	public bool IsStatic { get; init; }
	public bool IsIndexer { get; init; }
	public bool IsOverride { get; init; }
	public bool HasGetter { get; init; }
	/// <summary>Has a set or init accessor, which PropertyInfo.SetValue can call.</summary>
	public bool HasSetter { get; init; }
	/// <summary>The set/init accessor's access (its own modifier, else the property's), or null.</summary>
	public string? SetterAccess { get; init; }
	/// <summary>The declared type, for binding; null for types the model builds by hand.</summary>
	public TypeSyntax? TypeSyntax { get; init; }
	public string FilePath { get; init; } = "";
	public int Line { get; init; }
	public ModelType? DeclaringType { get; init; }
}

internal sealed class ModelMethod
{
	public required string Name { get; init; }
	public required string Access { get; init; }
	public bool IsStatic { get; init; }
	public List<string> ParameterTypes { get; } = new();
	public bool IsGeneric { get; init; }
	public string FilePath { get; init; } = "";
}

internal sealed class ModelEnumMember
{
	public required string Name { get; init; }
	/// <summary>The initializer, or null when the value is implicit.</summary>
	public ExpressionSyntax? Initializer { get; init; }
	public int Line { get; init; }
}

internal sealed class ModelType
{
	public required string FullName { get; set; }
	public required string Namespace { get; init; }
	public required string SimpleName { get; init; }
	public ModelTypeKind Kind { get; init; }
	public bool IsSerializable { get; set; }
	public ModelType? Outer { get; init; }
	public string FilePath { get; set; } = "";
	/// <summary>What makes two declarations parts of one partial type: the
	/// assembly, the namespace and each containing type, with every generic
	/// type's arity (`Foo` and `Foo&lt;T&gt;` are two types).</summary>
	public string PartialKey { get; set; } = "";
	public List<string> BaseTypeNames { get; } = new();
	public List<ModelField> Fields { get; } = new();
	public List<ModelProperty> Properties { get; } = new();
	public List<ModelMethod> Methods { get; } = new();
	public List<ModelType> NestedTypes { get; } = new();
	public List<ModelEnumMember> EnumMembers { get; } = new();
	/// <summary>An enum's underlying type as written, or "int".</summary>
	public string EnumUnderlyingType { get; set; } = "int";

	public bool IsEnum => Kind == ModelTypeKind.Enum;
	public bool IsValueType => Kind is ModelTypeKind.Struct or ModelTypeKind.Enum;

	public override string ToString() => FullName;

	/// <summary>The full name without the namespace (`BasePart+PartTier`): what
	/// snapshots and allowlists name a first-party type by, so moving it to
	/// another namespace (H3) does not change them.</summary>
	public string NameWithoutNamespace => Namespace.Length == 0 ? FullName : FullName[(Namespace.Length + 1)..];
}

/// <summary>
/// A syntax-only model of the game's C# code. The game does not compile
/// outside Unity, and most checks only need names and declared types; a
/// corlib-only compilation binds the symbols save keys are built from
/// (Semantics).
/// </summary>
internal sealed class CodeModel
{
	private readonly Dictionary<string, ModelType> _byFullName = new(StringComparer.Ordinal);
	private ScriptAssemblies? _assemblies;
	private readonly Dictionary<string, List<ModelType>> _bySimpleName = new(StringComparer.Ordinal);
	private readonly List<ModelType> _types = new();
	private readonly Dictionary<string, string> _guidToScript = new(StringComparer.OrdinalIgnoreCase);
	private readonly HashSet<string> _unityComponents = new(StringComparer.Ordinal);
	private readonly List<string> _formerNameProblems = new();
	// The game's trees with a stand-in for Unity's attribute, to bind
	// [FormerlySerializedAs] as the compiler does (aliases, constants, another
	// namespace's attribute of the same name); kept apart from _compilation,
	// whose trees the checks read.
	private CSharpCompilation? _formerNameCompilation;
	private readonly Dictionary<SyntaxTree, SemanticModel> _formerNameModels = new();
	private CSharpCompilation? _compilation;
	private readonly Dictionary<SyntaxTree, SemanticModel> _semanticModels = new();

	public IReadOnlyList<ModelType> Types => _types;

	public IEnumerable<SyntaxTree> SyntaxTrees => _compilation?.SyntaxTrees ?? Enumerable.Empty<SyntaxTree>();
	/// <summary>[FormerlySerializedAs] attributes whose name is not a constant string.</summary>
	public IReadOnlyList<string> FormerNameProblems => _formerNameProblems;

	public const string FormerlySerializedAsType = "UnityEngine.Serialization.FormerlySerializedAsAttribute";

	/// <summary>
	/// The code's compilation with stand-ins for the Unity attributes that
	/// decide what Unity serializes ([SerializeField], [SerializeReference],
	/// [FormerlySerializedAs]), so their uses bind as the compiler binds them;
	/// other Unity types stay error types. Null without code.
	/// </summary>
	public CSharpCompilation? SymbolCompilation => _formerNameCompilation ??= _compilation?.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
		"namespace UnityEngine.Serialization { [System.AttributeUsage(System.AttributeTargets.Field, AllowMultiple = true)] "
		+ "public sealed class FormerlySerializedAsAttribute : System.Attribute { public FormerlySerializedAsAttribute(string oldName) { } } }\n"
		+ "namespace UnityEngine { public sealed class SerializeField : System.Attribute { } public sealed class SerializeReference : System.Attribute { } }",
		path: "UnityAttributeStandIns.cs"));
	public IReadOnlyDictionary<string, string> GuidToScript => _guidToScript;

	/// <summary>
	/// When set, every member name a check looks up, with the type it looks on
	/// ("" for any type) and the check that asked (Check).
	/// tools/format/RenameMembers reads it to refuse a rename that data would
	/// notice.
	/// </summary>
	public List<(string Check, string Type, string Name)>? Lookups { get; set; }

	/// <summary>The check that is running, for Lookups.</summary>
	public string Check { get; set; } = "";

	public void Record(ModelType? type, string name) => Lookups?.Add((Check, type?.FullName ?? "", name));

	public CodeModel()
	{
		// Unity's built-in component class names that can appear in level data
		// with a namespace prefix. They are resolved by Unity, not by us.
		foreach (var name in new[]
				 {
					 "Transform", "Camera", "BoxCollider", "SphereCollider", "CapsuleCollider",
					 "MeshCollider", "Rigidbody", "HingeJoint", "FixedJoint", "SpringJoint",
					 "CharacterJoint", "ConfigurableJoint", "ParticleSystem", "MeshRenderer",
					 "MeshFilter", "AudioSource", "Light", "Animation", "Animator",
					 "BoxCollider2D", "CircleCollider2D", "PolygonCollider2D", "EdgeCollider2D",
					 "SpriteRenderer", "Canvas", "CanvasGroup", "RectTransform", "LineRenderer",
					 "TrailRenderer", "Cloth", "WindZone", "Terrain", "TerrainCollider",
					 "SkinnedMeshRenderer", "TextMesh", "Projector", "LensFlare", "ReflectionProbe",
					 "CameraPreview", "MonoBehaviour", "Behaviour", "Component", "GameObject",
				 })
		{
			_unityComponents.Add(name);
		}
	}

	/// <param name="preprocessorSymbols">Defines to parse with; none by default
	/// (the player build's view). The save key site listing adds
	/// `UNITY_EDITOR`, so Editor-only code that saves keys is listed too.</param>
	/// <summary>The code under Assets/Scripts, or under `folder` (relative to
	/// root): FormerNames reads all of Assets, Editor and test code included.</summary>
	public static CodeModel Load(string root, List<string> problems, IEnumerable<string>? preprocessorSymbols = null, string folder = "Assets/Scripts")
	{
		var model = new CodeModel();
		var scriptsRoot = Path.Combine(root, folder);
		if (!Directory.Exists(scriptsRoot))
		{
			problems.Add($"Assets/Scripts: missing (are you at the repository root?)");
			return model;
		}

		var files = Directory.EnumerateFiles(scriptsRoot, "*.cs", SearchOption.AllDirectories)
			.OrderBy(p => p, StringComparer.Ordinal)
			.ToList();
		// Which assembly compiles each script, so that parts of a partial type
		// are only merged within one assembly, as the compiler does.
		model._assemblies = ScriptAssemblies.Load(root,
			Directory.EnumerateFiles(Path.Combine(root, "Assets"), "*.asm*", SearchOption.AllDirectories).Select(f => Relative(root, f)),
			problems);
		var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: preprocessorSymbols);
		var trees = new List<SyntaxTree>();
		foreach (var file in files)
		{
			string text;
			try
			{
				text = Sources.Read(file);
			}
			catch (Exception e)
			{
				problems.Add($"{Relative(root, file)}: cannot read: {e.Message}");
				continue;
			}

			trees.Add(Sources.Parse(text, options, file));
		}

		// The game does not compile without Unity, but names bind through
		// namespaces, usings and aliases like the compiler binds them, and what
		// the checks bind only needs corlib.
		model._compilation = CSharpCompilation.Create(
			"NameCheckGame",
			trees,
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		foreach (var tree in trees)
		{
			model.ParseCompilationUnit(root, tree.FilePath, tree.GetCompilationUnitRoot());
		}

		model.Index();
		// Snapshots, allowlists and messages name a type without its namespace,
		// so two types with the same name there would merge. The types they name
		// are enums (save keys, event and part snapshots) and Unity objects
		// (components level data and YAML name, scripts with reflection sites);
		// another type may share a name with nothing that keys it.
		foreach (var group in model._types.GroupBy(t => t.NameWithoutNamespace)
			.Where(g => g.Select(t => t.FullName).Distinct().Count() > 1 && g.Any(model.IsKeyed)))
		{
			problems.Add($"Assets/Scripts: {string.Join(" and ", group.Select(t => $"{t.FullName} ({t.FilePath})").Distinct().OrderBy(n => n, StringComparer.Ordinal))} "
				+ $"have the same name without their namespace, {group.Key}, which snapshots and allowlists use; rename one");
		}
		model.LoadScriptGuids(root);
		return model;
	}

	private readonly Dictionary<string, List<string>> _usingsByFile = new(StringComparer.Ordinal);

	private void ParseCompilationUnit(string root, string file, CompilationUnitSyntax unit)
	{
		_usingsByFile[Relative(root, file)] = unit.DescendantNodes()
			.OfType<UsingDirectiveSyntax>()
			.Where(u => u.Alias == null && u.StaticKeyword.IsKind(SyntaxKind.None) && u.Name != null)
			.Select(u => u.Name!.ToString())
			.ToList();
		foreach (var member in unit.Members)
		{
			switch (member)
			{
				case NamespaceDeclarationSyntax ns:
					ParseNamespace(root, file, ns.Name.ToString(), ns.Members);
					break;
				case FileScopedNamespaceDeclarationSyntax ns:
					ParseNamespace(root, file, ns.Name.ToString(), ns.Members);
					break;
				case TypeDeclarationSyntax type:
					ParseType(root, file, type, "", null);
					break;
				case EnumDeclarationSyntax en:
					ParseEnum(root, file, en, "", null);
					break;
			}
		}
	}

	private void ParseNamespace(string root, string file, string ns, SyntaxList<MemberDeclarationSyntax> members)
	{
		foreach (var member in members)
		{
			switch (member)
			{
				case NamespaceDeclarationSyntax nestedNs:
					ParseNamespace(root, file, $"{ns}.{nestedNs.Name}", nestedNs.Members);
					break;
				case FileScopedNamespaceDeclarationSyntax nestedNs:
					ParseNamespace(root, file, $"{ns}.{nestedNs.Name}", nestedNs.Members);
					break;
				case TypeDeclarationSyntax type:
					ParseType(root, file, type, ns, null);
					break;
				case EnumDeclarationSyntax en:
					ParseEnum(root, file, en, ns, null);
					break;
			}
		}
	}

	private void ParseType(
		string root,
		string file,
		TypeDeclarationSyntax syntax,
		string ns,
		ModelType? outer)
	{
		var name = syntax.Identifier.ValueText;
		var fullName = CombineName(ns, outer, name, plus: true);
		var kind = syntax switch
		{
			StructDeclarationSyntax => ModelTypeKind.Struct,
			InterfaceDeclarationSyntax => ModelTypeKind.Interface,
			RecordDeclarationSyntax => ModelTypeKind.Record,
			_ => ModelTypeKind.Class,
		};

		var type = new ModelType
		{
			FullName = fullName,
			Namespace = ns,
			SimpleName = name,
			Kind = kind,
			Outer = outer,
			FilePath = Relative(root, file),
			IsSerializable = HasAttribute(syntax.AttributeLists, "Serializable"),
		};

		// The parts of a partial type are one type: Unity and the checks see
		// its members and base types together, and its file is the one named
		// after it, which binds a component or ScriptableObject (H3g P slices).
		var relative = Relative(root, file);
		type.PartialKey = (outer?.PartialKey ?? (_assemblies?.Of(relative) ?? "") + "|" + ns) + "." + name
			+ "`" + (syntax.TypeParameterList?.Parameters.Count ?? 0);
		var merged = false;
		if (syntax.Modifiers.Any(SyntaxKind.PartialKeyword)
			&& _types.FirstOrDefault(t => t.PartialKey == type.PartialKey && !t.IsEnum) is { } existing)
		{
			if (Path.GetFileName(type.FilePath) == name + ".cs")
			{
				existing.FilePath = type.FilePath;
			}
			existing.IsSerializable |= type.IsSerializable;
			type = existing;
			merged = true;
		}

		foreach (var baseType in syntax.BaseList?.Types ?? default)
		{
			if (!type.BaseTypeNames.Contains(baseType.Type.ToString()))
			{
				type.BaseTypeNames.Add(baseType.Type.ToString());
			}
		}

		foreach (var member in syntax.Members)
		{
			switch (member)
			{
				case FieldDeclarationSyntax field:
					ParseField(type, field, Relative(root, file));
					break;
				case PropertyDeclarationSyntax property:
					var modelProperty = new ModelProperty
					{
						Name = property.Identifier.ValueText,
						TypeName = property.Type.ToString(),
						Access = AccessOf(property.Modifiers),
						IsStatic = property.Modifiers.Any(SyntaxKind.StaticKeyword),
						IsIndexer = false,
						IsOverride = property.Modifiers.Any(SyntaxKind.OverrideKeyword),
						HasGetter = HasGetter(property.AccessorList, property.ExpressionBody),
						HasSetter = HasSetter(property.AccessorList),
						SetterAccess = SetterAccess(property.AccessorList, property.Modifiers),
						TypeSyntax = property.Type,
						FilePath = Relative(root, file),
						Line = LineOf(property),
						DeclaringType = type,
					};
					type.Properties.Add(modelProperty);
					break;
				case IndexerDeclarationSyntax indexer:
					var modelIndexer = new ModelProperty
					{
						Name = "this[]",
						TypeName = indexer.Type.ToString(),
						Access = AccessOf(indexer.Modifiers),
						IsStatic = indexer.Modifiers.Any(SyntaxKind.StaticKeyword),
						IsIndexer = true,
						IsOverride = indexer.Modifiers.Any(SyntaxKind.OverrideKeyword),
						HasGetter = HasGetter(indexer.AccessorList, indexer.ExpressionBody),
						HasSetter = HasSetter(indexer.AccessorList),
						SetterAccess = SetterAccess(indexer.AccessorList, indexer.Modifiers),
						TypeSyntax = indexer.Type,
						FilePath = Relative(root, file),
						Line = LineOf(indexer),
						DeclaringType = type,
					};
					type.Properties.Add(modelIndexer);
					break;
				case MethodDeclarationSyntax method:
					var modelMethod = new ModelMethod
					{
						Name = method.Identifier.ValueText,
						Access = AccessOf(method.Modifiers),
						IsStatic = method.Modifiers.Any(SyntaxKind.StaticKeyword),
						IsGeneric = method.TypeParameterList != null,
						FilePath = Relative(root, file),
					};
					foreach (var parameter in method.ParameterList.Parameters)
					{
						modelMethod.ParameterTypes.Add(parameter.Type?.ToString() ?? "");
					}
					type.Methods.Add(modelMethod);
					break;
				case TypeDeclarationSyntax nested:
					var nestedType = ParseNestedType(root, file, nested, ns, type);
					type.NestedTypes.Add(nestedType);
					break;
				case EnumDeclarationSyntax nestedEnum:
					var nestedModel = ParseNestedEnum(root, file, nestedEnum, ns, type);
					type.NestedTypes.Add(nestedModel);
					break;
			}
		}

		if (!merged)
		{
			_types.Add(type);
		}
		_lastParsed = type;
	}

	// The type ParseType registered or merged into, for a nested type's outer.
	private ModelType? _lastParsed;

	private ModelType ParseNestedType(
		string root,
		string file,
		TypeDeclarationSyntax syntax,
		string ns,
		ModelType outer)
	{
		ParseType(root, file, syntax, ns, outer);
		return _lastParsed!;
	}

	private void ParseEnum(
		string root,
		string file,
		EnumDeclarationSyntax syntax,
		string ns,
		ModelType? outer)
	{
		var name = syntax.Identifier.ValueText;
		var type = new ModelType
		{
			FullName = CombineName(ns, outer, name, plus: true),
			Namespace = ns,
			SimpleName = name,
			Kind = ModelTypeKind.Enum,
			Outer = outer,
			FilePath = Relative(root, file),
			IsSerializable = HasAttribute(syntax.AttributeLists, "Serializable"),
		};
		foreach (var baseType in syntax.BaseList?.Types ?? default)
		{
			type.BaseTypeNames.Add(baseType.Type.ToString());
		}
		if (type.BaseTypeNames.Count > 0)
		{
			type.EnumUnderlyingType = type.BaseTypeNames[0];
		}
		// Values are evaluated only for the enums a check needs (EnumValues),
		// so an enum the checker cannot evaluate does not stop the others.
		foreach (var member in syntax.Members)
		{
			type.EnumMembers.Add(new ModelEnumMember
			{
				Name = member.Identifier.ValueText,
				Initializer = member.EqualsValue?.Value,
				Line = member.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
			});
		}
		_types.Add(type);
	}

	private static readonly Dictionary<string, (BigInteger Min, BigInteger Max)> EnumRanges = new(StringComparer.Ordinal)
	{
		["byte"] = (byte.MinValue, byte.MaxValue),
		["sbyte"] = (sbyte.MinValue, sbyte.MaxValue),
		["short"] = (short.MinValue, short.MaxValue),
		["ushort"] = (ushort.MinValue, ushort.MaxValue),
		["int"] = (int.MinValue, int.MaxValue),
		["uint"] = (uint.MinValue, uint.MaxValue),
		["long"] = (long.MinValue, long.MaxValue),
		["ulong"] = (ulong.MinValue, ulong.MaxValue),
	};

	/// <summary>
	/// The value of every member, as the compiler would assign it. Returns
	/// null and adds a problem when a value is not a literal, an implicit
	/// value, or out of range for the underlying type.
	/// </summary>
	public IReadOnlyList<(ModelEnumMember Member, BigInteger Value)>? EnumValues(ModelType type, List<string> problems)
	{
		var underlying = NormalizeTypeName(type.EnumUnderlyingType);
		if (!EnumRanges.TryGetValue(underlying, out var range))
		{
			problems.Add($"{type.FilePath}: cannot evaluate enum {type.NameWithoutNamespace}: unknown underlying type {type.EnumUnderlyingType}");
			return null;
		}
		var values = new List<(ModelEnumMember, BigInteger)>();
		BigInteger next = 0;
		foreach (var member in type.EnumMembers)
		{
			BigInteger value;
			if (member.Initializer == null)
			{
				value = next;
			}
			else if (LiteralValue(member.Initializer) is BigInteger literal)
			{
				value = literal;
			}
			else
			{
				problems.Add($"{type.FilePath}: cannot evaluate {type.NameWithoutNamespace}.{member.Name} = {member.Initializer}; use a number (line {member.Line})");
				return null;
			}
			if (value < range.Min || value > range.Max)
			{
				problems.Add($"{type.FilePath}: {type.NameWithoutNamespace}.{member.Name} = {value} is out of range for {underlying} (line {member.Line})");
				return null;
			}
			values.Add((member, value));
			next = value + 1;
		}
		return values;
	}

	private static BigInteger? LiteralValue(ExpressionSyntax expression)
	{
		return expression switch
		{
			LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NumericLiteralExpression) => literal.Token.Value switch
			{
				int i => i,
				uint u => u,
				long l => l,
				ulong ul => ul,
				_ => null,
			},
			PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression } negative => -LiteralValue(negative.Operand),
			ParenthesizedExpressionSyntax parenthesized => LiteralValue(parenthesized.Expression),
			_ => null,
		};
	}

	/// <summary>
	/// Resolves a type name as written in code, including nested names such
	/// as "UIEvent.Type" or "Ns.UIEvent.Type", from the type it is used in.
	/// </summary>
	public ModelType? ResolveQualifiedTypeName(string typeName, ModelType? context)
	{
		var normalized = NormalizeTypeName(typeName);
		var segments = normalized.Split('.', '+');
		if (segments.Length == 1)
		{
			return ResolveTypeName(normalized, context);
		}
		// The longest prefix that names a top-level type (with or without its
		// namespace, or through a using), then nested types for the rest.
		for (var split = segments.Length - 1; split >= 1; split--)
		{
			var head = string.Join('.', segments.Take(split));
			var candidates = new List<string> { head };
			if (context != null && context.Namespace.Length > 0)
			{
				candidates.Add(context.Namespace + "." + head);
			}
			if (context != null && _usingsByFile.TryGetValue(context.FilePath, out var usings))
			{
				candidates.AddRange(usings.Select(ns => ns + "." + head));
			}
			foreach (var candidate in candidates)
			{
				if (_byFullName.TryGetValue(candidate, out var outer) && outer.Outer == null &&
					Descend(outer, segments.Skip(split)) is { } found)
				{
					return found;
				}
			}
		}
		return null;
	}

	private static ModelType? Descend(ModelType type, IEnumerable<string> names)
	{
		ModelType? current = type;
		foreach (var name in names)
		{
			current = current?.NestedTypes.FirstOrDefault(t => t.SimpleName == name);
		}
		return current;
	}

	private ModelType ParseNestedEnum(
		string root,
		string file,
		EnumDeclarationSyntax syntax,
		string ns,
		ModelType outer)
	{
		ParseEnum(root, file, syntax, ns, outer);
		return _types[^1];
	}

	private void ParseField(ModelType type, FieldDeclarationSyntax syntax, string file)
	{
		var access = AccessOf(syntax.Modifiers);
		var isStatic = syntax.Modifiers.Any(SyntaxKind.StaticKeyword);
		var isConst = syntax.Modifiers.Any(SyntaxKind.ConstKeyword);
		var isReadOnly = syntax.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);
		var hasSerializeField = HasAttribute(syntax.AttributeLists, "SerializeField");
		var hasSerializeReference = HasAttribute(syntax.AttributeLists, "SerializeReference");
		var hasNonSerialized = HasAttribute(syntax.AttributeLists, "NonSerialized");
		var formerNames = GetFormerNames(syntax.AttributeLists, $"{file}: {type.FullName}");
		var typeName = syntax.Declaration.Type.ToString();

		foreach (var variable in syntax.Declaration.Variables)
		{
			var field = new ModelField
			{
				Name = variable.Identifier.ValueText,
				TypeName = typeName,
				TypeSyntax = syntax.Declaration.Type,
				Access = access,
				IsStatic = isStatic,
				IsConst = isConst,
				IsReadOnly = isReadOnly,
				HasSerializeField = hasSerializeField,
				HasSerializeReference = hasSerializeReference,
				HasNonSerialized = hasNonSerialized,
				FilePath = file,
				Line = LineOf(variable),
				DeclaringType = type,
			};
			field.FormerNames.AddRange(formerNames);
			type.Fields.Add(field);
		}
	}

	private void Index()
	{
		foreach (var type in _types)
		{
			_byFullName[type.FullName] = type;
			// Unity's serialized typeName uses '+' for nested types; accept the
			// C# spelling as well so a manually written file is easier to read.
			_byFullName[type.FullName.Replace('+', '.')] = type;
			if (!_bySimpleName.TryGetValue(type.SimpleName, out var list))
			{
				list = new List<ModelType>();
				_bySimpleName[type.SimpleName] = list;
			}
			list.Add(type);
		}
	}

	private void LoadScriptGuids(string root)
	{
		foreach (var meta in Directory.EnumerateFiles(Path.Combine(root, "Assets"), "*.cs.meta", SearchOption.AllDirectories))
		{
			var script = meta[..^5];
			string? guid = null;
			foreach (var line in File.ReadLines(meta))
			{
				if (line.StartsWith("guid: ", StringComparison.Ordinal))
				{
					guid = line[6..].Trim();
					break;
				}
			}
			if (guid != null)
			{
				_guidToScript[guid] = Relative(root, script);
			}
		}
	}

	// An enum, or a type whose model base chain ends at a Unity object.
	private bool IsKeyed(ModelType type)
	{
		if (type.IsEnum)
		{
			return true;
		}
		var last = BaseChain(type).Prepend(type).Last();
		return last.BaseTypeNames.Select(NormalizeTypeName).Any(name => name is "MonoBehaviour" or "ScriptableObject" or "Component" or "Behaviour"
			or "UnityEngine.MonoBehaviour" or "UnityEngine.ScriptableObject" or "UnityEngine.Component" or "UnityEngine.Behaviour");
	}

	private static bool InheritsFrom(INamedTypeSymbol type, INamedTypeSymbol? baseType)
	{
		for (var current = type.BaseType; current != null && baseType != null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current, baseType))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>The one type with this name without its namespace
	/// (`BasePart.PartTier` or `BasePart+PartTier`), or null.</summary>
	public ModelType? ByNameWithoutNamespace(string name)
	{
		var normalized = name.Replace('.', '+');
		var found = _byFullName.Values.Distinct().Where(t => t.NameWithoutNamespace == normalized).ToList();
		return found.Count == 1 ? found[0] : null;
	}

	public ModelType? ByFullName(string fullName)
	{
		if (_byFullName.TryGetValue(fullName, out var type))
		{
			return type;
		}
		return null;
	}

	public ModelType? BySimpleName(string simpleName)
	{
		return _bySimpleName.TryGetValue(simpleName, out var list) && list.Count > 0 ? list[0] : null;
	}

	/// <summary>The class Unity creates from a .cs file: a top-level type named like the file.</summary>
	public ModelType? TypeForScript(string scriptPath)
	{
		var name = Path.GetFileNameWithoutExtension(scriptPath);
		var candidates = _types.Where(t => t.FilePath == scriptPath).ToList();
		return candidates.FirstOrDefault(t => t.SimpleName == name && t.Outer == null)
			   ?? candidates.FirstOrDefault(t => t.Outer == null)
			   ?? candidates.FirstOrDefault();
	}

	public ModelField? FindSerializedField(ModelType type, string name)
	{
		Record(type, name);
		foreach (var current in BaseChain(type).Prepend(type))
		{
			foreach (var field in current.Fields)
			{
				if (!field.IsSerializedField)
				{
					continue;
				}
				if (field.Name == name || field.FormerNames.Contains(name, StringComparer.Ordinal))
				{
					return field;
				}
			}
		}
		return null;
	}

	public bool IsComponentType(ModelType type)
	{
		foreach (var current in BaseChain(type).Prepend(type))
		{
			if (current.SimpleName is "Component" or "Behaviour" or "MonoBehaviour")
			{
				return true;
			}
			if (current.BaseTypeNames.Any(b => NormalizeTypeName(b) is "Component" or "Behaviour" or "MonoBehaviour"))
			{
				return true;
			}
		}
		return false;
	}

	public bool HasSimpleName(string simpleName) => _bySimpleName.ContainsKey(simpleName);

	public IReadOnlyList<ModelType> AllSimpleName(string simpleName) =>
		_bySimpleName.TryGetValue(simpleName, out var list) ? list : Array.Empty<ModelType>();

	public bool IsUnityType(string typeName)
	{
		return _unityComponents.Contains(typeName);
	}

	public ModelType? ResolveTypeName(string typeName, ModelType? context = null)
	{
		var normalized = NormalizeTypeName(typeName);
		if (normalized.Length == 0)
		{
			return null;
		}
		if (_byFullName.TryGetValue(normalized, out var exact))
		{
			return exact;
		}

		var last = normalized.Split('.', '+').Last();
		if (context != null)
		{
			// A field declared on a type sees that type's nested types first
			// (and its outers' nested types).
			for (var current = context; current != null; current = current.Outer)
			{
				var nested = current.NestedTypes.FirstOrDefault(t => t.SimpleName == last);
				if (nested != null)
				{
					return nested;
				}
			}
			var sameNamespace = _types
				.Where(t => t.SimpleName == last && t.Namespace == context.Namespace)
				.OrderBy(t => t.Outer == null ? 0 : 1)
				.ThenBy(t => t.FullName, StringComparer.Ordinal)
				.FirstOrDefault();
			if (sameNamespace != null)
			{
				return sameNamespace;
			}
		}

		if (_bySimpleName.TryGetValue(last, out var list) && list.Count > 0)
		{
			// Prefer a type in the global namespace, then the first one in a
			// stable order. The game has a few duplicate simple names.
			return list.OrderBy(t => t.Namespace.Length == 0 ? 0 : 1)
				.ThenBy(t => t.FullName, StringComparer.Ordinal)
				.First();
		}
		return null;
	}

	/// <summary>The type name as Unity/reflection would show it, or the syntax text.</summary>
	public string DisplayTypeName(string typeName)
	{
		var type = ResolveTypeName(typeName);
		return type?.FullName ?? NormalizeTypeName(typeName);
	}

	public ModelField? FindField(ModelType type, string name)
	{
		Record(type, name);
		var visited = new HashSet<string>(StringComparer.Ordinal);
		for (var current = type; current != null; current = ResolveBaseClass(current))
		{
			if (!visited.Add(current.FullName))
			{
				break;
			}
			foreach (var field in current.Fields)
			{
				// Private fields declared in a base class are not found by
				// GetField(Instance|Public|NonPublic); private fields of the
				// type itself are. A const is static.
				if (!field.IsStatic && !field.IsConst && field.Name == name &&
					(current == type || field.Access != "private"))
				{
					return field;
				}
			}
		}
		return null;
	}

	/// <summary>
	/// The game type a field holds (its element type with element), bound
	/// like the compiler binds it: null when it is not a game type, such as a
	/// Unity type or one this compilation cannot see; bound is whether the
	/// syntax bound to a game type at all.
	/// </summary>
	public ModelType? FieldType(ModelField field, bool element, out bool bound)
	{
		bound = false;
		var syntax = field.TypeSyntax;
		if (element)
		{
			syntax = syntax switch
			{
				ArrayTypeSyntax array => array.ElementType,
				GenericNameSyntax { TypeArgumentList.Arguments.Count: 1 } generic => generic.TypeArgumentList.Arguments[0],
				QualifiedNameSyntax { Right: GenericNameSyntax { TypeArgumentList.Arguments.Count: 1 } generic } => generic.TypeArgumentList.Arguments[0],
				_ => syntax,
			};
		}
		if (BindType(syntax) is not INamedTypeSymbol { TypeKind: not TypeKind.Error } symbol || !symbol.Locations.Any(l => l.IsInSource))
		{
			return null;
		}
		bound = true;
		return ByFullName(ModelName(symbol.OriginalDefinition));
	}

	/// <summary>The model type of a type symbol declared in the game's code.</summary>
	public ModelType? FromSymbol(ITypeSymbol? symbol) =>
		symbol is INamedTypeSymbol { TypeKind: not TypeKind.Error } named && named.Locations.Any(l => l.IsInSource)
			? ByFullName(ModelName(named.OriginalDefinition))
			: null;

	private static string ModelName(INamedTypeSymbol type) =>
		type.ContainingType != null ? ModelName(type.ContainingType) + "+" + type.Name
		: type.ContainingNamespace.IsGlobalNamespace ? type.Name : type.ContainingNamespace.ToDisplayString() + "." + type.Name;

	private ITypeSymbol? BindType(TypeSyntax? syntax)
	{
		if (syntax == null || _compilation == null)
		{
			return null;
		}
		return SemanticModelFor(syntax.SyntaxTree).GetTypeInfo(syntax).Type;
	}

	/// <summary>
	/// The semantic model of one of SyntaxTrees, bound with corlib only: game
	/// types, members and constants resolve, Unity types are error types.
	/// </summary>
	public SemanticModel? Semantics(SyntaxTree tree) =>
		_compilation != null && _compilation.ContainsSyntaxTree(tree) ? SemanticModelFor(tree) : null;

	private SemanticModel SemanticModelFor(SyntaxTree tree)
	{
		if (!_semanticModels.TryGetValue(tree, out var semantic))
		{
			semantic = _compilation!.GetSemanticModel(tree);
			_semanticModels[tree] = semantic;
		}
		return semantic;
	}

	public ModelProperty? FindProperty(ModelType type, string name)
	{
		Record(type, name);
		var visited = new HashSet<string>(StringComparer.Ordinal);
		for (var current = type; current != null; current = ResolveBaseClass(current))
		{
			if (!visited.Add(current.FullName))
			{
				break;
			}
			foreach (var property in current.Properties)
			{
				if (!property.IsStatic && !property.IsIndexer && property.Name == name &&
					(current == type || property.Access != "private"))
				{
					return property;
				}
			}
		}
		return null;
	}

	public IReadOnlyList<ModelMethod> FindMethods(ModelType type, string name)
	{
		return FindMethods(type, name, publicOnly: false);
	}

	private IReadOnlyList<ModelMethod> FindMethods(ModelType type, string name, bool publicOnly)
	{
		Record(type, name);
		var result = new List<ModelMethod>();
		var visited = new HashSet<string>(StringComparer.Ordinal);
		for (var current = type; current != null; current = ResolveBaseClass(current))
		{
			if (!visited.Add(current.FullName))
			{
				break;
			}
			result.AddRange(current.Methods.Where(m => m.Name == name && !m.IsStatic &&
													   (!publicOnly || m.Access == "public")));
		}
		return result;
	}

	/// <summary>
	/// What Type.GetMethod(name) sees. An override or a new member with the
	/// same signature replaces the base method; the remaining distinct
	/// overloads make GetMethod(name) throw AmbiguousMatchException.
	/// </summary>
	public IReadOnlyList<ModelMethod> FindPublicMethods(ModelType type, string name)
	{
		Record(type, name);
		var result = new List<ModelMethod>();
		var signatures = new HashSet<string>(StringComparer.Ordinal);
		var visited = new HashSet<string>(StringComparer.Ordinal);
		for (var current = type; current != null; current = ResolveBaseClass(current))
		{
			if (!visited.Add(current.FullName))
			{
				break;
			}
			foreach (var method in current.Methods.Where(m => m.Name == name && m.Access == "public"))
			{
				var signature = string.Join(",", method.ParameterTypes.Select(t => ReflectionTypeName(t, type)));
				if (signatures.Add(signature))
				{
					result.Add(method);
				}
			}
		}
		return result;
	}

	/// <summary>The full name reflection would report for a syntax type.</summary>
	public string ReflectionTypeName(string syntax, ModelType? context = null)
	{
		var text = NormalizeTypeName(syntax);
		var genericStart = text.IndexOf('<');
		if (genericStart >= 0)
		{
			var outer = text[..genericStart];
			var inner = text[(genericStart + 1)..^1];
			var outerName = outer switch
			{
				"List" => "System.Collections.Generic.List",
				"IList" => "System.Collections.Generic.IList",
				"Dictionary" => "System.Collections.Generic.Dictionary",
				_ => outer,
			};
			return $"{outerName}<{ReflectionTypeName(inner, context)}>";
		}
		if (text.EndsWith("[]", StringComparison.Ordinal))
		{
			return ReflectionTypeName(text[..^2], context) + "[]";
		}
		return text switch
		{
			"int" => "System.Int32",
			"uint" => "System.UInt32",
			"long" => "System.Int64",
			"ulong" => "System.UInt64",
			"short" => "System.Int16",
			"ushort" => "System.UInt16",
			"byte" => "System.Byte",
			"sbyte" => "System.SByte",
			"float" => "System.Single",
			"double" => "System.Double",
			"bool" => "System.Boolean",
			"string" => "System.String",
			"char" => "System.Char",
			"decimal" => "System.Decimal",
			"object" => "System.Object",
			"void" => "System.Void",
			_ => ResolveTypeName(text, context)?.FullName ?? text,
		};
	}

	public bool HasMethodAnywhere(string name)
	{
		Record(null, name);
		return _types.Any(t => t.Methods.Any(m => m.Name == name && !m.IsStatic));
	}

	public ModelType? ResolveBaseClass(ModelType type)
	{
		foreach (var baseName in type.BaseTypeNames)
		{
			var resolved = ResolveTypeName(baseName, type);
			if (resolved != null && resolved.Kind is ModelTypeKind.Class or ModelTypeKind.Record &&
				resolved.FullName != type.FullName)
			{
				return resolved;
			}
		}
		return null;
	}

	public IEnumerable<ModelType> BaseChain(ModelType type)
	{
		var visited = new HashSet<string>(StringComparer.Ordinal);
		for (var current = ResolveBaseClass(type); current != null; current = ResolveBaseClass(current))
		{
			if (!visited.Add(current.FullName))
			{
				yield break;
			}
			yield return current;
		}
	}

	/// <summary>The element type of a serialized array/list, or the type itself.</summary>
	public string ElementTypeName(string typeName)
	{
		var normalized = NormalizeTypeName(typeName);
		if (normalized.EndsWith("[]", StringComparison.Ordinal))
		{
			return normalized[..^2];
		}
		var genericStart = normalized.IndexOf('<');
		if (genericStart >= 0 && normalized.EndsWith('>'))
		{
			var outer = normalized[..genericStart];
			if (outer is "List" or "IList" or "System.Collections.Generic.List" or
				"System.Collections.Generic.IList" or "IEnumerable" or "System.Collections.Generic.IEnumerable")
			{
				return normalized[(genericStart + 1)..^1].Trim();
			}
		}
		return normalized;
	}

	public static string NormalizeTypeName(string typeName)
	{
		var text = typeName.Trim();
		text = text.Replace("global::", "", StringComparison.Ordinal);
		text = text.Replace("?", "", StringComparison.Ordinal);
		while (text.StartsWith('(') && text.EndsWith(')'))
		{
			text = text[1..^1].Trim();
		}
		// Drop tuple element names.
		if (text.Contains(' ') && text.Contains('<'))
		{
			text = text[..text.IndexOf(' ')] + text[(text.IndexOf(' ') + 1)..];
		}
		return text;
	}

	private static string CombineName(string ns, ModelType? outer, string name, bool plus)
	{
		if (outer != null)
		{
			return outer.FullName + (plus ? "+" : ".") + name;
		}
		return ns.Length == 0 ? name : ns + "." + name;
	}

	private static string AccessOf(SyntaxTokenList modifiers)
	{
		// Only "private" is hidden from derived classes by reflection;
		// private protected members are returned for them.
		if (modifiers.Any(SyntaxKind.PublicKeyword)) return "public";
		if (modifiers.Any(SyntaxKind.PrivateKeyword) && modifiers.Any(SyntaxKind.ProtectedKeyword)) return "private protected";
		if (modifiers.Any(SyntaxKind.PrivateKeyword)) return "private";
		if (modifiers.Any(SyntaxKind.ProtectedKeyword) && modifiers.Any(SyntaxKind.InternalKeyword)) return "protected internal";
		if (modifiers.Any(SyntaxKind.ProtectedKeyword)) return "protected";
		if (modifiers.Any(SyntaxKind.InternalKeyword)) return "internal";
		return "private";
	}

	private static bool HasAttribute(SyntaxList<AttributeListSyntax> lists, string shortName)
	{
		return lists.SelectMany(l => l.Attributes).Any(a => IsAttribute(a, shortName));
	}

	private static bool HasSetter(AccessorListSyntax? accessors)
	{
		return accessors != null && accessors.Accessors.Any(a =>
			a.IsKind(SyntaxKind.SetAccessorDeclaration) || a.IsKind(SyntaxKind.InitAccessorDeclaration));
	}

	private static bool HasGetter(AccessorListSyntax? accessors, ArrowExpressionClauseSyntax? expressionBody)
	{
		return accessors == null ? expressionBody != null : accessors.Accessors.Any(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
	}

	private static string? SetterAccess(AccessorListSyntax? accessors, SyntaxTokenList propertyModifiers)
	{
		var setter = accessors?.Accessors.FirstOrDefault(a =>
			a.IsKind(SyntaxKind.SetAccessorDeclaration) || a.IsKind(SyntaxKind.InitAccessorDeclaration));
		if (setter == null)
		{
			return null;
		}
		return AccessOf(setter.Modifiers.Count > 0 ? setter.Modifiers : propertyModifiers);
	}

	private static int LineOf(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

	// The names of the [FormerlySerializedAs] attributes in the lists: the
	// ones that bind to Unity's attribute, through usings and aliases, with
	// their constant argument.
	private List<string> GetFormerNames(SyntaxList<AttributeListSyntax> lists, string member)
	{
		var names = new List<string>();
		foreach (var attribute in lists.SelectMany(l => l.Attributes))
		{
			// Bind only the attributes whose written name could be it: its own
			// name, or a using alias of the file.
			var written = RightmostName(attribute.Name);
			var unit = attribute.SyntaxTree.GetCompilationUnitRoot();
			if (written is not ("FormerlySerializedAs" or "FormerlySerializedAsAttribute") &&
				!unit.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(u => u.Alias?.Name.Identifier.ValueText == written))
			{
				continue;
			}
			if (_compilation == null || !_compilation.ContainsSyntaxTree(attribute.SyntaxTree))
			{
				continue;
			}
			if (!_formerNameModels.TryGetValue(attribute.SyntaxTree, out var semantic))
			{
				semantic = SymbolCompilation!.GetSemanticModel(attribute.SyntaxTree);
				_formerNameModels[attribute.SyntaxTree] = semantic;
			}
			var info = semantic.GetSymbolInfo(attribute);
			if (!(info.Symbol != null ? new[] { info.Symbol } : info.CandidateSymbols.AsEnumerable())
				.Any(symbol => symbol.ContainingType?.ToDisplayString() == FormerlySerializedAsType))
			{
				continue;
			}
			var argument = attribute.ArgumentList?.Arguments.FirstOrDefault();
			var value = argument == null ? default : semantic.GetConstantValue(argument.Expression);
			if (value.HasValue && value.Value is string text)
			{
				names.Add(text);
			}
			else
			{
				_formerNameProblems.Add($"{member} has a [FormerlySerializedAs] whose name is not a constant string (line {LineOf(attribute)})");
			}
		}
		return names;
	}

	/// <summary>
	/// Whether an attribute is written as `shortName` or `shortNameAttribute`,
	/// as the compiler resolves it. Stripping a trailing "Attribute" from the
	/// written name instead would read [XmlAttribute] as [Xml].
	/// </summary>
	public static bool IsAttribute(AttributeSyntax attribute, string shortName)
	{
		var last = RightmostName(attribute.Name);
		return last == shortName || last == shortName + "Attribute";
	}

	/// <summary>The written type name without its qualifier (`global::`, namespaces).</summary>
	private static string RightmostName(NameSyntax name) => name switch
	{
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
		AliasQualifiedNameSyntax aliased => aliased.Name.Identifier.ValueText,
		SimpleNameSyntax simple => simple.Identifier.ValueText,
		_ => name.ToString(),
	};

	public static string Relative(string root, string path)
	{
		var relative = Path.GetRelativePath(root, path);
		return relative.Replace(Path.DirectorySeparatorChar, '/');
	}
}
