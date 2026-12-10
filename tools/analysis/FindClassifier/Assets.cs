using System.Globalization;
using System.Text;
using NameCheck;

namespace FindClassifier;

/// <summary>A GameObject as it exists at edit time in a prefab or scene.</summary>
internal sealed class Node
{
	public AssetFile File { get; set; } = null!;
	// The GameObject's file ID in the file that declares it (for a node
	// cloned from a nested prefab instance, its ID in the source prefab).
	public long Id { get; init; }
	// Null when the name could not be read (a value split across lines).
	public string? Name { get; set; }
	// Null when not known.
	public bool? Active { get; set; }
	public Node? Parent { get; set; }
	public List<Node> Children { get; } = new();
	// A child could not be resolved, so no lookup below this node is proven.
	public bool ChildrenUnknown { get; set; }
	// Inside a nested prefab instance the classifier could not resolve:
	// nothing about this node is proven.
	public bool Unresolved { get; set; }
	// The MonoBehaviour scripts on the object: (component file ID, script GUID).
	public List<(long Component, string Guid)> Scripts { get; } = new();
	// For a node cloned from a nested prefab instance: the node of the
	// source prefab it stands for, and the instance.
	public Node? Original { get; private set; }
	public Instance? Instance { get; private set; }

	public bool IsRoot => Parent == null;

	public IEnumerable<Node> SelfAndDescendants()
	{
		yield return this;
		foreach (var child in Children)
		{
			foreach (var node in child.SelfAndDescendants())
				yield return node;
		}
	}

	public string HierarchyPath()
	{
		var names = new List<string>();
		for (var node = this; node != null; node = node.Parent)
			names.Insert(0, node.Name ?? "?");
		return string.Join("/", names);
	}

	public void SetInstance(Instance instance) => Instance = instance;

	public Node Clone(Node? parent, AssetFile file, Dictionary<Node, Node> map)
	{
		var copy = new Node { File = file, Id = Id, Name = Name, Active = Active, Parent = parent, ChildrenUnknown = ChildrenUnknown, Unresolved = Unresolved, Original = this };
		copy.Scripts.AddRange(Scripts);
		map[this] = copy;
		foreach (var child in Children)
			copy.Children.Add(child.Clone(copy, file, map));
		return copy;
	}
}

/// <summary>A nested prefab instance (or a variant's base) and what it overrides.</summary>
internal sealed class Instance
{
	public long Id { get; init; }
	public string? SourceGuid { get; init; }
	public AssetFile? Source { get; init; }
	// m_Modifications: the target's GUID and file ID, and the property path.
	public List<(string? Guid, long Id, string PropertyPath)> Modifications { get; } = new();
}

internal sealed class AssetFile
{
	public string Path { get; init; } = "";
	public bool IsScene { get; init; }
	public List<Node> Roots { get; } = new();
	// The GameObject nodes of the file by their own file ID, and by the file
	// IDs of their Transforms (used to resolve instances of this prefab).
	public Dictionary<long, Node> ByGameObject { get; } = new();
	public Dictionary<long, Node> ByTransform { get; } = new();
	public Dictionary<long, (Node Node, string Guid)> ByComponent { get; } = new();
	// The file nests prefab instances: its IDs above do not cover them.
	public bool HasInstances { get; set; }
	// Script GUIDs anywhere in the file, nested instances included.
	public HashSet<string> AllScriptGuids { get; } = new(StringComparer.Ordinal);

	public IEnumerable<Node> Nodes() => Roots.SelectMany(r => r.SelfAndDescendants());
}

/// <summary>
/// Every prefab and scene under Assets, read with the name checker's Unity
/// YAML reader and resolved into GameObject hierarchies. Nested prefab
/// instances (only the baked levels have them) are cloned from their source
/// prefab with the instance's name and active overrides, removed objects,
/// added objects and added components applied. An instance whose source
/// itself nests instances is left unresolved, and everything under it counts
/// as unproven.
/// </summary>
internal sealed class Assets
{
	public Dictionary<string, string> GuidToPath { get; } = new(StringComparer.Ordinal);
	public List<AssetFile> Files { get; } = new();
	public List<string> Problems { get; } = new();

	private readonly string _root;
	private readonly Dictionary<string, AssetFile?> _cache = new(StringComparer.Ordinal);
	private readonly HashSet<string> _loading = new(StringComparer.Ordinal);

	private Assets(string root) => _root = root;

