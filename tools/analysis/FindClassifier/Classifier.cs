using System.Text;
using Microsoft.CodeAnalysis;

namespace FindClassifier;

internal sealed record Hazard(string Key, string Detail);

internal sealed class Result
{
	public Site Site { get; init; } = null!;
	public List<Hazard> Hazards { get; } = new();
	public int Users { get; set; }
	public int UserFiles { get; set; }
	public string Folder => Classifier.FolderOf(Site.File);
}

/// <summary>
/// Lists, for each Find site, the hazards the tool found for turning it into
/// a serialized reference (docs/plans/phase-h5.md, 3a): what someone
/// migrating the site by hand has to check. The hazards are checked in a
/// fixed order and all of them are kept. A site with none is not proven
/// safe: the analysis does not follow everything (the report's first
/// section says what it does not see), and the migration is reviewed site by
/// site with evidence.
/// </summary>
internal static class Classifier
{
	public static string FolderOf(string file)
	{
		if (!file.StartsWith(Code.GameFolder, StringComparison.Ordinal))
			return "(outside Assets/Scripts/Game)";
		var rest = file[Code.GameFolder.Length..];
		var slash = rest.IndexOf('/');
		return slash < 0 ? "(root)" : rest[..slash];
	}

	public static List<Result> Classify(Code code, Assets assets)
	{
		var users = new Dictionary<string, List<Node>>(StringComparer.Ordinal);
		var byName = new Dictionary<string, List<Node>>(StringComparer.Ordinal);
		var unreadable = 0;
		foreach (var file in assets.Files)
		{
			foreach (var node in file.Nodes())
			{
				foreach (var (_, guid) in node.Scripts)
				{
					if (!users.TryGetValue(guid, out var list))
						users[guid] = list = new List<Node>();
					if (!list.Contains(node))
						list.Add(node);
				}
				if (node.Name == null || node.Unresolved)
					unreadable++;
				else
				{
					if (!byName.TryGetValue(node.Name, out var named))
						byName[node.Name] = named = new List<Node>();
					named.Add(node);
				}
			}
		}

		var mutations = new MutationCheck(code, assets);
		var results = new List<Result>();
		foreach (var site in code.Sites)
		{
			var result = new Result { Site = site };
			var hazards = result.Hazards;
			void Add(string key, string detail = "") => hazards.Add(new Hazard(key, detail));

			if (site.File.StartsWith(Code.GameFolder + "TestSupport/", StringComparison.Ordinal))
				Add("test support code", "test harness code, not game code");
			if (site.EditorOnly)
				Add("Editor-only code", "only compiled with UNITY_EDITOR");
			var path = site.FullPath;
			if (path == null)
				Add("non-literal path", site.Anchor == Anchor.Chain && site.Argument != null ? "an earlier link of the chain is not constant" : $"argument `{site.ArgumentText}`");

			// Who runs the call.
			List<Node> scriptUsers = new();
			if (site.Script == null)
			{
				Add("not in a component", site.NotComponent ?? "");
			}
			else
			{
				// Both compilations: a subclass only the Editor compiles still runs in Play mode.
				var types = code.Equivalents(site.Script).SelectMany(code.SelfAndSubtypes).Where(t => !t.IsAbstract).ToList();
				var guids = types.Select(t => code.ScriptGuids.TryGetValue(t, out var g) ? g : null).OfType<string>().ToHashSet(StringComparer.Ordinal);
				scriptUsers = guids.SelectMany(g => users.TryGetValue(g, out var list) ? list : Enumerable.Empty<Node>()).Distinct().ToList();
				result.Users = scriptUsers.Count;
				result.UserFiles = scriptUsers.Select(n => n.File.Path).Distinct().Count();
				var added = types.Where(t => code.AddedAtRunTime.Contains(t)).Select(t => t.Name).Distinct().ToList();
				if (added.Count > 0)
					Add("script added at run time", $"AddComponent of {string.Join(", ", added)}");
			}

			var found = new List<(Node User, List<Node> Path)>();
			Node? target = null;
			if (site.Kind == FindKind.Transform)
				found = ClassifyTransform(code, site, path, scriptUsers, Add);
			else
				target = ClassifyGameObject(site, path, scriptUsers, byName, unreadable, Add);

			if (path != null)
			{
				var created = path.Split('/').Where(segment => code.CreatedNames.Contains(segment) ||
					code.CreatedPrefixes.Any(prefix => segment.StartsWith(prefix, StringComparison.Ordinal))).ToList();
				if (created.Count > 0)
					Add("name given at run time", $"code creates or names objects `{string.Join("`, `", created)}`");
			}
			if (site.Script != null && path != null && (site.Kind == FindKind.Transform ? site.RootAnchor == Anchor.Self : !site.StaticContext))
			{
				foreach (var (key, detail) in mutations.Hazards(site, found, target))
					Add(key, detail);
			}
			results.Add(result);
		}
		return results;
	}

