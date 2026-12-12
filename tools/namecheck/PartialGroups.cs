using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// The files that declare parts of the same `partial` type. The per-file
/// ratchets (the style baseline, `known-part-type-uses.txt`) count debt per
/// source file; splitting a class into partial files (H3g) moves members, and
/// the debt in them, to a new file. Within such a group of files the
/// allowance may move from one file to another as long as the group's total
/// does not grow. Files that share any partial type are one group (a file
/// with parts of two types joins both groups). Moving members into a helper
/// object (H5 3c) moves debt the same way, to the helper's own file: the
/// member-move plans read by <see cref="MovePlans"/> join each helper's file
/// to the files of its owner.
/// </summary>
internal static class PartialGroups
{
	/// <summary>
	/// Each file (repository path) that shares a partial type with another
	/// file, with the sorted list of its group's files. The helpers come from
	/// <see cref="MovePlans.Helpers"/>, which has already refused a plan whose
	/// helper file does not declare its type.
	/// </summary>
	public static Dictionary<string, IReadOnlyList<string>> Of(IEnumerable<(string File, SyntaxTree Tree)> files,
		IReadOnlyList<(string Owner, string HelperFile, string HelperType)>? helpers = null)
	{
		helpers ??= Array.Empty<(string, string, string)>();
		var helperOwners = helpers.Select(helper => helper.Owner).ToHashSet(StringComparer.Ordinal);
		var declarers = new Dictionary<string, List<string>>(StringComparer.Ordinal);
		var known = new HashSet<string>(StringComparer.Ordinal);
		var parent = new Dictionary<string, string>(StringComparer.Ordinal);
		string Find(string file)
		{
			while (parent[file] != file)
			{
				file = parent[file] = parent[parent[file]];
			}
			return file;
		}
		var owners = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var (file, tree) in files)
		{
			known.Add(file);
			foreach (var type in tree.GetCompilationUnitRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
			{
				var name = FullName(type);
				if (helperOwners.Contains(name))
				{
					(declarers.TryGetValue(name, out var list) ? list : declarers[name] = new List<string>()).Add(file);
				}
				if (!type.Modifiers.Any(SyntaxKind.PartialKeyword))
				{
					continue;
				}
				parent.TryAdd(file, file);
				if (owners.TryGetValue(name, out var owner))
				{
					parent[Find(owner)] = Find(file);
				}
				else
				{
					owners[name] = file;
				}
			}
		}
		// A helper's file joins the group of every file that declares its owner.
		foreach (var (owner, helperFile, _) in helpers)
		{
			if (!known.Contains(helperFile) || !declarers.TryGetValue(owner, out var ownerFiles))
			{
				continue;
			}
			parent.TryAdd(helperFile, helperFile);
			foreach (var ownerFile in ownerFiles)
			{
				parent.TryAdd(ownerFile, ownerFile);
				if (Find(ownerFile) != Find(helperFile))
				{
					parent[Find(ownerFile)] = Find(helperFile);
				}
			}
		}
		return parent.Keys.GroupBy(Find, StringComparer.Ordinal)
			.Where(group => group.Count() > 1)
			.SelectMany(group =>
			{
				IReadOnlyList<string> members = group.Order(StringComparer.Ordinal).ToList();
				return members.Select(file => (file, members));
			})
			.ToDictionary(entry => entry.file, entry => entry.members, StringComparer.Ordinal);
	}

	// Namespaces and containing types, with each generic type's arity.
	internal static string FullName(TypeDeclarationSyntax type) =>
		string.Join(".", type.AncestorsAndSelf().Reverse().Select(node => node switch
		{
			BaseNamespaceDeclarationSyntax ns => ns.Name.ToString(),
			TypeDeclarationSyntax declaration => declaration.Identifier.ValueText
				+ (declaration.TypeParameterList is { } list ? "`" + list.Parameters.Count : ""),
			BaseTypeDeclarationSyntax other => other.Identifier.ValueText,
			_ => null,
		}).Where(part => part != null));

	/// <summary>
	/// Whether the group of <paramref name="file"/> as a whole stays within
	/// the base: the sum of <paramref name="current"/> over the group's files
	/// is no more than the sum of <paramref name="previous"/>. Gives the two
	/// sums and the group's files.
	/// </summary>
	public static bool WithinGroup(IReadOnlyDictionary<string, IReadOnlyList<string>> groups, string file,
		Func<string, int> current, Func<string, int> previous, out int now, out int before, out IReadOnlyList<string> members)
	{
		now = before = 0;
		members = Array.Empty<string>();
		if (!groups.TryGetValue(file, out var found))
		{
			return false;
		}
		members = found;
		now = found.Sum(current);
		before = found.Sum(previous);
		return now <= before;
	}
}

