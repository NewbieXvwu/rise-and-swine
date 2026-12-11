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
/// with parts of two types joins both groups).
/// </summary>
internal static class PartialGroups
{
	/// <summary>
	/// Each file (repository path) that shares a partial type with another
	/// file, with the sorted list of its group's files.
	/// </summary>
	public static Dictionary<string, IReadOnlyList<string>> Of(IEnumerable<(string File, SyntaxTree Tree)> files)
	{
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
			foreach (var type in tree.GetCompilationUnitRoot().DescendantNodes().OfType<TypeDeclarationSyntax>()
				.Where(type => type.Modifiers.Any(SyntaxKind.PartialKeyword)))
			{
				parent.TryAdd(file, file);
				var name = FullName(type);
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
	private static string FullName(TypeDeclarationSyntax type) =>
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
