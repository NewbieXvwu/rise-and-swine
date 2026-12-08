using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace NamespacePass;

// One assembly Unity compiles: its sources (repository-relative paths), its
// metadata references, the other projects it references, its options and its
// Editor defines.
public sealed record ProjectInput(
	string Name,
	IReadOnlyList<string> Sources,
	IReadOnlyList<MetadataReference> References,
	IReadOnlyList<string> ProjectReferences,
	CSharpCompilationOptions Options,
	LanguageVersion Language,
	IReadOnlyList<string> Defines);

// A set of assemblies compiled with one define set per assembly: the Editor,
// and the IL2CPP players (compare_il.py builds the same configurations).
public sealed record Configuration(string Name, IReadOnlyDictionary<string, IReadOnlyList<string>> Defines);

public sealed class Workspace
{
	public required string Root { get; init; }
	public required IReadOnlyList<ProjectInput> Projects { get; init; }
	public required IReadOnlyList<Configuration> Configurations { get; init; }

	// The projects a configuration compiles, as compilations of the given
	// texts (repository-relative path -> text). pathOf names each source in
	// that configuration's trees (the moved path after the pass).
	public Dictionary<string, CSharpCompilation> Compile(Configuration configuration, IReadOnlyDictionary<string, string> texts,
		Func<string, string>? pathOf = null)
	{
		var byName = Projects.ToDictionary(p => p.Name);
		var built = new Dictionary<string, CSharpCompilation>();
		CSharpCompilation Build(ProjectInput project)
		{
			if (built.TryGetValue(project.Name, out var done))
				return done;
			var references = project.References.ToList();
			foreach (var name in project.ProjectReferences.Where(configuration.Defines.ContainsKey))
				references.Add(Build(byName[name]).ToMetadataReference());
			var options = new CSharpParseOptions(project.Language, DocumentationMode.Parse, SourceCodeKind.Regular, configuration.Defines[project.Name]);
			var trees = project.Sources.Select(s =>
			{
				var path = pathOf?.Invoke(s) ?? s;
				return CSharpSyntaxTree.ParseText(texts[s], options, Path.Combine(Root, path), Encoding.UTF8);
			}).ToList();
			var compilation = CSharpCompilation.Create(project.Name, trees, references, project.Options);
			built[project.Name] = compilation;
			return compilation;
		}
		foreach (var project in Projects.Where(p => configuration.Defines.ContainsKey(p.Name)))
			Build(project);
		return built;
	}

	public IEnumerable<string> AllSources => Projects.SelectMany(p => p.Sources).Distinct(StringComparer.Ordinal);

	// Every Editor response file of a compile-input snapshot becomes a project;
	// with a player DAG, the assemblies a player includes are also compiled in
	// the macOS and iOS IL2CPP configurations (the defines compare_il.py uses).
	public static Workspace Load(string root, string snapshot, string? playerDag)
	{
		var rsps = CompileInputs.Rsps(snapshot);
		var names = rsps.Select(r => Path.GetFileNameWithoutExtension(r)).ToHashSet(StringComparer.Ordinal);
		var projects = new List<ProjectInput>();
		foreach (var rsp in rsps)
		{
			var sources = new List<string>();
			var references = new List<MetadataReference>();
			var projectReferences = new List<string>();
			var defines = new List<string>();
			var nowarn = new List<string>();
			string? langVersion = null;
			var unsafeCode = false;
			foreach (var raw in File.ReadAllLines(rsp))
			{
				var line = raw.Trim();
				var colon = line.IndexOf(':');
				var key = colon > 0 ? line[..colon].TrimStart('-', '/').ToLowerInvariant() : "";
				var value = colon > 0 ? line[(colon + 1)..].Trim('"') : "";
				if (key is "r" or "reference")
				{
					var path = Path.IsPathRooted(value) ? value : Path.Combine(snapshot, value);
					var assembly = Path.GetFileName(path);
					assembly = assembly.EndsWith(".ref.dll", StringComparison.Ordinal) ? assembly[..^8] : Path.GetFileNameWithoutExtension(assembly);
					if (names.Contains(assembly))
						projectReferences.Add(assembly);
					else
						references.Add(MetadataReference.CreateFromFile(path));
				}
				else if (key is "define" or "d")
					defines.AddRange(value.Split(';', StringSplitOptions.RemoveEmptyEntries));
				else if (key == "nowarn")
					nowarn.AddRange(value.Split(',', ';').Select(v => v.Trim()).Where(v => v.Length > 0).Select(v => v.All(char.IsDigit) ? "CS" + v.PadLeft(4, '0') : v));
				else if (key == "langversion")
					langVersion = value;
				else if (line is "/unsafe+" or "-unsafe+" or "/unsafe" or "-unsafe")
					unsafeCode = true;
				else if (!line.StartsWith('-') && !line.StartsWith('/') && line.Trim('"').EndsWith(".cs", StringComparison.Ordinal))
					sources.Add(line.Trim('"'));
			}
			var missing = sources.Where(s => !File.Exists(Path.Combine(root, s))).ToList();
			if (missing.Count > 0)
				throw new InvalidDataException($"{Path.GetFileName(rsp)} lists files this checkout does not have ({missing[0]}); use the snapshot of this revision");
			var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: unsafeCode)
				.WithSpecificDiagnosticOptions(nowarn.Select(id => KeyValuePair.Create(id, ReportDiagnostic.Suppress)));
			var language = LanguageVersionFacts.TryParse(langVersion ?? "default", out var version) ? version : LanguageVersion.Default;
			projects.Add(new ProjectInput(Path.GetFileNameWithoutExtension(rsp), sources, references, projectReferences, options, language, defines));
		}
		var compiled = projects.SelectMany(p => p.Sources).ToHashSet(StringComparer.Ordinal);
		foreach (var file in Git(root, "ls-files", "-z", "--", "Assets/*.cs").Split('\0', StringSplitOptions.RemoveEmptyEntries))
		{
			if (!compiled.Contains(file))
				throw new InvalidDataException($"no response file compiles {file}; use the snapshot of this revision");
		}

