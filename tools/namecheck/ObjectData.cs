using System.Buffers.Binary;
using System.Text;

namespace NameCheck;

/// <summary>
/// The indent-based text format that <c>ObjectDeserializer</c> reads. Before
/// this, <c>LevelLoader</c> wraps each object tree in a length-prefixed binary
/// blob whose first line is "GameObject &lt;name&gt;".
/// </summary>
internal sealed class ObjectDataFile
{
	public required string Path { get; init; }
	public List<ObjectNode> Payloads { get; } = new();
}

internal sealed class ObjectNode
{
	public required string Text { get; init; }
	public int Indent { get; init; }
	public List<ObjectNode> Children { get; } = new();
}

internal sealed class ObjectDataCheck
{
	private readonly string _root;
	private readonly CodeModel _model;
	private readonly Config _config;
	private readonly List<string> _problems;
	private readonly HashSet<(string Path, string Component, string Member)> _reported = new();
	private readonly HashSet<(string Component, string Member)> _unresolved = new();
	private readonly Dictionary<(string Component, string Member), string> _unresolvedExample = new();

	internal static readonly HashSet<string> IgnoredByDeserializer = new(StringComparer.Ordinal)
	{
		"m_ObjectHideFlags", "m_EditorHideFlags", "m_Name", "m_PrefabParentObject",
		"m_PrefabInternal", "m_GameObject", "m_EditorClassIdentifier", "m_Script",
		"m_Mesh", "m_ConnectedBody", "m_RootOrder", "m_Mass",
	};

	private static readonly HashSet<string> UnityBehaviourTypes = new(StringComparer.Ordinal)
	{
		"Camera", "Light", "AudioSource", "Animation", "Animator", "Canvas", "CanvasGroup",
		"MonoBehaviour", "Behaviour", "Terrain", "WindZone", "Cloth", "Projector",
		"LensFlare", "ReflectionProbe",
	};

	private static readonly HashSet<string> UnityTypes = new(StringComparer.Ordinal)
	{
		"Transform", "Camera", "BoxCollider", "SphereCollider", "CapsuleCollider",
		"MeshCollider", "Rigidbody", "HingeJoint", "FixedJoint", "SpringJoint",
		"CharacterJoint", "ConfigurableJoint", "ParticleSystem", "MeshRenderer",
		"MeshFilter", "AudioSource", "Light", "Animation", "Animator",
		"BoxCollider2D", "CircleCollider2D", "PolygonCollider2D", "EdgeCollider2D",
		"SpriteRenderer", "Canvas", "CanvasGroup", "RectTransform", "LineRenderer",
		"TrailRenderer", "Cloth", "WindZone", "Terrain", "TerrainCollider",
		"SkinnedMeshRenderer", "TextMesh", "Projector", "LensFlare", "ReflectionProbe",
		"GameObject", "Material", "Texture2D", "Sprite", "Mesh", "AudioClip",
		"Vector2", "Vector3", "Vector4", "Quaternion", "Color", "Rect", "Bounds",
		"Keyframe", "AnimationCurve", "LayerMask", "Behaviour", "MonoBehaviour",
		"ScriptableObject", "Component",
	};

	public ObjectDataCheck(string root, CodeModel model, Config config, List<string> problems)
	{
		_root = root;
		_model = model;
		_config = config;
		_problems = problems;
	}

	public IReadOnlyDictionary<(string Component, string Member), string> Unresolved => _unresolvedExample;

	/// <summary>
	/// A member the level data sets on a component (not inside one of its
	/// values), as ObjectDeserializer resolves the name: its declaration, the
	/// component types the data names when it sets it, and the data files.
	/// LevelInitReads checks initializers against these.
	/// </summary>
	internal sealed class SetMember
	{
		public required ModelType Declaring { get; init; }
		public required string Name { get; init; }
		public bool IsProperty { get; init; }
		public SortedSet<string> Components { get; } = new(StringComparer.Ordinal);
		public SortedSet<string> Files { get; } = new(StringComparer.Ordinal);
	}

	/// <summary>Keyed by the declaring type's full name and the member's name.</summary>
	public Dictionary<(string Declaring, string Name), SetMember> SetMembers { get; } = new();

