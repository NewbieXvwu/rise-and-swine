using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace NameCheck;

/// <summary>
/// Reads the game's C# files. tools/format/RenameMembers runs the checks on
/// the text a rename would write before it writes anything, by putting that
/// text in Overlay (full path to text).
/// </summary>
internal static class Sources
{
	// The last tree parsed for each path and parse options, with its text. A
	// syntax tree is immutable and does not belong to a compilation, so the
	// checks that parse the same file share one tree, and the self-test, which
	// changes one or two files between full runs, parses only those again.
	private static readonly Dictionary<(string Path, CSharpParseOptions Options), (string Text, SyntaxTree Tree)> s_trees = new();

	public static IReadOnlyDictionary<string, string>? Overlay { get; set; }

	/// <summary>
	/// CSharpSyntaxTree.ParseText(text, options, path), reusing the tree an
	/// earlier call made from the same text, options and path.
	/// </summary>
	public static SyntaxTree Parse(string text, CSharpParseOptions options, string path)
	{
		lock (s_trees)
		{
			if (s_trees.TryGetValue((path, options), out var cached) && string.Equals(cached.Text, text, StringComparison.Ordinal))
			{
				return cached.Tree;
			}
			var tree = CSharpSyntaxTree.ParseText(text, options, path: path);
			s_trees[(path, options)] = (text, tree);
			return tree;
		}
	}

	public static string Read(string path)
	{
		if (Overlay != null && Overlay.TryGetValue(Path.GetFullPath(path), out var text))
		{
			return text;
		}
		return File.ReadAllText(path);
	}
}