	// The users in which the path resolves, with the objects along it (the target last).
	private static List<(Node User, List<Node> Path)> ClassifyTransform(Code code, Site site, string? path, List<Node> scriptUsers, Action<string, string> add)
	{
		var found = new List<(Node User, List<Node> Path)>();
		switch (site.RootAnchor)
		{
			case Anchor.Other:
				add("receiver is not the script's own transform", $"`{(site.Anchor == Anchor.Chain ? Root(site).Receiver : site.Receiver)}`");
				return found;
			case Anchor.GlobalChain:
				add("lookup under a GameObject.Find result", "a scene-wide lookup");
				return found;
		}
		if (site.StaticContext)
		{
			add("receiver is not the script's own transform", "static context");
			return found;
		}
		if (site.Script == null || path == null)
			return found;
		if (path.Length == 0 || path.Split('/').Any(s => s.Length == 0 || s is "." or ".."))
		{
			add("unusual path", $"`{path}`");
			return found;
		}
		if (scriptUsers.Count == 0)
		{
			add("no prefab or scene uses the script", "");
			return found;
		}
		var missing = new List<Node>();
		var ambiguous = new List<Node>();
		var unknown = new List<Node>();
		foreach (var user in scriptUsers)
		{
			var nodes = new List<Node>();
			switch (Resolve(user, path, nodes))
			{
				case Outcome.Found: found.Add((user, nodes)); break;
				case Outcome.Missing: missing.Add(user); break;
				case Outcome.Ambiguous: ambiguous.Add(user); break;
				case Outcome.Unknown: unknown.Add(user); break;
			}
		}
		if (unknown.Count > 0)
			add("asset hierarchy not resolved", Where(unknown));
		if (missing.Count == scriptUsers.Count)
			add("target missing in every user", Where(missing));
		else if (missing.Count > 0)
			add("target missing in some users", $"{missing.Count} of {scriptUsers.Count}: {Where(missing)}");
		if (ambiguous.Count > 0)
			add("ambiguous: duplicate sibling names", Where(ambiguous));
		return found;
	}

	// The one object the name can find, when there is one.
	private static Node? ClassifyGameObject(Site site, string? path, List<Node> scriptUsers, Dictionary<string, List<Node>> byName, int unreadable, Action<string, string> add)
	{
		// A static member has no instance to hold a serialized field.
		if (site.StaticContext)
			add("static context", "no instance to hold a field");
		if (path == null)
			return null;
		if (path.Contains('/'))
		{
			add("GameObject.Find with a path", $"`{path}`");
			return null;
		}
		if (site.Script == null || site.StaticContext)
			return null;
		if (scriptUsers.Count == 0)
		{
			add("no prefab or scene uses the script", "");
			return null;
		}
		var prefabUsers = scriptUsers.Where(u => !u.File.IsScene).ToList();
		if (prefabUsers.Count > 0)
		{
			// GameObject.Find searches whatever scene the prefab is instantiated in.
			add("script on a prefab: the searched scene is not known", Where(prefabUsers));
			return null;
		}
		var named = byName.TryGetValue(path, out var list) ? list : new List<Node>();
		if (named.Count == 0)
		{
			add("no object of that name in any scene or prefab", "created at run time or missing");
			return null;
		}
		if (named.Count > 1)
		{
			add("name not unique across scenes and prefabs", $"{named.Count} objects, in {Where(named)}");
			return null;
		}
		if (unreadable > 0)
			add("some object names could not be read", $"{unreadable} objects");
		var target = named[0];
		var outside = scriptUsers.Where(u => u.File != target.File).ToList();
		if (outside.Count > 0)
			add("target not in the script's scene", $"target in {target.File.Path}; script in {Where(outside)}");
		for (var node = target; node != null; node = node.Parent)
		{
			if (node.Active != true)
			{
				add("target or an ancestor is inactive", $"`{node.HierarchyPath()}`");
				break;
			}
		}
		return target;
	}

