using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Test code does not time its waits with the wall clock. Time.realtimeSince-
/// Startup (and the unscaled times) and DateTime.Now keep running while the
/// Mac sleeps, which it does every few seconds with the lid closed on
/// battery, and Thread.Sleep and a Stopwatch race whatever else a loaded
/// machine runs: a test that waits on them fails without a regression
/// (.agents/notes/implemented/bug-fix/2026-12-07-test-waits-across-sleep.md).
/// A wait counts with TestTimeout (at most a second a frame), a fake clock
/// (ReplayFixture.RealTime, Time.captureDeltaTime) or frames.
///
/// Test code is every first-party file under Assets/Tests and in a
/// TestSupport folder, read in every #if branch. Code inside the class
/// TestTimeout is exempt, and so are the reads in Allowed, each counted, so a
/// new read in an allowed method is reported and an entry nothing matches
/// any more is stale. The project does not compile outside Unity: a stub of
/// the Unity clocks binds the Unity members, the runtime binds the rest.
/// </summary>
internal static class WallClockTestChecks
{
	private const string Advice = "count a wait with TestTimeout, a fake clock or frames (tools/namecheck/WallClockTestChecks.cs)";

	private const string Stub = @"namespace UnityEngine
{
	public static class Time
	{
		public static float realtimeSinceStartup { get { return 0f; } }
		public static double realtimeSinceStartupAsDouble { get { return 0d; } }
		public static float unscaledTime { get { return 0f; } }
		public static double unscaledTimeAsDouble { get { return 0d; } }
		public static float unscaledDeltaTime { get { return 0f; } }
		public static float fixedUnscaledTime { get { return 0f; } }
		public static double fixedUnscaledTimeAsDouble { get { return 0d; } }
		public static float fixedUnscaledDeltaTime { get { return 0f; } }
	}
	public class CustomYieldInstruction {}
	public class WaitForSecondsRealtime : CustomYieldInstruction
	{
		public WaitForSecondsRealtime(float time) {}
	}
}
namespace UnityEditor
{
	public static class EditorApplication
	{
		public static double timeSinceStartup { get { return 0d; } }
	}
}";

	// Members that read the wall clock or wait on it, by containing type.
	private static readonly Dictionary<string, HashSet<string>> ClockMembers = new(StringComparer.Ordinal)
	{
		["UnityEngine.Time"] = new(StringComparer.Ordinal)
		{
			"realtimeSinceStartup", "realtimeSinceStartupAsDouble", "unscaledTime", "unscaledTimeAsDouble",
			"unscaledDeltaTime", "fixedUnscaledTime", "fixedUnscaledTimeAsDouble", "fixedUnscaledDeltaTime",
		},
		["UnityEditor.EditorApplication"] = new(StringComparer.Ordinal) { "timeSinceStartup" },
		["System.DateTime"] = new(StringComparer.Ordinal) { "Now", "UtcNow", "Today" },
		["System.DateTimeOffset"] = new(StringComparer.Ordinal) { "Now", "UtcNow" },
		["System.Environment"] = new(StringComparer.Ordinal) { "TickCount", "TickCount64" },
		["System.Threading.Thread"] = new(StringComparer.Ordinal) { "Sleep" },
		["System.Threading.Tasks.Task"] = new(StringComparer.Ordinal) { "Delay" },
	};

	// Types whose every use measures or waits on the wall clock.
	private static readonly HashSet<string> ClockTypes = new(StringComparer.Ordinal)
	{
		"System.Diagnostics.Stopwatch", "UnityEngine.WaitForSecondsRealtime",
	};

	// The class that counts a test's waits; its own reads are the point.
	private const string Implementation = "TestTimeout";

	/// <summary>The reads that stay, by file and Type.Member, each with how many there are and why.</summary>
	internal static readonly (string Path, string Member, int Reads, string Reason)[] Allowed =
	{
		("Assets/Scripts/Game/TestSupport/CutoverScreenSmokeTestSupport.cs", "CutoverScreenSmokeTestSupport.SeedNetworkOffline", 1,
			"sets the last reachability check an hour ahead, so none runs during the test; no wait"),
		("Assets/Tests/ModLoader/Editor/ModLoaderSessionPlayTests.cs", "ModLoaderSessionPlayTests.VanillaBootReachesRealMainMenuWithNoLoaderPathsOnDisk", 2,
			"counts its wait at most a second a frame, as TestTimeout does; the assembly cannot reference Assembly-CSharp"),
		("Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs", "PhysicsReplayTests.ReplayHooksAreInert", 1,
			"compares the replay's clock with the real one when no attempt runs; no wait"),
		("Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs", "PhysicsReplayTests.WithSimHost", 2,
			"counts its wait at most a second a frame, as TestTimeout does; the assembly cannot reference Assembly-CSharp"),
	};