/// <summary>
/// The member-move plans of the H5 X slices (`compare_il.py --member-moves`,
/// tools/format/README.md "Moving members into helpers"), one JSON file each
/// in <see cref="Folder"/>: which owner type each helper's file belongs to.
/// A plan is read against the parsed sources, because a helper's file joins
/// an allowance group only when it really declares the helper type and some
/// checked file declares the owner type; otherwise a plan could hand any
/// file a share of another file's allowance.
/// </summary>
internal static class MovePlans
{
	public const string Folder = "tools/format/moves";

	/// <summary>
	/// Each valid helper with its owner's full name and its own. A plan that
	/// cannot be read, a helper without a "type", a file that does not declare
	/// that type, and an owner type no checked file declares are problems; a
	/// refused helper joins no group. When problems is null the plan is still
	/// refused, silently: the style ratchet owns the plans and reports them.
	/// </summary>
	public static IReadOnlyList<(string Owner, string HelperFile, string HelperType)> Helpers(string root,
		IEnumerable<(string File, SyntaxTree Tree)> files, List<string>? problems)
	{
		var found = new List<(string, string, string)>();
		var folder = Path.Combine(root, Folder);
		if (!Directory.Exists(folder))
		{
			return found;
		}
		var trees = files.ToDictionary(entry => entry.File, entry => entry.Tree, StringComparer.Ordinal);
		var declarers = trees
			.SelectMany(entry => entry.Value.GetCompilationUnitRoot().DescendantNodes().OfType<TypeDeclarationSyntax>()
				.Select(type => (Type: PartialGroups.FullName(type), File: entry.Key)))
			.GroupBy(entry => entry.Type, StringComparer.Ordinal)
			.ToDictionary(group => group.Key, group => group.Select(entry => entry.File).ToHashSet(StringComparer.Ordinal),
				StringComparer.Ordinal);
		foreach (var path in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal))
		{
			var relative = Folder + "/" + Path.GetFileName(path);
			try
			{
				// The folder is shared with the other move tools (MoveStatics
				// keeps its H3g plans here, with comments): parse those plans
				// tolerantly, and leave a plan that belongs to MoveStatics (it
				// names "moves" or "newTypes") or that names neither an owner
				// nor helpers to the tool that owns it.
				using var document = JsonDocument.Parse(File.ReadAllText(path),
					new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
				var plan = document.RootElement;
				if (plan.ValueKind == JsonValueKind.Object
					&& (plan.TryGetProperty("moves", out _) || plan.TryGetProperty("newTypes", out _)
						|| (!plan.TryGetProperty("owner", out _) && !plan.TryGetProperty("helpers", out _))))
				{
					continue;
				}
				if (plan.ValueKind != JsonValueKind.Object
					|| !plan.TryGetProperty("owner", out var owner) || owner.ValueKind != JsonValueKind.String
					|| !plan.TryGetProperty("helpers", out var helpers) || helpers.ValueKind != JsonValueKind.Array)
				{
					problems?.Add($"{relative}: not a member-move plan (an object with \"owner\" and \"helpers\")");
					continue;
				}
				if (!declarers.ContainsKey(owner.GetString()!))
				{
					problems?.Add($"{relative}: no checked file declares the plan's owner type {owner.GetString()}");
					continue;
				}
				foreach (var helper in helpers.EnumerateArray())
				{
					if (helper.ValueKind != JsonValueKind.Object
						|| !helper.TryGetProperty("file", out var file) || file.ValueKind != JsonValueKind.String)
					{
						problems?.Add($"{relative}: a helper without a \"file\"");
						continue;
					}
					if (!helper.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
					{
						problems?.Add($"{relative}: the helper {file.GetString()} has no \"type\"");
						continue;
					}
					if (!trees.ContainsKey(file.GetString()!))
					{
						problems?.Add(File.Exists(Path.Combine(root, file.GetString()!))
							? $"{relative}: the helper file {file.GetString()} is not one of the checked sources"
							: $"{relative}: the helper file {file.GetString()} does not exist");
						continue;
					}
					if (!declarers.TryGetValue(type.GetString()!, out var typeFiles) || !typeFiles.Contains(file.GetString()!))
					{
						problems?.Add($"{relative}: {file.GetString()} does not declare the helper type {type.GetString()}");
						continue;
					}
					found.Add((owner.GetString()!, file.GetString()!, type.GetString()!));
				}
			}
			catch (Exception e) when (e is IOException or JsonException)
			{
				problems?.Add($"{relative}: cannot be read ({e.Message})");
			}
		}
		return found;
	}
}