	public static Assets Load(string root)
	{
		var assets = new Assets(root);
		var folder = System.IO.Path.Combine(root, "Assets");
		var paths = new List<string>();
		foreach (var meta in Directory.EnumerateFiles(folder, "*.meta", SearchOption.AllDirectories))
		{
			var asset = Code.Relative(root, meta[..^".meta".Length]);
			if (Code.MetaGuid(meta) is { Length: > 0 } guid)
				assets.GuidToPath[guid] = asset;
		}
		foreach (var file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
		{
			if (file.EndsWith(".prefab", StringComparison.Ordinal) || file.EndsWith(".unity", StringComparison.Ordinal))
				paths.Add(Code.Relative(root, file));
		}
		foreach (var path in paths.OrderBy(p => p, StringComparer.Ordinal))
		{
			if (assets.Get(path) is { } file)
				assets.Files.Add(file);
		}
		return assets;
	}

	private AssetFile? Get(string path)
	{
		if (_cache.TryGetValue(path, out var cached))
			return cached;
		if (!_loading.Add(path))
		{
			Problems.Add($"{path}: nests itself");
			return null;
		}
		AssetFile? file;
		try
		{
			file = Build(path);
		}
		catch (Exception e) when (e is IOException or FormatException or InvalidDataException)
		{
			Problems.Add($"{path}: cannot read: {e.Message}");
			file = null;
		}
		_loading.Remove(path);
		_cache[path] = file;
		return file;
	}

	private sealed record TransformDoc(long Id, long GameObject, long Father, List<long> Children);

	private AssetFile Build(string path)
	{
		var full = System.IO.Path.Combine(_root, path);
		var lines = File.ReadAllLines(full);
		var docs = UnityYaml.Read(full);
		var file = new AssetFile { Path = path, IsScene = path.EndsWith(".unity", StringComparison.Ordinal) };
		var transforms = new Dictionary<long, TransformDoc>();
		// Stripped objects: their instance and the object they stand for in its source.
		var stripped = new Dictionary<long, (long Instance, long Source)>();
		var instances = new Dictionary<long, YamlDocument>();
		var behaviours = new List<YamlDocument>();
		foreach (var doc in docs)
		{
			var instance = Ref(doc.Child("m_PrefabInstance")?.Value);
			if (doc.ClassId == 1001)
			{
				instances[doc.FileId] = doc;
				continue;
			}
			if (instance != 0)
			{
				stripped[doc.FileId] = (instance, Ref(doc.Child("m_CorrespondingSourceObject")?.Value));
				continue;
			}
			switch (doc.ClassId)
			{
				case 1:
					var node = new Node
					{
						File = file,
						Id = doc.FileId,
						Name = Scalar(doc.Child("m_Name"), lines),
						Active = doc.Child("m_IsActive")?.Value switch { "1" => true, "0" => false, _ => null },
					};
					file.ByGameObject[doc.FileId] = node;
					break;
				case 4 or 224:
					transforms[doc.FileId] = new TransformDoc(
						doc.FileId,
						Ref(doc.Child("m_GameObject")?.Value),
						Ref(doc.Child("m_Father")?.Value),
						doc.Child("m_Children")?.Items.Select(i => Ref(i.Value)).ToList() ?? new List<long>());
					break;
				case 114:
					behaviours.Add(doc);
					break;
			}
		}
		foreach (var transform in transforms.Values)
		{
			if (file.ByGameObject.TryGetValue(transform.GameObject, out var node))
				file.ByTransform[transform.Id] = node;
			else
				Problems.Add($"{path}: Transform {transform.Id} has no GameObject");
		}

		// Nested prefab instances, cloned from their source.
		var instanceRoots = new Dictionary<long, Node>();
		var instanceMaps = new Dictionary<long, (AssetFile? Source, Dictionary<Node, Node> Map)>();
		foreach (var (id, doc) in instances)
		{
			file.HasInstances = true;
			var (root, source, map) = Instantiate(file, doc, lines);
			instanceRoots[id] = root;
			instanceMaps[id] = (source, map);
		}
		Node? FromStripped(long strippedId, bool transform)
		{
			if (!stripped.TryGetValue(strippedId, out var s) || !instanceMaps.TryGetValue(s.Instance, out var m) || m.Source == null)
				return null;
			var lookup = transform ? m.Source.ByTransform : m.Source.ByGameObject;
			return lookup.TryGetValue(s.Source, out var original) && m.Map.TryGetValue(original, out var copy) ? copy : null;
		}

		// Parents and children, in m_Children order.
		foreach (var transform in transforms.Values)
		{
			if (!file.ByTransform.TryGetValue(transform.Id, out var node))
				continue;
			foreach (var childId in transform.Children)
			{
				Node? child = null;
				if (file.ByTransform.TryGetValue(childId, out var own))
					child = own;
				else if (stripped.TryGetValue(childId, out var s) && instanceRoots.TryGetValue(s.Instance, out var instanceRoot))
					child = instanceRoot;
				if (child == null)
				{
					node.ChildrenUnknown = true;
					Problems.Add($"{path}: child {childId} of {node.Name} is not in the file");
					continue;
				}
				child.Parent = node;
				node.Children.Add(child);
			}
		}
		foreach (var transform in transforms.Values)
		{
			if (!file.ByTransform.TryGetValue(transform.Id, out var node))
				continue;
			if (transform.Father == 0)
			{
				file.Roots.Add(node);
			}
			else if (node.Parent == null)
			{
				// An object added under an object of a nested instance.
				var parent = file.ByTransform.TryGetValue(transform.Father, out var own) ? own : FromStripped(transform.Father, transform: true);
				if (parent == null)
				{
					node.Unresolved = true;
					file.Roots.Add(node);
					continue;
				}
				node.Parent = parent;
				parent.Children.Add(node);
			}
		}
		foreach (var (id, doc) in instances)
		{
			var root = instanceRoots[id];
			if (root.Parent != null)
				continue;
			var parentId = Ref(doc.Child("m_Modification")?.Child("m_TransformParent")?.Value);
			if (parentId == 0)
			{
				file.Roots.Add(root);
				continue;
			}
			var parent = file.ByTransform.TryGetValue(parentId, out var own) ? own : FromStripped(parentId, transform: true);
			if (parent == null)
			{
				root.Unresolved = true;
				file.Roots.Add(root);
				continue;
			}
			root.Parent = parent;
			parent.Children.Add(root);
		}

		foreach (var doc in behaviours)
		{
			var guid = UnityYaml.ScriptGuid(doc.Child("m_Script")?.Value ?? "");
			if (guid == null)
				continue;
			var owner = Ref(doc.Child("m_GameObject")?.Value);
			var node = file.ByGameObject.TryGetValue(owner, out var own) ? own : FromStripped(owner, transform: false);
			if (node == null)
			{
				Problems.Add($"{path}: MonoBehaviour {doc.FileId} has no GameObject");
				continue;
			}
			node.Scripts.Add((doc.FileId, guid));
			file.ByComponent[doc.FileId] = (node, guid);
		}
		foreach (var node in file.Nodes())
		{
			foreach (var (_, guid) in node.Scripts)
				file.AllScriptGuids.Add(guid);
		}
		foreach (var (source, _) in instanceMaps.Values)
		{
			if (source != null)
				file.AllScriptGuids.UnionWith(source.AllScriptGuids);
		}
		return file;
	}

	// A clone of the instance's source prefab with the instance's
	// modifications applied, and the map from source nodes to their copies.
	private (Node Root, AssetFile? Source, Dictionary<Node, Node> Map) Instantiate(AssetFile file, YamlDocument doc, string[] lines)
	{
		var map = new Dictionary<Node, Node>();
		var guid = UnityYaml.ScriptGuid(doc.Child("m_SourcePrefab")?.Value ?? "");
		var source = guid != null && GuidToPath.TryGetValue(guid, out var sourcePath) && sourcePath.EndsWith(".prefab", StringComparison.Ordinal)
			? Get(sourcePath)
			: null;
		if (source == null || source.HasInstances || source.Roots.Count != 1)
		{
			// Not resolved: an opaque node that may hold any script its source holds.
			var opaque = new Node { File = file, Id = doc.FileId, Unresolved = true, ChildrenUnknown = true };
			if (source != null)
			{
				foreach (var script in source.AllScriptGuids)
					opaque.Scripts.Add((0, script));
			}
			return (opaque, source, map);
		}
		var root = source.Roots[0].Clone(null, file, map);
		var modification = doc.Child("m_Modification");
		var instance = new Instance { Id = doc.FileId, SourceGuid = guid, Source = source };
		foreach (var item in modification?.Child("m_Modifications")?.Items ?? new List<YamlNode>())
			instance.Modifications.Add((UnityYaml.ScriptGuid(item.ChildValue("target") ?? ""), Ref(item.ChildValue("target")), item.ChildValue("propertyPath") ?? ""));
		foreach (var copy in map.Values)
			copy.SetInstance(instance);
		Node? Target(string? value)
		{
			if (UnityYaml.ScriptGuid(value ?? "") != guid)
				return null;
			var id = Ref(value);
			return source.ByGameObject.TryGetValue(id, out var original) && map.TryGetValue(original, out var copy) ? copy : null;
		}
		foreach (var item in modification?.Child("m_Modifications")?.Items ?? new List<YamlNode>())
		{
			var property = item.ChildValue("propertyPath");
			if (property is not ("m_Name" or "m_IsActive"))
				continue;
			var target = Target(item.ChildValue("target"));
			if (target == null)
			{
				// A name or active flag on an object the classifier cannot place.
				if (IsGameObject(source, guid, item.ChildValue("target")) is not false)
					root.ChildrenUnknown = true;
				continue;
			}
			if (property == "m_Name")
				target.Name = Scalar(item.Child("value"), lines);
			else
				target.Active = item.ChildValue("value") switch { "1" => true, "0" => false, _ => null };
		}
		foreach (var item in modification?.Child("m_RemovedGameObjects")?.Items ?? new List<YamlNode>())
		{
			var target = Target(item.Value);
			if (target == null)
			{
				root.ChildrenUnknown = true;
				continue;
			}
			if (target.Parent == null)
				target.Unresolved = true;
			else
				target.Parent.Children.Remove(target);
		}
		foreach (var item in modification?.Child("m_RemovedComponents")?.Items ?? new List<YamlNode>())
		{
			var id = Ref(item.Value);
			if (source.ByComponent.TryGetValue(id, out var component) && map.TryGetValue(component.Node, out var copy))
				copy.Scripts.RemoveAll(s => s.Component == id);
		}
		return (root, source, map);
	}

	// Whether a modification target is a GameObject of the source; null when unknown.
	private static bool? IsGameObject(AssetFile source, string? guid, string? value)
	{
		if (UnityYaml.ScriptGuid(value ?? "") != guid)
			return null;
		var id = Ref(value);
		if (source.ByGameObject.ContainsKey(id))
			return true;
		return source.ByTransform.ContainsKey(id) || source.ByComponent.ContainsKey(id) ? false : null;
	}

	public static long Ref(string? value) => value == null ? 0 : UnityYaml.FileIdOf(value) ?? 0;

	// A scalar's value, unquoted; null when it continues on the next line,
	// which the name checker's reader does not join.
	public static string? Scalar(YamlNode? node, string[] lines)
	{
		if (node == null)
			return null;
		if (node.Line < lines.Length)
		{
			var next = lines[node.Line];
			var indent = next.Length - next.TrimStart(' ').Length;
			if (next.Trim().Length > 0 && indent > node.Indent && !next.TrimStart().StartsWith("- ", StringComparison.Ordinal))
				return null;
		}
		return Unquote(node.Value);
	}

	public static string? Unquote(string raw)
	{
		if (raw.Length == 0)
			return raw;
		if (raw[0] == '\'')
		{
			if (raw.Length < 2 || raw[^1] != '\'')
				return null;
			return raw[1..^1].Replace("''", "'");
		}
		if (raw[0] != '"')
			return raw;
		if (raw.Length < 2 || raw[^1] != '"' || raw.EndsWith("\\\"", StringComparison.Ordinal) && !raw.EndsWith("\\\\\"", StringComparison.Ordinal))
			return null;
		var text = new StringBuilder();
		var body = raw[1..^1];
		for (var i = 0; i < body.Length; i++)
		{
			if (body[i] != '\\')
			{
				text.Append(body[i]);
				continue;
			}
			if (++i >= body.Length)
				return null;
			switch (body[i])
			{
				case '\\': text.Append('\\'); break;
				case '"': text.Append('"'); break;
				case '/': text.Append('/'); break;
				case ' ': text.Append(' '); break;
				case '0': text.Append('\0'); break;
				case 'a': text.Append('\a'); break;
				case 'b': text.Append('\b'); break;
				case 't': text.Append('\t'); break;
				case 'n': text.Append('\n'); break;
				case 'r': text.Append('\r'); break;
				case 'e': text.Append('\u001b'); break;
				case 'x' or 'u' or 'U':
					var length = body[i] switch { 'x' => 2, 'u' => 4, _ => 8 };
					if (i + length >= body.Length)
						return null;
					if (!int.TryParse(body.AsSpan(i + 1, length), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
						return null;
					text.Append(char.ConvertFromUtf32(code));
					i += length;
					break;
				default:
					return null;
			}
		}
		return text.ToString();
	}
}