	/// <summary>The game's component types the level data names, with the data files.</summary>
	public Dictionary<ModelType, SortedSet<string>> NamedComponents { get; } = new();

	public void Run()
	{
		LevelDataNames.Check(_model, _config, _problems);
		foreach (var file in EnumerateDataFiles())
		{
			var data = Read(file);
			if (data == null)
			{
				continue;
			}
			var relative = CodeModel.Relative(_root, file);
			foreach (var payload in data.Payloads)
			{
				CheckPayload(relative, payload);
			}
		}
	}

	private IEnumerable<string> EnumerateDataFiles()
	{
		var assets = Path.Combine(_root, "Assets");
		if (!Directory.Exists(assets))
		{
			yield break;
		}
		foreach (var file in Directory.EnumerateFiles(assets, "*.bytes", SearchOption.AllDirectories)
					 .OrderBy(p => p, StringComparer.Ordinal))
		{
			yield return file;
		}
	}

	private ObjectDataFile? Read(string file)
	{
		byte[] bytes;
		try
		{
			bytes = File.ReadAllBytes(file);
		}
		catch (Exception e)
		{
			_problems.Add($"{CodeModel.Relative(_root, file)}: cannot read: {e.Message}");
			return null;
		}

		var result = new ObjectDataFile { Path = file };
		var offsets = FindPayloads(bytes);
		foreach (var (start, length) in offsets)
		{
			var text = Encoding.UTF8.GetString(bytes, start, length).TrimStart('\uFEFF');
			var root = ParseTree(text);
			if (root.Children.Count == 0)
			{
				continue;
			}
			result.Payloads.Add(root);
		}
		return result;
	}

	/// <summary>
	/// Every component name in every level data payload, with its file, for
	/// tools that list what level data names (tools/format/NamespacePass).
	/// </summary>
	internal static List<(string File, string Component)> ComponentNames(string root)
	{
		var result = new List<(string, string)>();
		var assets = Path.Combine(root, "Assets");
		if (!Directory.Exists(assets))
		{
			return result;
		}
		foreach (var file in Directory.EnumerateFiles(assets, "*.bytes", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
		{
			var bytes = File.ReadAllBytes(file);
			var relative = CodeModel.Relative(root, file);
			void Walk(ObjectNode node)
			{
				foreach (var child in node.Children)
				{
					var typeAndName = ParseTypeAndName(child.Text);
					if (typeAndName?.Type == "Component")
					{
						result.Add((relative, typeAndName.Value.Name));
					}
					else if (typeAndName?.Type == "GameObject")
					{
						Walk(child);
					}
				}
			}
			foreach (var (start, length) in FindPayloads(bytes))
			{
				Walk(ParseTree(Encoding.UTF8.GetString(bytes, start, length).TrimStart('\uFEFF')));
			}
		}
		return result;
	}

	/// <summary>
	/// Each ObjectDeserializer payload is a length-prefixed UTF-8 string (with
	/// BOM) inside a LevelLoader binary stream. The prefix is checked so a
	/// chance occurrence of the marker in binary data is not treated as text.
	/// </summary>
	private static List<(int Start, int Length)> FindPayloads(byte[] bytes)
	{
		var result = new List<(int, int)>();
		var marker = new byte[]
		{
			0xEF, 0xBB, 0xBF, (byte)'G', (byte)'a', (byte)'m', (byte)'e',
			(byte)'O', (byte)'b', (byte)'j', (byte)'e', (byte)'c', (byte)'t', (byte)' ',
		};
		var markerLength = marker.Length;
		var search = 0;
		while (search <= bytes.Length - markerLength)
		{
			var found = bytes.AsSpan(search).IndexOf(marker);
			if (found < 0)
			{
				break;
			}
			var offset = search + found;
			if (offset >= 4)
			{
				var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset - 4, 4));
				if (length > 0 && offset + length <= bytes.Length)
				{
					var text = bytes.AsSpan(offset, Math.Min(length, 32));
					if (text.StartsWith(marker))
					{
						result.Add((offset, length));
						search = offset + length;
						continue;
					}
				}
			}
			search = offset + markerLength;
		}
		return result;
	}

