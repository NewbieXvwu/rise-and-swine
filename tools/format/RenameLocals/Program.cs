using System.Text;
using System.Text.Json;
using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace RenameLocals;

// Renames local variables from a mapping file, with the semantic model of the
// exact Unity compilation (see Renamer for what it refuses).
//
//   RenameLocals list  --root REPO [--inputs SNAPSHOT | --unity-project DIR --rsp FILE ...] FILE...
//   RenameLocals apply --root REPO [--inputs SNAPSHOT | --unity-project DIR --rsp FILE ...] --mapping JSON [--write]
//   RenameLocals --self-test
//
// `list` prints the locals of the given files as a JSON array in the mapping
// format with "new" empty, for writing a mapping. `apply` checks every rename
// in the mapping and, with --write and only if none is refused, edits the
// files. The compiler inputs come from a compile-input snapshot
// (tools/format/snapshot_inputs.py): --inputs, or by default the one for the
// checkout in the current directory. Or each --rsp is a Bee compiler response
// file of a live Unity checkout DIR. A file is compiled with the response file
// that lists it.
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
			Console.Error.WriteLine($"renamelocals: {e.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		if (args.Length == 0 || args[0] is not ("list" or "apply"))
			return Usage();
		string? root = null, unityProject = null, mapping = null, inputs = null;
		var rsps = new List<string>();
		var files = new List<string>();
		var write = false;
		for (var i = 1; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new InvalidDataException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--unity-project": unityProject = Path.GetFullPath(Next()); break;
				case "--rsp": rsps.Add(Next()); break;
				case "--mapping": mapping = Next(); break;
				case "--inputs": inputs = Next(); break;
				case "--write": write = true; break;
				case "--files-from": files.AddRange(File.ReadAllLines(Next()).Where(l => l.Length > 0)); break;
				default: files.Add(args[i]); break;
			}
		}
		if (rsps.Count == 0)
		{
			unityProject = CompileInputs.Resolve(inputs)
				?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one (tools/format/snapshot_inputs.py) or pass --unity-project and --rsp");
			rsps.AddRange(CompileInputs.Rsps(unityProject));
		}
		if (root == null || unityProject == null)
			return Usage();
		return args[0] == "list" ? List(root, unityProject, rsps, files) : Apply(root, unityProject, rsps, mapping, write);
	}

	private static int Usage()
	{
		Console.Error.WriteLine("usage: RenameLocals list  --root REPO [--inputs SNAPSHOT | --unity-project DIR --rsp FILE ...] [--files-from LIST] FILE...");
		Console.Error.WriteLine("       RenameLocals apply --root REPO [--inputs SNAPSHOT | --unity-project DIR --rsp FILE ...] --mapping JSON [--write]");
		Console.Error.WriteLine("       RenameLocals --self-test");
		return 2;
	}

	private static int List(string root, string unityProject, List<string> rsps, List<string> files)
	{
		var entries = new List<Rename>();
		foreach (var rsp in rsps)
		{
			var wanted = UnityCompilation.Sources(rsp).Where(files.Contains).ToList();
			if (wanted.Count == 0)
				continue;
			var (compilation, trees) = UnityCompilation.Build(rsp, root, unityProject);
			foreach (var file in wanted)
			{
				var model = compilation.GetSemanticModel(trees[file]);
				entries.AddRange(Renamer.Locals(trees[file], model).Select(l => new Rename(file, l.Member, l.Symbol.Name, "", l.Line)));
			}
		}
		Console.WriteLine(JsonSerializer.Serialize(entries, new JsonSerializerOptions
		{
			WriteIndented = true,
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		}));
		return 0;
	}

	private static int Apply(string root, string unityProject, List<string> rsps, string? mapping, bool write)
	{
		if (mapping == null)
			return Usage();
		var renames = RenameMapping.Load(mapping);
		var problems = new List<string>();
		var outputs = new Dictionary<string, string>();
		var unplaced = renames.Select(r => r.File).ToHashSet();
		foreach (var rsp in rsps)
		{
			var sources = UnityCompilation.Sources(rsp).ToHashSet();
			var mine = renames.Where(r => sources.Contains(r.File)).GroupBy(r => r.File).ToList();
			if (mine.Count == 0)
				continue;
			var (compilation, trees) = UnityCompilation.Build(rsp, root, unityProject);
			foreach (var group in mine)
			{
				unplaced.Remove(group.Key);
				var result = Renamer.Apply(compilation, trees[group.Key], group.ToList());
				foreach (var line in result.Applied)
					Console.WriteLine(line);
				problems.AddRange(result.Problems);
				if (result.NewText != null)
					outputs[group.Key] = result.NewText;
			}
		}
		problems.AddRange(unplaced.Select(f => $"{f}: no response file compiles this file"));
		foreach (var problem in problems)
			Console.WriteLine("refused: " + problem);
		Console.WriteLine($"{renames.Count} renames in {renames.Select(r => r.File).Distinct().Count()} files; {problems.Count} problems.");
		if (problems.Count > 0)
		{
			Console.WriteLine("Nothing was written.");
			return 1;
		}
		if (write)
		{
			foreach (var (file, text) in outputs)
			{
				var path = Path.Combine(root, file);
				var original = File.ReadAllBytes(path);
				var bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
				var bytes = Encoding.UTF8.GetBytes(text);
				File.WriteAllBytes(path, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
			}
			Console.WriteLine($"Wrote {outputs.Count} files.");
		}
		return 0;
	}
}
