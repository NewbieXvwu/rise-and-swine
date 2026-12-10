namespace FindClassifier;

// H5 step 3a: lists every Transform.Find and GameObject.Find call in game
// code (Assets/Scripts/Game) and sorts it into the plan's classes, Auto or
// Manual with the reasons (docs/plans/phase-h5.md, 3a). It reads C# with
// Roslyn and prefabs and scenes with the name checker's Unity YAML reader;
// it needs no Unity.
//
//   FindClassifier classify --root REPO [--out REPORT.md]
//   FindClassifier rewrite --root REPO [--dry-run] SELECTOR...
//   FindClassifier check-migrations --root REPO
//   FindClassifier self-test
//
// `classify` prints the totals and, with --out, writes the report
// (docs/reports/find-classification.md). `rewrite` turns the selected Auto
// sites into serialized fields (Rewrite.cs); a selector is a site as the
// report writes it (`Online/LeaderboardEntry.cs:19:41`) or a file or folder
// prefix under Assets/Scripts/Game/ (`Online/`), which takes its Auto sites.
// `check-migrations`, which tools/check.py runs, checks the migrated fields
// against their list and the scenes' and prefabs' instances (Migrations.cs).
internal static class Program
{
	private static int Main(string[] args)
	{
		if (args is ["self-test"])
			return SelfTest.Run();
		if (args.Length > 0 && args[0] == "rewrite")
			return RewriteCommand(args);
		if (args is ["check-migrations", "--root", var checkRoot])
			return Migrations.Run(Path.GetFullPath(checkRoot));
		if (args.Length == 0 || args[0] != "classify")
			return Usage();
		string? root = null, output = null;
		for (var i = 1; i < args.Length; i++)
		{
			if (i + 1 >= args.Length)
				return Usage();
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(args[++i]); break;
				case "--out": output = args[++i]; break;
				default: return Usage();
			}
		}
		if (root == null)
			return Usage();
		var (results, code, assets) = Run(root);
		var auto = results.Count(r => r.Auto);
		Console.WriteLine($"{results.Count} sites: {auto} Auto, {results.Count - auto} Manual.");
		foreach (var problem in assets.Problems.Distinct())
			Console.Error.WriteLine($"findclassifier: {problem}");
		if (output != null)
		{
			File.WriteAllText(output, Classifier.Report(results, code, assets,
				"dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- classify --root . --out docs/reports/find-classification.md"));
			Console.WriteLine($"Wrote {output}.");
		}
		// An asset the classifier could not read may hide a user or a target.
		return assets.Problems.Count == 0 ? 0 : 1;
	}

	private static int RewriteCommand(string[] args)
	{
		string? root = null;
		var dryRun = false;
		var selectors = new List<string>();
		for (var i = 1; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--root" when i + 1 < args.Length: root = Path.GetFullPath(args[++i]); break;
				case "--dry-run": dryRun = true; break;
				default:
					if (args[i].StartsWith("--", StringComparison.Ordinal))
						return Usage();
					selectors.Add(args[i]);
					break;
			}
		}
		if (root == null || selectors.Count == 0)
			return Usage();
		return Rewrite.Run(root, selectors, dryRun);
	}

	public static (List<Result> Results, Code Code, Assets Assets) Run(string root)
	{
		var code = Code.Load(root);
		var assets = Assets.Load(root);
		return (Classifier.Classify(code, assets), code, assets);
	}

	private static int Usage()
	{
		Console.Error.WriteLine("usage: FindClassifier classify --root REPO [--out REPORT.md]\n       FindClassifier rewrite --root REPO [--dry-run] SELECTOR...\n       FindClassifier check-migrations --root REPO\n       FindClassifier self-test");
		return 2;
	}
}
