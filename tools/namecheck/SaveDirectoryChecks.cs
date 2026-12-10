using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Keeps direct <c>Application.persistentDataPath</c> inside <c>WPFPrefs.SaveRoot</c>
/// and restricts <c>WPFPrefs.SaveRoot</c> to <c>WPFPrefs</c> and <c>ModLoaderBootstrap</c>
/// so game code always goes through <c>WPFPrefs.PersistentDataPath</c>.
/// </summary>
internal static class SaveDirectoryChecks
{
	private const string SaveRootAdvice = "use WPFPrefs.PersistentDataPath instead";
	private const string PersistentDataPathAdvice =
		"use WPFPrefs.PersistentDataPath, which keeps macOS saves in the bundle identifier folder";
	private const string SessionStateKeyAdvice =
		"use ModEditorAutomationSession constants/helpers instead";

	public static void Run(string root, List<string> problems)
	{
		RunSaveRootChecks(root, problems);
		RunAutomationSessionKeyChecks(root, problems);
	}

	// A checkout: in a linked worktree .git is a file, not a folder. Anything
	// else is a synthetic root (the self-test's), which has no git to list it.
	private static bool IsRepository(string root) =>
		(Directory.Exists(Path.Combine(root, ".git")) || File.Exists(Path.Combine(root, ".git")))
		&& File.Exists(Path.Combine(root, ".editorconfig"));

	internal static List<string> EnumerateGameScripts(string root, List<string> problems)
	{
		if (IsRepository(root))
		{
			return GameCode.Files(root, problems);
		}
		string scriptsRoot = Path.Combine(root, "Assets", "Scripts");
		if (!Directory.Exists(scriptsRoot))
		{
			return new List<string>();
		}
		var asmdefFolders = Directory.EnumerateFiles(scriptsRoot, "*.asmdef", SearchOption.AllDirectories)
			.Select(f => (Path.GetDirectoryName(CodeModel.Relative(root, f)) ?? "").Replace('\\', '/') + "/")
			.ToList();
		return Directory.EnumerateFiles(scriptsRoot, "*.cs", SearchOption.AllDirectories)
			.OrderBy(p => p, StringComparer.Ordinal)
			.Where(file =>
			{
				string relative = CodeModel.Relative(root, file);
				return !relative.Split('/').Contains("Editor")
					&& !asmdefFolders.Any(folder => relative.StartsWith(folder, StringComparison.Ordinal));
			})
			.ToList();
	}

	private static void RunSaveRootChecks(string root, List<string> problems)
	{
		var parses = new List<(string Relative, CompilationUnitSyntax Unit)>();
		foreach (string file in EnumerateGameScripts(root, problems))
		{
			string relative = CodeModel.Relative(root, file);
			string text = Sources.Read(file);
			if (!MightReferenceSaveRoot(text))
			{
				continue;
			}
			foreach (string[] symbols in PhysicsQueryChecks.SymbolSets(text))
			{
				var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);
				parses.Add((relative, Sources.Parse(text, options, file).GetCompilationUnitRoot()));
			}
		}

		string? wpfPrefsNs = GameCode.OnlyClass(
			"WPFPrefs",
			parses.Select(p => (SyntaxNode)p.Unit),
			problems,
			"the save directory check");
		string? bootstrapNs = GameCode.OnlyClass(
			"ModLoaderBootstrap",
			parses.Select(p => (SyntaxNode)p.Unit),
			problems,
			"the save directory check");

