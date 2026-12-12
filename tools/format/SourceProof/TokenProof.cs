using System.Text;
using FormatShared;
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
// --allow-prefix P (repeatable) also lets the head drop the qualifier P in
// front of a member access or qualified name, such as `this.` (the IDE0003
// pass) or `base.` and `UnityEngine.Object.` (IDE0002). Only the tokens of the
// qualifier go; comments between them stay. --allow-delegate-assignment lets
// `x = (T)Delegate.Combine(x, h);` become `x += h;` (Remove: `-=`) where both x
// are the same text and only whitespace lies between the replaced tokens.
// --allow-local-renames MAPPING lets an identifier change from a mapped local's
// old name to its new name inside the mapped member. --allow-member-renames
// MAPPING lets an identifier change from a mapped member's old name to its new
// name anywhere, and the head add the attribute lines the mapping asks for (see
// StripInsertions). Nothing else may change.
//
// Files are parsed with the defines the formatter used: those of the response
// file (--rsp) that compiles them, or --define. Code that is active for the
// formatter but parsed as inactive here would be reported as changed.
internal static class TokenProof
{
	// Value is a token's ValueText: `int` for the verbatim identifier `@int`.
	private readonly record struct Item(string Kind, string Text, int Line, TextSpan Span, bool IsToken, string? Value = null);

	// A qualifier the head dropped: its text and the spans of its tokens in the base.
	// A delegate assignment rewrite is a removal too: its first span (from `=` to
	// the `,`) becomes the Replacement operator, the rest (the call's `)`) goes.
	public sealed record Removal(string Prefix, TextSpan[] Tokens, int Line, string Replacement = "");

	// `x = (T)Delegate.Combine(x, h)` in the base: the operator that replaces
	// the tokens from `=` to `,`, and the call's closing parenthesis.
	private sealed record DelegateAssignment(string Operator, SyntaxKind OperatorKind, int[] TokenStarts, int CloseStart);

	public const string CombineRewrite = "Delegate.Combine → +=";
	public const string LocalRename = "renamed local identifiers";
	public const string RemoveRewrite = "Delegate.Remove → -=";
	public const string MemberRenameKind = "renamed member identifiers";
	public const string InsertedAttributes = "inserted attribute lines";
	public const string InsertedUsings = "inserted using lines";

	// The qualifiers that could be dropped, by the start of their first token.
	private sealed record Qualifier(string Prefix, int[] TokenStarts);

	public sealed class Stats
	{
		public int Files, Changed, Tokens, Directives, DisabledRegions, Comments;
		public readonly SortedDictionary<string, int> Removed = new(StringComparer.Ordinal);
		// The renamed members whose declaration StripInsertions found.
		public readonly HashSet<string> Declared = new(StringComparer.Ordinal);
	}

	// The parse options for each file listed in the response files.
	public static Dictionary<string, CSharpParseOptions> OptionsByFile(List<string> rsps)
	{
		var byFile = new Dictionary<string, CSharpParseOptions>();
		foreach (var rsp in rsps)
		{
			var (sources, defines) = ReadRsp(rsp);
			var options = Options(defines);
			foreach (var source in sources)
				byFile.TryAdd(source, options);
		}
		return byFile;
	}

