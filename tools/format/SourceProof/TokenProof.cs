using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace SourceProof;

// Checks, for every file that differs between two checkouts:
//
// - bytes: the UTF-8 BOM and the sequence of line terminators are unchanged,
//   so no line was added, removed, joined or split;
// - lines: each line has the same non-whitespace characters, so nothing moved
//   between lines;
// - tokens: the Roslyn token stream is unchanged, kind and text. That covers
//   string literals, preprocessor directives (their tokens and messages),
//   comments and documentation comments (text other than the indentation in
//   front of `///`), and the code inside `#if` branches that are inactive
//   under the parse symbols, tokenized the same way. The number of inactive
//   regions whose whitespace changed is reported: parsed with the symbols the
//   formatter used, it shows whether the formatter touched inactive code.
//
// Only whitespace and end-of-line trivia between them may differ, and the line
// terminators are held fixed by the byte check.
internal static class TokenProof
{
	private readonly record struct Item(string Kind, string Text, int Line);

	private sealed class Stats
	{
		public int Files, Changed, Tokens, Directives, DisabledRegions, Comments, DisabledRegionsChanged;
	}

	public static int Run(string baseRoot, string headRoot, List<string> files, string[] symbols)
	{
		var options = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse, SourceCodeKind.Regular, symbols);
		var stats = new Stats();
		var failures = 0;
		foreach (var file in files)
		{
			stats.Files++;
			var before = File.ReadAllBytes(Path.Combine(baseRoot, file));
			var after = File.ReadAllBytes(Path.Combine(headRoot, file));
			if (before.AsSpan().SequenceEqual(after))
				continue;
			stats.Changed++;
			var problem = CompareBytes(before, after)
				?? CompareLines(Decode(before), Decode(after))
				?? CompareTokens(Decode(before), Decode(after), options, stats);
			if (problem != null)
			{
				failures++;
				Console.WriteLine($"{file}: {problem}");
			}
		}
		Console.WriteLine($"{stats.Files} files, {stats.Changed} changed, {failures} with a difference other than whitespace.");
		Console.WriteLine($"Changed files: {stats.Tokens} tokens, {stats.Directives} directives, "
			+ $"{stats.DisabledRegions} inactive regions, {stats.Comments} comments compared.");
		Console.WriteLine($"Inactive regions with whitespace changes: {stats.DisabledRegionsChanged}.");
		return failures == 0 ? 0 : 1;
	}

	private static string Decode(byte[] bytes)
	{
		var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
		return new UTF8Encoding(false, true).GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
	}

	private static string? CompareBytes(byte[] before, byte[] after)
	{
		static bool Bom(byte[] b) => b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF;
		if (Bom(before) != Bom(after))
			return Bom(before) ? "the UTF-8 BOM was removed" : "a UTF-8 BOM was added";
		var a = Terminators(before);
		var b = Terminators(after);
		if (a.Count != b.Count)
			return $"line count changed from {a.Count} to {b.Count}";
		for (var i = 0; i < a.Count; i++)
		{
			if (a[i] != b[i])
				return $"line {i + 1}: line terminator changed from {a[i]} to {b[i]}";
		}
		return null;
	}

	private static List<string> Terminators(byte[] bytes)
	{
		var result = new List<string>();
		for (var i = 0; i < bytes.Length; i++)
		{
			if (bytes[i] == '\r')
			{
				var crlf = i + 1 < bytes.Length && bytes[i + 1] == '\n';
				result.Add(crlf ? "CRLF" : "CR");
				if (crlf)
					i++;
			}
			else if (bytes[i] == '\n')
			{
				result.Add("LF");
			}
		}
		return result;
	}

	private static string? CompareLines(string before, string after)
	{
		var a = SourceText.From(before).Lines;
		var b = SourceText.From(after).Lines;
		if (a.Count != b.Count)
			return $"line count changed from {a.Count} to {b.Count}";
		for (var i = 0; i < a.Count; i++)
		{
			if (StripWhitespace(a[i].ToString()) != StripWhitespace(b[i].ToString()))
				return $"line {i + 1}: non-whitespace text changed";
		}
		return null;
	}

	private static string StripWhitespace(string line)
	{
		var builder = new StringBuilder(line.Length);
		foreach (var c in line)
		{
			if (c != ' ' && c != '\t' && c != '\f' && c != '\v')
				builder.Append(c);
		}
		return builder.ToString();
	}

	private static string? CompareTokens(string before, string after, CSharpParseOptions options, Stats stats)
	{
		var a = Items(before, options, stats);
		var b = Items(after, options, null);
		var disabledBefore = DisabledTexts(before, options);
		var disabledAfter = DisabledTexts(after, options);
		stats.DisabledRegionsChanged += disabledBefore.Zip(disabledAfter).Count(p => p.First != p.Second);
		var count = Math.Min(a.Count, b.Count);
		for (var i = 0; i < count; i++)
		{
			if (a[i].Kind != b[i].Kind || a[i].Text != b[i].Text)
				return $"line {a[i].Line}: {a[i].Kind} {Show(a[i].Text)} became {b[i].Kind} {Show(b[i].Text)} (line {b[i].Line})";
		}
		if (a.Count != b.Count)
			return $"token count changed from {a.Count} to {b.Count}";
		return null;
	}

	private static List<string> DisabledTexts(string text, CSharpParseOptions options) =>
		CSharpSyntaxTree.ParseText(text, options).GetRoot().DescendantTrivia(descendIntoTrivia: true)
			.Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)).Select(t => t.ToString()).ToList();

	private static string Show(string text) =>
		"\"" + (text.Length > 60 ? text[..60] + "…" : text).Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";

	private static List<Item> Items(string text, CSharpParseOptions options, Stats? stats)
	{
		var root = CSharpSyntaxTree.ParseText(text, options).GetRoot();
		var items = new List<Item>();
		foreach (var token in root.DescendantTokens(descendIntoTrivia: false))
			AddToken(token, items, stats);
		return items;
	}

	private static void AddToken(SyntaxToken token, List<Item> items, Stats? stats)
	{
		foreach (var trivia in token.LeadingTrivia)
			AddTrivia(trivia, items, stats);
		if (stats != null)
			stats.Tokens++;
		items.Add(new Item(token.Kind().ToString(), token.Text, Line(token.GetLocation())));
		foreach (var trivia in token.TrailingTrivia)
			AddTrivia(trivia, items, stats);
	}

	private static void AddTrivia(SyntaxTrivia trivia, List<Item> items, Stats? stats)
	{
		var kind = trivia.Kind();
		if (kind is SyntaxKind.WhitespaceTrivia or SyntaxKind.EndOfLineTrivia)
			return;
		if (trivia.HasStructure)
		{
			if (stats != null && SyntaxFacts.IsPreprocessorDirective(kind))
				stats.Directives++;
			foreach (var token in trivia.GetStructure()!.DescendantTokens(descendIntoTrivia: false))
				AddToken(token, items, stats);
			return;
		}
		var text = trivia.ToString();
		switch (kind)
		{
			case SyntaxKind.DocumentationCommentExteriorTrivia:
				// The `///` at the start of a documentation comment line carries
				// the line's indentation in front of it.
				text = text.TrimStart(' ', '\t');
				break;
			case SyntaxKind.DisabledTextTrivia:
				// Code in a branch that is inactive under the parse symbols is
				// compared as tokens too, so the proof does not depend on the
				// symbols the formatter ran with.
				if (stats != null)
					stats.DisabledRegions++;
				var start = Line(trivia.GetLocation());
				items.Add(new Item("DisabledTextStart", "", start));
				foreach (var token in SyntaxFactory.ParseTokens(text, options: (CSharpParseOptions)trivia.SyntaxTree!.Options))
				{
					AddDisabledTrivia(token.LeadingTrivia, items, start);
					items.Add(new Item(token.Kind().ToString(), token.Text, start));
					AddDisabledTrivia(token.TrailingTrivia, items, start);
				}
				return;
			case SyntaxKind.SingleLineCommentTrivia:
			case SyntaxKind.MultiLineCommentTrivia:
				if (stats != null)
					stats.Comments++;
				break;
		}
		items.Add(new Item(kind.ToString(), text, Line(trivia.GetLocation())));
	}

	// Trivia of tokens parsed out of disabled text: comments only, as disabled
	// text never holds directives.
	private static void AddDisabledTrivia(SyntaxTriviaList list, List<Item> items, int line)
	{
		foreach (var trivia in list)
		{
			if (!trivia.IsKind(SyntaxKind.WhitespaceTrivia) && !trivia.IsKind(SyntaxKind.EndOfLineTrivia))
				items.Add(new Item(trivia.Kind().ToString(), trivia.ToString(), line));
		}
	}

	private static int Line(Location location) => location.GetLineSpan().StartLinePosition.Line + 1;
}