	private static Site Root(Site site) => site.Anchor == Anchor.Chain && site.Inner != null ? Root(site.Inner) : site;

	private enum Outcome { Found, Missing, Ambiguous, Unknown }

	// Transform.Find takes the first child of each name, in m_Children
	// order; a serialized reference must not depend on that order, so every
	// segment must name exactly one child.
	private static Outcome Resolve(Node start, string path, List<Node> nodes)
	{
		if (start.Unresolved)
			return Outcome.Unknown;
		var current = start;
		foreach (var segment in path.Split('/'))
		{
			if (current.ChildrenUnknown || current.Children.Any(c => c.Name == null || c.Unresolved))
			{
				// An unreadable child might be the one.
				var known = current.Children.Where(c => c.Name == segment && !c.Unresolved).ToList();
				if (known.Count > 1)
					return Outcome.Ambiguous;
				return Outcome.Unknown;
			}
			var matches = current.Children.Where(c => c.Name == segment).ToList();
			if (matches.Count == 0)
				return Outcome.Missing;
			if (matches.Count > 1)
				return Outcome.Ambiguous;
			current = matches[0];
			nodes.Add(current);
		}
		return Outcome.Found;
	}

	private static string Where(List<Node> nodes)
	{
		var files = nodes.Select(n => n.File.Path).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
		var shown = string.Join(", ", files.Take(3).Select(f => $"`{f}`"));
		return files.Count > 3 ? $"{shown} and {files.Count - 3} more" : shown;
	}

