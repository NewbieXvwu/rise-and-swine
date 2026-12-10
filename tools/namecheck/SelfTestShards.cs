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
	// 12-07, when 15 stopped healthy runs; 35 leaves the rest of a self-test
	// job (45 minutes for each part, .github/workflows/checks.yml) room to
	// report.
	public static TimeSpan DefaultTimeout => TimeSpan.FromMinutes(35);

	public static bool IsWorker => Environment.GetEnvironmentVariable(WorkerVariable) == "1";

	public static string? WorkerFixture => IsWorker ? Environment.GetEnvironmentVariable(FixtureVariable) : null;

	public static int Run(string root, int count, TimeSpan timeout, List<string> failures, int breakages, int cleanChanges)
	{
		var reports = new List<WorkerReport>();
		var groups = new List<string>();
		var ok = RunWorkers(root, Enumerable.Range(0, count), count, timeout, reports, groups) && failures.Count == 0;
		foreach (var failure in failures)
		{
			Console.Error.WriteLine("namecheck self-test: " + failure);
		}
		return ok ? Verify(count, reports, groups, breakages, cleanChanges) : 1;
	}

	/// <summary>
	/// Part part.Index of part.Count (SelfTest.Run): of count workers per part,
	/// count * part.Count in all, the ones whose index is part.Index modulo
	/// part.Count. Writes what Combine needs to reportPath when they all
	/// passed: the part, the cases this process ran itself (part 0's), and
	/// each worker's report and groups.
	/// </summary>
	public static int RunPart(string root, (int Index, int Count) part, int count, TimeSpan timeout, List<string> failures,
		int breakages, int cleanChanges, string reportPath)
	{
		var total = count * part.Count;
		var reports = new List<WorkerReport>();
		var groups = new List<string>();
		var ok = RunWorkers(root, Enumerable.Range(0, total).Where(index => index % part.Count == part.Index), total, timeout, reports, groups)
			&& failures.Count == 0;
		foreach (var failure in failures)
		{
			Console.Error.WriteLine("namecheck self-test: " + failure);
		}
		if (!ok)
		{
			return 1;
		}
		var lines = new List<string> { $"{PartLine}{part.Index} {part.Count} {total}", $"{InProcessLine}{breakages} {cleanChanges}" };
		lines.AddRange(reports.Select(report => $"{WorkerLine}{report.Index} {report.Cases} {report.Run} {report.Breakages} {report.CleanChanges}"));
		lines.AddRange(groups.Select(group => GroupLine + group));
		File.WriteAllLines(reportPath, lines);
		Console.WriteLine($"Namecheck self-test part {part.Index + 1} of {part.Count} passed ({reports.Count} of {total} workers); "
			+ "--self-test-combine checks all the parts.");
		return 0;
	}

	/// <summary>
	/// Checks the reports RunPart wrote, one per part, as Run checks its
	/// workers: every part and every worker reported once, the workers
	/// counted the same cases and together ran each once, and the groups
	/// ran once.
	/// </summary>
	public static int Combine(IReadOnlyList<string> reportPaths)
	{
		var parts = new List<(int Index, int Count, int Total)>();
		var reports = new List<WorkerReport>();
		var groups = new List<string>();
		int breakages = 0, cleanChanges = 0;
		foreach (var path in reportPaths)
		{
			var lines = File.ReadAllLines(path);
			if (lines.Length < 2 || !lines[0].StartsWith(PartLine, StringComparison.Ordinal) || !lines[1].StartsWith(InProcessLine, StringComparison.Ordinal))
			{
				Console.Error.WriteLine($"namecheck self-test: {path} is not a part report");
				return 1;
			}
			var header = Numbers(lines[0][PartLine.Length..], 3);
			var inProcess = Numbers(lines[1][InProcessLine.Length..], 2);
			if (header == null || inProcess == null)
			{
				Console.Error.WriteLine($"namecheck self-test: {path} is not a part report");
				return 1;
			}
			parts.Add((header[0], header[1], header[2]));
			breakages += inProcess[0];
			cleanChanges += inProcess[1];
			foreach (var line in lines.Skip(2))
			{
				if (line.StartsWith(GroupLine, StringComparison.Ordinal))
				{
					groups.Add(line[GroupLine.Length..]);
				}
				else if (line.StartsWith(WorkerLine, StringComparison.Ordinal) && Numbers(line[WorkerLine.Length..], 5) is { } worker)
				{
					reports.Add(new WorkerReport(worker[0], worker[1], worker[2], worker[3], worker[4]));
				}
				else
				{
					Console.Error.WriteLine($"namecheck self-test: {path}: unexpected line {line}");
					return 1;
				}
			}
		}
		var partCounts = parts.Select(part => part.Count).Distinct().ToList();
		var totals = parts.Select(part => part.Total).Distinct().ToList();
		if (partCounts.Count != 1 || totals.Count != 1
			|| !parts.Select(part => part.Index).OrderBy(index => index).SequenceEqual(Enumerable.Range(0, partCounts[0])))
		{
			Console.Error.WriteLine("namecheck self-test: the part reports are not one each of the same parts: "
				+ string.Join(", ", parts.Select(part => $"{part.Index}/{part.Count} of {part.Total} workers")));
			return 1;
		}
		return Verify(totals[0], reports, groups, breakages, cleanChanges);
	}

	private const string PartLine = "part ";

	private const string InProcessLine = "in-process ";

	private const string WorkerLine = "worker ";

	private const string GroupLine = "group ";

	private static int[]? Numbers(string text, int count)
	{
		var fields = text.Split(' ');
		var numbers = new int[fields.Length];
		for (var i = 0; i < fields.Length; i++)
		{
			if (!int.TryParse(fields[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out numbers[i]))
			{
				return null;
			}
		}
		return numbers.Length == count ? numbers : null;
	}

	private sealed record WorkerReport(int Index, int Cases, int Run, int Breakages, int CleanChanges);

	// Starts the workers with these indices of count and waits for them, all
	// at the same time; adds the report of each that passed. False when one
	// failed, hung or did not report.
	private static bool RunWorkers(string root, IEnumerable<int> indices, int count, TimeSpan timeout, List<WorkerReport> reports, List<string> groups)
	{
		var deadline = Stopwatch.StartNew();
		var workers = indices.Select(index => new Worker(root, index, count)).ToList();
		var ok = true;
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
			var workerGroups = new List<string>();
			foreach (var line in worker.Output)
			{
				if (line.StartsWith(ReportPrefix, StringComparison.Ordinal))
				{
					report = line[ReportPrefix.Length..];
				}
				else if (line.StartsWith(GroupPrefix, StringComparison.Ordinal))
				{
					workerGroups.Add(line[GroupPrefix.Length..]);
				}
				else if (!line.StartsWith(StartedPrefix, StringComparison.Ordinal))
				{
					Console.WriteLine(line);
				}
			}
			groups.AddRange(workerGroups);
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
			reports.Add(new WorkerReport(worker.Index, numbers[0], numbers[1], numbers[2], numbers[3]));
		}
		return ok;
	}

	// Each worker numbers the cases itself, so all must count the same cases
	// and together run each once; every one of the count workers must have
	// reported once; the groups one worker runs whole must each have run to
	// the end, once.
	private static int Verify(int count, List<WorkerReport> reports, List<string> groups, int breakages, int cleanChanges)
	{
		if (!reports.Select(report => report.Index).OrderBy(index => index).SequenceEqual(Enumerable.Range(0, count)))
		{
			Console.Error.WriteLine($"namecheck self-test: reports from workers {string.Join(", ", reports.Select(report => report.Index).OrderBy(index => index))}, "
				+ $"not each of the {count} once");
			return 1;
		}
		var cases = reports.Select(report => report.Cases).Distinct().ToList();
		var casesRun = reports.Sum(report => report.Run);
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
		breakages += reports.Sum(report => report.Breakages);
		cleanChanges += reports.Sum(report => report.CleanChanges);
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
