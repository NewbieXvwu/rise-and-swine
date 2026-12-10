namespace FindClassifier;

// H5 step 3a: lists every Transform.Find and GameObject.Find call in game
// code (Assets/Scripts/Game) with the hazards it found for turning the call
// into a serialized reference, for whoever migrates a subsystem's lookups
// by hand (docs/plans/phase-h5.md, 3a). A site without a hazard is not
// proven safe. It reads C# with Roslyn and prefabs and scenes with the name
// checker's Unity YAML reader; it needs no Unity.
//
//   FindClassifier inventory --root REPO [--out REPORT.md]
//   FindClassifier self-test
//
// `inventory` prints the totals and, with --out, writes the inventory
// (docs/reports/find-inventory.md).
internal static class Program
{
	private static int Main(string[] args)
	{
		if (args is ["self-test"])
			return SelfTest.Run();
		if (args.Length == 0 || args[0] != "inventory")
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
		var flagged = results.Count(r => r.Hazards.Count > 0);
		Console.WriteLine($"{results.Count} sites: {flagged} with a hazard, {results.Count - flagged} with none found (not a proof).");
		foreach (var problem in assets.Problems.Distinct())
			Console.Error.WriteLine($"findclassifier: {problem}");
		if (output != null)
		{
			File.WriteAllText(output, Classifier.Report(results, code, assets,
				"dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- inventory --root . --out docs/reports/find-inventory.md"));
			Console.WriteLine($"Wrote {output}.");
		}
		// An asset the tool could not read may hide a user or a target.
		return assets.Problems.Count == 0 ? 0 : 1;
	}

	public static (List<Result> Results, Code Code, Assets Assets) Run(string root)
	{
		var code = Code.Load(root);
		var assets = Assets.Load(root);
		return (Classifier.Classify(code, assets), code, assets);
	}

	private static int Usage()
	{
		Console.Error.WriteLine("usage: FindClassifier inventory --root REPO [--out REPORT.md]\n       FindClassifier self-test");
		return 2;
	}
}