	private static ObjectNode ParseTree(string text)
	{
		var root = new ObjectNode { Text = "", Indent = -1 };
		var stack = new List<ObjectNode> { root };
		var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
			.Replace('\r', '\n')
			.Split('\n');
		foreach (var line in lines)
		{
			if (line.Length == 0)
			{
				continue;
			}
			var indent = 0;
			while (indent < line.Length && line[indent] == '\t')
			{
				indent++;
			}
			var content = line[indent..];
			if (content.Length == 0)
			{
				continue;
			}
			var node = new ObjectNode { Text = content, Indent = indent };
			while (stack.Count > 1 && stack[^1].Indent >= indent)
			{
				stack.RemoveAt(stack.Count - 1);
			}
			stack[^1].Children.Add(node);
			stack.Add(node);
		}
		return root;
	}

	private void CheckPayload(string path, ObjectNode payload)
	{
		var header = ParseTypeAndName(payload.Children[0].Text);
		if (header == null || header.Value.Type != "GameObject")
		{
			AddProblem(path, $"payload does not start with \"GameObject <name>\": {payload.Children[0].Text}");
			return;
		}
		CheckObject(path, payload.Children[0]);
	}

	private void CheckObject(string path, ObjectNode node)
	{
		foreach (var child in node.Children)
		{
			var typeAndName = ParseTypeAndName(child.Text);
			if (typeAndName == null)
			{
				AddProblem(path, $"\"{child.Text}\" is not a \"<type> <name>\" line, which ObjectDeserializer.ReadObject cannot read");
				continue;
			}
			if (typeAndName.Value.Type == "Component")
			{
				var component = typeAndName.Value.Name;
				if (component is "TextMesh" or "UnityEngine.TextMesh")
				{
					AddProblem(path, $"legacy TextMesh component on {node.Text}; use TextMeshPro");
					continue;
				}
				var simple = component.Contains('.') ? component[(component.LastIndexOf('.') + 1)..] : component;
				var resolved = ResolveComponent(simple);
				if (resolved == null)
				{
					AddUnresolved(path, component, "(component)", "component type does not exist");
					continue;
				}
				if (resolved.IsParticleSystem)
				{
					// ObjectDeserializer.ReadParticleSystem does not use
					// reflection for any of the module names.
					continue;
				}
				CheckComponent(path, resolved, component, child);
			}
			else if (typeAndName.Value.Type == "GameObject")
			{
				CheckObject(path, child);
			}
			else
			{
				// ObjectDeserializer.ReadObject reads only these two and logs
				// an error for anything else.
				AddProblem(path, $"a {typeAndName.Value.Type} block ({typeAndName.Value.Name}) where ObjectDeserializer reads only components and child objects; it is ignored");
			}
		}
	}

	private void CheckComponent(string path, ExpectedType component, string componentDisplay, ObjectNode node)
	{
		if (component.Model != null)
		{
			if (!NamedComponents.TryGetValue(component.Model, out var files))
			{
				NamedComponents[component.Model] = files = new SortedSet<string>(StringComparer.Ordinal);
			}
			files.Add(path);
		}
		var children = node.Children;
		for (var i = 0; i < children.Count; i++)
		{
			var child = children[i];
			var property = ParseProperty(child.Text);
			if (property == null)
			{
				continue;
			}
			var name = property.Value.Name;
			if (component.Model != null)
			{
				RecordSet(path, component.Model, name,
					scalar: property.Value.Type is "Integer" or "Float" or "Boolean" or "Enum" or "String" or "ObjectReference" or "Bounds");
			}
			switch (property.Value.Type)
			{
				case "Integer":
				case "Float":
				case "Boolean":
				case "Enum":
					SetProperty(path, component, componentDisplay, name, scalar: true);
					break;
				case "String":
					SetProperty(path, component, componentDisplay, name, scalar: true);
					// ObjectDeserializer.SetProperty's String branch reads one
					// more property unconditionally. The writer emits a dummy
					// line for it; it is data, not a field assignment.
					if (i + 1 < children.Count)
					{
						i++;
					}
					break;
				case "ObjectReference":
					SetProperty(path, component, componentDisplay, name, scalar: true);
					// m_FileID and m_PathID are read but never assigned.
					break;
				case "Bounds":
					SetProperty(path, component, componentDisplay, name, scalar: true);
					break;
				case "Array":
					CheckArray(path, component, componentDisplay, name, child);
					break;
				case "AnimationCurve":
					CheckAnimationCurve(path, component, componentDisplay, name, child);
					break;
				case "Generic":
				case "Color":
				case "Vector2":
				case "Vector3":
				case "Rect":
				case "16":
				case "Quaternion":
					CheckGeneric(path, component, componentDisplay, name, property.Value.Type, child);
					break;
				default:
					// ObjectDeserializer.ReadComponent logs an error and ignores
					// a value of a type it does not read.
					AddProblem(path, $"{componentDisplay}.{name} has a value of type {property.Value.Type}, which ObjectDeserializer does not read; it is ignored");
					break;
			}
		}
	}

