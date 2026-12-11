using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace NameCheck;

/// <summary>
/// Which C# files are the game's own code, decided by what Unity compiles
/// them into and not by folder names, so a check keeps its scope when files
/// move (H3 folders and namespaces) and when the game gets its own
/// assemblies (H4d): a file under Assets/Scripts that one of the game's
/// assemblies compiles (Assemblies; ScriptAssemblies says which, so no
/// Editor folder outside an .asmdef, which puts a file in
/// Assembly-CSharp-Editor) and that is first-party code. First-party code is decided by the rules of
/// tools/format/first_party_files.py, ported here rule for rule (the
/// self-test runs both on the same cases): Git's tracked
/// and untracked, not ignored files; not vendored, which is what a section of
/// the root .editorconfig with `generated_code = true` matches; and no
/// `&lt;auto-generated` marker in the first 2048 bytes. With includeVendored,
/// vendored and generated files count too, and so do the third-party
/// assemblies (ThirdPartyAssemblies), which Assembly-CSharp compiled until
/// they got their own; an Editor folder inside one of them is still that
/// assembly, players included, so its files count.
/// </summary>
internal static class GameCode
{
	private const int HeaderBytes = 2048;

	/// <summary>The assemblies the game's own code is compiled into:
	/// Assembly-CSharp until the H4d split, RiseAndSwine.Game and
	/// RiseAndSwine.Desktop after it
	/// (.agents/notes/proposed/architecture/2026-12-05-assembly-split.md).
	/// Both sides count the same files, so the split keeps every check's scope.</summary>
	public static readonly IReadOnlyList<string> Assemblies = new[] { ScriptAssemblies.Predefined, "RiseAndSwine.Game", "RiseAndSwine.Desktop" };

	/// <summary>The assemblies other than the game's and the third-party ones
	/// that compile scripts under Assets/Scripts (CheckScope).</summary>
	public static readonly IReadOnlyList<string> OtherAssemblies = new[] { "RiseAndSwine.Messages", "RiseAndSwine.Modding", "RiseAndSwine.ModLoader" };

	/// <summary>A file the game code always has (CheckScope).</summary>
	public const string AnchorFile = "BasePart.cs";

	/// <summary>The game code; with includeOtherAssemblies, the first-party
	/// scripts of OtherAssemblies (the modding API, the mod loader, the
	/// messages) too.</summary>
	public static List<string> Files(string root, List<string> problems, bool includeVendored = false, bool includeOtherAssemblies = false)
	{
		List<(string Glob, Regex Regex)> vendored;
		List<string> files;
		try
		{
			vendored = VendoredGlobs(root).Select(g => (g, Glob(g))).ToList();
			files = ProjectFiles(root);
		}
		catch (InvalidDataException e)
		{
			problems.Add(e.Message);
			return new List<string>();
		}
		var assemblies = ScriptAssemblies.Load(root, files, problems);
		bool Compiled(string relative)
		{
			var assembly = assemblies.Of(relative);
			return Assemblies.Contains(assembly, StringComparer.Ordinal) || (includeVendored && ThirdPartyAssemblies.Names.Contains(assembly, StringComparer.Ordinal))
				|| (includeOtherAssemblies && OtherAssemblies.Contains(assembly, StringComparer.Ordinal));
		}
		return files
			.Where(relative => relative.StartsWith("Assets/Scripts/", StringComparison.Ordinal) && relative.EndsWith(".cs", StringComparison.Ordinal)
				&& Compiled(relative)
				&& (includeVendored || ExclusionReason(root, relative, vendored) == null))
			.Select(relative => Path.Combine(root, relative))
			.Where(File.Exists)
			.ToList();
	}