	public static string Report(List<Result> results, Code code, Assets assets, string command)
	{
		var mutations = new MutationCheck(code, assets);
		var unbounded = code.Mutations.Where(mutations.Unbounded).GroupBy(m => m.Where).Select(g => g.First()).ToList();
		// A chained Find is one lookup: the outer link's path covers the inner one.
		var outerOf = results.Where(r => r.Site.Anchor == Anchor.Chain && r.Site.Inner != null)
			.ToDictionary(r => r.Site.Inner!, r => r);
		var text = new StringBuilder();
		text.AppendLine("# `transform.Find` / `GameObject.Find` inventory (H5 step 3a)");
		text.AppendLine();
		text.AppendLine($"Generated by `{command}`; do not edit by hand. Regenerate it before migrating a subsystem's lookups.");
		text.AppendLine("The approach is in `docs/plans/phase-h5.md` (3a) and the decision note");
		text.AppendLine("`.agents/notes/proposed/architecture/2026-12-10-transform-find-classifier.md`.");
		text.AppendLine();
		text.AppendLine("Every `Transform.Find` and `GameObject.Find` call in game code, with the hazards the tool found for turning it into a");
		text.AppendLine("serialized reference. Lookups move to serialized references by hand, subsystem by subsystem, when a refactor touches");
		text.AppendLine("that subsystem anyway, and each site is reviewed with evidence. The hazards say where to look first.");
		text.AppendLine();
		text.AppendLine("**An empty hazard list is not a proof that a site is safe to migrate.** The tool does not see everything:");
		text.AppendLine();
		text.AppendLine($"- changes to the hierarchy in another type that it cannot tie to a site are not repeated on every site; they are listed by folder under \"{MutationCheck.UnboundedSection}\" ({unbounded.Count} changes in {unbounded.Select(m => m.TypeName).Distinct().Count()} types), and any of them may reach any site;");
		text.AppendLine("- the bounds it ties changes with (the component the changed object carries, the prefabs and scenes it can come from) follow only the common data flows;");
		text.AppendLine($"- components added by a type known only at run time ({code.AddedByRunTimeType.Count} calls) and fields set through reflection ({code.SetByReflection.Count} calls) are listed at the end, not on the sites they may affect;");
		text.AppendLine("- code outside `Assets/Scripts` (packages, Editor scripts) is not read.");
		text.AppendLine();
		var nodes = assets.Files.SelectMany(f => f.Nodes()).ToList();
		text.AppendLine($"Read {assets.Files.Count(f => !f.IsScene)} prefabs and {assets.Files.Count(f => f.IsScene)} scenes: {nodes.Count} GameObjects, "
			+ $"{assets.Files.Count(f => f.HasInstances)} files with nested prefab instances, {nodes.Count(n => n.Name == null || n.Unresolved)} objects whose name or place could not be read.");
		text.AppendLine();
		var flagged = results.Count(r => r.Hazards.Count > 0);
		text.AppendLine("## Totals");
		text.AppendLine();
		text.AppendLine("| | Sites | With a hazard | No hazard found |");
		text.AppendLine("|---|---:|---:|---:|");
		foreach (var kind in new[] { FindKind.Transform, FindKind.GameObject })
		{
			var some = results.Where(r => r.Site.Kind == kind).ToList();
			text.AppendLine($"| `{kind}.Find` | {some.Count} | {some.Count(r => r.Hazards.Count > 0)} | {some.Count(r => r.Hazards.Count == 0)} |");
		}
		text.AppendLine($"| **All** | **{results.Count}** | **{flagged}** | **{results.Count - flagged}** |");
		text.AppendLine();

		text.AppendLine("## By folder");
		text.AppendLine();
		text.AppendLine("Unbounded changes: the changes in the folder's own code listed under \"" + MutationCheck.UnboundedSection + "\".");
		text.AppendLine();
		text.AppendLine("| Folder | Sites | With a hazard | No hazard found | Unbounded changes |");
		text.AppendLine("|---|---:|---:|---:|---:|");
		var folders = results.Select(r => r.Folder).Concat(unbounded.Select(m => FolderOf(m.Where))).Distinct().OrderBy(f => f, StringComparer.Ordinal);
		foreach (var folder in folders)
		{
			var group = results.Where(r => r.Folder == folder).ToList();
			text.AppendLine($"| {folder} | {group.Count} | {group.Count(r => r.Hazards.Count > 0)} | {group.Count(r => r.Hazards.Count == 0)} | {unbounded.Count(m => FolderOf(m.Where) == folder)} |");
		}
		text.AppendLine();

		text.AppendLine("## Hazards, counted once per site that has it");
		text.AppendLine();
		text.AppendLine("| Hazard | Sites | `Transform.Find` | `GameObject.Find` | Only hazard |");
		text.AppendLine("|---|---:|---:|---:|---:|");
		foreach (var group in results.SelectMany(r => r.Hazards.Select(x => x.Key).Distinct().Select(k => (k, r))).GroupBy(p => p.k)
			.OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
		{
			text.AppendLine($"| {group.Key} | {group.Count()} | {group.Count(p => p.r.Site.Kind == FindKind.Transform)} | {group.Count(p => p.r.Site.Kind == FindKind.GameObject)} | {group.Count(p => p.r.Hazards.Select(x => x.Key).Distinct().Count() == 1)} |");
		}
		text.AppendLine();

		text.AppendLine("## Sites");
		text.AppendLine();
		text.AppendLine("Users: the components in prefabs and scenes (nested instances in baked levels included) that run the call, and the files they are in.");
		text.AppendLine("An empty Hazards cell means the tool found none, not that there is none.");
		text.AppendLine();
		text.AppendLine("| Site | Member | Call | Path | Result used as | Users | Hazards |");
		text.AppendLine("|---|---|---|---|---|---:|---|");
		foreach (var result in results)
		{
			var site = result.Site;
			var where = $"`{site.File[Code.GameFolder.Length..]}:{site.Line}:{site.Column}`";
			var member = $"`{site.Type}.{site.Method}`";
			var call = site.Kind == FindKind.GameObject ? "GameObject.Find" : site.Anchor switch
			{
				Anchor.Self => "transform.Find",
				Anchor.Chain => $"chained Find, replaces {Location(site.Inner!)}",
				_ => $"`{Cell(site.Receiver)}`.Find",
			};
			if (outerOf.TryGetValue(site, out var outerLink))
				call += $", inner link of {Location(outerLink.Site)}";
			var path = site.FullPath is { } p ? $"`{Cell(p)}`" : $"non-literal: `{Cell(site.ArgumentText)}`";
			var users = site.Script == null ? "" : $"{result.Users} in {result.UserFiles}";
			var hazards = string.Join("; ", result.Hazards.Select(r => r.Detail.Length == 0 ? r.Key : $"{r.Key} ({Cell(r.Detail)})"));
			text.AppendLine($"| {where} | {member} | {call} | {path} | {Cell(site.Use)} | {users} | {hazards} |");
		}
		text.AppendLine();
		text.AppendLine($"## {MutationCheck.UnboundedSection}");
		text.AppendLine();
		text.AppendLine("Changes to the hierarchy in run-time code whose object the tool cannot tie to particular prefabs or scenes: neither the component");
		text.AppendLine("it carries nor where it comes from bounds it. Any of them may reach any site; they are on a site's list only when the site's own");
		text.AppendLine("type (or a base or subclass) makes them. When migrating a subsystem, read its folder's changes and those of the code that");
		text.AppendLine("works on its objects. Deactivation only matters to `GameObject.Find`, and sibling order only to `Transform.Find`. Objects the");
		text.AppendLine("code has just created are left out, except when it moves one ahead of its siblings or gives it a name known only at run time.");
		foreach (var folder in unbounded.GroupBy(m => FolderOf(m.Where)).OrderBy(g => g.Key, StringComparer.Ordinal))
		{
			text.AppendLine();
			text.AppendLine($"### {folder.Key}");
			text.AppendLine();
			text.AppendLine("| Where | Type | Change |");
			text.AppendLine("|---|---|---|");
			foreach (var mutation in folder.OrderBy(m => m.TypeName, StringComparer.Ordinal).ThenBy(m => m.Where, StringComparer.Ordinal))
				text.AppendLine($"| `{Cell(Short(mutation.Where))}` | `{mutation.TypeName}` | {Cell(mutation.Describe())} |");
		}
		if (code.AddedByRunTimeType.Count > 0)
		{
			text.AppendLine();
			text.AppendLine("## Components added by a type known only at run time");
			text.AppendLine();
			text.AppendLine("These can add any script to any object, so the hazard \"script added at run time\" can be missing from any site.");
			text.AppendLine();
			foreach (var where in code.AddedByRunTimeType)
				text.AppendLine($"- `{Short(where)}`");
		}
		if (code.SetByReflection.Count > 0)
		{
			text.AppendLine();
			text.AppendLine("## Fields and properties set through reflection");
			text.AppendLine();
			text.AppendLine("A field set this way can hold any object, so the tool's bound \"a serialized field names an object of its own prefab or");
			text.AppendLine("scene\" does not hold for the fields these calls can reach.");
			text.AppendLine();
			foreach (var where in code.SetByReflection)
				text.AppendLine($"- `{Short(where)}`");
		}
		if (assets.Problems.Count > 0)
		{
			text.AppendLine();
			text.AppendLine("## Asset problems");
			text.AppendLine();
			foreach (var problem in assets.Problems.Distinct())
				text.AppendLine($"- {Cell(problem)}");
		}
		return text.ToString();
	}

	private static string Short(string where) => where.StartsWith(Code.GameFolder, StringComparison.Ordinal) ? where[Code.GameFolder.Length..] : where;

	private static string Location(Site site) => $"`{site.File[Code.GameFolder.Length..]}:{site.Line}:{site.Column}`";

	private static string Cell(string text) => text.Replace("|", "\\|").Replace("\n", " ").Replace("\r", "");
}
