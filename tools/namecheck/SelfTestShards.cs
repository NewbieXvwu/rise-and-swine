using System.Diagnostics;

namespace NameCheck;

/// <summary>
/// Runs the self-test's fixture cases in worker processes. Every case runs
/// every check on the whole fixture, a few seconds of Roslyn binding each, so
/// one process took over twenty minutes on CI. Each worker builds its own
/// fixture, checks that it passes unchanged, and runs every Count-th case
/// (SelfTest.Mine); the cases restore the fixture after themselves, so a case
/// sees the same fixture in a worker as in one process.
/// </summary>
internal static class SelfTestShards
{
	private const string ReportPrefix = "namecheck self-test shard: ";

	// A worker holds a few hundred MB of syntax trees and compilations.
	public static int DefaultWorkers => Math.Clamp(Environment.ProcessorCount, 1, 8);

	public static int Run(string root, int count, List<string> failures, int breakages, int cleanChanges)
	{
		var workers = Enumerable.Range(0, count).Select(index => Start(root, index, count)).ToList();
		var cases = new HashSet<int>();
		var casesRun = 0;
		var ok = failures.Count == 0;
		foreach (var (index, process, output, error) in workers)
		{
			process.WaitForExit();
			Console.Error.Write(error.Result);
			string? report = null;
			foreach (var line in output.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries))
			{
				if (line.StartsWith(ReportPrefix, StringComparison.Ordinal))
				{
					report = line[ReportPrefix.Length..];
				}
				else
				{
					Console.WriteLine(line);
				}
			}
			var numbers = report?.Split(' ').Select(int.Parse).ToArray();
			if (process.ExitCode != 0 || numbers is not { Length: 4 })
			{
				Console.Error.WriteLine($"namecheck self-test: worker {index + 1} of {count} failed (exit code {process.ExitCode})");
				ok = false;
				continue;
			}
			cases.Add(numbers[0]);
			casesRun += numbers[1];
			breakages += numbers[2];
			cleanChanges += numbers[3];
		}

		foreach (var failure in failures)
		{
			Console.Error.WriteLine("namecheck self-test: " + failure);
		}
		if (!ok)
		{
			return 1;
		}
		// Each worker numbers the cases itself, so all must count the same
		// cases and together run each once.
		if (cases.Count != 1 || cases.Single() != casesRun)
		{
			Console.Error.WriteLine($"namecheck self-test: the workers counted {string.Join(", ", cases)} case(s) and ran {casesRun}");
			return 1;
		}
		Console.WriteLine($"Namecheck self-test passed ({breakages} deliberate breakages detected, {cleanChanges} harmless changes accepted).");
		return 0;
	}

	/// <summary>Written by a worker that passed, for Run to add up.</summary>
	public static void Report(int cases, int casesRun, int breakages, int cleanChanges) =>
		Console.WriteLine($"{ReportPrefix}{cases} {casesRun} {breakages} {cleanChanges}");

	private static (int Index, Process Process, Task<string> Output, Task<string> Error) Start(string root, int index, int count)
	{
		// The apphost runs the tool directly; under `dotnet NameCheck.dll` the
		// process is the dotnet host, which needs the assembly.
		var self = Environment.ProcessPath ?? throw new InvalidOperationException("cannot find the running executable");
		var start = new ProcessStartInfo(self)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};
		if (Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
		{
			start.ArgumentList.Add(typeof(SelfTestShards).Assembly.Location);
		}
		foreach (var argument in new[] { "--root", root, "--self-test-shard", $"{index}/{count}" })
		{
			start.ArgumentList.Add(argument);
		}
		var process = Process.Start(start) ?? throw new InvalidOperationException($"cannot start {self}");
		return (index, process, process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
	}
}
