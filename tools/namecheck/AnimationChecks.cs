namespace NameCheck;

/// <summary>
/// Names that animation clips store, checked from the YAML so that scenes are
/// covered too: the EditMode tests in Assets/Tests/NameGuards cannot open a
/// scene without running its Edit mode scripts, which leave state behind.
///
/// - A curve on a script (class ID 114) names a serialized field of that
///   script; Unity binds it by the current field name, so
///   [FormerlySerializedAs] does not help.
/// - An event names a method that Unity calls on every script of the object
///   that plays the clip (an Animation, or an Animator through its
///   controller). Some script there must declare it, private or inherited,
///   with no parameter or one an animation event can pass.
/// </summary>
internal static class AnimationChecks
{
	private const string ClipFileId = "7400000";

	private const string PlaybackType = "RiseAndSwine.Modding.AnimationPlayback";

	// Behaviour's own animatable property, not a script field.
	private static readonly HashSet<string> BehaviourProperties = new(StringComparer.Ordinal) { "m_Enabled" };

	private static readonly HashSet<string> EventParameterTypes = new(StringComparer.Ordinal)
	{
		"float", "System.Single", "int", "System.Int32", "string", "System.String",
		"AnimationEvent", "UnityEngine.AnimationEvent", "Object", "UnityEngine.Object", "GameObject", "UnityEngine.GameObject",
	};

	private sealed class Clip
	{
		public required string Path { get; init; }
		public List<(string Function, int Line)> Events { get; } = new();
	}

	public static void Run(string root, CodeModel model, List<string> problems)
	{
		var assets = Path.Combine(root, "Assets");
		if (!Directory.Exists(assets))
		{
			return;
		}
		var clips = new Dictionary<string, Clip>(StringComparer.OrdinalIgnoreCase);
		foreach (var file in Directory.EnumerateFiles(assets, "*.anim", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
		{
			var relative = CodeModel.Relative(root, file);
			var guid = MetaGuid(file);
			var clip = new Clip { Path = relative };
			foreach (var document in UnityYaml.Read(file))
			{
				foreach (var node in document.Children.SelectMany(UnityYaml.Walk))
				{
					if (node.Child("functionName") is { } function && function.Value.Trim().Length > 0)
					{
						clip.Events.Add((function.Value.Trim(), function.Line));
					}
					if (node.ChildValue("classID")?.Trim() == "114" && node.Child("attribute") is { } attribute)
					{
						CheckScriptCurve(relative, model, node, attribute, problems);
					}
				}
			}
			if (guid != null)
			{
				clips[guid] = clip;
			}
		}

		var played = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var file in Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories)
					 .Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
					 .Where(p => !YamlChecks.IsTestFixture(root, p))
					 .OrderBy(p => p, StringComparer.Ordinal))
		{
			CheckPlayers(root, CodeModel.Relative(root, file), UnityYaml.Read(file), model, clips, played, problems);
		}
		foreach (var (guid, clip) in clips.OrderBy(c => c.Value.Path, StringComparer.Ordinal))
		{
			if (clip.Events.Count > 0 && !played.Contains(guid))
			{
				problems.Add($"{clip.Path}: has animation events, but no prefab or scene plays it, so their receivers cannot be checked");
			}
		}
	}

	private static void CheckScriptCurve(string relative, CodeModel model, YamlNode curve, YamlNode attribute, List<string> problems)
	{
		var field = attribute.Value.Trim().Split('.')[0];
		var guid = curve.Child("script") is { } script ? UnityYaml.ScriptGuid(script.Value) : null;
		if (guid == null || !model.GuidToScript.TryGetValue(guid, out var scriptPath))
		{
			problems.Add($"{relative}: curve {curve.ChildValue("path")?.Trim()}/{attribute.Value.Trim()} animates a script that does not exist (line {attribute.Line})");
			return;
		}
		var type = model.TypeForScript(scriptPath);
		if (type == null || BehaviourProperties.Contains(field))
		{
			return;
		}
		RecordPath(model, type, attribute.Value.Trim().Split('.'));
		var exists = model.BaseChain(type).Prepend(type)
			.SelectMany(t => t.Fields)
			.Any(f => f.IsSerializedField && f.Name == field);
		if (!exists)
		{
			problems.Add($"{relative}: curve {curve.ChildValue("path")?.Trim()}/{attribute.Value.Trim()} animates {type.NameWithoutNamespace}.{field}, which is not a serialized field; animation curves bind by the current field name (line {attribute.Line})");
		}
	}

