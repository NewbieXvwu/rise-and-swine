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
			CheckMethodCallers(relative, documents, model, config, problems);
			CheckPullButtons(relative, documents, model, config, problems);
			pressActions.CheckAsset(relative, documents, problems);
			CheckDraggableButtons(relative, documents, model, problems);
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

	/// <summary>
	/// A DraggableButton calls the public method `methodToInvoke` of the
	/// component `targetComponent` (on `messageTargetObject`), found with
	/// GetComponent(string) and GetMethod(name) like MethodCaller. A stored
	/// pair must name a component and one public method that takes no
	/// parameter or one string (messageParameter); empty means no call.
	/// </summary>
	private static void CheckDraggableButtons(string relative, List<YamlDocument> documents, CodeModel model, List<string> problems)
	{
		foreach (var document in documents)
		{
			if (document.TypeName != "MonoBehaviour" || document.Child("m_Script") is not { } script
				|| UnityYaml.ScriptGuid(script.Value) is not { } guid || !model.GuidToScript.TryGetValue(guid, out var scriptPath)
				|| model.TypeForScript(scriptPath) is not { } type
				|| !model.BaseChain(type).Prepend(type).Any(t => t.SimpleName == "DraggableButton"))
			{
				continue;
			}
			var componentName = document.Child("targetComponent")?.Value.Trim() ?? "";
			var methodNode = document.Child("methodToInvoke");
			var methodName = methodNode?.Value.Trim() ?? "";
			if (componentName.Length == 0 && methodName.Length == 0)
			{
				continue;
			}
			var component = model.BySimpleName(componentName);
			if (component == null || !model.IsComponentType(component))
			{
				problems.Add($"{relative}: DraggableButton target component \"{componentName}\" does not exist (line {document.Line})");
			}
			else if (model.FindPublicMethods(component, methodName) is not [var method])
			{
				problems.Add($"{relative}: DraggableButton calls {componentName}.{methodName}, which does not exist, is not public or is overloaded (line {methodNode?.Line ?? document.Line})");
			}
			else if (method.ParameterTypes.Count > 1 || (method.ParameterTypes.Count == 1 && model.ReflectionTypeName(method.ParameterTypes[0], component) != "System.String"))
			{
				// OnActivate passes messageParameter when the first parameter
				// is a string, and nothing otherwise, so any other method
				// throws when the button is pressed.
				problems.Add($"{relative}: DraggableButton calls {componentName}.{methodName}, which takes parameters it cannot pass (it passes none or one string) (line {methodNode?.Line ?? document.Line})");
			}
		}
	}

	private static void CheckMethodCallers(
		string relative,
		List<YamlDocument> documents,
		CodeModel model,
		Config config,
		List<string> problems)
	{
		foreach (var document in documents)
		{
			foreach (var node in document.Children.SelectMany(UnityYaml.Walk))
			{
				if (node.Children.Count == 0)
				{
					continue;
				}
				var componentNode = node.Child("m_targetComponent");
				var methodNode = node.Child("m_methodToInvoke");
				if (componentNode == null || methodNode == null)
				{
					continue;
				}
				var componentName = componentNode.Value.Trim();
				var methodName = methodNode.Value.Trim();
				if (componentName.Length == 0 || methodName.Length == 0)
				{
					continue;
				}

				var component = model.BySimpleName(componentName);
				if (component == null || !model.IsComponentType(component))
				{
					if (!config.KnownMethodCallers.ContainsKey((componentName, methodName, "missing")))
					{
						problems.Add($"{relative}: MethodCaller target component {componentName} does not exist (line {methodNode.Line})");
					}
					continue;
				}

				var methods = model.FindPublicMethods(component, methodName);
				if (methods.Count == 0)
				{
					if (!config.KnownMethodCallers.ContainsKey((componentName, methodName, "missing")))
					{
						problems.Add($"{relative}: MethodCaller calls {componentName}.{methodName}, which does not exist or is not public (line {methodNode.Line})");
					}
					continue;
				}
				if (methods.Count > 1)
				{
					if (!config.KnownMethodCallers.ContainsKey((componentName, methodName, "ambiguous")))
					{
						problems.Add($"{relative}: MethodCaller calls overloaded {componentName}.{methodName}; GetMethod(name) throws AmbiguousMatchException (line {methodNode.Line})");
					}
					continue;
				}

				var method = methods[0];
				var parameters = node.Child("m_parameters");
				var items = parameters?.Items ?? new List<YamlNode>();
				if (parameters != null && parameters.Value == "[]")
				{
					items = new List<YamlNode>();
				}
				if (items.Count != method.ParameterTypes.Count)
				{
					if (!config.KnownMethodCallers.ContainsKey((componentName, methodName, "parameters")))
					{
						problems.Add($"{relative}: MethodCaller passes {items.Count} parameter(s) to {componentName}.{methodName}, which takes {method.ParameterTypes.Count} (line {methodNode.Line})");
					}
					continue;
				}
				for (var i = 0; i < items.Count; i++)
				{
					var stored = items[i].Child("typeName")?.Value.Trim() ?? "";
					var expected = model.ReflectionTypeName(method.ParameterTypes[i], component);
					if (stored.Length > 0 && !SameTypeName(stored, expected) &&
						!config.KnownMethodCallers.ContainsKey((componentName, methodName, "parameters")))
					{
						problems.Add($"{relative}: MethodCaller parameter {i} of {componentName}.{methodName} is stored as {stored}, expected {expected} (line {items[i].Line})");
					}
				}
			}
		}
	}

	private static bool SameTypeName(string stored, string expected)
	{
		static string Normalize(string value) =>
			value.Replace('+', '.').Replace("System.Void", "void", StringComparison.Ordinal).Trim();

		if (Normalize(stored) == Normalize(expected))
		{
			return true;
		}
		// Unity sometimes stores a nested type without its outer name when the
		// enum is declared in the component itself; accept the suffix.
		var storedParts = Normalize(stored).Split('.');
		var expectedParts = Normalize(expected).Split('.');
		return storedParts.Length < expectedParts.Length &&
			   expectedParts.Skip(expectedParts.Length - storedParts.Length)
				   .SequenceEqual(storedParts, StringComparer.Ordinal);
	}

	private static void CheckPullButtons(
		string relative,
		List<YamlDocument> documents,
		CodeModel model,
		Config config,
		List<string> problems)
	{
		var byId = documents.GroupBy(d => d.FileId).ToDictionary(g => g.Key, g => g.First());
		foreach (var document in documents)
		{
			if (document.TypeName != "MonoBehaviour")
			{
				continue;
			}
			var script = document.Child("m_Script");
			var guid = script == null ? null : UnityYaml.ScriptGuid(script.Value);
			if (guid == null || !model.GuidToScript.TryGetValue(guid, out var scriptPath))
			{
				continue;
			}
			var type = model.TypeForScript(scriptPath);
			if (type == null || type.SimpleName != "PullButton")
			{
				continue;
			}

			var methodNode = document.Child("methodToCall");
			var callObjectNode = document.Child("callObject");
			if (methodNode == null || callObjectNode == null)
			{
				continue;
			}
			var method = methodNode.Value.Trim();
			if (method.Length == 0)
			{
				continue;
			}
			var callObjectId = UnityYaml.FileIdOf(callObjectNode.Value);
			if (callObjectId is null or 0)
			{
				continue;
			}
			if (!byId.TryGetValue(callObjectId.Value, out var gameObjectDoc) || gameObjectDoc.ClassId != 1)
			{
				continue;
			}

			var componentIds = new List<long>();
			var components = gameObjectDoc.Child("m_Component");
			if (components != null)
			{
				foreach (var item in components.Items)
				{
					var reference = item.Children.FirstOrDefault(c => c.Key == "component") ?? item;
					var fileId = UnityYaml.FileIdOf(reference.Value);
					if (fileId != null)
					{
						componentIds.Add(fileId.Value);
					}
				}
			}

			var found = false;
			var checkedAnyScript = false;
			foreach (var id in componentIds)
			{
				if (!byId.TryGetValue(id, out var componentDoc) || componentDoc.TypeName != "MonoBehaviour")
				{
					continue;
				}
				var componentScript = componentDoc.Child("m_Script");
				var componentGuid = componentScript == null ? null : UnityYaml.ScriptGuid(componentScript.Value);
				if (componentGuid == null || !model.GuidToScript.TryGetValue(componentGuid, out var componentPath))
				{
					continue;
				}
				var componentType = model.TypeForScript(componentPath);
				if (componentType == null)
				{
					continue;
				}
				checkedAnyScript = true;
				if (model.FindMethods(componentType, method).Count > 0)
				{
					found = true;
					break;
				}
			}

			if (checkedAnyScript && !found)
			{
				problems.Add($"{relative}: PullButton.methodToCall \"{method}\" has no receiver on callObject {callObjectId} (line {methodNode.Line})");
			}
		}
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
