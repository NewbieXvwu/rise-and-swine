using Microsoft.CodeAnalysis;

namespace FindClassifier;

/// <summary>
/// Whether code anywhere can change what a Find site finds before or after
/// the call, so that a serialized reference to the edit-time object would
/// differ from what the lookup returns. Every change in the code
/// (Code.Mutations) is checked against the objects the lookup goes through
/// in each user; a change bounded to objects with some script counts only
/// when such an object is on the lookup's path (or beside it, for a change
/// that can give an object the target's name), and an unbounded change
/// counts for every site.
/// </summary>
internal sealed class MutationCheck
{
	public const string OwnType = "type changes the hierarchy at run time";
	public const string OtherType = "another type can change the target";
	public const string AnyObject = "an object of any type is changed at run time";
	public const string UnboundedSection = "Changes the classifier cannot bound";

	private readonly Code _code;
	private readonly HashSet<string> _usedGuids;
	private readonly Dictionary<string, HashSet<string>?> _carriers = new(StringComparer.Ordinal);

	public MutationCheck(Code code, Assets assets)
	{
		_code = code;
		_usedGuids = assets.Files.SelectMany(f => f.Nodes()).SelectMany(n => n.Scripts).Select(s => s.Guid).ToHashSet(StringComparer.Ordinal);
	}

	public IEnumerable<(string Key, string Detail)> Reasons(Site site, List<(Node User, List<Node> Path)> found, Node? target)
	{
		var buckets = new SortedDictionary<string, List<Mutation>>(StringComparer.Ordinal);
		foreach (var mutation in _code.Mutations)
		{
			// Two bounds on the changed object, each sound on its own: the
			// component it carries, and the prefabs and scenes it can be in.
			var guids = mutation.Carrier == null ? null : Guids(mutation.Carrier);
			var anchors = Anchors(mutation.Origin);
			var harmful = site.Kind == FindKind.Transform
				? HarmsTransform(mutation, guids, found) && (anchors == null || found.Any(p => p.User.File.AllScriptGuids.Overlaps(anchors)))
				: HarmsGameObject(mutation, guids, target) && (anchors == null || target != null && target.File.AllScriptGuids.Overlaps(anchors));
			if (!harmful)
				continue;
			var key = mutation.Type != null && site.Script != null &&
				(Code.Derives(site.Script, mutation.Type) || Code.Derives(mutation.Type, site.Script))
				? OwnType
				: guids != null || anchors != null ? OtherType : AnyObject;
			if (!buckets.TryGetValue(key, out var list))
				buckets[key] = list = new List<Mutation>();
			list.Add(mutation);
		}
		foreach (var key in new[] { OwnType, OtherType, AnyObject })
		{
			if (!buckets.TryGetValue(key, out var list))
				continue;
			// The same for every site: the report lists them once.
			if (key == AnyObject)
			{
				yield return (key, $"{list.Select(m => m.Where).Distinct().Count()} changes, listed under \"{UnboundedSection}\"");
				continue;
			}
			var shown = list.OrderBy(m => m.Where, StringComparer.Ordinal).Select(m => $"{m.Describe()} at `{m.Where[Code.GameFolder.Length..]}`").Distinct().ToList();
			yield return (key, shown.Count > 3 ? string.Join("; ", shown.Take(3)) + $"; and {shown.Count - 3} more" : string.Join("; ", shown));
		}
	}

	// A change neither bound can limit: it counts for every site.
	public bool Unbounded(Mutation mutation) =>
		(mutation.Carrier == null || Guids(mutation.Carrier) == null) && Anchors(mutation.Origin) == null;

	// Transform.Find returns the first child of each name, and finds inactive
	// objects too. It changes when an object on the path is moved, renamed or
	// destroyed, or when an object beside the path gets a path name or is
	// moved before its namesake.
	private static bool HarmsTransform(Mutation mutation, HashSet<string>? guids, List<(Node User, List<Node> Path)> found)
	{
		if (mutation.Change == Change.Deactivate)
			return false;
		if (guids == null)
			return true;
		bool Carries(Node node) => node.Scripts.Any(s => guids.Contains(s.Guid));
		// The objects whose children the lookup searches.
		IEnumerable<Node> Searched((Node User, List<Node> Path) p) => p.Path.SkipLast(1).Prepend(p.User);
		return mutation.Change switch
		{
			Change.Reparent or Change.Destroy => found.Any(p => p.Path.Any(Carries)),
			Change.DetachChildren => found.Any(p => Searched(p).Any(Carries)),
			// A constant new name is also a name given at run time (Code.CreatedNames).
			Change.Rename => found.Any(p => p.Path.Any(Carries) || mutation.NewName == null && Searched(p).SelectMany(n => n.Children).Any(Carries)),
			Change.Reorder => found.Any(p => Searched(p).SelectMany(n => n.Children).Any(Carries)),
			_ => true,
		};
	}

	// GameObject.Find returns an active object of that name anywhere; the
	// order of siblings does not matter, their activity does.
	private bool HarmsGameObject(Mutation mutation, HashSet<string>? guids, Node? target)
	{
		if (mutation.Change == Change.Reorder)
			return false;
		if (guids == null)
			return true;
		// No single target: the site is Manual already.
		if (target == null)
			return false;
		bool Carries(Node node) => node.Scripts.Any(s => guids.Contains(s.Guid));
		var chain = new List<Node>();
		for (var node = target; node != null; node = node.Parent)
			chain.Add(node);
		return mutation.Change switch
		{
			// Any object with the script, in any scene or instantiated prefab, may take the name.
			Change.Rename => Carries(target) || mutation.NewName == null && guids.Overlaps(_usedGuids),
			_ => chain.Any(Carries),
		};
	}

	// The script GUIDs whose prefabs and scenes the object can be in; null
	// when it can be anywhere.
	private HashSet<string>? Anchors(Origin origin)
	{
		if (origin.Reach == Reach.Outside)
			return null;
		var all = new HashSet<string>(StringComparer.Ordinal);
		foreach (var anchor in origin.Anchors)
		{
			if (Guids(anchor) is not { } guids)
				return null;
			all.UnionWith(guids);
		}
		return all;
	}

	// The script GUIDs of the carrier and its subclasses; null when one of
	// them is added at run time, which can put it on any object.
	private HashSet<string>? Guids(INamedTypeSymbol carrier) => Guids(Code.MetadataName(carrier));

	private HashSet<string>? Guids(string carrier)
	{
		if (_carriers.TryGetValue(carrier, out var cached))
			return cached;
		var types = _code.Equivalents(carrier).SelectMany(_code.SelfAndSubtypes).ToList();
		HashSet<string>? guids = types.Any(t => _code.AddedAtRunTime.Contains(t))
			? null
			: types.Select(t => _code.ScriptGuids.TryGetValue(t, out var g) ? g : null).OfType<string>().ToHashSet(StringComparer.Ordinal);
		_carriers[carrier] = guids;
		return guids;
	}
}
