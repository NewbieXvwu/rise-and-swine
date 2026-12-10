using System.Text;
using Microsoft.CodeAnalysis;

namespace FindClassifier;

internal sealed record Reason(string Key, string Detail);

internal sealed class Result
{
	public Site Site { get; init; } = null!;
	public List<Reason> Reasons { get; } = new();
	public int Users { get; set; }
	public int UserFiles { get; set; }
	// The prefabs and scenes the users are in.
	public List<string> UserPaths { get; } = new();
	public bool Auto => Reasons.Count == 0;
	public string Class => Auto ? "Auto" : "Manual";
	public string Folder
	{
		get
		{
			var rest = Site.File[Code.GameFolder.Length..];
			var slash = rest.IndexOf('/');
			return slash < 0 ? "(root)" : rest[..slash];
		}
	}
}

/// <summary>
/// Sorts each Find site into the plan's two classes (docs/plans/phase-h5.md,
/// 3a). A site is Auto only when everything the plan's rule asks for is
/// proven; anything not proven is a Manual reason. The reasons are checked
/// in a fixed order and all of them are kept; the first is the one the
/// counts use.
/// </summary>
internal static class Classifier
{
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
			var reasons = result.Reasons;
			void Add(string key, string detail = "") => reasons.Add(new Reason(key, detail));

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
				result.UserPaths.AddRange(scriptUsers.Select(n => n.File.Path).Distinct().OrderBy(p => p, StringComparer.Ordinal));
				result.UserFiles = result.UserPaths.Count;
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
				foreach (var (key, detail) in mutations.Reasons(site, found, target))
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
		var unbounded = code.Mutations.Where(mutations.Unbounded).ToList();
		// A chained Find is one lookup: the outer link's path covers the inner one.
		var outerOf = results.Where(r => r.Site.Anchor == Anchor.Chain && r.Site.Inner != null)
			.ToDictionary(r => r.Site.Inner!, r => r);
		var text = new StringBuilder();
		text.AppendLine("# `transform.Find` / `GameObject.Find` classification (H5 step 3a)");
		text.AppendLine();
		text.AppendLine($"Generated by `{command}`; do not edit by hand. Regenerate it before planning or reviewing a migration batch.");
		text.AppendLine("The rules are in `docs/plans/phase-h5.md` (3a) and the decision note");
		text.AppendLine("`.agents/notes/proposed/architecture/2026-12-10-transform-find-classifier.md`.");
		text.AppendLine("Auto means the classifier proved every condition of the plan's Auto rule from the code and the assets, and any");
		text.AppendLine("condition it could not prove is a Manual reason. That includes run-time changes: every change to the hierarchy");
		text.AppendLine("in run-time code, in any type (re-parent, detach children, rename, also to a constant, destroy, reorder siblings,");
		text.AppendLine("and for `GameObject.Find` deactivate), is a Manual reason unless it is proven not to reach the objects the lookup");
		text.AppendLine("goes through, in every user. Two bounds can prove that: the game component the changed object carries, and the");
		text.AppendLine("prefabs and scenes it can be in (followed through locals, fields, serialized fields, collections, parameters and");
		text.AppendLine("return values). A change neither bound limits counts for every site; those are listed once, under");
		text.AppendLine($"\"{MutationCheck.UnboundedSection}\". What is not proven: components added by a type known only at run time");
		text.AppendLine("(listed at the end), and code outside `Assets/Scripts` (packages, Editor scripts).");
		text.AppendLine("The counts use each site's first reason; the site table lists all of them.");
		text.AppendLine();
		var nodes = assets.Files.SelectMany(f => f.Nodes()).ToList();
		text.AppendLine($"Read {assets.Files.Count(f => !f.IsScene)} prefabs and {assets.Files.Count(f => f.IsScene)} scenes: {nodes.Count} GameObjects, "
			+ $"{assets.Files.Count(f => f.HasInstances)} files with nested prefab instances, {nodes.Count(n => n.Name == null || n.Unresolved)} objects whose name or place could not be proven.");
		text.AppendLine();
		var auto = results.Count(r => r.Auto);
		text.AppendLine("## Totals");
		text.AppendLine();
		text.AppendLine("| | Sites | Auto | Manual |");
		text.AppendLine("|---|---:|---:|---:|");
		foreach (var kind in new[] { FindKind.Transform, FindKind.GameObject })
		{
			var some = results.Where(r => r.Site.Kind == kind).ToList();
			text.AppendLine($"| `{kind}.Find` | {some.Count} | {some.Count(r => r.Auto)} | {some.Count(r => !r.Auto)} |");
		}
		text.AppendLine($"| **All** | **{results.Count}** | **{auto}** | **{results.Count - auto}** |");
		text.AppendLine();
		var covered = results.Count(r => r.Auto && outerOf.TryGetValue(r.Site, out var outer) && outer.Auto);
		if (covered > 0)
			text.AppendLine($"{covered} Auto sites are the inner link of an Auto chained Find; a migration replaces the chain through its outer link, so the Auto sites make {auto - covered} lookups.");
		var onlyUnbounded = results.Count(r => !r.Auto && r.Reasons.All(x => x.Key == MutationCheck.AnyObject));
		text.AppendLine($"{onlyUnbounded} sites are Manual only because of changes the classifier cannot bound (\"{MutationCheck.UnboundedSection}\").");
		text.AppendLine();

