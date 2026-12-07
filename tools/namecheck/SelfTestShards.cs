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
	// Set for the workers Run starts: a shard run by hand would pass after
	// running a fraction of the cases.
	private const string WorkerVariable = "NAMECHECK_SELFTEST_WORKER";

	// The worker's fixture, chosen by Run so it can delete it after stopping
	// a worker that hangs.
	private const string FixtureVariable = "NAMECHECK_SELFTEST_FIXTURE";

	private const string ReportPrefix = "namecheck self-test shard: ";

	private const string GroupPrefix = "namecheck self-test shard group: ";

	private const string StartedPrefix = "namecheck self-test shard started: ";

	// A worker holds a few hundred MB of syntax trees and compilations.
	public static int DefaultWorkers => Math.Clamp(Environment.ProcessorCount, 1, 8);

	// The limit only catches a worker that hangs, so it must not be the first
	// thing a slow but healthy run reaches. A worker took about five minutes
	// on a CI runner with four workers when this was added, and 9-14 by
	// 12-07, when 15 stopped healthy runs; 35 leaves the rest of the
	// Repository checks job (60 minutes, .github/workflows/checks.yml) room
	// to report.
	public static TimeSpan DefaultTimeout => TimeSpan.FromMinutes(35);

	public static bool IsWorker => Environment.GetEnvironmentVariable(WorkerVariable) == "1";

	public static string? WorkerFixture => IsWorker ? Environment.GetEnvironmentVariable(FixtureVariable) : null;

	public static int Run(string root, int count, TimeSpan timeout, List<string> failures, int breakages, int cleanChanges)
	{
		var deadline = Stopwatch.StartNew();
		var workers = Enumerable.Range(0, count).Select(index => new Worker(root, index, count)).ToList();
		var cases = new HashSet<int>();
		var casesRun = 0;
		var groups = new List<string>();
		var ok = failures.Count == 0;
		foreach (var worker in workers)
		{
			// The workers run at the same time, so they share one deadline.
			var finished = worker.Process.WaitForExit(Math.Max(0, (int)(timeout - deadline.Elapsed).TotalMilliseconds));
			if (!finished)
			{
				worker.Process.Kill(entireProcessTree: true);
			}
			// Without a timeout, this also waits for the output to be read.
			worker.Process.WaitForExit();
			if (Directory.Exists(worker.Fixture))
			{
				Directory.Delete(worker.Fixture, recursive: true);
			}
			Console.Error.Write(string.Concat(worker.Error.Select(line => line + "\n")));
			string? report = null;
			foreach (var line in worker.Output)
			{
				if (line.StartsWith(ReportPrefix, StringComparison.Ordinal))
				{
					report = line[ReportPrefix.Length..];
				}
				else if (line.StartsWith(GroupPrefix, StringComparison.Ordinal))
				{
					groups.Add(line[GroupPrefix.Length..]);
				}
				else if (!line.StartsWith(StartedPrefix, StringComparison.Ordinal))
				{
					Console.WriteLine(line);
				}
			}
			var name = $"worker {worker.Index + 1} of {count} (--self-test-shard {worker.Index}/{count})";
			if (!finished)
			{
				Console.Error.WriteLine($"namecheck self-test: {name} did not finish in {timeout.TotalMinutes:0.##} minutes and was stopped; "
					+ $"the last case it started: {worker.LastStarted ?? "none"}");
				ok = false;
				continue;
			}
			var numbers = report?.Split(' ').Select(int.Parse).ToArray();
			if (worker.Process.ExitCode != 0 || numbers is not { Length: 4 })
			{
				Console.Error.WriteLine($"namecheck self-test: {name} failed (exit code {worker.Process.ExitCode})");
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
		// cases and together run each once; the groups one worker runs whole
		// must each have run to the end, once.
		if (cases.Count != 1 || cases.Single() != casesRun)
		{
			Console.Error.WriteLine($"namecheck self-test: the workers counted {string.Join(", ", cases)} case(s) and ran {casesRun}");
			return 1;
		}
		var groupProblems = SelfTest.FirstWorkerGroups.Where(group => groups.Count(g => g == group) != 1)
			.Select(group => $"{group} ran {groups.Count(g => g == group)} time(s)").ToList();
		if (groupProblems.Count > 0)
		{
			Console.Error.WriteLine($"namecheck self-test: {string.Join("; ", groupProblems)}, not once");
			return 1;
		}
		Console.WriteLine($"Namecheck self-test passed ({breakages} deliberate breakages detected, {cleanChanges} harmless changes accepted).");
		return 0;
	}

	/// <summary>Written by a worker before each case it runs, so a stopped worker names it.</summary>
	public static void Started(string name)
	{
		if (IsWorker)
		{
			Console.WriteLine(StartedPrefix + name);
		}
	}

	/// <summary>Written by a worker that passed, for Run to add up.</summary>
	public static void Report(int cases, int casesRun, int breakages, int cleanChanges, IEnumerable<string> groups)
	{
		foreach (var group in groups)
		{
			Console.WriteLine(GroupPrefix + group);
		}
		Console.WriteLine($"{ReportPrefix}{cases} {casesRun} {breakages} {cleanChanges}");
	}

	private sealed class Worker
	{
		public Worker(string root, int index, int count)
		{
			Index = index;
			// The apphost runs the tool directly; under `dotnet NameCheck.dll`
			// the process is the dotnet host, which needs the assembly.
			var self = Environment.ProcessPath ?? throw new InvalidOperationException("cannot find the running executable");
			var start = new ProcessStartInfo(self)
			{
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
			};
			start.Environment[WorkerVariable] = "1";
			start.Environment[FixtureVariable] = Fixture;
			if (Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
			{
				start.ArgumentList.Add(typeof(SelfTestShards).Assembly.Location);
			}
			foreach (var argument in new[] { "--root", root, "--self-test-shard", $"{index}/{count}" })
			{
				start.ArgumentList.Add(argument);
			}
			Process = new Process { StartInfo = start };
			// Both pipes are read as the worker writes, so neither fills up.
			Process.OutputDataReceived += (_, e) =>
			{
				if (e.Data == null)
				{
					return;
				}
				lock (Output)
				{
					Output.Add(e.Data);
					if (e.Data.StartsWith(StartedPrefix, StringComparison.Ordinal))
					{
						LastStarted = e.Data[StartedPrefix.Length..];
					}
				}
			};
			Process.ErrorDataReceived += (_, e) =>
			{
				if (e.Data != null)
				{
					lock (Error)
					{
						Error.Add(e.Data);
					}
				}
			};
			if (!Process.Start())
			{
				throw new InvalidOperationException($"cannot start {self}");
			}
			Process.BeginOutputReadLine();
			Process.BeginErrorReadLine();
		}

		public int Index { get; }

		public string Fixture { get; } = Path.Combine(Path.GetTempPath(), "namecheck-selftest-" + Guid.NewGuid().ToString("N"));

		public Process Process { get; }

		public List<string> Output { get; } = new();

		public List<string> Error { get; } = new();

		public string? LastStarted { get; private set; }
	}
}