		var configurations = new List<Configuration> { new("editor", projects.ToDictionary(p => p.Name, p => p.Defines)) };
		if (playerDag != null)
			configurations.AddRange(Players(root, snapshot, playerDag, projects));
		return new Workspace { Root = root, Projects = projects, Configurations = configurations };
	}

	// compare_il.py's PLAYERS: the macOS player's defines edited into the
	// release configurations.
	private static readonly string[] Standalone =
	{
		"UNITY_STANDALONE", "UNITY_STANDALONE_OSX", "PLATFORM_STANDALONE", "PLATFORM_STANDALONE_OSX",
		"PLATFORM_SUPPORTS_MONO", "ENABLE_CLUSTER_SYNC", "ENABLE_CLUSTERINPUT",
	};

	private static IEnumerable<Configuration> Players(string root, string snapshot, string playerDag, List<ProjectInput> projects)
	{
		// The game's response file: Assembly-CSharp's, or RiseAndSwine.Game's
		// after the H4d split. A snapshot keeps only the one Unity compiled, and
		// has no Bee input data, so the newer one, as tools/ci/game_assembly.py
		// takes it there.
		var dag = Path.Combine(snapshot, "Library", "Bee", "artifacts", playerDag + ".dag");
		var rsp = new[] { "RiseAndSwine.Game", "Assembly-CSharp" }.Select(n => Path.Combine(dag, n + ".rsp")).Where(File.Exists)
			.OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
			?? throw new InvalidDataException($"the compile-input snapshot has no player DAG ({dag} has no response file of the game's assembly)");
		var defines = File.ReadAllLines(rsp).Select(l => l.Trim())
			.Where(l => l.StartsWith("-define:", StringComparison.OrdinalIgnoreCase) || l.StartsWith("/define:", StringComparison.OrdinalIgnoreCase)
				|| l.StartsWith("-d:", StringComparison.OrdinalIgnoreCase) || l.StartsWith("/d:", StringComparison.OrdinalIgnoreCase))
			.Select(l => l[(l.IndexOf(':') + 1)..].Trim('"')).ToList();
		if (!defines.Contains("UNITY_STANDALONE_OSX") || defines.Any(d => d.StartsWith("UNITY_EDITOR", StringComparison.Ordinal)))
			throw new InvalidDataException($"{rsp} is not a macOS player build");
		var asmdefs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
		foreach (var file in Git(root, "ls-files", "-z", "--", "*.asmdef").Split('\0', StringSplitOptions.RemoveEmptyEntries))
		{
			var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, file))).RootElement;
			asmdefs[data.GetProperty("name").GetString()!] = data;
		}
		var players = new (string Name, string Platform, string[] Removed, string[] Added)[]
		{
			("macos-il2cpp", "macOSStandalone", new[] { "ENABLE_MONO" }, new[] { "ENABLE_IL2CPP" }),
			("ios-il2cpp", "iOS", Standalone.Append("ENABLE_MONO").ToArray(), new[] { "ENABLE_IL2CPP", "UNITY_IOS", "UNITY_IPHONE", "PLATFORM_IOS" }),
		};
		foreach (var (name, platform, removed, added) in players)
		{
			var kept = defines.Where(d => !removed.Contains(d) && d != "ENABLE_IL2CPP").ToList();
			kept.AddRange(added.Where(a => !kept.Contains(a)));
			var included = projects.Where(p => InPlayer(p.Name, platform, kept, asmdefs))
				.ToDictionary(p => p.Name, _ => (IReadOnlyList<string>)kept);
			yield return new Configuration(name, included);
		}
	}

	private static bool InPlayer(string name, string platform, List<string> defines, Dictionary<string, JsonElement> asmdefs)
	{
		if (name == "Assembly-CSharp")
			return true;
		if (!asmdefs.TryGetValue(name, out var data))
			return false;
		static List<string> Strings(JsonElement data, string key) =>
			data.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array
				? value.EnumerateArray().Select(v => v.GetString() ?? "").ToList() : new List<string>();
		if (Strings(data, "optionalUnityReferences").Contains("TestAssemblies"))
			return false;
		var include = Strings(data, "includePlatforms");
		if (include.Count > 0 && !include.Contains(platform) || Strings(data, "excludePlatforms").Contains(platform))
			return false;
		foreach (var constraint in Strings(data, "defineConstraints"))
		{
			var wanted = !constraint.StartsWith('!');
			if (defines.Contains(constraint.TrimStart('!')) != wanted)
				return false;
		}
		return true;
	}

	public static string Git(string root, params string[] args)
	{
		var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
		foreach (var arg in args)
			start.ArgumentList.Add(arg);
		using var process = Process.Start(start)!;
		var output = process.StandardOutput.ReadToEnd();
		var error = process.StandardError.ReadToEnd();
		process.WaitForExit();
		if (process.ExitCode != 0)
			throw new InvalidOperationException($"git {string.Join(' ', args)} failed: {error.Trim()}");
		return output;
	}
}
