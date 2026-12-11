using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// A Play Mode test that starts the game must be in the Play Mode smoke test
/// assembly (SessionAssembly). The local Unity check runs each Play Mode test
/// assembly in its own request, so in its own Play session, but the tests of
/// one assembly share that session, in the order of their full names. A test
/// that boots the game leaves it running (GameManager and the other
/// singletons in DontDestroyOnLoad); the smoke tests are written for that,
/// the other Play Mode tests expect an empty world. GoalAreaPlaybackTests
/// boots the game from the animation test assembly, and once a namespace
/// sorted it before the StarLevelTransition test (PR #489), that test loaded
/// a real level and failed far from the cause.
///
/// A type starts the game when its code (nested types included) loads a
/// scene (SceneManager.LoadScene or LoadSceneAsync, EditorSceneManager's
/// LoadScene(Async)InPlayMode) or keeps an object across scene loads
/// (DontDestroyOnLoad), or names a type that does: by an identifier (in the
/// same assembly, or anywhere under Assets/Tests), or by its full name in a
/// string, as tests reach Assembly-CSharp with Type.GetType. The types read
/// are the top-level ones under Assets/Tests and in the game's TestSupport
/// folders; game code itself is not followed (every game type is a few calls
/// from LoadScene), so a test that drives the real game through its own API
/// is still allowed where the game does not run, and fails there. Every
/// file is read in each #if configuration of SymbolSets. A test assembly is
/// one whose .asmdef under Assets/Tests references the test framework; it is
/// a Play Mode one unless its only platform is the Editor. The Edit Mode
/// tests that start the game enter Play mode themselves, which starts from a
/// new scene and a reloaded domain, so they are not checked here.
/// </summary>
internal static class TestSessions
{
	public const string TestsFolder = "Assets/Tests/";

	/// <summary>The Play Mode test assembly whose tests share a running game.</summary>
	public const string SessionAssembly = "RiseAndSwine.PlayModeSmokeTests";

	private static readonly string[][] s_symbolSets = { Array.Empty<string>(), new[] { "UNITY_EDITOR", "UNITY_INCLUDE_TESTS" } };

	private static readonly HashSet<string> s_sceneManagers = new(StringComparer.Ordinal) { "SceneManager", "EditorSceneManager" };

	private static readonly HashSet<string> s_sceneLoads = new(StringComparer.Ordinal)
	{
		"LoadScene", "LoadSceneAsync", "LoadSceneInPlayMode", "LoadSceneAsyncInPlayMode",
	};

	private static readonly HashSet<string> s_testAttributes = new(StringComparer.Ordinal) { "Test", "UnityTest", "TestCase", "TestCaseSource" };

	private sealed class Declared
	{
		public required string Name { get; init; }
		public required string FullName { get; init; }
		public required string Relative { get; init; }
		public required string Assembly { get; init; }
		public required int Line { get; init; }
		public bool IsTest { get; set; }
		public string? Root { get; set; }
		public HashSet<string> Identifiers { get; } = new(StringComparer.Ordinal);
		public HashSet<string> Strings { get; } = new(StringComparer.Ordinal);

		// Why it starts the game: its own call, or the type it names that does.
		public string? Starts { get; set; }

		public bool InTests => Relative.StartsWith(TestsFolder, StringComparison.Ordinal);
	}

