using System.Text;
using System.Text.Json;
using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MoveStatics;

// Moves static members to other types and points every use at them, from a
// plan (tools/format/moves/*.json; Mover says what it does and refuses).
//
//   MoveStatics --root REPO --plan PLAN [--inputs SNAPSHOT | --unity-project DIR] [--files-from LIST]
//               [--proof-mapping OUT] [--write] [FILE...]
//   MoveStatics --self-test
//
// Each Editor response file of the compile-input snapshot makes one
// assembly (Workspace); one that does not compile stops the tool. Only the
// files listed (the first-party ones) are edited. Before anything is written,
// every assembly is built again from the edited sources (Pipeline.Verify).
// Without --write it prints what it would do. --proof-mapping writes the
// mapping compare_il.py --member-moves reads (the plan's moves, the access
// they give and the reset method's mapping); pass that file to the proof, not
// the plan.
//
// Limits: only the Editor's define set is compiled, so a use in a branch only
// a player compiles is neither rewritten nor counted (compile-check.py finds
// it); reflection is followed only in the shape Mover describes.
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or IOException)
		{
			Console.Error.WriteLine($"movestatics: {e.Message}");
			return 2;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		string? root = null, unityProject = null, inputs = null, planPath = null, proofMapping = null;
		var files = new HashSet<string>(StringComparer.Ordinal);
		var write = false;
		for (var i = 0; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--unity-project": unityProject = Path.GetFullPath(Next()); break;
				case "--inputs": inputs = Next(); break;
				case "--plan": planPath = Next(); break;
				case "--proof-mapping": proofMapping = Next(); break;
				case "--write": write = true; break;
				case "--files-from": files.UnionWith(File.ReadAllLines(Next()).Where(l => l.Length > 0)); break;
				default:
					if (args[i].StartsWith('-'))
						throw new ArgumentException($"unknown argument {args[i]}");
					files.Add(args[i].Replace('\\', '/'));
					break;
			}
		}
		if (root == null || planPath == null || files.Count == 0)
		{
			Console.Error.WriteLine("usage: MoveStatics --root REPO --plan PLAN [--inputs SNAPSHOT | --unity-project DIR] [--files-from LIST] [--proof-mapping OUT] [--write] [FILE...]");
			return 2;
		}
		unityProject ??= CompileInputs.Resolve(inputs)
			?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one (tools/format/snapshot_inputs.py) or pass --unity-project");
		var plan = Plan.Load(planPath);
		var workspace = Workspace.FromResponseFiles(CompileInputs.Rsps(unityProject), root);
		var result = Pipeline.Run(workspace, plan, files);

		foreach (var site in result.Sites.OrderBy(s => s, StringComparer.Ordinal))
			Console.WriteLine(site);
		foreach (var note in result.Notes)
			Console.WriteLine("note: " + note);
		foreach (var (old, count) in result.SitesByMember.OrderBy(p => p.Key, StringComparer.Ordinal))
			Console.WriteLine($"{count,5} uses of {old}");
		foreach (var difference in result.ExpectedDifferences)
			Console.WriteLine("expected IL difference: " + difference);
		foreach (var problem in result.Problems)
			Console.WriteLine("refused: " + problem);
		var edited = result.Outputs.Keys.Count(f => !result.NewFiles.Contains(f));
		Console.WriteLine($"{result.SitesByMember.Values.Sum()} uses rewritten and {result.ReflectionSites} reflection sites, {plan.Moves.Count} members moved, {plan.Delete.Count} deleted; "
			+ $"{edited} files edited, {result.NewFiles.Count} created; {result.Problems.Count} problems.");
		if (result.Problems.Count > 0)
		{
			Console.WriteLine("Nothing was written.");
			return 1;
		}
		if (proofMapping != null)
		{
			File.WriteAllText(proofMapping, JsonSerializer.Serialize(result.ProofMapping.Select(m => new { assembly = m.Assembly, old = m.Old, @new = m.New, access = m.Access }),
				new JsonSerializerOptions { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull }) + "\n");
		}
		if (!write)
		{
			Console.WriteLine("Dry run: nothing was written (--write writes).");
			return 0;
		}
		foreach (var (file, text) in result.Outputs)
		{
			var path = Path.Combine(root, file);
			if (result.NewFiles.Contains(file))
			{
				if (File.Exists(path) || File.Exists(path + ".meta"))
					throw new IOException($"{file} (or its .meta) already exists");
				File.WriteAllText(path, text, new UTF8Encoding(false));
				File.WriteAllText(path + ".meta", Meta(Guid.NewGuid()), new UTF8Encoding(false));
				continue;
			}
			var original = File.ReadAllBytes(path);
			var bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
			var bytes = Encoding.UTF8.GetBytes(text.TrimStart('﻿'));
			File.WriteAllBytes(path, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
		}
		return 0;
	}

	// The .meta Unity writes for a new script, with a new random GUID.
	public static string Meta(Guid guid) =>
		"fileFormatVersion: 2\n"
		+ $"guid: {guid:N}\n"
		+ "MonoImporter:\n"
		+ "  externalObjects: {}\n"
		+ "  serializedVersion: 2\n"
		+ "  defaultReferences: []\n"
		+ "  executionOrder: 0\n"
		+ "  icon: {instanceID: 0}\n"
		+ "  userData: \n"
		+ "  assetBundleName: \n"
		+ "  assetBundleVariant: \n";
}
