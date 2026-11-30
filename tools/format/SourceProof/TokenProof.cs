using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SourceProof;

// Checks, for every file that differs between two checkouts:
//
// - bytes: the UTF-8 BOM and the sequence of line terminators are unchanged,
//   so no line was added, removed, joined or split;
// - lines: each line has the same non-whitespace characters, so nothing moved
//   between lines;
// - tokens: the Roslyn token stream of the active code is unchanged, kind and
//   text, which covers every literal;
// - trivia: the code in inactive `#if` branches is unchanged byte for byte;
//   preprocessor directives, comments and documentation comments are unchanged
//   except for horizontal whitespace at the start and end of each line, so
//   whitespace inside them (`# region` or `name = "x"`) counts.
//
// --allow-this-qualifier also lets the head drop `this.` in front of a member
// access (the IDE0003 pass); nothing else may change.
//
// Files are parsed with the defines the formatter used: those of the response
// file (--rsp) that compiles them, or --define. Code that is active for the
// formatter but parsed as inactive here would be reported as changed.
internal static class TokenProof
{
	private readonly record struct Item(string Kind, string Text, int Line, TextSpan Span);

	public sealed class Stats
	{
		public int Files, Changed, Tokens, Directives, DisabledRegions, Comments, RemovedQualifiers;
	}

	public static int Run(string baseRoot, string headRoot, List<string> files, string[] symbols, List<string> rsps, bool allowThisQualifier)
	{
		var fallback = Options(symbols);
		var byFile = new Dictionary<string, CSharpParseOptions>();
		foreach (var rsp in rsps)
		{
			var (sources, defines) = ReadRsp(rsp);
			var options = Options(defines);
			foreach (var source in sources)
				byFile.TryAdd(source, options);
		}
		var stats = new Stats();
		var failures = 0;
		var fallbacks = 0;
		foreach (var file in files)
		{
			stats.Files++;
			var before = File.ReadAllBytes(Path.Combine(baseRoot, file));
			var after = File.ReadAllBytes(Path.Combine(headRoot, file));
			if (before.AsSpan().SequenceEqual(after))
				continue;
			stats.Changed++;
			if (!byFile.TryGetValue(file, out var options))
			{
				options = fallback;
				fallbacks++;
			}
			var problem = Compare(before, after, options, stats, allowThisQualifier);
			if (problem != null)
			{
				failures++;
				Console.WriteLine($"{file}: {problem}");
			}
		}
		var allowed = allowThisQualifier ? "whitespace and dropped `this.`" : "whitespace";
		Console.WriteLine($"{stats.Files} files, {stats.Changed} changed, {failures} with a difference other than {allowed}.");
		Console.WriteLine($"Changed files: {stats.Tokens} tokens, {stats.Directives} directives, "
			+ $"{stats.DisabledRegions} inactive regions, {stats.Comments} comments compared"
			+ (rsps.Count > 0 ? $"; {fallbacks} changed files in no response file used --define." : "."));
		if (allowThisQualifier)
			Console.WriteLine($"Removed `this.` qualifiers: {stats.RemovedQualifiers}.");
		return failures == 0 ? 0 : 1;
	}

	public static CSharpParseOptions Options(IEnumerable<string> symbols) =>
		new(LanguageVersion.Preview, DocumentationMode.Parse, SourceCodeKind.Regular, symbols);

	// The sources and defines of a Bee compiler response file. Arguments are one
	// per line; values may be quoted.
	private static (List<string> Sources, List<string> Defines) ReadRsp(string path)
	{
		var sources = new List<string>();
		var defines = new List<string>();
		foreach (var raw in File.ReadAllLines(path))
		{
			var line = raw.Trim();
			if (line.StartsWith("-define:", StringComparison.Ordinal) || line.StartsWith("/define:", StringComparison.Ordinal))
				defines.AddRange(line["-define:".Length..].Trim('"').Split(';', StringSplitOptions.RemoveEmptyEntries));
			else if (!line.StartsWith('-') && !line.StartsWith('/') && line.Trim('"').EndsWith(".cs", StringComparison.Ordinal))
				sources.Add(line.Trim('"'));
		}
		return (sources, defines);
	}