	public static void Run(string root, List<string> problems)
	{
		List<string> files;
		try
		{
			files = GameCode.ProjectFiles(root);
		}
		catch (InvalidDataException e)
		{
			problems.Add(e.Message);
			return;
		}
		// GameCode.Files reports an .asmdef it cannot read.
		var assemblies = ScriptAssemblies.Load(root, files, new List<string>());
		var playMode = TestAssemblies(root, assemblies, problems);
		if (playMode.Count == 0)
		{
			return; // No tests here (the self-test's fixture).
		}
		var declared = Read(root, files, assemblies);
		Propagate(declared);

		foreach (var type in declared.Where(t => t.Starts != null && playMode.TryGetValue(t.Assembly, out var play) && play
			&& t.Assembly != SessionAssembly).OrderBy(t => t.Relative, StringComparer.Ordinal).ThenBy(t => t.Line))
		{
			problems.Add($"{type.Relative}:{type.Line}: {type.Name} starts the game ({type.Starts}) in the Play Mode test assembly {type.Assembly}, "
				+ "whose tests share one Play session and expect no game running: the game it leaves running changes what the tests that sort "
				+ $"after it see; move it into {SessionAssembly}, whose tests are written for a running game");
		}
		// Without one, this check no longer sees how the tests start the game,
		// and would pass whatever the other assemblies did.
		if (!playMode.ContainsKey(SessionAssembly))
		{
			problems.Add($"{TestsFolder}: no Play Mode test assembly is named {SessionAssembly}, the one whose tests may start the game; "
				+ "if it was renamed, update TestSessions.SessionAssembly");
		}
		else if (!declared.Any(t => t.Assembly == SessionAssembly && t.IsTest && t.Starts != null))
		{
			problems.Add($"{TestsFolder}: no test in {SessionAssembly} starts the game as TestSessions sees it (a scene load or DontDestroyOnLoad, "
				+ "in the test or in a TestSupport type it names); the check no longer recognises how the tests start the game");
		}
	}

