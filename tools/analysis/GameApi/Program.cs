using System.Text;
using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NamespacePass;
using RenameMembers;

namespace GameApi;

// H5 step 4: the public and protected surface of the game's code, by
// subsystem folder, with where each type and member is used from and what
// binds it by name (docs/reports/game-api-inventory.md).
//
//   GameApi inventory --root REPO [--inputs SNAPSHOT] --out MARKDOWN [--members TSV]
//   GameApi self-test
//
// The code is bound with Unity's own compiler inputs (a compile-input
// snapshot, tools/format/README.md), so a use from the Editor assembly or
// Desktop binds as Unity binds it. What data names comes from the rename
// tool's guards (tools/format/RenameMembers/NameGuards.cs) and the name
// checker's lookups (tools/namecheck, Program.CheckAll), the same sources
// RenameMembers refuses renames from. `--members` writes one line per type
// and member, for the PRs that act on the report.
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
		{
			Console.Error.WriteLine($"gameapi: {e.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		if (args is ["self-test"])
			return SelfTest.Run();
		if (args.Length == 0 || args[0] != "inventory")
			return Usage();
		string? root = null, inputs = null, output = null, members = null;
		for (var i = 1; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new InvalidDataException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--inputs": inputs = Next(); break;
				case "--out": output = Path.GetFullPath(Next()); break;
				case "--members": members = Path.GetFullPath(Next()); break;
				default: return Usage();
			}
		}
		if (root == null || output == null)
			return Usage();
		foreach (var file in new[] { output, members })
		{
			var directory = file == null ? null : Path.GetDirectoryName(file);
			if (directory != null && !Directory.Exists(directory))
				throw new InvalidDataException($"{directory} does not exist (the directory of {file})");
		}
		var snapshot = CompileInputs.Resolve(inputs)
			?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one (tools/format/snapshot_inputs.py) or pass --inputs");

		// What data names, as RenameMembers learns it: namecheck must pass.
		var lookups = new List<(string Check, string Type, string Name)>();
		var problems = NameCheck.Program.CheckAll(root, lookups: lookups);
		if (problems.Count > 0)
			throw new InvalidDataException($"namecheck does not pass ({problems.Count} problems, first: {problems[0]}); fix that first");
		var dataProblems = new List<string>();
		var model = NameCheck.CodeModel.Load(root, dataProblems);
		// What data names, from the same sources the checks use: the level
		// components and values Rovio's data set are a frozen list now that
		// baked levels are the only levels (namecheck's LevelSetMembers), and
		// a baked level stores each value as a prefab override of the field.
		var levelSet = NameCheck.LevelSetMembers.Load(root, model, dataProblems);
		if (dataProblems.Count > 0)
			throw new InvalidDataException($"namecheck's level data list does not load ({dataProblems.Count} problems, first: {dataProblems[0]}); fix that first");
		var levelComponents = levelSet.NamedComponents.Select(t => t.FullName).ToHashSet(StringComparer.Ordinal);
		var levelDataMembers = levelSet.Members.Select(m => (m.Declaring.FullName, m.Name)).ToHashSet();

		var workspace = Workspace.Load(root, snapshot, "200000P");
		var texts = workspace.AllSources.ToDictionary(f => f, f => File.ReadAllText(Path.Combine(root, f), Encoding.UTF8), StringComparer.Ordinal);
		var editor = workspace.Compile(workspace.Configurations.Single(c => c.Name == "editor"), texts);
		var player = workspace.Compile(workspace.Configurations.Single(c => c.Name == "macos-il2cpp"), texts);
		var allTypes = editor.Values.SelectMany(c => NameGuards.AllTypes(c.Assembly.GlobalNamespace)).ToList();
		var facts = new Facts
		{
			Guards = new NameGuards { Lookups = lookups, AllowPublic = true, ReflectionSites = NameCheck.ReflectionSites.Read(root) },
			Uses = ReflectionUses.Find(editor, allTypes, root),
			LevelComponents = levelComponents,
			LevelDataMembers = levelDataMembers,
			Root = root,
		};
		var entries = Inventory.Collect(editor, facts, Declared(player, root));
		var revision = SnapshotRevision(snapshot);
		var head = Git(root, "rev-parse HEAD") ?? "?";
		// The snapshot only gives the compiler its inputs (references,
		// defines, the file list); the code is the checkout's. A snapshot of
		// another revision still binds the code if no file was added, removed
		// or moved and no assembly definition changed since, which is what
		// the warning asks to check.
		if (revision != head)
			Console.Error.WriteLine($"gameapi: warning: the compile-input snapshot is of {Short(revision)}, the checkout is at {Short(head)}; "
				+ "if a file under Assets/ was added, removed or moved since, or an .asmdef changed, make a snapshot of this checkout (tools/format/snapshot_inputs.py)");
		File.WriteAllText(output, Report.Write(entries, Short(head), Short(revision)));
		Console.WriteLine($"Wrote {Inventory.Relative(root, output)}: {entries.Count(e => e.IsType)} types, {entries.Count(e => !e.IsType)} members.");
		if (members != null)
		{
			File.WriteAllText(members, Report.Members(entries));
			Console.WriteLine($"Wrote {members}.");
		}
		return 0;
	}

	private static string SnapshotRevision(string snapshot) =>
		System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(snapshot, "manifest.json"))).RootElement.GetProperty("rev").GetString() ?? "?";

	private static string Short(string revision) => revision[..Math.Min(8, revision.Length)];

	private static string? Git(string root, string arguments)
	{
		var start = new System.Diagnostics.ProcessStartInfo("git", arguments)
		{
			WorkingDirectory = root,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		using var process = System.Diagnostics.Process.Start(start);
		if (process == null)
			return null;
		var output = process.StandardOutput.ReadToEnd();
		process.StandardError.ReadToEnd();
		process.WaitForExit();
		return process.ExitCode == 0 ? output.Trim() : null;
	}

	// Every type and member the player compiles in game code, by
	// documentation ID: what is missing from it is Editor-only.
	private static HashSet<string> Declared(IReadOnlyDictionary<string, CSharpCompilation> compilations, string root)
	{
		var ids = new HashSet<string>(StringComparer.Ordinal);
		foreach (var compilation in compilations.Values)
		{
			foreach (var type in NameGuards.AllTypes(compilation.Assembly.GlobalNamespace))
			{
				if (!type.Locations.Any(l => l.IsInSource && Inventory.Relative(root, l.SourceTree!.FilePath).StartsWith(Inventory.GameFolder, StringComparison.Ordinal)))
					continue;
				ids.Add(type.GetDocumentationCommentId()!);
				foreach (var member in type.GetMembers())
				{
					if (member.GetDocumentationCommentId() is { } id)
						ids.Add(id);
				}
			}
		}
		return ids;
	}

	private static int Usage()
	{
		Console.Error.WriteLine("usage: GameApi inventory --root REPO [--inputs SNAPSHOT] --out MARKDOWN [--members TSV]\n"
			+ "       GameApi self-test");
		return 2;
	}
}
