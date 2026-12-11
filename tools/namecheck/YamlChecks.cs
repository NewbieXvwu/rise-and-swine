using System.Globalization;
using System.Numerics;

namespace NameCheck;

internal static class YamlChecks
{
	internal static readonly HashSet<string> RootHeaderKeys = new(StringComparer.Ordinal)
	{
		// Unity's own MonoBehaviour / ScriptableObject header. These are not
		// fields of the script class.
		"m_ObjectHideFlags",
		"m_CorrespondingSourceObject",
		"m_PrefabInstance",
		"m_PrefabAsset",
		"m_GameObject",
		"m_Enabled",
		"m_EditorHideFlags",
		"m_Script",
		"m_Name",
		"m_EditorClassIdentifier",
		"serializedVersion",
	};

	private static readonly HashSet<string> UnityComponentNames = new(StringComparer.Ordinal)
	{
		"Transform", "Camera", "BoxCollider", "SphereCollider", "CapsuleCollider",
		"MeshCollider", "Rigidbody", "HingeJoint", "FixedJoint", "SpringJoint",
		"CharacterJoint", "ConfigurableJoint", "ParticleSystem", "MeshRenderer",
		"MeshFilter", "AudioSource", "Light", "Animation", "Animator",
		"BoxCollider2D", "CircleCollider2D", "PolygonCollider2D", "EdgeCollider2D",
		"SpriteRenderer", "Canvas", "CanvasGroup", "RectTransform", "LineRenderer",
		"TrailRenderer", "Cloth", "WindZone", "Terrain", "TerrainCollider",
		"SkinnedMeshRenderer", "TextMesh", "Projector", "LensFlare", "ReflectionProbe",
	};