	/// <summary>The test assemblies defined under Assets/Tests, and whether
	/// each is a Play Mode one.</summary>
	private static Dictionary<string, bool> TestAssemblies(string root, ScriptAssemblies assemblies, List<string> problems)
	{
		var result = new Dictionary<string, bool>(StringComparer.Ordinal);
		foreach (var (path, name, _) in assemblies.Definitions.Where(d => d.Path.StartsWith(TestsFolder, StringComparison.Ordinal)))
		{
			JsonElement json;
			try
			{
				using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, path)),
					new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
				json = document.RootElement.Clone();
			}
			catch (Exception e) when (e is JsonException or IOException)
			{
				problems.Add($"{path}: cannot read: {e.Message}");
				continue;
			}
			if (!Strings(json, "optionalUnityReferences").Contains("TestAssemblies") && !Strings(json, "precompiledReferences").Contains("nunit.framework.dll"))
			{
				continue;
			}
			var platforms = Strings(json, "includePlatforms");
			result[name] = platforms.Count == 0 || platforms.Any(p => p != "Editor");
		}
		return result;
	}

	private static List<string> Strings(JsonElement json, string property) =>
		json.ValueKind == JsonValueKind.Object && json.TryGetProperty(property, out var array) && array.ValueKind == JsonValueKind.Array
			? array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
			: new List<string>();

	/// <summary>The top-level types under Assets/Tests and in the game's
	/// TestSupport folders, merged over the #if configurations.</summary>
	private static List<Declared> Read(string root, List<string> files, ScriptAssemblies assemblies)
	{
		var byKey = new Dictionary<(string Relative, string FullName), Declared>();
		foreach (var relative in files.Where(f => f.EndsWith(".cs", StringComparison.Ordinal)))
		{
			var assembly = assemblies.Of(relative);
			var read = relative.StartsWith(TestsFolder, StringComparison.Ordinal)
				|| (GameCode.IsTestSupport(relative) && GameCode.Assemblies.Contains(assembly, StringComparer.Ordinal));
			var full = Path.Combine(root, relative);
			if (!read || !File.Exists(full))
			{
				continue;
			}
			var text = Sources.Read(full);
			foreach (var symbols in s_symbolSets)
			{
				var tree = Sources.Parse(text, new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols), full);
				foreach (var (ns, syntax) in GameCode.DeclaredTypes(tree.GetRoot()))
				{
					var name = syntax.Identifier.ValueText;
					var fullName = ns.Length == 0 ? name : ns + "." + name;
					if (!byKey.TryGetValue((relative, fullName), out var type))
					{
						type = new Declared
						{
							Name = name,
							FullName = fullName,
							Relative = relative,
							Assembly = assembly,
							Line = syntax.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
						};
						byKey[(relative, fullName)] = type;
					}
					Collect(syntax, type, relative);
				}
			}
		}
		return byKey.Values.ToList();
	}

	private static void Collect(BaseTypeDeclarationSyntax syntax, Declared type, string relative)
	{
		foreach (var node in syntax.DescendantNodes())
		{
			switch (node)
			{
				case InvocationExpressionSyntax call when type.Root == null && StartsTheGame(call) is { } what:
					type.Root = $"{what} at {relative}:{call.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
					break;
				// In A.B.C as a type, A and B are namespaces or outer types.
				case IdentifierNameSyntax identifier when !Qualifies(identifier):
					type.Identifiers.Add(identifier.Identifier.ValueText);
					break;
				case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
					type.Strings.Add(TypeNameOf(literal.Token.ValueText));
					break;
				case MethodDeclarationSyntax method when method.AttributeLists.SelectMany(list => list.Attributes).Any(IsTestAttribute):
					type.IsTest = true;
					break;
			}
		}
	}

	/// <summary>"SceneManager.LoadScene" or "DontDestroyOnLoad" for a call that
	/// starts the game or keeps an object across scenes, else null.</summary>
	private static string? StartsTheGame(InvocationExpressionSyntax call)
	{
		switch (call.Expression)
		{
			case MemberAccessExpressionSyntax access when s_sceneLoads.Contains(access.Name.Identifier.ValueText)
				&& RightmostName(access.Expression) is { } manager && s_sceneManagers.Contains(manager):
				return manager + "." + access.Name.Identifier.ValueText;
			case MemberAccessExpressionSyntax access when access.Name.Identifier.ValueText == "DontDestroyOnLoad":
				return "DontDestroyOnLoad";
			case IdentifierNameSyntax identifier when identifier.Identifier.ValueText == "DontDestroyOnLoad":
				return "DontDestroyOnLoad";
			default:
				return null;
		}
	}

	/// <summary>Whether the name is on the left of a qualified name, at any
	/// depth: RiseAndSwine and PlayModeSmokeTests in
	/// RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup.</summary>
	private static bool Qualifies(IdentifierNameSyntax identifier)
	{
		for (SyntaxNode node = identifier; node.Parent is QualifiedNameSyntax qualified; node = qualified)
		{
			if (qualified.Left == node)
			{
				return true;
			}
		}
		return false;
	}

	private static string? RightmostName(ExpressionSyntax expression) => expression switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
		_ => null,
	};

	private static bool IsTestAttribute(AttributeSyntax attribute)
	{
		var name = attribute.Name switch
		{
			QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
			AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
			SimpleNameSyntax simple => simple.Identifier.ValueText,
			_ => "",
		};
		return s_testAttributes.Contains(name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name);
	}

	// "RiseAndSwine.TestSupport.GoalAreaTestSupport+Runner, Assembly-CSharp"
	// → "RiseAndSwine.TestSupport.GoalAreaTestSupport".
	private static string TypeNameOf(string text)
	{
		var end = text.IndexOfAny(new[] { ',', '+' });
		return (end < 0 ? text : text[..end]).Trim();
	}

	/// <summary>Marks every type that names one that starts the game, until
	/// nothing changes.</summary>
	private static void Propagate(List<Declared> declared)
	{
		foreach (var type in declared.Where(t => t.Root != null))
		{
			type.Starts = type.Root;
		}
		var byName = declared.ToLookup(t => t.Name, StringComparer.Ordinal);
		var byFullName = declared.ToLookup(t => t.FullName, StringComparer.Ordinal);
		for (var changed = true; changed;)
		{
			changed = false;
			foreach (var type in declared.Where(t => t.Starts == null))
			{
				var named = type.Identifiers.SelectMany(name => byName[name])
					.Where(other => other.Assembly == type.Assembly || (other.InTests && type.InTests))
					.Concat(type.Strings.SelectMany(name => byFullName[name]))
					.Where(other => other != type && other.Starts != null)
					.OrderBy(other => other.FullName, StringComparer.Ordinal)
					.FirstOrDefault();
				if (named != null)
				{
					type.Starts = $"through {named.Name}: {named.Starts}";
					changed = true;
				}
			}
		}
	}
}