	// A curve on a field of a nested serialized type (settings.weight, or
	// items.Array.data[0].weight for a list) binds by every name in its path,
	// so each is recorded with the type it is looked up on; a name past a type
	// the model cannot resolve is recorded for any type, and the path ends at
	// a Unity value type that no game type answers to.
	private static readonly HashSet<string> UnityValueTypes = new(StringComparer.Ordinal)
	{
		"Color", "Color32", "Vector2", "Vector3", "Vector4", "Vector2Int", "Vector3Int", "Quaternion", "Rect", "Bounds", "Matrix4x4",
		"Keyframe",
	};

	private static void RecordPath(CodeModel model, ModelType type, string[] segments)
	{
		ModelType? current = type;
		for (var i = 0; i < segments.Length; i++)
		{
			if (segments[i] == "Array" && i + 1 < segments.Length && segments[i + 1].StartsWith("data[", StringComparison.Ordinal))
			{
				i++;
				continue;
			}
			model.Record(current, segments[i]);
			var field = current == null ? null : model.BaseChain(current).Prepend(current).SelectMany(t => t.Fields)
				.FirstOrDefault(f => f.IsSerializedField && f.Name == segments[i]);
			if (field == null)
			{
				current = null;
				continue;
			}
			var list = i + 1 < segments.Length && segments[i + 1] == "Array";
			var typeName = list ? model.ElementTypeName(field.TypeName) : field.TypeName;
			// The field's type is bound like the compiler binds it, so a game
			// type named like a Unity type (Example.Color) is followed, and a
			// Unity type is not mistaken for a game type of the same name.
			current = model.FieldType(field, list, out var bound);
			var simple = CodeModel.NormalizeTypeName(typeName).Split('.').Last();
			if (!bound && (model.IsUnityType(CodeModel.NormalizeTypeName(typeName)) || UnityValueTypes.Contains(simple)))
			{
				// Color.a, Vector3.x: Unity's own fields, which no rename touches.
				return;
			}
		}
	}

	private static void CheckPlayers(
		string root,
		string relative,
		List<YamlDocument> documents,
		CodeModel model,
		Dictionary<string, Clip> clips,
		HashSet<string> played,
		List<string> problems)
	{
		foreach (var document in documents)
		{
			IEnumerable<string> guids;
			bool playbackOwner = document.ClassId == 114 && IsAnimationPlayback(document, model);
			if (document.ClassId == 111 || playbackOwner)
			{
				// Animation and AnimationPlayback both name their clips in
				// m_Animation/m_Animations or m_Clip/m_Clips.
				guids = ClipGuids(document);
			}
			else if (document.ClassId == 95 && document.Child("m_Controller") is { } controller &&
					 UnityYaml.ScriptGuid(controller.Value) is { } controllerGuid &&
					 FindByGuid(root, controllerGuid, ".controller") is { } controllerPath)
			{
				guids = ClipGuids(UnityYaml.Read(controllerPath).SelectMany(d => d.Children));
			}
			else
			{
				continue;
			}
			var gameObject = UnityYaml.FileIdOf(document.Child("m_GameObject")?.Value ?? "");
			var scripts = documents
				.Where(d => d.TypeName == "MonoBehaviour" && UnityYaml.FileIdOf(d.Child("m_GameObject")?.Value ?? "") == gameObject)
				.Select(d => d.Child("m_Script") is { } s ? UnityYaml.ScriptGuid(s.Value) : null)
				.Where(g => g != null && model.GuidToScript.ContainsKey(g))
				.Select(g => model.TypeForScript(model.GuidToScript[g!]))
				.OfType<ModelType>()
				.ToList();
			foreach (var guid in guids.Distinct(StringComparer.OrdinalIgnoreCase))
			{
				if (!clips.TryGetValue(guid, out var clip))
				{
					continue;
				}
				played.Add(guid);
				foreach (var (function, line) in clip.Events)
				{
					var methods = scripts.SelectMany(s => model.FindMethods(s, function)).ToList();
					if (methods.Count == 0)
					{
						problems.Add($"{relative}: an object plays {clip.Path}, whose event \"{function}\" (line {line}) has no receiver method on its scripts ({string.Join(", ", scripts.Select(s => s.SimpleName))}) (line {document.Line})");
					}
					else if (!methods.Any(m => CanReceive(model, m, playbackOwner)))
					{
						string signature = playbackOwner ? "one AnimationPlayback can pass" : "one an animation event can pass";
						problems.Add($"{relative}: an object plays {clip.Path}, whose event \"{function}\" has no receiver with no parameter or {signature} (line {document.Line})");
					}
				}
			}
		}
	}