	/// <summary>
	/// Problems that keep the game code from shrinking unseen: a first-party
	/// script under Assets/Scripts that an assembly compiles which is neither
	/// the game's (Assemblies), nor in OtherAssemblies, nor third-party, nor
	/// an Editor one; and a game code without AnchorFile. An .asmdef or
	/// .asmref of another name over any of the game's folders would otherwise
	/// take that folder's files out of every check on game code, and the
	/// checks would pass on what is left.
	/// </summary>
	public static void CheckScope(string root, List<string> problems)
	{
		var files = Files(root, problems);
		if (!files.Any(file => Path.GetFileName(file) == AnchorFile))
		{
			problems.Add($"Assets/Scripts: the game code (GameCode) is {files.Count} file(s), without {AnchorFile}: the game's scripts are compiled "
				+ $"into an assembly it does not count ({string.Join(", ", Assemblies)}); if that assembly is the game's, add it to GameCode.Assemblies");
		}
		List<(string Glob, Regex Regex)> vendored;
		List<string> project;
		try
		{
			vendored = VendoredGlobs(root).Select(g => (g, Glob(g))).ToList();
			project = ProjectFiles(root);
		}
		catch (InvalidDataException)
		{
			return; // Files reported it.
		}
		// Files reported any asmdef it could not read.
		var assemblies = ScriptAssemblies.Load(root, project, new List<string>());
		var unknown = project
			.Where(relative => relative.StartsWith("Assets/Scripts/", StringComparison.Ordinal) && relative.EndsWith(".cs", StringComparison.Ordinal))
			.Select(relative => (Relative: relative, Assembly: assemblies.Of(relative)))
			.Where(f => !Assemblies.Contains(f.Assembly, StringComparer.Ordinal) && !OtherAssemblies.Contains(f.Assembly, StringComparer.Ordinal)
				&& !ThirdPartyAssemblies.Names.Contains(f.Assembly, StringComparer.Ordinal)
				&& !f.Assembly.StartsWith(ScriptAssemblies.Predefined + "-", StringComparison.Ordinal)
				&& File.Exists(Path.Combine(root, f.Relative)) && ExclusionReason(root, f.Relative, vendored) == null);
		foreach (var group in unknown.GroupBy(f => f.Assembly).OrderBy(g => g.Key, StringComparer.Ordinal))
		{
			problems.Add($"{group.First().Relative}: {group.Key} compiles it and {group.Count() - 1} other first-party script(s) under Assets/Scripts, "
				+ $"but it is neither one of the game's assemblies ({string.Join(", ", Assemblies)}) nor a known other one ({string.Join(", ", OtherAssemblies)}); "
				+ "add it to GameCode.Assemblies if it is the game's, else to GameCode.OtherAssemblies");
		}
	}

	/// <summary>Whether a file is in a folder named TestSupport: code compiled into
	/// the game only for the test assemblies, which may do what game code may not.</summary>
	public static bool IsTestSupport(string relative) => relative.Split('/').Contains("TestSupport");

	/// <summary>first_party_files.py's exclusion_reason for a file under Assets/ or tools/.</summary>
	public static string? ExclusionReason(string root, string relative, List<(string Glob, Regex Regex)> vendored)
	{
		if (!relative.StartsWith("Assets/", StringComparison.Ordinal) && !relative.StartsWith("tools/", StringComparison.Ordinal))
		{
			return "outside Assets/ and tools/";
		}
		foreach (var (glob, regex) in vendored)
		{
			if (regex.IsMatch(relative))
			{
				return $"vendored: .editorconfig [{glob}]";
			}
		}
		using var stream = File.OpenRead(Path.Combine(root, relative));
		var header = new byte[HeaderBytes];
		var read = stream.Read(header, 0, header.Length);
		return header.AsSpan(0, read).IndexOf("<auto-generated"u8) >= 0 ? "generated" : null;
	}

	/// <summary>Tracked files and untracked files Git does not ignore, sorted.
	/// The checks that ask Git for source files use this list, so a file that
	/// is not added yet is checked like a committed one.</summary>
	internal static List<string> ProjectFiles(string root)
	{
		var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
		foreach (var arg in new[] { "ls-files", "-z", "--cached", "--others", "--exclude-standard" })
		{
			start.ArgumentList.Add(arg);
		}
		using var process = Process.Start(start) ?? throw new InvalidDataException("git: cannot start git ls-files");
		var output = process.StandardOutput.ReadToEnd();
		var error = process.StandardError.ReadToEnd();
		process.WaitForExit();
		if (process.ExitCode != 0)
		{
			throw new InvalidDataException($"git ls-files failed in {root}: {error.Trim()}");
		}
		return output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
	}