	// The member a name on a component resolves to, in ObjectDeserializer's
	// order (a scalar goes to a field, a property, an aliased field, an
	// aliased property; a block only to fields). Engine names, ignored names
	// and names that resolve to nothing (reported by SetProperty and
	// CheckField) are not members of the game's types.
	private void RecordSet(string path, ModelType component, string name, bool scalar)
	{
		(ModelType? Declaring, string Name, bool IsProperty) found = (null, "", false);
		if (_model.FindField(component, name) is { } field)
		{
			found = (field.DeclaringType, field.Name, false);
		}
		else if (scalar && _model.FindProperty(component, name) is { } property)
		{
			found = (property.DeclaringType, property.Name, true);
		}
		else if (_model.FindLegacyField(component, name) is { } legacyField)
		{
			found = (legacyField.DeclaringType, legacyField.Name, false);
		}
		else if (scalar && _model.FindLegacyProperty(component, name) is { } legacyProperty)
		{
			found = (legacyProperty.DeclaringType, legacyProperty.Name, true);
		}
		if (found.Declaring == null)
		{
			return;
		}
		var key = (found.Declaring.FullName, found.Name);
		if (!SetMembers.TryGetValue(key, out var member))
		{
			SetMembers[key] = member = new SetMember { Declaring = found.Declaring, Name = found.Name, IsProperty = found.IsProperty };
		}
		member.Components.Add(component.FullName);
		member.Files.Add(path);
	}

	private void CheckArray(string path, ExpectedType owner, string ownerDisplay, string name, ObjectNode node)
	{
		var field = CheckField(path, owner, ownerDisplay, name, "array field");
		if (field == null)
		{
			return;
		}
		var element = ResolveExpectedType(_model.ElementTypeName(field.DeclaredType), field.Context);
		if (element == null)
		{
			return;
		}
		foreach (var child in node.Children)
		{
			if (!child.Text.StartsWith("Element ", StringComparison.Ordinal))
			{
				// ArraySize size = N: the name is read but not used for
				// reflection.
				continue;
			}
			if (element.IsValueType || element.IsUnityObject)
			{
				// ReadValueType / GetReferencedObject read the element's only
				// property; its name is not reflected.
				continue;
			}
			if (element.Model == null && !element.IsUnity)
			{
				continue;
			}
			// The first property is the element marker ("Generic data"). Its
			// name is not assigned. Remaining properties are read by
			// ReadGeneric and are assigned on the element object.
			var elementOwner = element.Model != null ? ExpectedType.ModelType(element.Model) : element;
			var nested = child.Children.Skip(1);
			foreach (var property in nested)
			{
				CheckPropertyOn(path, elementOwner, element.Display, property);
			}
		}
	}

	private void CheckAnimationCurve(string path, ExpectedType owner, string ownerDisplay, string name, ObjectNode node)
	{
		var field = CheckField(path, owner, ownerDisplay, name, "animation curve field");
		if (field == null)
		{
			return;
		}
		// ReadAnimationCurve ignores the name of the "Array m_Curve" line and
		// uses AnimationCurve.keys. Only the keyframe assignments are named.
		foreach (var array in node.Children)
		{
			foreach (var element in array.Children)
			{
				if (!element.Text.StartsWith("Element ", StringComparison.Ordinal))
				{
					continue;
				}
				foreach (var property in element.Children.Skip(1))
				{
					CheckPropertyOn(path, AnyKeyframe(), "Keyframe", property);
				}
			}
		}
	}