	public static void Run(string root, CodeModel model, Config config, List<string> problems)
	{
		var assets = Path.Combine(root, "Assets");
		if (!Directory.Exists(assets))
		{
			return;
		}

		var files = Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories)
			.Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
						p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) ||
						p.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
			.Where(p => !IsTestFixture(root, p))
			.OrderBy(p => p, StringComparer.Ordinal);
		var unknownScripts = new HashSet<string>(StringComparer.Ordinal);
		var eventEnums = EventEnums.Find(model, problems);
		var pressActions = PressActionChecks.Load(root, model, problems);
		var prefabSources = new PrefabSources(root);
		foreach (var file in files)
		{
			List<YamlDocument> documents;
			try
			{
				documents = UnityYaml.Read(file);
			}
			catch (Exception e)
			{
				problems.Add($"{CodeModel.Relative(root, file)}: cannot parse YAML: {e.Message}");
				continue;
			}
			if (documents.Count == 0)
			{
				continue;
			}

			var relative = CodeModel.Relative(root, file);
			foreach (var text in documents.Where(document => document.ClassId == 102))
			{
				problems.Add($"{relative}:{text.Line}: legacy TextMesh component {text.FileId}; use TextMeshPro");
			}
			CheckSerializedFields(relative, documents, model, config, unknownScripts, problems);
			CheckEventProperties(relative, documents, eventEnums, problems);
			pressActions.CheckAsset(relative, documents, problems);
			CheckRemovedCallOverrides(relative, documents, model, prefabSources, problems);
			if (!relative.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
			{
				CheckMeshColliderCookingOptions(relative, documents, problems);
			}
		}

		if (unknownScripts.Count > 0)
		{
			// These are scripts compiled outside Assets/Scripts (package or
			// precompiled assemblies). Their fields cannot be modelled from
			// source, so they are not checked. Keep the message out of the
			// normal output unless someone asks with NAMECHECK_VERBOSE.
			if (Environment.GetEnvironmentVariable("NAMECHECK_VERBOSE") == "1")
			{
				Console.Error.WriteLine($"namecheck: skipped {unknownScripts.Count} scripts without source: {string.Join(", ", unknownScripts.Take(5))}");
			}
		}
	}

	/// <summary>
	/// Deliberately broken assets that EditMode tests use to prove their checks
	/// fail (a `Fixtures` folder under Assets/Tests).
	/// </summary>
	public static bool IsTestFixture(string root, string path)
	{
		var relative = CodeModel.Relative(root, path);
		return relative.StartsWith("Assets/Tests/", StringComparison.Ordinal) && relative.Contains("/Fixtures/", StringComparison.Ordinal);
	}

	private static void CheckSerializedFields(
		string relative,
		List<YamlDocument> documents,
		CodeModel model,
		Config config,
		HashSet<string> unknownScripts,
		List<string> problems)
	{
		foreach (var document in documents)
		{
			if (document.TypeName != "MonoBehaviour")
			{
				continue;
			}
			var script = document.Child("m_Script");
			if (script == null)
			{
				continue;
			}
			var guid = UnityYaml.ScriptGuid(script.Value);
			if (guid == null)
			{
				continue;
			}
			if (!model.GuidToScript.TryGetValue(guid, out var scriptPath))
			{
				// A script that is not under Assets must be a package script
				// listed in package-scripts.txt; anything else is a script that
				// was deleted or lost its .meta, which Unity shows as missing.
				if (!config.PackageScripts.ContainsKey(guid))
				{
					problems.Add($"{relative}: m_Script {guid} is no script under Assets and not a package script in tools/namecheck/package-scripts.txt; the component's script is missing (line {script.Line})");
				}
				unknownScripts.Add(guid);
				continue;
			}
			var type = model.TypeForScript(scriptPath);
			if (type == null)
			{
				unknownScripts.Add(scriptPath);
				continue;
			}
			if (type.NameWithoutNamespace == "CakeRaceMenu")
			{
				foreach (var name in new[] { "lockScreen", "lockScreenLoading" })
				{
					var reference = document.Child(name);
					var id = reference == null ? null : UnityYaml.FileIdOf(reference.Value);
					if (id is null or 0 || !documents.Any(asset => asset.FileId == id && asset.TypeName == "GameObject"))
					{
						problems.Add($"{relative}: CakeRaceMenu.{name} must reference a GameObject (line {document.Line})");
					}
				}
			}

			foreach (var node in document.Children)
			{
				if (RootHeaderKeys.Contains(node.Key))
				{
					continue;
				}
				CheckField(relative, model, config, type, node, problems);
			}
		}
	}

	private static void CheckField(
		string relative,
		CodeModel model,
		Config config,
		ModelType owner,
		YamlNode node,
		List<string> problems)
	{
		if (node.Key == "serializedVersion")
		{
			return;
		}
		var field = model.FindSerializedField(owner, node.Key);
		if (field == null && IsRemovedCallField(model, owner, node.Key))
		{
			// Unity drops the key the next time it saves the asset; until the
			// assets are reserialized it may stay, but only empty, so no call
			// is silently lost with the field.
			if (!IsEmptyValue(node))
			{
				problems.Add($"{relative}: {owner.NameWithoutNamespace}.{node.Key} was removed with the typed method calls, but this asset still sets it; give the button a PressAction (line {node.Line})");
			}
			return;
		}
		if (field == null)
		{
			if (!config.KnownUnresolved.ContainsKey((owner.NameWithoutNamespace, node.Key)))
			{
				problems.Add($"{relative}: {owner.NameWithoutNamespace}.{node.Key} is not a serialized field (line {node.Line})");
			}
			return;
		}

		var elementName = model.ElementTypeName(field.TypeName);
		var elementType = model.ResolveTypeName(elementName, field.DeclaringType);
		if (elementType == null)
		{
			return;
		}

		if (node.Items.Count > 0)
		{
			foreach (var item in node.Items)
			{
				if (item.Children.Count > 0)
				{
					CheckMapping(relative, model, config, elementType, item.Children, problems);
				}
			}
		}
		else if (node.Children.Count > 0)
		{
			CheckMapping(relative, model, config, elementType, node.Children, problems);
		}
	}

	private static void CheckMapping(
		string relative,
		CodeModel model,
		Config config,
		ModelType type,
		List<YamlNode> children,
		List<string> problems)
	{
		foreach (var child in children)
		{
			if (child.Key.Length == 0)
			{
				continue;
			}
			CheckField(relative, model, config, type, child, problems);
		}
	}

	private static void CheckEventProperties(
		string relative,
		List<YamlDocument> documents,
		EventEnums? enums,
		List<string> problems)
	{
		if (enums == null)
		{
			return;
		}
		foreach (var document in documents)
		{
			foreach (var node in document.Children.SelectMany(UnityYaml.Walk))
			{
				// An EventSender: m_event: { m_eventType: N } and m_parameters.
				var valueNode = node.Child("m_event")?.Child("m_eventType");
				if (valueNode == null)
				{
					continue;
				}
				var stored = valueNode.Value.Trim();
				var member = BigInteger.TryParse(stored, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
					? enums.EventValues.FirstOrDefault(m => m.Value == value).Member
					: null;
				if (member == null)
				{
					problems.Add($"{relative}: EventProperty.m_eventType {stored} is not a value of {enums.EventType.NameWithoutNamespace} (line {valueNode.Line})");
					continue;
				}
				if (member.Name != "UI")
				{
					// None and TimeBombExplode take no parameters; EventSender
					// ignores whatever is stored.
					continue;
				}
				// EventSender.UIEventType reads the first parameter with
				// Enum.Parse, which accepts a number or a member name.
				var parameter = node.Child("m_parameters")?.Items.FirstOrDefault();
				var argument = parameter?.ChildValue("stringValue")?.Trim();
				var valid = argument != null && (BigInteger.TryParse(argument, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
					? enums.UiValues.Any(m => m.Value == number)
					: enums.UiValues.Any(m => m.Member.Name == argument));
				if (!valid)
				{
					problems.Add($"{relative}: UI event sends \"{argument}\", which is not a {enums.UiType.NameWithoutNamespace} value (line {valueNode.Line})");
				}
			}
		}
	}

	// The fields that held a button's call by name: Button's and
	// AnimatedButton's MethodCaller, PullButton's methodToCall and
	// callObject, and the message strings of DraggableButton and of Button,
	// which no code had read since the decompile
	// (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md).
	private static readonly HashSet<(string Type, string Field)> RemovedCallFields = new()
	{
		("Button", "methodToCall"),
		("AnimatedButton", "methodToCall"),
		("PullButton", "methodToCall"),
		("PullButton", "callObject"),
		("DraggableButton", "messageTargetObject"),
		("DraggableButton", "targetComponent"),
		("DraggableButton", "methodToInvoke"),
		("DraggableButton", "messageParameter"),
		("Button", "messageTargetObject"),
		("Button", "targetComponent"),
		("Button", "methodToInvoke"),
		("Button", "messageParameter"),
	};

	// The removed call fields' names, for a prefab instance override whose
	// target's class cannot be resolved.
	private static readonly HashSet<string> RemovedCallFieldNames = RemovedCallFields.Select(field => field.Field).ToHashSet(StringComparer.Ordinal);

	/// <summary>
	/// A prefab instance can override a removed call field of a component of
	/// its source prefab (propertyPath methodToCall.m_methodToInvoke, say);
	/// Unity drops that value as silently as one in the component's own
	/// YAML, so it may only be empty too. The override's target is resolved
	/// in its source prefab to the component's class, so a class that keeps a
	/// field with a removed name may still have it overridden; a target that
	/// cannot be resolved (a nested instance's object) is held to the rule
	/// whenever the field has a removed name.
	/// </summary>
	private static void CheckRemovedCallOverrides(string relative, List<YamlDocument> documents, CodeModel model, PrefabSources sources, List<string> problems)
	{
		foreach (var document in documents.Where(document => document.TypeName == "PrefabInstance"))
		{
			var modifications = document.Child("m_Modification")?.Child("m_Modifications");
			foreach (var item in modifications?.Items ?? new List<YamlNode>())
			{
				var propertyPath = item.ChildValue("propertyPath")?.Trim() ?? "";
				var field = propertyPath.Split('.', '[')[0];
				if (!RemovedCallFieldNames.Contains(field))
				{
					continue;
				}
				var value = item.ChildValue("value")?.Trim() ?? "";
				var reference = UnityYaml.FileIdOf(item.ChildValue("objectReference") ?? "");
				if ((value.Length == 0 || value == "0") && reference is null or 0)
				{
					continue;
				}
				var targetNode = item.Child("target");
				var owner = targetNode == null ? null : sources.ScriptType(model, UnityYaml.ScriptGuid(targetNode.Value), UnityYaml.FileIdOf(targetNode.Value));
				if (owner != null && !IsRemovedCallField(model, owner, field))
				{
					continue;
				}
				problems.Add($"{relative}: a prefab instance overrides {(owner != null ? owner.NameWithoutNamespace + "." : "")}{propertyPath}, which was removed with the typed method calls; give the button a PressAction (line {item.Line})");
			}
		}
	}

	// The objects of the prefabs a prefab instance can name as a source, by
	// the prefab's GUID; read once, when an override first needs them.
	private sealed class PrefabSources
	{
		private readonly string _root;
		private Dictionary<string, string>? _paths;
		private readonly Dictionary<string, Dictionary<long, YamlDocument>?> _documents = new(StringComparer.OrdinalIgnoreCase);

		public PrefabSources(string root)
		{
			_root = root;
		}

		// The script class of the object fileId in the prefab guid, or null.
		public ModelType? ScriptType(CodeModel model, string? guid, long? fileId)
		{
			if (guid == null || fileId == null)
			{
				return null;
			}
			if (_paths == null)
			{
				_paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				foreach (var meta in Directory.EnumerateFiles(Path.Combine(_root, "Assets"), "*.prefab.meta", SearchOption.AllDirectories))
				{
					var line = File.ReadLines(meta).FirstOrDefault(text => text.StartsWith("guid: ", StringComparison.Ordinal));
					if (line != null)
					{
						_paths[line["guid: ".Length..].Trim()] = meta[..^".meta".Length];
					}
				}
			}
			if (!_documents.TryGetValue(guid, out var byId))
			{
				byId = _paths.TryGetValue(guid, out var path) ? UnityYaml.Read(path).GroupBy(d => d.FileId).ToDictionary(g => g.Key, g => g.First()) : null;
				_documents[guid] = byId;
			}
			if (byId == null || !byId.TryGetValue(fileId.Value, out var target) || target.Child("m_Script") is not { } script
				|| UnityYaml.ScriptGuid(script.Value) is not { } scriptGuid || !model.GuidToScript.TryGetValue(scriptGuid, out var scriptPath))
			{
				return null;
			}
			return model.TypeForScript(scriptPath);
		}
	}

	private static bool IsRemovedCallField(CodeModel model, ModelType owner, string key) =>
		model.BaseChain(owner).Prepend(owner).Any(type => RemovedCallFields.Contains((type.NameWithoutNamespace, key)));

	// An empty string, an empty list, a null reference ({fileID: 0}), or a
	// mapping (an emptied MethodCaller) whose values are all empty.
	private static bool IsEmptyValue(YamlNode node)
	{
		if (node.Children.Count > 0)
		{
			return node.Children.All(IsEmptyValue);
		}
		if (node.Items.Count > 0)
		{
			return false;
		}
		var value = node.Value.Trim();
		return value.Length == 0 || value == "[]" || UnityYaml.FileIdOf(value) == 0;
	}

	private static void CheckMeshColliderCookingOptions(
		string relative,
		List<YamlDocument> documents,
		List<string> problems)
	{
		foreach (var document in documents)
		{
			if (document.TypeName == "MeshCollider")
			{
				var cooking = document.Child("m_CookingOptions");
				if (cooking == null)
				{
					problems.Add($"{relative}: MeshCollider is missing m_CookingOptions (expected 14 without UseFastMidphase; line {document.Line})");
					continue;
				}
				var raw = cooking.Value.Trim();
				if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value != 14)
				{
					problems.Add($"{relative}: MeshCollider has m_CookingOptions={raw} (expected 14 without UseFastMidphase; line {cooking.Line})");
				}
				continue;
			}
			if (document.TypeName != "PrefabInstance")
			{
				continue;
			}
			var modifications = document.Child("m_Modification")?.Child("m_Modifications");
			if (modifications == null)
			{
				continue;
			}
			foreach (var item in modifications.Items)
			{
				var propertyPath = item.ChildValue("propertyPath")?.Trim();
				if (propertyPath == null ||
					(!propertyPath.Equals("m_CookingOptions", StringComparison.Ordinal) &&
					 !propertyPath.EndsWith(".m_CookingOptions", StringComparison.Ordinal)))
				{
					continue;
				}
				var valueNode = item.Child("value");
				var raw = valueNode?.Value.Trim() ?? string.Empty;
				if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value != 14)
				{
					problems.Add($"{relative}: PrefabInstance overrides {propertyPath}={raw} (expected 14 without UseFastMidphase; line {valueNode?.Line ?? item.Line})");
				}
			}
		}
	}
}