	public static int Run(string baseRoot, string headRoot, List<string> files, string[] symbols, List<string> rsps, ISet<string> prefixes, bool allowDelegates,
		List<Rename>? renames, List<MemberRename>? memberRenames = null)
	{
		// A member that becomes a property changes its declaration and its
		// uses beyond a name; the IL proof covers those entries.
		if (memberRenames?.FirstOrDefault(r => r.Becomes != null) is { } accessor)
		{
			Console.Error.WriteLine($"sourceproof: {accessor.Member} becomes a {accessor.Becomes}; the token proof does not cover such entries, compare_il.py does");
			return 2;
		}
		var fallback = Options(symbols);
		var byFile = OptionsByFile(rsps);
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
			var problem = Compare(before, after, options, stats, prefixes, allowDelegates, renames?.Where(r => r.File == file).ToList(), memberRenames, memberRenames);
			if (problem != null)
			{
				failures++;
				Console.WriteLine($"{file}: {problem}");
			}
		}
		foreach (var rename in memberRenames?.Where(r => (r.FormerlySerializedAs || r.LevelDataName) && !stats.Declared.Contains(r.NewMember)) ?? Enumerable.Empty<MemberRename>())
		{
			failures++;
			Console.WriteLine($"{rename.NewMember}: no changed file declares it, so its requested attributes were not seen");
		}
		var allowed = "whitespace"
			+ (prefixes.Count == 0 ? "" : ", dropped " + string.Join(", ", prefixes.Order().Select(p => $"`{p}`")))
			+ (allowDelegates ? ", delegate operators" : "")
			+ (renames != null ? ", mapped local renames" : "")
			+ (memberRenames != null ? ", mapped member renames and their attributes" : "");
		Console.WriteLine($"{stats.Files} files, {stats.Changed} changed, {failures} with a difference other than {allowed}.");
		Console.WriteLine($"Changed files: {stats.Tokens} tokens, {stats.Directives} directives, "
			+ $"{stats.DisabledRegions} inactive regions, {stats.Comments} comments compared"
			+ (rsps.Count > 0 ? $"; {fallbacks} changed files in no response file used --define." : "."));
		foreach (var (prefix, count) in stats.Removed)
			Console.WriteLine(prefix is CombineRewrite or RemoveRewrite or LocalRename or MemberRenameKind or InsertedAttributes or InsertedUsings
				? $"{prefix}: {count}." : $"Removed `{prefix}` qualifiers: {count}.");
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
	// With prefixes, the head may also drop those qualifiers; the line check then
	// runs on the base without their tokens.
	// With allowDelegates, `x = (T)Delegate.Combine(x, h);` may become `x += h;`
	// (Remove: `-=`) where x is the same text on both sides.
	// With renames, an identifier may change from a mapped local's old name to
	// its new one inside the mapped member (MemberKey); that the identifier is
	// that local is for the IL comparison to show.
	// With memberRenames, an identifier may change from a mapped member's old
	// name to its new one anywhere, and the head may add the attribute lines
	// that the renames in inserted declared in this file ask for.
	public static string? Compare(byte[] before, byte[] after, CSharpParseOptions options, Stats stats, ISet<string>? prefixes = null, bool allowDelegates = false,
		IReadOnlyList<Rename>? renames = null, IReadOnlyList<MemberRename>? memberRenames = null, IReadOnlyList<MemberRename>? inserted = null)
	{
		string? problem;
		if (inserted != null && inserted.Any(r => r.FormerlySerializedAs || r.LevelDataName))
		{
			var head = Decode(after, out var hasBom);
			problem = StripInsertions(Decode(before), ref head, options, inserted, stats);
			if (problem != null)
				return problem;
			after = Encoding.UTF8.GetBytes((hasBom ? "\uFEFF" : "") + head);
		}
		problem = CompareBytes(before, after);
		if (problem != null)
			return problem;
		var (a, b) = (Decode(before), Decode(after));
		if ((prefixes == null || prefixes.Count == 0) && !allowDelegates && renames == null && memberRenames == null)
			return CompareLines(a, b) ?? CompareTokens(a, b, options, stats, null, false, null, null, out _);
		problem = CompareTokens(a, b, options, stats, prefixes == null ? null : prefixes.Contains, allowDelegates, renames, memberRenames, out var removals);
		if (problem != null)
			return problem;
		foreach (var removal in removals.Where(r => r.Prefix.Length > 0))
			stats.Removed[removal.Prefix] = stats.Removed.GetValueOrDefault(removal.Prefix) + 1;
		return CompareLines(RemoveTokens(a, removals), b);
	}

	// Every qualifier the head dropped, whatever it is, or null and the first
	// other difference.
	public static List<Removal>? FindRemovals(string before, string after, CSharpParseOptions options, out string? problem)
	{
		problem = CompareTokens(before, after, options, new Stats(), _ => true, false, null, null, out var removals);
		return problem == null ? removals : null;
	}