	public static void Run(string root, List<string> problems)
	{
		List<string> files;
		try
		{
			var vendored = GameCode.VendoredGlobs(root).Select(g => (g, GameCode.Glob(g))).ToList();
			files = GameCode.ProjectFiles(root)
				.Where(relative => relative.EndsWith(".cs", StringComparison.Ordinal) && IsTestCode(relative)
					&& GameCode.ExclusionReason(root, relative, vendored) == null)
				.ToList();
		}
		catch (InvalidDataException e)
		{
			problems.Add(e.Message);
			return;
		}

		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var variants = files.Select(relative =>
		{
			var path = Path.Combine(root, relative);
			var text = File.ReadAllText(path);
			return (Relative: relative, Trees: PhysicsQueryChecks.SymbolSets(text)
				.Select(symbols => Sources.Parse(text, options.WithPreprocessorSymbols(symbols), path))
				.ToList());
		}).ToList();
		var exemptNamespace = variants.Count == 0 ? null
			: GameCode.OnlyClass(Implementation, variants.SelectMany(v => v.Trees).Select(t => t.GetRoot()), problems, "the wall clock check");
		var baseTrees = variants.Select(v => v.Trees[0]).ToList();
		var compilation = CSharpCompilation.Create(
			"WallClockTestChecks",
			baseTrees.Append(CSharpSyntaxTree.ParseText(Stub, options, path: Path.Combine(root, "Assets", "WallClockTestChecksStub.cs"))),
			new[] { typeof(object), typeof(System.Diagnostics.Stopwatch), typeof(Thread), typeof(Task) }
				.Select(type => type.Assembly.Location).Distinct(StringComparer.Ordinal)
				.Select(location => MetadataReference.CreateFromFile(location)),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		var allowed = Allowed.ToDictionary(a => (a.Path, a.Member), a => a);
		var matched = new HashSet<(string, string)>();
		foreach (var (relative, trees) in variants)
		{
			var found = new SortedSet<(int Line, string Api, string Member)>();
			foreach (var tree in trees)
			{
				var variant = tree == trees[0] ? compilation : compilation.ReplaceSyntaxTree(trees[0], tree);
				Collect(tree, variant.GetSemanticModel(tree), found, node => GameCode.InsideClass(node, Implementation, exemptNamespace));
			}
			foreach (var group in found.GroupBy(f => f.Member))
			{
				var reads = group.ToList();
				if (allowed.TryGetValue((relative, group.Key), out var entry))
				{
					matched.Add((relative, group.Key));
					if (reads.Count == entry.Reads)
					{
						continue;
					}
					foreach (var (line, api, _) in reads)
					{
						problems.Add($"{relative}:{line}: {api} reads the wall clock in test code; {group.Key} may read it {entry.Reads} time(s) ({entry.Reason}), and reads it {reads.Count} time(s)");
					}
					continue;
				}
				foreach (var (line, api, _) in reads)
				{
					problems.Add($"{relative}:{line}: {api} reads the wall clock in test code, which runs on while the Mac sleeps; {Advice}");
				}
			}
		}
		foreach (var entry in Allowed.Where(a => !matched.Contains((a.Path, a.Member))))
		{
			problems.Add($"{entry.Path}: the wall clock check allows {entry.Member} {entry.Reads} read(s), and it has none: remove the entry from WallClockTestChecks.Allowed");
		}
	}

	/// <summary>Whether a file is test code: under Assets/Tests, or in a TestSupport folder.</summary>
	internal static bool IsTestCode(string relative) =>
		relative.StartsWith("Assets/Tests/", StringComparison.Ordinal) || GameCode.IsTestSupport(relative);

	private static void Collect(SyntaxTree tree, SemanticModel model, SortedSet<(int, string, string)> found, Func<SyntaxNode, bool> exempt)
	{
		foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
		{
			var text = name.Identifier.ValueText;
			// Binding is what decides; every finding needs one of these names
			// (an alias of a clock type names it in its using directive).
			if (!ClockTypes.Any(type => type.EndsWith("." + text, StringComparison.Ordinal))
				&& !ClockMembers.Values.Any(members => members.Contains(text)))
			{
				continue;
			}
			if (exempt(name) || InNameOrTypeOf(name))
			{
				continue;
			}
			var info = model.GetSymbolInfo(name);
			var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
			if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor)
			{
				symbol = constructor.ContainingType;
			}
			string? api = null;
			if (symbol is INamedTypeSymbol type && ClockTypes.Contains(type.OriginalDefinition.ToDisplayString()))
			{
				api = type.Name;
			}
			else if (symbol is IPropertySymbol or IMethodSymbol or IFieldSymbol
				&& symbol.ContainingType is { } owner
				&& ClockMembers.TryGetValue(owner.OriginalDefinition.ToDisplayString(), out var members)
				&& members.Contains(symbol.Name))
			{
				api = owner.Name + "." + symbol.Name;
			}
			if (api != null)
			{
				found.Add((name.GetLocation().GetLineSpan().StartLinePosition.Line + 1, api, MemberOf(name)));
			}
		}
	}

	// nameof(Stopwatch) and typeof(Stopwatch) read no clock.
	private static bool InNameOrTypeOf(SyntaxNode node) =>
		node.Ancestors().Any(ancestor => ancestor is TypeOfExpressionSyntax
			|| ancestor is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } });

	/// <summary>Type.Member of the member a node is in, the innermost type's name first.</summary>
	private static string MemberOf(SyntaxNode node)
	{
		var member = node.AncestorsAndSelf().OfType<MemberDeclarationSyntax>()
			.FirstOrDefault(m => m is not BaseTypeDeclarationSyntax and not BaseNamespaceDeclarationSyntax);
		var type = node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? "";
		var name = member switch
		{
			MethodDeclarationSyntax method => method.Identifier.ValueText,
			ConstructorDeclarationSyntax => ".ctor",
			PropertyDeclarationSyntax property => property.Identifier.ValueText,
			BaseFieldDeclarationSyntax field => string.Join(",", field.Declaration.Variables.Select(v => v.Identifier.ValueText)),
			_ => member == null ? "(file)" : member.Kind().ToString(),
		};
		return type + "." + name;
	}
}