	// Null when the two versions differ only as allowed, else the first difference.
	// With allowThisQualifier, the head may also drop `this.` in front of a
	// member access; the line check then runs on the base without those tokens.
	public static string? Compare(byte[] before, byte[] after, CSharpParseOptions options, Stats stats, bool allowThisQualifier = false)
	{
		var problem = CompareBytes(before, after);
		if (problem != null)
			return problem;
		var (a, b) = (Decode(before), Decode(after));
		if (!allowThisQualifier)
			return CompareLines(a, b) ?? CompareTokens(a, b, options, stats, null);
		var removed = new List<TextSpan>();
		problem = CompareTokens(a, b, options, stats, removed);
		if (problem != null)
			return problem;
		stats.RemovedQualifiers += removed.Count / 2;
		var builder = new StringBuilder(a);
		foreach (var span in removed.OrderByDescending(s => s.Start))
			builder.Remove(span.Start, span.Length);
		return CompareLines(builder.ToString(), b);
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

	// `removed` is null when nothing may be removed; otherwise it collects the
	// spans of the `this` and `.` tokens the head dropped.
	private static string? CompareTokens(string before, string after, CSharpParseOptions options, Stats stats, List<TextSpan>? removed)
	{
		var a = Items(before, options, stats);
		var b = Items(after, options, null);
		var i = 0;
		var j = 0;
		while (i < a.Count && j < b.Count)
		{
			if (a[i].Kind == b[j].Kind && a[i].Text == b[j].Text)
			{
				i++;
				j++;
			}
			else if (removed != null && a[i].Kind == ThisQualifier && i + 1 < a.Count && a[i + 1].Kind == ThisQualifierDot)
			{
				removed.Add(a[i].Span);
				removed.Add(a[i + 1].Span);
				i += 2;
			}
			else
			{
				return $"line {a[i].Line}: {a[i].Kind} {Show(a[i].Text)} became {b[j].Kind} {Show(b[j].Text)} (line {b[j].Line})";
			}
		}
		if (i != a.Count || j != b.Count)
			return $"token count changed from {a.Count} to {b.Count}";
		return null;
	}

	// `this` and the `.` after it, where `this.` qualifies a member access.
	private const string ThisQualifier = "ThisQualifier";
	private const string ThisQualifierDot = "ThisQualifierDot";

	private static string TokenKind(SyntaxToken token)
	{
		if (token.IsKind(SyntaxKind.ThisKeyword) && token.Parent is ThisExpressionSyntax { Parent: MemberAccessExpressionSyntax access } expression
			&& access.Expression == expression && access.IsKind(SyntaxKind.SimpleMemberAccessExpression))
			return ThisQualifier;
		if (token.IsKind(SyntaxKind.DotToken) && token.Parent is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } dotted
			&& dotted.OperatorToken == token)
			return ThisQualifierDot;
		return token.Kind().ToString();
	}

	private static string Show(string text) =>
		"\"" + (text.Length > 60 ? text[..60] + "…" : text).Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";

	private static List<Item> Items(string text, CSharpParseOptions options, Stats? stats)
	{
		var root = CSharpSyntaxTree.ParseText(text, options).GetRoot();
		var items = new List<Item>();
		foreach (var token in root.DescendantTokens(descendIntoTrivia: false))
		{
			foreach (var trivia in token.LeadingTrivia)
				AddTrivia(trivia, items, stats);
			if (stats != null)
				stats.Tokens++;
			items.Add(new Item(TokenKind(token), token.Text, Line(token.GetLocation()), token.Span));
			foreach (var trivia in token.TrailingTrivia)
				AddTrivia(trivia, items, stats);
		}
		return items;
	}

	private static void AddTrivia(SyntaxTrivia trivia, List<Item> items, Stats? stats)
	{
		var kind = trivia.Kind();
		if (kind is SyntaxKind.WhitespaceTrivia or SyntaxKind.EndOfLineTrivia)
			return;
		var text = trivia.ToFullString();
		if (stats != null)
		{
			if (SyntaxFacts.IsPreprocessorDirective(kind))
				stats.Directives++;
			else if (kind == SyntaxKind.DisabledTextTrivia)
				stats.DisabledRegions++;
			else
				stats.Comments++;
		}
		// Inactive code is compared exactly: it is never formatted, and a line
		// break inside a verbatim string there is string content once the branch
		// is active. Directives and comments, including structured documentation
		// comments, may only be re-indented or lose trailing whitespace.
		if (kind != SyntaxKind.DisabledTextTrivia)
			text = TrimLines(text);
		items.Add(new Item(kind.ToString(), text, Line(trivia.GetLocation()), trivia.Span));
	}

	private static string TrimLines(string text)
	{
		var lines = SourceText.From(text).Lines;
		return string.Join("\n", lines.Select(l => l.ToString().Trim(' ', '\t')));
	}

	private static int Line(Location location) => location.GetLineSpan().StartLinePosition.Line + 1;
}