	private void CheckGeneric(
		string path,
		ExpectedType owner,
		string ownerDisplay,
		string name,
		string kind,
		ObjectNode node)
	{
		var field = CheckField(path, owner, ownerDisplay, name, $"{kind} field");
		if (field == null)
		{
			return;
		}

		if (field.SkipChildren)
		{
			return;
		}
		var target = field.IsUnity
			? ExpectedType.Unity(field.UnityType)
			: ResolveExpectedType(field.DeclaredType, field.Context);
		if (target == null)
		{
			return;
		}
		foreach (var child in node.Children)
		{
			CheckPropertyOn(path, target, target.Display, child);
		}
	}

	private void CheckPropertyOn(string path, ExpectedType owner, string ownerDisplay, ObjectNode node)
	{
		var property = ParseProperty(node.Text);
		if (property == null)
		{
			return;
		}
		switch (property.Value.Type)
		{
			case "Integer":
			case "Float":
			case "Boolean":
			case "Enum":
			case "String":
			case "ObjectReference":
			case "Bounds":
				SetProperty(path, owner, ownerDisplay, property.Value.Name, scalar: true);
				break;
			case "Array":
				CheckArray(path, owner, ownerDisplay, property.Value.Name, node);
				break;
			case "AnimationCurve":
				CheckAnimationCurve(path, owner, ownerDisplay, property.Value.Name, node);
				break;
			case "Generic":
			case "Color":
			case "Vector2":
			case "Vector3":
			case "Rect":
			case "16":
			case "Quaternion":
				CheckGeneric(path, owner, ownerDisplay, property.Value.Name, property.Value.Type, node);
				break;
			default:
				// Nested values are read by ObjectDeserializer.ReadComponent too.
				AddProblem(path, $"{ownerDisplay}.{property.Value.Name} has a value of type {property.Value.Type}, which ObjectDeserializer does not read; it is ignored");
				break;
		}
	}

	private static ExpectedType AnyKeyframe()
	{
		return ExpectedType.Unity("Keyframe");
	}

	private FieldRef? CheckField(
		string path,
		ExpectedType owner,
		string ownerDisplay,
		string name,
		string what)
	{
		if (owner.Model != null)
		{
			// Generic, Array and AnimationCurve blocks only go to fields, by
			// their current name and then by [LevelDataName].
			var field = _model.FindField(owner.Model, name) ?? _model.FindLegacyField(owner.Model, name);
			if (field != null)
			{
				return new FieldRef(field.TypeName, "", false, context: field.DeclaringType);
			}
			AddUnresolved(path, ownerDisplay, name, $"{what} not found");
			return null;
		}
		if (owner.IsUnity)
		{
			if (IsUnitySpecialField(owner.Display, name))
			{
				var specialType = SpecialFieldType(owner.Display, name);
				return new FieldRef("", specialType ?? "", true, skipChildren: specialType == null);
			}
			if (_model.IsUnityMember(owner.Display, name))
			{
				// Unity members only need their name checked. A member that
				// contains another object (Vector3.x and friends) has no game
				// type to recurse into.
				return new FieldRef("", "object", true);
			}
			AddUnresolved(path, ownerDisplay, name, $"{what} not found on Unity type");
			return null;
		}
		return null;
	}

	private void SetProperty(string path, ExpectedType owner, string ownerDisplay, string name, bool scalar)
	{
		if (owner.Model != null)
		{
			if (_model.FindField(owner.Model, name) != null)
			{
				return;
			}
			if (name == "m_IsKinematic" && IsRigidbody(owner.Model))
			{
				return;
			}
			if (_model.FindProperty(owner.Model, name) != null)
			{
				return;
			}
			if (_model.FindLegacyField(owner.Model, name) != null)
			{
				return;
			}
			if (_model.FindLegacyProperty(owner.Model, name) != null)
			{
				return;
			}
			if (name == "m_Enabled" && IsBehaviour(owner.Model))
			{
				return;
			}
			if (name == "orthographic size" && IsNamed(owner.Model, "Camera"))
			{
				return;
			}
			if (IgnoredByDeserializer.Contains(name))
			{
				return;
			}
			AddUnresolved(path, ownerDisplay, name, "field/property not found");
			return;
		}

		if (owner.IsUnity)
		{
			if (IsUnitySpecialScalar(owner.Display, name))
			{
				return;
			}
			if (_model.IsUnityMember(owner.Display, name))
			{
				return;
			}
			if (name == "m_IsKinematic" && IsNamed(owner, "Rigidbody"))
			{
				return;
			}
			if (name == "m_Enabled" && IsUnityBehaviour(Simple(owner.Display)))
			{
				return;
			}
			if (IgnoredByDeserializer.Contains(name))
			{
				return;
			}
			AddUnresolved(path, ownerDisplay, name, "field/property not found on Unity type");
		}
	}