	private static IEnumerable<string> ClipGuids(YamlDocument document)
	{
		return ClipGuids(document.Children);
	}

	private static IEnumerable<string> ClipGuids(IEnumerable<YamlNode> nodes)
	{
		return nodes.SelectMany(UnityYaml.Walk)
			.Select(n => n.Value)
			.Where(v => UnityYaml.FileIdOf(v)?.ToString() == ClipFileId)
			.Select(UnityYaml.ScriptGuid)
			.OfType<string>();
	}

	private static bool IsAnimationPlayback(YamlDocument document, CodeModel model)
	{
		var guid = document.Child("m_Script") is { } script ? UnityYaml.ScriptGuid(script.Value) : null;
		if (guid == null || !model.GuidToScript.TryGetValue(guid, out var scriptPath))
		{
			return false;
		}
		return model.TypeForScript(scriptPath)?.FullName == PlaybackType;
	}

	private static bool CanReceive(CodeModel model, ModelMethod method, bool playback)
	{
		if (method.ParameterTypes.Count == 0)
		{
			return true;
		}
		if (method.ParameterTypes.Count > 1)
		{
			return false;
		}
		var type = CodeModel.NormalizeTypeName(method.ParameterTypes[0]);
		if (playback)
		{
			// AnimationPlayback.InvokeReceiver tries exactly these two signatures
			// after the parameterless one; anything else is never called.
			return type is "AnimationEvent" or "UnityEngine.AnimationEvent" or "PlaybackEvent" or "RiseAndSwine.Modding.PlaybackEvent";
		}
		if (EventParameterTypes.Contains(type))
		{
			return true;
		}
		var resolved = model.ResolveTypeName(type);
		return resolved != null && (resolved.IsEnum || model.IsComponentType(resolved));
	}

	private static string? MetaGuid(string file)
	{
		var meta = file + ".meta";
		if (!File.Exists(meta))
		{
			return null;
		}
		foreach (var line in File.ReadLines(meta))
		{
			if (line.StartsWith("guid: ", StringComparison.Ordinal))
			{
				return line[6..].Trim();
			}
		}
		return null;
	}

	private static readonly Dictionary<string, string?> ControllerPaths = new(StringComparer.OrdinalIgnoreCase);

	private static string? FindByGuid(string root, string guid, string extension)
	{
		if (ControllerPaths.TryGetValue(root + "|" + guid, out var cached))
		{
			return cached;
		}
		string? found = null;
		foreach (var meta in Directory.EnumerateFiles(Path.Combine(root, "Assets"), "*" + extension + ".meta", SearchOption.AllDirectories))
		{
			if (MetaGuid(meta[..^5]) == guid)
			{
				found = meta[..^5];
				break;
			}
		}
		ControllerPaths[root + "|" + guid] = found;
		return found;
	}
}