	public static string RemoveTokens(string text, IEnumerable<Removal> removals)
	{
		var builder = new StringBuilder(text);
		var edits = removals.SelectMany(r => r.Tokens.Select((span, k) => (span, text: k == 0 ? r.Replacement : "")));
		foreach (var (span, replacement) in edits.OrderByDescending(e => e.span.Start))
		{
			builder.Remove(span.Start, span.Length);
			builder.Insert(span.Start, replacement);
		}
		return builder.ToString();
	}

	public static string Decode(byte[] bytes, out bool hasBom)
	{
		hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
		return Decode(bytes);
	}

	private static string Decode(byte[] bytes)
	{
		var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
		return new UTF8Encoding(false, true).GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
	}

	// Removes from the head the lines a member rename inserted for the
	// attributes its mapping asks for: for each renamed member declared in the
	// file and per requested attribute, one line that
	// holds nothing but `[FormerlySerializedAs("Old")]` or
	// `[LevelDataName("Old")]` (the name may be qualified or end in Attribute)
	// among the attribute lists of the renamed member's declaration, and a line
	// that holds nothing but `using UnityEngine.Serialization;` (for
	// FormerlySerializedAs) or `using RiseAndSwine.Core;` (for LevelDataName)
	// when the base has no such directive. The rest must then compare like any
	// renamed file.
	public static string? StripInsertions(string before, ref string after, CSharpParseOptions options, IReadOnlyList<MemberRename> inserted, Stats stats)
	{
		var root = CSharpSyntaxTree.ParseText(after, options).GetRoot();
		var text = SourceText.From(after);
		var lines = new SortedSet<int>();
		var serialized = false;
		var level = false;
		foreach (var rename in inserted.Where(r => r.FormerlySerializedAs || r.LevelDataName))
		{
			var declarations = root.DescendantNodes().Where(n => n switch
			{
				VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax } field => rename.Kind == 'F' && field.Identifier.ValueText == rename.New,
				PropertyDeclarationSyntax property => rename.Kind == 'P' && property.Identifier.ValueText == rename.New,
				_ => false,
			}).Where(n => MemberRenameMapping.TypeId(n) == rename.Type).ToList();
			if (declarations.Count == 0)
				continue;
			if (declarations.Count > 1)
				return $"{rename.NewMember}: {declarations.Count} declarations of it in the head";
			stats.Declared.Add(rename.NewMember);
			serialized |= rename.FormerlySerializedAs;
			level |= rename.LevelDataName;
			var member = (MemberDeclarationSyntax)(declarations[0] is VariableDeclaratorSyntax ? declarations[0].Parent!.Parent! : declarations[0]);
			foreach (var (wanted, name) in new[] { (rename.FormerlySerializedAs, "FormerlySerializedAs"), (rename.LevelDataName, "LevelDataName") })
			{
				if (!wanted)
					continue;
				var line = member.AttributeLists.Where(l => MemberRenameMapping.IsInsertedAttribute(l, name, rename.Old))
					.Select(l => WholeLine(text, l)).FirstOrDefault(l => l >= 0 && !lines.Contains(l), -1);
				if (line < 0)
					return $"{rename.NewMember}: no line of its own holds the [{name}(\"{rename.Old}\")] the mapping asks for";
				lines.Add(line);
				stats.Removed[InsertedAttributes] = stats.Removed.GetValueOrDefault(InsertedAttributes) + 1;
			}
		}
		var baseUsings = CSharpSyntaxTree.ParseText(before, options).GetRoot().DescendantNodes().OfType<UsingDirectiveSyntax>().ToList();
		foreach (var (wanted, ns) in new[] { (serialized, MemberRenameMapping.SerializationNamespace), (level, MemberRenameMapping.LevelDataNameNamespace) })
		{
			if (!wanted || baseUsings.Any(u => MemberRenameMapping.IsUsing(u, ns)))
				continue;
			var line = root.DescendantNodes().OfType<UsingDirectiveSyntax>().Where(u => MemberRenameMapping.IsUsing(u, ns))
				.Select(u => WholeLine(text, u)).FirstOrDefault(l => l >= 0, -1);
			if (line >= 0)
			{
				lines.Add(line);
				stats.Removed[InsertedUsings] = stats.Removed.GetValueOrDefault(InsertedUsings) + 1;
			}
		}
		foreach (var line in lines.Reverse())
		{
			var removed = text.Lines[line];
			text = text.Replace(TextSpan.FromBounds(removed.Start, removed.EndIncludingLineBreak), "");
		}
		after = text.ToString();
		return null;
	}

	// The line a node fills alone, apart from indentation, or -1.
	private static int WholeLine(SourceText text, SyntaxNode node)
	{
		var line = text.Lines.GetLineFromPosition(node.SpanStart);
		return node.Span.End <= line.End && line.ToString().Trim(' ', '\t') == node.ToString() ? line.LineNumber : -1;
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

	// `allow` is null when nothing may be dropped; otherwise it says which
	// qualifiers may be, and `removals` collects them.
	private static string? CompareTokens(string before, string after, CSharpParseOptions options, Stats stats, Func<string, bool>? allow, bool allowDelegates,
		IReadOnlyList<Rename>? renames, IReadOnlyList<MemberRename>? memberRenames, out List<Removal> removals)
	{
		removals = new List<Removal>();
		var (a, qualifiers, delegates, root) = Items(before, options, stats);
		var (b, _, _, afterRoot) = Items(after, options, null);
		var closes = new HashSet<int>();
		var i = 0;
		var j = 0;
		while (i < a.Count && j < b.Count)
		{
			if (Same(a[i], b[j]))
			{
				i++;
				j++;
				continue;
			}
			if (allowDelegates && a[i].IsToken && closes.Remove(a[i].Span.Start))
			{
				removals.Add(new Removal("", new[] { a[i].Span }, a[i].Line));
				a.RemoveAt(i);
				continue;
			}
			if (allowDelegates && a[i].IsToken && delegates.TryGetValue(a[i].Span.Start, out var site) && b[j].Kind == site.OperatorKind.ToString())
			{
				// Only the tokens from `=` to `,` go, with nothing but whitespace between them.
				if (i + site.TokenStarts.Length > a.Count
					|| site.TokenStarts.Where((start, k) => !a[i + k].IsToken || a[i + k].Span.Start != start).Any())
					return $"line {a[i].Line}: a delegate assignment changed other than to {site.Operator}";
				var spans = site.TokenStarts.Select((_, k) => a[i + k].Span).ToArray();
				var whole = TextSpan.FromBounds(spans[0].Start, spans[^1].End);
				removals.Add(new Removal(site.Operator == "+=" ? CombineRewrite : RemoveRewrite, new[] { whole }, a[i].Line, site.Operator));
				a.RemoveRange(i + 1, site.TokenStarts.Length - 1);
				a[i] = a[i] with { Kind = site.OperatorKind.ToString(), Text = site.Operator };
				closes.Add(site.CloseStart);
				continue;
			}
			// A mapping names a local by its name, not its spelling: `int` for a
			// local written `@int`. The new name is never verbatim (RenameLocals
			// refuses keywords), so its text is its name.
			if (renames != null && a[i].IsToken && b[j].IsToken && a[i].Kind == nameof(SyntaxKind.IdentifierToken) && b[j].Kind == a[i].Kind
				&& renames.Any(r => r.Old == a[i].Value && r.New == b[j].Text)
				&& MemberKey.Of(root.FindToken(a[i].Span.Start).Parent!) is { } member
				&& renames.Any(r => r.Old == a[i].Value && r.New == b[j].Text && r.Member == member))
			{
				removals.Add(new Removal(LocalRename, new[] { a[i].Span }, a[i].Line, b[j].Text));
				i++;
				j++;
				continue;
			}
			// A documentation comment may only have a renamed member's name
			// changed in a cref.
			if (memberRenames != null && !a[i].IsToken && !b[j].IsToken && a[i].Kind == b[j].Kind
				&& a[i].Kind is nameof(SyntaxKind.SingleLineDocumentationCommentTrivia) or nameof(SyntaxKind.MultiLineDocumentationCommentTrivia)
				&& RenamedCrefs(root.FindTrivia(a[i].Span.Start), afterRoot.FindTrivia(b[j].Span.Start), memberRenames) is { } crefs)
			{
				removals.AddRange(crefs.Select(c => new Removal(MemberRenameKind, new[] { c.Span }, a[i].Line, c.Name)));
				i++;
				j++;
				continue;
			}
			// A member is renamed wherever it is used; that the identifier is
			// that member is for the IL comparison to show.
			if (memberRenames != null && a[i].IsToken && b[j].IsToken && a[i].Kind == nameof(SyntaxKind.IdentifierToken) && b[j].Kind == a[i].Kind
				&& memberRenames.Any(r => r.Old == a[i].Value && r.New == b[j].Text))
			{
				removals.Add(new Removal(MemberRenameKind, new[] { a[i].Span }, a[i].Line, b[j].Text));
				i++;
				j++;
				continue;
			}
			var dropped = allow == null ? null : Dropped(a, i, b[j], qualifiers);
			if (dropped == null)
				return $"line {a[i].Line}: {a[i].Kind} {Show(a[i].Text)} became {b[j].Kind} {Show(b[j].Text)} (line {b[j].Line})";
			var (prefix, indices) = dropped.Value;
			if (!allow!(prefix))
				return $"line {a[i].Line}: the qualifier `{prefix}` was dropped";
			removals.Add(new Removal(prefix, indices.Select(k => a[k].Span).ToArray(), a[i].Line));
			foreach (var k in indices.OrderByDescending(k => k))
				a.RemoveAt(k);
		}
		if (i < a.Count && allowDelegates && a[i].IsToken && closes.Remove(a[i].Span.Start))
		{
			removals.Add(new Removal("", new[] { a[i].Span }, a[i].Line));
			a.RemoveAt(i);
		}
		if (i != a.Count || j != b.Count)
			return $"token count changed from {a.Count} to {b.Count}";
		if (closes.Count > 0)
			return "a delegate assignment kept its call's closing parenthesis";
		return null;
	}

	// The cref identifiers a member rename changed in a documentation comment,
	// or null when anything else in it changed: the comment's tokens must be
	// the same except identifiers in a cref that go from a mapped member's old
	// name to its new one, and the text must be the same with those replaced,
	// apart from whitespace at the ends of lines.
	private static List<(TextSpan Span, string Name)>? RenamedCrefs(SyntaxTrivia before, SyntaxTrivia after, IReadOnlyList<MemberRename> memberRenames)
	{
		if (before.GetStructure() is not { } a || after.GetStructure() is not { } b)
			return null;
		var aTokens = a.DescendantTokens(descendIntoTrivia: true).ToList();
		var bTokens = b.DescendantTokens(descendIntoTrivia: true).ToList();
		if (aTokens.Count != bTokens.Count)
			return null;
		var renamed = new List<(TextSpan Span, string Name)>();
		for (var k = 0; k < aTokens.Count; k++)
		{
			if (aTokens[k].Text == bTokens[k].Text && aTokens[k].Kind() == bTokens[k].Kind())
				continue;
			if (!aTokens[k].IsKind(SyntaxKind.IdentifierToken) || !bTokens[k].IsKind(SyntaxKind.IdentifierToken)
				|| aTokens[k].Parent?.FirstAncestorOrSelf<CrefSyntax>() == null
				|| !memberRenames.Any(r => r.Old == aTokens[k].ValueText && r.New == bTokens[k].Text))
				return null;
			renamed.Add((aTokens[k].Span, bTokens[k].Text));
		}
		if (renamed.Count == 0)
			return null;
		var text = new StringBuilder(before.ToFullString());
		foreach (var (span, name) in renamed.OrderByDescending(r => r.Span.Start))
			text.Remove(span.Start - before.FullSpan.Start, span.Length).Insert(span.Start - before.FullSpan.Start, name);
		return TrimLines(text.ToString()) == TrimLines(after.ToFullString()) ? renamed : null;
	}

	// Every `x = (T)Delegate.Combine(x, h);` or Remove statement whose first
	// argument is the same text as the assigned expression, by the start of `=`.
	private static Dictionary<int, DelegateAssignment> DelegateAssignments(SyntaxNode root)
	{
		var found = new Dictionary<int, DelegateAssignment>();
		foreach (var assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
		{
			if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) || assignment.Parent is not ExpressionStatementSyntax
				|| assignment.Right is not CastExpressionSyntax { Expression: InvocationExpressionSyntax invocation }
				|| invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Combine" or "Remove" } method
				|| method.Expression.ToString() is not ("Delegate" or "System.Delegate" or "global::System.Delegate")
				|| invocation.ArgumentList.Arguments.Count != 2
				|| !SyntaxFactory.AreEquivalent(invocation.ArgumentList.Arguments[0].Expression, assignment.Left, topLevel: false))
				continue;
			var combine = method.Name.Identifier.ValueText == "Combine";
			var comma = invocation.ArgumentList.Arguments.GetSeparator(0);
			var tokens = assignment.DescendantTokens()
				.Where(t => t.SpanStart >= assignment.OperatorToken.SpanStart && t.SpanStart <= comma.SpanStart)
				.Select(t => t.SpanStart).ToArray();
			found[assignment.OperatorToken.SpanStart] = new DelegateAssignment(combine ? "+=" : "-=",
				combine ? SyntaxKind.PlusEqualsToken : SyntaxKind.MinusEqualsToken, tokens, invocation.ArgumentList.CloseParenToken.SpanStart);
		}
		return found;
	}

	private static bool Same(Item a, Item b) => a.Kind == b.Kind && a.Text == b.Text;

	// A qualifier starting at item i whose removal makes the base continue with
	// `next`: its text and the indices of its token items. Trivia between its
	// tokens stays.
	private static (string Prefix, List<int> Indices)? Dropped(List<Item> a, int i, Item next, Dictionary<int, List<Qualifier>> qualifiers)
	{
		if (!a[i].IsToken || !qualifiers.TryGetValue(a[i].Span.Start, out var candidates))
			return null;
		foreach (var candidate in candidates)
		{
			var indices = new List<int>();
			var k = i;
			foreach (var start in candidate.TokenStarts)
			{
				while (k < a.Count && !a[k].IsToken)
					k++;
				if (k == a.Count || a[k].Span.Start != start)
					break;
				indices.Add(k++);
			}
			if (indices.Count != candidate.TokenStarts.Length)
				continue;
			var rest = i;
			while (rest < a.Count && indices.Contains(rest))
				rest++;
			if (rest < a.Count && Same(a[rest], next))
				return (candidate.Prefix, indices);
		}
		return null;
	}

	// The name under which dropped inferable type arguments are counted.
	public const string TypeArguments = "<type arguments>";

	// A name, `this`, `base`, or a dotted chain of names after one of them.
	private static bool IsQualifier(ExpressionSyntax expression) => expression switch
	{
		NameSyntax or ThisExpressionSyntax or BaseExpressionSyntax => true,
		MemberAccessExpressionSyntax access => access.IsKind(SyntaxKind.SimpleMemberAccessExpression) && IsQualifier(access.Expression),
		_ => false,
	};

	// Every qualifier in front of a member access or qualified name: a name,
	// `this` or `base` (or a dotted chain of them) and the `.` (or `::`) after it.
	private static Dictionary<int, List<Qualifier>> Qualifiers(SyntaxNode root)
	{
		var found = new Dictionary<int, List<Qualifier>>();
		foreach (var node in root.DescendantNodes())
		{
			var (left, separator) = node switch
			{
				MemberAccessExpressionSyntax access when access.IsKind(SyntaxKind.SimpleMemberAccessExpression)
					&& IsQualifier(access.Expression) => (access.Expression, access.OperatorToken),
				QualifiedNameSyntax qualified => ((SyntaxNode)qualified.Left, qualified.DotToken),
				AliasQualifiedNameSyntax alias => (alias.Alias, alias.ColonColonToken),
				_ => ((SyntaxNode?)null, default(SyntaxToken)),
			};
			List<SyntaxToken> tokens;
			string prefix;
			if (left != null)
			{
				tokens = left.DescendantTokens().Append(separator).ToList();
				prefix = string.Concat(tokens.Select(t => t.Text));
			}
			else if (node is TypeArgumentListSyntax { Parent: GenericNameSyntax } arguments)
			{
				// IDE0002 also drops type arguments the compiler can infer. They
				// are listed under one name so a pass can allow or revert them.
				tokens = arguments.DescendantTokens().ToList();
				prefix = TypeArguments;
			}
			else
			{
				continue;
			}
			var qualifier = new Qualifier(prefix, tokens.Select(t => t.SpanStart).ToArray());
			if (!found.TryGetValue(tokens[0].SpanStart, out var list))
				found[tokens[0].SpanStart] = list = new List<Qualifier>();
			list.Add(qualifier);
		}
		return found;
	}

	private static string Show(string text) =>
		"\"" + (text.Length > 60 ? text[..60] + "…" : text).Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";

	private static (List<Item> Items, Dictionary<int, List<Qualifier>> Qualifiers, Dictionary<int, DelegateAssignment> Delegates, SyntaxNode Root) Items(string text, CSharpParseOptions options, Stats? stats)
	{
		var root = CSharpSyntaxTree.ParseText(text, options).GetRoot();
		var items = new List<Item>();
		foreach (var token in root.DescendantTokens(descendIntoTrivia: false))
		{
			AddTrivia(token.LeadingTrivia, items, stats);
			if (stats != null)
				stats.Tokens++;
			items.Add(new Item(token.Kind().ToString(), token.Text, Line(token.GetLocation()), token.Span, true, token.ValueText));
			AddTrivia(token.TrailingTrivia, items, stats);
		}
		return (items, Qualifiers(root), DelegateAssignments(root), root);
	}

	private static void AddTrivia(SyntaxTriviaList list, List<Item> items, Stats? stats)
	{
		for (var i = 0; i < list.Count; i++)
		{
			// The indentation of a line the compiler reads as a directive inside
			// an inactive branch is a separate whitespace trivia before it. It is
			// part of the inactive text and must not change either.
			if (list[i].IsKind(SyntaxKind.WhitespaceTrivia) && i + 1 < list.Count && IsInactiveDirective(list[i + 1]))
				items.Add(new Item("InactiveIndentation", list[i].ToFullString(), Line(list[i].GetLocation()), list[i].Span, false));
			else
				AddTrivia(list[i], items, stats);
		}
	}

	private static bool IsInactiveDirective(SyntaxTrivia trivia) =>
		trivia.GetStructure() is DirectiveTriviaSyntax { IsActive: false };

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
		// inside a verbatim string there is string content once the branch is
		// active. That includes lines the compiler reads as directives inside an
		// inactive branch, such as `#region` in such a string. Active directives
		// and comments, including structured documentation comments, may only
		// be re-indented or lose trailing whitespace.
		var inactive = kind == SyntaxKind.DisabledTextTrivia || IsInactiveDirective(trivia);
		if (!inactive)
			text = TrimLines(text);
		items.Add(new Item(kind.ToString(), text, Line(trivia.GetLocation()), trivia.Span, false));
	}

	private static string TrimLines(string text)
	{
		var lines = SourceText.From(text).Lines;
		return string.Join("\n", lines.Select(l => l.ToString().Trim(' ', '\t')));
	}

	private static int Line(Location location) => location.GetLineSpan().StartLinePosition.Line + 1;
}
