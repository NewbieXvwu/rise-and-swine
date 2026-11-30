using System.Text;
using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace RenameMembers;

// Renames members from a mapping file across every assembly Unity compiles,
// with the semantic model of the exact Unity compilations (see MemberRenamer
// for what it refuses).
//
//   RenameMembers apply --root REPO [--inputs SNAPSHOT | --unity-project DIR] --mapping JSON [--write]
//   RenameMembers --self-test
//
// `apply` checks every rename in the mapping and, with --write and only if
// none is refused, edits the files. The compiler inputs come from a
// compile-input snapshot (tools/format/snapshot_inputs.py): --inputs, or by
// default the one for the checkout in the current directory. Every Editor
// response file becomes a project; a reference to another response file's
// assembly becomes a reference to that project, so a member of
// Assembly-CSharp is renamed in Assembly-CSharp-Editor too.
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
			Console.Error.WriteLine($"renamemembers: {e.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		if (args.Length == 0 || args[0] != "apply")
			return Usage();
		string? root = null, unityProject = null, mapping = null, inputs = null;
		var write = false;
		for (var i = 1; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new InvalidDataException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--unity-project": unityProject = Path.GetFullPath(Next()); break;
				case "--mapping": mapping = Next(); break;
				case "--inputs": inputs = Next(); break;
				case "--write": write = true; break;
				default: return Usage();
			}
		}
		unityProject ??= CompileInputs.Resolve(inputs)
			?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one (tools/format/snapshot_inputs.py) or pass --unity-project");
		if (root == null || mapping == null)
			return Usage();

		var renames = MemberRenameMapping.Load(mapping);
		var projects = Projects(root, unityProject);
		var result = MemberRenamer.Apply(projects, renames);
		foreach (var line in result.Applied)
			Console.WriteLine(line);
		foreach (var problem in result.Problems)
			Console.WriteLine("refused: " + problem);
		Console.WriteLine($"{renames.Count} renames; {result.Outputs.Count} files changed; {result.Problems.Count} problems.");
		if (result.Problems.Count > 0)
		{
			Console.WriteLine("Nothing was written.");
			return 1;
		}
		if (write)
		{
			foreach (var (path, text) in result.Outputs)
			{
				var original = File.ReadAllBytes(path);
				var bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
				var bytes = Encoding.UTF8.GetBytes(text);
				File.WriteAllBytes(path, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
			}
			Console.WriteLine($"Wrote {result.Outputs.Count} files.");
		}
		return 0;
	}

	private static int Usage()
	{
		Console.Error.WriteLine("usage: RenameMembers apply --root REPO [--inputs SNAPSHOT | --unity-project DIR] --mapping JSON [--write]");
		Console.Error.WriteLine("       RenameMembers --self-test");
		return 2;
	}

	// One project per Editor response file, with the sources read from the
	// repository.
	private static List<Project> Projects(string root, string unityProject)
	{
		var rsps = CompileInputs.Rsps(unityProject);
		var names = rsps.Select(r => Path.GetFileNameWithoutExtension(r)).ToHashSet(StringComparer.Ordinal);
		var projects = new List<Project>();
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
					var path = Path.IsPathRooted(value) ? value : Path.Combine(unityProject, value);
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
			var options = new CSharpParseOptions(
				LanguageVersionFacts.TryParse(langVersion ?? "default", out var version) ? version : LanguageVersion.Default,
				DocumentationMode.Parse, SourceCodeKind.Regular, defines);
			var trees = sources.Select(s => CSharpSyntaxTree.ParseText(
				File.ReadAllText(Path.Combine(root, s)), options, Path.Combine(root, s), Encoding.UTF8)).ToList();
			var compilationOptions = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: unsafeCode)
				.WithSpecificDiagnosticOptions(nowarn.Select(id => KeyValuePair.Create(id, ReportDiagnostic.Suppress)));
			projects.Add(new Project(Path.GetFileNameWithoutExtension(rsp), trees, references, projectReferences, compilationOptions));
		}
		var tracked = projects.SelectMany(p => p.Trees).Select(t => Path.GetRelativePath(root, t.FilePath).Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
		foreach (var file in TrackedSources(root).Where(f => !tracked.Contains(f)))
			throw new InvalidDataException($"no response file compiles {file}; use the snapshot of this revision");
		return projects;
	}

	private static IEnumerable<string> TrackedSources(string root)
	{
		var start = new System.Diagnostics.ProcessStartInfo("git", "ls-files -z -- Assets/*.cs")
		{
			WorkingDirectory = root,
			RedirectStandardOutput = true,
		};
		using var process = System.Diagnostics.Process.Start(start)!;
		var output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		return output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
	}
}
