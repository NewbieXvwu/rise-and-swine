using System.Diagnostics;

namespace FormatShared;

// Where a tool reads Unity's compiler inputs from when it is given no response
// files: a compile-input snapshot (tools/format/snapshot_inputs.py), given with
// --inputs or found for the checkout in the current directory the same way the
// Python tools find it.
public static class CompileInputs
{
	public const string EditorDag = "200b0aE";

	public static string? Resolve(string? inputs)
	{
		if (inputs != null)
		{
			var full = Path.GetFullPath(inputs);
			if (!File.Exists(Path.Combine(full, "manifest.json")))
				throw new InvalidDataException($"{inputs} is not a compile-input snapshot (no manifest.json)");
			return full;
		}
		var root = Run("git", "rev-parse --show-toplevel", Directory.GetCurrentDirectory());
		if (root == null)
			return null;
		var found = Run("python3", "-I -B tools/format/snapshot_inputs.py find", root.Trim());
		if (found == null)
			return null;
		Console.Error.WriteLine($"Using the compile-input snapshot {found.Trim()}");
		return found.Trim();
	}

	// The Editor response files in a snapshot or Unity checkout.
	public static List<string> Rsps(string project) =>
		Directory.GetFiles(Path.Combine(project, "Library", "Bee", "artifacts", EditorDag + ".dag"), "*.rsp")
			.Where(f => !f.EndsWith(".mvfrm.rsp", StringComparison.Ordinal))
			.OrderBy(f => f, StringComparer.Ordinal)
			.ToList();

	private static string? Run(string file, string arguments, string directory)
	{
		var start = new ProcessStartInfo(file, arguments)
		{
			WorkingDirectory = directory,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		using var process = Process.Start(start);
		if (process == null)
			return null;
		var output = process.StandardOutput.ReadToEnd();
		process.StandardError.ReadToEnd();
		process.WaitForExit();
		return process.ExitCode == 0 ? output : null;
	}
}
