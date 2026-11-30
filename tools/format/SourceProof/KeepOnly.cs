using System.Text;

namespace SourceProof;

// Narrows a qualifier pass to the qualifiers it is meant to drop. The head is
// what the analyzer's code fix wrote; the base is the file before it. Every
// difference must be a dropped qualifier (anything else stops the command), and
// each file is rewritten as the base with only the allowed qualifiers removed.
// --keep FILE:LINE keeps every qualifier on that base line.
internal static class KeepOnly
{
	public static int Run(string baseRoot, string headRoot, List<string> files, string[] symbols, List<string> rsps,
		ISet<string> prefixes, ISet<string> keep)
	{
		var fallback = TokenProof.Options(symbols);
		var byFile = TokenProof.OptionsByFile(rsps);
		var applied = new SortedDictionary<string, int>(StringComparer.Ordinal);
		var reverted = new SortedDictionary<string, int>(StringComparer.Ordinal);
		var failures = 0;
		var kept = new HashSet<string>(StringComparer.Ordinal);
		foreach (var file in files)
		{
			var beforeBytes = File.ReadAllBytes(Path.Combine(baseRoot, file));
			var afterBytes = File.ReadAllBytes(Path.Combine(headRoot, file));
			if (beforeBytes.AsSpan().SequenceEqual(afterBytes))
				continue;
			var before = TokenProof.Decode(beforeBytes, out var hasBom);
			var after = TokenProof.Decode(afterBytes, out _);
			var removals = TokenProof.FindRemovals(before, after, byFile.GetValueOrDefault(file, fallback), out var problem);
			if (removals == null)
			{
				failures++;
				Console.WriteLine($"{file}: {problem}");
				continue;
			}
			var accepted = new List<TokenProof.Removal>();
			foreach (var removal in removals)
			{
				var key = $"{file}:{removal.Line}";
				var take = prefixes.Contains(removal.Prefix) && !keep.Contains(key);
				if (keep.Contains(key))
					kept.Add(key);
				var counts = take ? applied : reverted;
				counts[removal.Prefix] = counts.GetValueOrDefault(removal.Prefix) + 1;
				if (take)
					accepted.Add(removal);
			}
			var text = TokenProof.RemoveTokens(before, accepted);
			var bytes = Encoding.UTF8.GetBytes(text);
			File.WriteAllBytes(Path.Combine(headRoot, file), hasBom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
		}
		foreach (var (prefix, count) in applied)
			Console.WriteLine($"applied  `{prefix}`: {count}");
		foreach (var (prefix, count) in reverted.OrderByDescending(p => p.Value))
			Console.WriteLine($"reverted `{prefix}`: {count}");
		foreach (var key in keep.Except(kept))
		{
			failures++;
			Console.WriteLine($"--keep {key}: the pass dropped no qualifier on that line");
		}
		return failures == 0 ? 0 : 1;
	}
}
