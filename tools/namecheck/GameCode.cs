using System.Text;
using System.Text.RegularExpressions;

namespace NameCheck;

/// <summary>
/// Which C# files are the game's own code, decided by what Unity compiles
/// them into and not by folder names, so a check keeps its scope when files
/// move (H3 folders and namespaces): a file under Assets/Scripts that
/// Assembly-CSharp compiles (no .asmdef in its folder or above, no Editor
/// folder on its path) and that is not vendored code. Vendored code is what
/// the root .editorconfig marks `generated_code = true`, the same list
/// tools/format/first_party_files.py reads. With includeVendored, every file
/// Assembly-CSharp compiles under Assets/Scripts.
/// </summary>
internal static class GameCode
{
	public static List<string> Files(string root, bool includeVendored = false)
	{
		var scripts = Path.Combine(root, "Assets", "Scripts");
		if (!Directory.Exists(scripts))
		{
			return new List<string>();
		}
		var vendored = VendoredPatterns(root);
		var asmdefFolders = Directory.EnumerateFiles(Path.Combine(root, "Assets"), "*.asmdef", SearchOption.AllDirectories)
			.Select(f => CodeModel.Relative(root, Path.GetDirectoryName(f)!) + "/")
			.ToList();
		return Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
			.Where(file =>
			{
				var relative = CodeModel.Relative(root, file);
				return !relative.Split('/').Contains("Editor")
					&& !asmdefFolders.Any(folder => relative.StartsWith(folder, StringComparison.Ordinal))
					&& (includeVendored || !vendored.Any(pattern => pattern.IsMatch(relative)));
			})
			.OrderBy(p => p, StringComparer.Ordinal)
			.ToList();
	}

	/// <summary>Whether a file is in a folder named TestSupport: code compiled into
	/// the game only for the test assemblies, which may do what game code may not.</summary>
	public static bool IsTestSupport(string relative) => relative.Split('/').Contains("TestSupport");

	/// <summary>The top-level type names a file declares.</summary>
	public static IEnumerable<string> DeclaredTypes(Microsoft.CodeAnalysis.SyntaxNode root) =>
		root.DescendantNodes(n => n is Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax
				or Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax)
			.OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax>()
			.Select(t => t.Identifier.ValueText);

	/// <summary>The sections of the root .editorconfig with `generated_code = true`.</summary>
	private static List<Regex> VendoredPatterns(string root)
	{
		var path = Path.Combine(root, ".editorconfig");
		var patterns = new List<Regex>();
		if (!File.Exists(path))
		{
			return patterns;
		}
		string? section = null;
		foreach (var raw in File.ReadAllLines(path))
		{
			var line = raw.Trim();
			if (line.StartsWith('[') && line.EndsWith(']'))
			{
				section = line[1..^1];
			}
			else if (section != null && line.Replace(" ", "").Equals("generated_code=true", StringComparison.OrdinalIgnoreCase))
			{
				patterns.Add(Glob(section));
			}
		}
		return patterns;
	}

	/// <summary>An EditorConfig section glob as a regex over repository-relative
	/// paths (first_party_files.py's glob_regex): `*` stays in a folder, `**`
	/// crosses folders, `{a,b}` is a choice; a glob without `/` matches a file
	/// name in any folder.</summary>
	private static Regex Glob(string glob)
	{
		var builder = new StringBuilder();
		for (var i = 0; i < glob.Length; i++)
		{
			var c = glob[i];
			if (c == '*' && i + 1 < glob.Length && glob[i + 1] == '*')
			{
				builder.Append(".*");
				i++;
			}
			else
			{
				builder.Append(c switch
				{
					'*' => "[^/]*",
					'?' => "[^/]",
					'{' => "(?:",
					'}' => ")",
					',' => "|",
					_ => Regex.Escape(c.ToString()),
				});
			}
		}
		var body = builder.ToString();
		return new Regex(glob.Contains('/') ? "^" + body.TrimStart('/') + "$" : "(^|/)" + body + "$");
	}
}