		text.AppendLine("## By folder");
		text.AppendLine();
		text.AppendLine("| Folder | Sites | Auto | Manual | Files with an Auto site |");
		text.AppendLine("|---|---:|---:|---:|---:|");
		foreach (var group in results.GroupBy(r => r.Folder).OrderBy(g => g.Key, StringComparer.Ordinal))
		{
			text.AppendLine($"| {group.Key} | {group.Count()} | {group.Count(r => r.Auto)} | {group.Count(r => !r.Auto)} | {group.Where(r => r.Auto).Select(r => r.Site.File).Distinct().Count()} |");
		}
		text.AppendLine();

		text.AppendLine("## Manual sites by first reason");
		text.AppendLine();
		text.AppendLine("| Reason | Sites | `Transform.Find` | `GameObject.Find` |");
		text.AppendLine("|---|---:|---:|---:|");
		foreach (var group in results.Where(r => !r.Auto).GroupBy(r => r.Reasons[0].Key).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
		{
			text.AppendLine($"| {group.Key} | {group.Count()} | {group.Count(r => r.Site.Kind == FindKind.Transform)} | {group.Count(r => r.Site.Kind == FindKind.GameObject)} |");
		}
		text.AppendLine();
		text.AppendLine("## Every reason, counted once per site that has it");
		text.AppendLine();
		text.AppendLine("| Reason | Sites | Only reason |");
		text.AppendLine("|---|---:|---:|");
		foreach (var group in results.SelectMany(r => r.Reasons.Select(x => x.Key).Distinct().Select(k => (k, r))).GroupBy(p => p.k)
			.OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
		{
			text.AppendLine($"| {group.Key} | {group.Count()} | {group.Count(p => p.r.Reasons.Select(x => x.Key).Distinct().Count() == 1)} |");
		}
		text.AppendLine();

		text.AppendLine("## Auto sites by file");
		text.AppendLine();
		text.AppendLine("| File | Auto | Of sites in file |");
		text.AppendLine("|---|---:|---:|");
		foreach (var group in results.GroupBy(r => r.Site.File).Where(g => g.Any(r => r.Auto)).OrderBy(g => g.Key, StringComparer.Ordinal))
		{
			text.AppendLine($"| `{group.Key[Code.GameFolder.Length..]}` | {group.Count(r => r.Auto)} | {group.Count()} |");
		}
		text.AppendLine();

		text.AppendLine("## Sites");
		text.AppendLine();
		text.AppendLine("Users: the components in prefabs and scenes (nested instances in baked levels included) that run the call, and the files they are in.");
		text.AppendLine();
		text.AppendLine("| Site | Member | Call | Path | Result used as | Users | Class | Reasons |");
		text.AppendLine("|---|---|---|---|---|---:|---|---|");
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
			var reasons = string.Join("; ", result.Reasons.Select(r => r.Detail.Length == 0 ? r.Key : $"{r.Key} ({Cell(r.Detail)})"));
			text.AppendLine($"| {where} | {member} | {call} | {path} | {Cell(site.Use)} | {users} | {result.Class} | {reasons} |");
		}
		text.AppendLine();
		text.AppendLine($"## {MutationCheck.UnboundedSection}");
		text.AppendLine();
		text.AppendLine("Changes to an object whose component and whose prefab or scene the classifier cannot bound. Each one is a Manual reason for every");
		text.AppendLine("`Transform.Find` site (except deactivation, which `Transform.Find` ignores) and every `GameObject.Find` site (except sibling order).");
		text.AppendLine("Bounding one (a typed reference, an object the code created, a serialized field) can turn sites Auto.");
		text.AppendLine();
		text.AppendLine("| Where | Type | Change |");
		text.AppendLine("|---|---|---|");
		foreach (var mutation in unbounded.GroupBy(m => m.Where).Select(g => g.First()).OrderBy(m => m.Where, StringComparer.Ordinal))
			text.AppendLine($"| `{Cell(mutation.Where.StartsWith(Code.GameFolder, StringComparison.Ordinal) ? mutation.Where[Code.GameFolder.Length..] : mutation.Where)}` | `{mutation.TypeName}` | {Cell(mutation.Describe())} |");
		if (code.AddedByRunTimeType.Count > 0)
		{
			text.AppendLine();
			text.AppendLine("## Components added by a type known only at run time");
			text.AppendLine();
			text.AppendLine("These can add any script to any object, so a script \"no prefab or scene adds at run time\" is not proven against them.");
			text.AppendLine();
			foreach (var where in code.AddedByRunTimeType)
				text.AppendLine($"- `{where}`");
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

	private static string Location(Site site) => $"`{site.File[Code.GameFolder.Length..]}:{site.Line}:{site.Column}`";

	private static string Cell(string text) => text.Replace("|", "\\|").Replace("\n", " ").Replace("\r", "");
}