	private bool IsUnitySpecialScalar(string typeDisplay, string name)
	{
		var simple = Simple(typeDisplay);
		return simple switch
		{
			"Keyframe" => name is "time" or "inSlope" or "outSlope",
			"Rigidbody" => name == "m_IsKinematic",
			"Camera" => name == "orthographic size",
			_ => false,
		};
	}

	private bool IsUnitySpecialField(string typeDisplay, string name)
	{
		var simple = Simple(typeDisplay);
		return simple switch
		{
			"Camera" => name == "m_BackGroundColor",
			"BoxCollider" => name is "m_Center" or "m_Size",
			"Transform" => name is "m_LocalRotation" or "m_LocalPosition" or "m_LocalScale",
			_ => false,
		};
	}

	private static string? SpecialFieldType(string typeDisplay, string name)
	{
		return Simple(typeDisplay) switch
		{
			"Camera" => "Color",
			"BoxCollider" => "Vector3",
			"Transform" => name == "m_LocalRotation" ? "Quaternion" : "Vector3",
			_ => null,
		};
	}

	private static string Simple(string typeName)
	{
		var last = typeName.Split('.', '+').Last();
		return last;
	}

	private bool IsNamed(ExpectedType type, string name)
	{
		return type.Model != null ? IsNamed(type.Model, name) : Simple(type.Display) == name;
	}

	private bool IsNamed(ModelType type, string name)
	{
		foreach (var current in _model.BaseChain(type).Prepend(type))
		{
			if (current.SimpleName == name)
			{
				return true;
			}
			// MonoBehaviour and friends are Unity types, not in the model.
			if (current.BaseTypeNames.Any(b => Simple(CodeModel.NormalizeTypeName(b)) == name))
			{
				return true;
			}
		}
		return false;
	}

	private bool IsBehaviour(ModelType type) => IsNamed(type, "Behaviour") || IsNamed(type, "MonoBehaviour");
	private static bool IsUnityBehaviour(string typeName) => UnityBehaviourTypes.Contains(typeName);
	private bool IsRigidbody(ModelType type) => IsNamed(type, "Rigidbody");
	private bool IsCamera(ModelType type) => IsNamed(type, "Camera");

	private ExpectedType? ResolveComponent(string simpleName)
	{
		var type = _model.BySimpleName(simpleName);
		if (type != null && IsComponent(type))
		{
			return ExpectedType.ModelType(type);
		}
		if (type != null)
		{
			return null;
		}
		if (UnityTypes.Contains(simpleName) && !IsPlainDataType(simpleName))
		{
			return ExpectedType.Unity(simpleName);
		}
		return null;
	}

	private static bool IsPlainDataType(string name)
	{
		return name is "Vector2" or "Vector3" or "Vector4" or "Quaternion" or "Color" or
			"Rect" or "Bounds" or "Keyframe" or "AnimationCurve" or "GameObject" or
			"Material" or "Texture2D" or "Sprite" or "Mesh" or "AudioClip";
	}

	private bool IsComponent(ModelType type)
	{
		return IsNamed(type, "Component") || IsNamed(type, "Behaviour") || IsNamed(type, "MonoBehaviour");
	}