		foreach (var group in parses.GroupBy(p => p.Relative))
		{
			var found = new SortedSet<(int Line, string Message)>();
			foreach (var (_, unit) in group)
			{
				Collect(unit, found, wpfPrefsNs, bootstrapNs);
			}
			foreach (var (line, message) in found)
			{
				problems.Add($"{group.Key}: {message} (line {line})");
			}
		}
	}

	private static void Collect(
		CompilationUnitSyntax unit,
		SortedSet<(int Line, string Message)> found,
		string? wpfPrefsNs,
		string? bootstrapNs)
	{
		var appAliases = new HashSet<string>(StringComparer.Ordinal);
		var wpfPrefsAliases = new HashSet<string>(StringComparer.Ordinal);
		bool hasStaticApp = false;
		bool hasStaticWpfPrefs = false;

		foreach (UsingDirectiveSyntax directive in unit.DescendantNodes().OfType<UsingDirectiveSyntax>())
		{
			if (directive.Name == null)
			{
				continue;
			}
			string target = UnaliasGlobal(directive.Name.ToString());
			if (!directive.StaticKeyword.IsKind(SyntaxKind.None))
			{
				if (target is "UnityEngine.Application" or "Application")
				{
					hasStaticApp = true;
					if (!GameCode.InsideClass(directive, "WPFPrefs", wpfPrefsNs))
					{
						found.Add((Line(directive),
							$"using static UnityEngine.Application brings persistentDataPath into scope; {PersistentDataPathAdvice}"));
					}
				}
				else if (target is "RiseAndSwine.Saves.WPFPrefs" or "WPFPrefs")
				{
					hasStaticWpfPrefs = true;
					if (!IsSaveRootCaller(directive, wpfPrefsNs, bootstrapNs))
					{
						found.Add((Line(directive),
							$"using static RiseAndSwine.Saves.WPFPrefs brings SaveRoot into scope; {SaveRootAdvice}"));
					}
				}
				continue;
			}

			if (directive.Alias != null)
			{
				string alias = directive.Alias.Name.Identifier.ValueText;
				if (target is "UnityEngine.Application" or "Application")
				{
					appAliases.Add(alias);
				}
				else if (target is "RiseAndSwine.Saves.WPFPrefs" or "WPFPrefs")
				{
					wpfPrefsAliases.Add(alias);
				}
			}
		}

		foreach (MemberAccessExpressionSyntax access in unit.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
		{
			string member = access.Name.Identifier.ValueText;
			if (member == "persistentDataPath" && IsApplication(access.Expression, appAliases))
			{
				int line = Line(access.Name);
				if (GameCode.InsideClass(access, "WPFPrefs", wpfPrefsNs))
				{
					if (!IsInsideSaveRootProperty(access))
					{
						found.Add((line,
							"Application.persistentDataPath is used directly in WPFPrefs outside SaveRoot; use WPFPrefs.SaveRoot or WPFPrefs.PersistentDataPath"));
					}
				}
				else
				{
					found.Add((line, $"Application.persistentDataPath is used directly; {PersistentDataPathAdvice}"));
				}
			}
			else if (member == "SaveRoot" && IsWpfPrefs(access.Expression, wpfPrefsAliases))
			{
				if (!IsSaveRootCaller(access, wpfPrefsNs, bootstrapNs))
				{
					found.Add((Line(access.Name), $"WPFPrefs.SaveRoot is used directly; {SaveRootAdvice}"));
				}
			}
		}

		if (hasStaticApp || hasStaticWpfPrefs)
		{
			foreach (IdentifierNameSyntax identifier in unit.DescendantNodes().OfType<IdentifierNameSyntax>())
			{
				if (IsMemberAccessName(identifier) || IsDeclarationIdentifier(identifier))
				{
					continue;
				}
				string text = identifier.Identifier.ValueText;
				if (hasStaticApp && text == "persistentDataPath")
				{
					if (!(GameCode.InsideClass(identifier, "WPFPrefs", wpfPrefsNs) && IsInsideSaveRootProperty(identifier)))
					{
						found.Add((Line(identifier), $"Application.persistentDataPath is used directly; {PersistentDataPathAdvice}"));
					}
				}
				else if (hasStaticWpfPrefs && text == "SaveRoot")
				{
					if (!IsSaveRootCaller(identifier, wpfPrefsNs, bootstrapNs))
					{
						found.Add((Line(identifier), $"WPFPrefs.SaveRoot is used directly; {SaveRootAdvice}"));
					}
				}
			}
		}
	}

	private static bool IsSaveRootCaller(SyntaxNode node, string? wpfPrefsNs, string? bootstrapNs) =>
		GameCode.InsideClass(node, "WPFPrefs", wpfPrefsNs)
		|| GameCode.InsideClass(node, "ModLoaderBootstrap", bootstrapNs);

	private static bool IsInsideSaveRootProperty(SyntaxNode node) =>
		node.Ancestors().OfType<PropertyDeclarationSyntax>()
			.Any(prop => prop.Identifier.ValueText == "SaveRoot");

	private static bool IsApplication(ExpressionSyntax expression, HashSet<string> aliases) =>
		expression switch
		{
			IdentifierNameSyntax id => id.Identifier.ValueText == "Application"
				|| aliases.Contains(id.Identifier.ValueText),
			AliasQualifiedNameSyntax alias => alias.Alias.Identifier.ValueText == "global"
				&& alias.Name.Identifier.ValueText == "Application",
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "Application"
				&& IsUnityEngine(access.Expression),
			_ => false,
		};

	private static bool IsWpfPrefs(ExpressionSyntax expression, HashSet<string> aliases) =>
		expression switch
		{
			IdentifierNameSyntax id => id.Identifier.ValueText == "WPFPrefs"
				|| aliases.Contains(id.Identifier.ValueText),
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "WPFPrefs"
				&& IsSavesNamespace(access.Expression),
			_ => false,
		};

	private static bool IsUnityEngine(ExpressionSyntax expression) =>
		expression switch
		{
			IdentifierNameSyntax id => id.Identifier.ValueText == "UnityEngine",
			AliasQualifiedNameSyntax alias => alias.Alias.Identifier.ValueText == "global"
				&& alias.Name.Identifier.ValueText == "UnityEngine",
			_ => false,
		};

	private static bool IsSavesNamespace(ExpressionSyntax expression) =>
		expression switch
		{
			IdentifierNameSyntax id => id.Identifier.ValueText == "Saves",
			AliasQualifiedNameSyntax alias => alias.Alias.Identifier.ValueText == "global"
				&& alias.Name.Identifier.ValueText == "Saves",
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "Saves"
				&& IsRiseAndSwineNamespace(access.Expression),
			_ => false,
		};

	private static bool IsRiseAndSwineNamespace(ExpressionSyntax expression) =>
		expression switch
		{
			IdentifierNameSyntax id => id.Identifier.ValueText == "RiseAndSwine",
			AliasQualifiedNameSyntax alias => alias.Alias.Identifier.ValueText == "global"
				&& alias.Name.Identifier.ValueText == "RiseAndSwine",
			_ => false,
		};

	private static string UnaliasGlobal(string name) =>
		name.StartsWith("global::", StringComparison.Ordinal) ? name["global::".Length..] : name;

	private static bool IsMemberAccessName(IdentifierNameSyntax identifier) =>
		identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier;

	private static bool IsDeclarationIdentifier(IdentifierNameSyntax identifier) =>
		identifier.Parent is VariableDeclaratorSyntax
		|| identifier.Parent is ParameterSyntax
		|| (identifier.Parent is MemberDeclarationSyntax member && member.ChildTokens().Any(t => t == identifier.Identifier));

	private static bool MightReferenceSaveRoot(string text) =>
		text.Contains("persistentDataPath", StringComparison.Ordinal)
		|| text.Contains("SaveRoot", StringComparison.Ordinal)
		|| text.Contains("WPFPrefs", StringComparison.Ordinal)
		|| text.Contains("ModLoaderBootstrap", StringComparison.Ordinal)
		|| text.Contains("Application", StringComparison.Ordinal)
		|| text.Contains("\\u", StringComparison.OrdinalIgnoreCase);

	private static void RunAutomationSessionKeyChecks(string root, List<string> problems)
	{
		var files = new List<(string Relative, string FullPath)>();
		if (IsRepository(root))
		{
			List<(string Glob, System.Text.RegularExpressions.Regex Regex)> vendored;
			List<string> projectFiles;
			try
			{
				vendored = GameCode.VendoredGlobs(root)
					.Select(g => (g, GameCode.Glob(g)))
					.ToList();
				projectFiles = GameCode.ProjectFiles(root);
			}
			catch (InvalidDataException e)
			{
				problems.Add(e.Message);
				return;
			}
			foreach (string relative in projectFiles)
			{
				if (!relative.StartsWith("Assets/", StringComparison.Ordinal)
					|| !relative.EndsWith(".cs", StringComparison.Ordinal)
					|| GameCode.ExclusionReason(root, relative, vendored) != null)
				{
					continue;
				}
				string fullPath = Path.Combine(root, relative);
				if (File.Exists(fullPath))
				{
					files.Add((relative, fullPath));
				}
			}
		}
		else
		{
			string assetsRoot = Path.Combine(root, "Assets");
			if (Directory.Exists(assetsRoot))
			{
				foreach (string fullPath in Directory.EnumerateFiles(assetsRoot, "*.cs", SearchOption.AllDirectories)
					.OrderBy(p => p, StringComparer.Ordinal))
				{
					files.Add((CodeModel.Relative(root, fullPath), fullPath));
				}
			}
		}

		var parses = new List<(string Relative, CompilationUnitSyntax Unit)>();
		foreach (var (relative, fullPath) in files)
		{
			string text = Sources.Read(fullPath);
			if (!MightReferenceAutomationKey(text))
			{
				continue;
			}
			foreach (string[] symbols in PhysicsQueryChecks.SymbolSets(text))
			{
				var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);
				parses.Add((relative, Sources.Parse(text, options, fullPath).GetCompilationUnitRoot()));
			}
		}

		string? automationSessionNs = GameCode.OnlyClass(
			"ModEditorAutomationSession",
			parses.Select(p => (SyntaxNode)p.Unit),
			problems,
			"the automation session key check");

		foreach (var group in parses.GroupBy(p => p.Relative))
		{
			var found = new SortedSet<(int Line, string Message)>();
			foreach (var (_, unit) in group)
			{
				CollectAutomationKeys(unit, found, automationSessionNs);
			}
			foreach (var (line, message) in found)
			{
				problems.Add($"{group.Key}: {message} (line {line})");
			}
		}
	}

	private static void CollectAutomationKeys(
		CompilationUnitSyntax unit,
		SortedSet<(int Line, string Message)> found,
		string? automationSessionNs)
	{
		foreach (LiteralExpressionSyntax literal in unit.DescendantNodes().OfType<LiteralExpressionSyntax>())
		{
			if (!literal.IsKind(SyntaxKind.StringLiteralExpression))
			{
				continue;
			}
			string value = literal.Token.ValueText;
			if ((value == "RiseAndSwine.ModLoader.Automation" || value == "RiseAndSwine.ModLoader.Root")
				&& !GameCode.InsideClass(literal, "ModEditorAutomationSession", automationSessionNs))
			{
				found.Add((Line(literal), $"SessionState key literal \"{value}\" is duplicated; {SessionStateKeyAdvice}"));
			}
		}
	}

	private static bool MightReferenceAutomationKey(string text) =>
		text.Contains("ModEditorAutomationSession", StringComparison.Ordinal)
		|| text.Contains("RiseAndSwine.ModLoader.", StringComparison.Ordinal)
		|| text.Contains("\\u", StringComparison.OrdinalIgnoreCase)
		|| text.Contains("\\x", StringComparison.OrdinalIgnoreCase);

	private static int Line(SyntaxNode node) =>
		node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
}