	/// <summary>first_party_files.py's vendored_globs: the section globs of the root
	/// .editorconfig that set generated_code = true; none, or no file, is an error.</summary>
	public static List<string> VendoredGlobs(string root)
	{
		var path = Path.Combine(root, ".editorconfig");
		if (!File.Exists(path))
		{
			throw new InvalidDataException(".editorconfig: missing; it lists the vendored code (generated_code = true)");
		}
		var globs = new List<string>();
		string? section = null;
		foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
		{
			var line = raw.Trim();
			if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';'))
			{
				continue;
			}
			if (line.StartsWith('[') && line.EndsWith(']'))
			{
				section = line[1..^1];
				continue;
			}
			var equals = line.IndexOf('=');
			var key = equals < 0 ? line : line[..equals];
			var value = equals < 0 ? "" : line[(equals + 1)..];
			if (section != null && key.Trim().ToLowerInvariant() == "generated_code" && value.Trim().ToLowerInvariant() == "true")
			{
				globs.Add(section);
			}
		}
		if (globs.Count == 0)
		{
			throw new InvalidDataException(".editorconfig marks no vendored code (generated_code = true)");
		}
		return globs;
	}

	/// <summary>first_party_files.py's glob_regex, matched against the whole
	/// repository-relative path: `*` stays within a folder, `**` crosses
	/// folders, `?` is one character, `{a,b}` is a choice (a comma or a closing
	/// brace outside one is itself), `[...]` a character class (`[!...]` its
	/// complement), `\x` the character x. A glob without `/` matches the file
	/// name in any folder; one with `/` is relative to the repository root.</summary>
	public static Regex Glob(string glob)
	{
		var builder = new StringBuilder();
		var depth = 0;
		for (var i = 0; i < glob.Length; i++)
		{
			var c = glob[i];
			if (c == '*' && i + 1 < glob.Length && glob[i + 1] == '*')
			{
				builder.Append(".*");
				i++;
			}
			else if (c == '*')
			{
				builder.Append("[^/]*");
			}
			else if (c == '?')
			{
				builder.Append("[^/]");
			}
			else if (c == '{')
			{
				builder.Append("(?:");
				depth++;
			}
			else if (c == '}' && depth > 0)
			{
				builder.Append(')');
				depth--;
			}
			else if (c == ',' && depth > 0)
			{
				builder.Append('|');
			}
			else if (c == '[')
			{
				var end = glob.IndexOf(']', i + 1);
				if (end < 0)
				{
					throw new InvalidDataException($".editorconfig: the section [{glob}] has a [ without ]");
				}
				var body = glob[(i + 1)..end];
				builder.Append(body.StartsWith('!') ? "[^" + Escape(body[1..]) + "]" : "[" + Escape(body) + "]");
				i = end;
			}
			else if (c == '\\' && i + 1 < glob.Length)
			{
				builder.Append(Escape(glob[i + 1].ToString()));
				i++;
			}
			else
			{
				builder.Append(Escape(c.ToString()));
			}
		}
		var pattern = builder.ToString();
		if (glob.Contains('/'))
		{
			return new Regex("^(?:" + (pattern.StartsWith('/') ? pattern[1..] : pattern) + ")$", RegexOptions.CultureInvariant);
		}
		return new Regex("^(?:(?:.*/)?" + pattern + ")$", RegexOptions.CultureInvariant);
	}

	// Python's re.escape: a backslash before each character special in a regex.
	private static string Escape(string text)
	{
		var builder = new StringBuilder();
		foreach (var c in text)
		{
			if ("()[]{}?*+-|^$\\.&~# \t\n\r\v\f".Contains(c))
			{
				builder.Append(c switch { '\t' => "\\t", '\n' => "\\n", '\r' => "\\r", '\v' => "\\v", '\f' => "\\f", ' ' => "\\ ", _ => "\\" + c });
			}
			else
			{
				builder.Append(c);
			}
		}
		return builder.ToString();
	}

	/// <summary>The top-level type declarations of a file, with the namespace they are in.</summary>
	public static IEnumerable<(string Namespace, Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax Type)> DeclaredTypes(Microsoft.CodeAnalysis.SyntaxNode root) =>
		root.DescendantNodes(n => n is Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax
				or Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax)
			.OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax>()
			.Select(t => (NamespaceOf(t), t));

	public static string NamespaceOf(Microsoft.CodeAnalysis.SyntaxNode node) =>
		string.Join(".", node.Ancestors().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString()));

	/// <summary>
	/// The namespace of the one class called name that the files declare, in any
	/// preprocessor branch (roots holds every parse of every file), or null with
	/// a problem: an exemption is for that class, not for whatever else has its
	/// simple name (another namespace, a struct or enum, a type in a branch).
	/// </summary>
	public static string? OnlyClass(string name, IEnumerable<Microsoft.CodeAnalysis.SyntaxNode> roots, List<string> problems, string check)
	{
		var namespaces = roots.SelectMany(DeclaredTypes)
			.Where(t => t.Type is Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax && t.Type.Identifier.ValueText == name)
			.Select(t => t.Namespace)
			.Distinct(StringComparer.Ordinal)
			.ToList();
		if (namespaces.Count == 1)
		{
			return namespaces[0];
		}
		problems.Add(namespaces.Count == 0
			? $"Assets/Scripts: {check} exempts the class {name}, which the game code does not declare"
			: $"Assets/Scripts: {check} exempts the class {name}, which {namespaces.Count} namespaces declare ({string.Join(", ", namespaces.Select(n => n.Length == 0 ? "global" : n))})");
		return null;
	}

	/// <summary>Whether a node is inside the top-level class name in namespace ns.</summary>
	public static bool InsideClass(Microsoft.CodeAnalysis.SyntaxNode node, string name, string? ns) =>
		ns != null && node.Ancestors().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax>().LastOrDefault() is
			Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax outer
		&& outer.Identifier.ValueText == name && NamespaceOf(outer) == ns;
}