	private ExpectedType? ResolveExpectedType(string typeName, ModelType? context)
	{
		var normalized = CodeModel.NormalizeTypeName(typeName);
		if (normalized.Length == 0)
		{
			return null;
		}
		var modelType = _model.ResolveTypeName(normalized, context);
		if (modelType != null)
		{
			if (IsComponent(modelType) || modelType.Kind is ModelTypeKind.Class or ModelTypeKind.Struct or ModelTypeKind.Record)
			{
				var expected = ExpectedType.ModelType(modelType);
				var isUnityObject = IsComponent(modelType) || IsNamed(modelType, "ScriptableObject");
				return new ExpectedType
				{
					Display = expected.Display,
					Model = modelType,
					IsUnityObject = isUnityObject,
				};
			}
		}
		var simple = Simple(normalized);
		if (UnityTypes.Contains(simple))
		{
			return ExpectedType.Unity(normalized.StartsWith("UnityEngine.", StringComparison.Ordinal) ? normalized : "UnityEngine." + simple);
		}
		if (simple is "int" or "float" or "double" or "bool" or "string" or "long" or "short" or "byte" or
			"uint" or "ulong" or "ushort" or "sbyte" or "char" or "decimal" or "System.Int32" or "System.Single" or
			"System.Boolean" or "System.String" or "System.Double")
		{
			return ExpectedType.ValueType(normalized);
		}
		return null;
	}

	private void AddUnresolved(string path, string component, string member, string reason)
	{
		var key = (component, member);
		if (!_unresolvedExample.ContainsKey(key))
		{
			_unresolvedExample[key] = $"{path}: {component}.{member}";
		}
		if (_config.KnownUnresolved.TryGetValue(key, out var knownReason))
		{
			_ = knownReason;
			return;
		}
		if (!_reported.Add((path, component, member)))
		{
			return;
		}
		_problems.Add($"{path}: {component}.{member} resolves to nothing in ObjectDeserializer ({reason})");
	}

	private void AddProblem(string path, string message)
	{
		if (_reported.Add((path, "", message)))
		{
			_problems.Add($"{path}: {message}");
		}
	}

	private static (string Type, string Name)? ParseTypeAndName(string text)
	{
		var space = text.IndexOf(' ');
		if (space < 0)
		{
			return null;
		}
		return (text[..space], text[(space + 1)..]);
	}

	/// <summary>Mirrors ObjectDeserializer.ObjectReader.ReadProperty. </summary>
	private static (string Type, string Name)? ParseProperty(string text)
	{
		var parts = text.Split(' ');
		if (parts.Length == 2)
		{
			return (parts[0], parts[1]);
		}
		if (parts.Length == 4 && parts[2] == "=")
		{
			return (parts[0], parts[1]);
		}
		if (parts.Length > 4)
		{
			var name = new StringBuilder();
			for (var i = 1; i < parts.Length; i++)
			{
				if (parts[i] == "=")
				{
					break;
				}
				if (i > 1)
				{
					name.Append(' ');
				}
				name.Append(parts[i]);
			}
			return (parts[0], name.ToString());
		}
		return null;
	}

	private sealed class FieldRef
	{
		public FieldRef(
			string declaredType,
			string unityType,
			bool isUnity,
			bool skipChildren = false,
			ModelType? context = null)
		{
			DeclaredType = declaredType;
			UnityType = unityType;
			IsUnity = isUnity;
			SkipChildren = skipChildren;
			Context = context;
		}

		public string DeclaredType { get; }
		public string UnityType { get; }
		public bool IsUnity { get; }
		public bool SkipChildren { get; }
		public ModelType? Context { get; }
	}

	internal sealed class ExpectedType
	{
		public required string Display { get; init; }
		public ModelType? Model { get; init; }
		public bool IsUnity { get; init; }
		public bool IsValueType { get; init; }
		public bool IsUnityObject { get; init; }
		public bool IsParticleSystem { get; init; }

		public static ExpectedType ModelType(ModelType type) => new()
		{
			Display = type.FullName,
			Model = type,
		};

		public static ExpectedType Unity(string name) => new()
		{
			Display = name.StartsWith("UnityEngine.", StringComparison.Ordinal) ? name : "UnityEngine." + name,
			IsUnity = true,
			IsUnityObject = name is not ("Vector2" or "Vector3" or "Vector4" or "Quaternion" or
				"Color" or "Rect" or "Bounds" or "Keyframe" or "AnimationCurve" or "LayerMask"),
			IsParticleSystem = name == "ParticleSystem",
		};

		public static ExpectedType ValueType(string name) => new()
		{
			Display = name,
			IsValueType = true,
		};
	}
}
