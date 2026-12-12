using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NamespacePass;

public sealed class RewriteException : Exception
{
	public RewriteException(string message) : base(message) { }
}

// The text edits of the pass on one file, as text, so that every byte the pass
// does not mean to change stays as it was (encoding, line terminators,
// comments, blank lines):
//
// - Wrap: the types of a file without a namespace go into
//   `namespace N { ... }` after the using directives (C# 9 has no file-scoped
//   namespaces). Every non-blank line of the body gets one more indentation
//   unit (the file's own: a tab in all first-party files), except lines that
//   start inside a multi-line string literal, whose text would change, and
//   preprocessor directives at column 0, which stay there. The blank lines
//   between the usings and the types stay before `namespace`.
// - Rename: a namespace the file declares, or names in a `using`, that the
//   layout renames (CakeRace -> RiseAndSwine.CakeRace) is renamed in place,
//   without reindenting.
// - Usings: each namespace the file now needs gets a `using`, in sorted order
//   among the file's unconditional usings when those are sorted (System
//   first), else after them; each alias (`using Button = RiseAndSwine.Ui.Button;`)
//   goes after the usings.
//
// It refuses what it cannot wrap safely: a file-scoped namespace, a file
// to wrap with both a namespace and types outside it, and an `#if` that the
// namespace's braces would cross (a region that starts among the usings and
// ends among the types).
public static class Rewriter
{
	// Qualifications insert a namespace (`RiseAndSwine.Core.`) before the
	// identifier that starts at a position of the original text: for a name
	// an alias cannot give back its meaning (a generic type, or `global::X`).
	// Literals insert one right after the opening quote of a string literal
	// that names a moved type as "Type, Assembly".
	public sealed record Request(
		string? Namespace,
		IReadOnlyCollection<string> Usings,
		IReadOnlyCollection<(string Name, string Target)> Aliases,
		Func<string, string> RenameNamespace,
		IReadOnlyCollection<(int Position, string Prefix)>? Qualifications = null,
		IReadOnlyCollection<(int Position, string Prefix)>? Literals = null);

	public static string Rewrite(string text, CSharpParseOptions options, Request request)
	{
		var tree = CSharpSyntaxTree.ParseText(text, options);
		var root = (CompilationUnitSyntax)tree.GetRoot();
		var eol = DetectEol(text);
		var unit = DetectIndent(text);
		var edits = new List<(int Position, int Length, string Text, int Order)>();

		var namespaces = root.Members.OfType<BaseNamespaceDeclarationSyntax>().ToList();
		if (namespaces.OfType<FileScopedNamespaceDeclarationSyntax>().Any())
			throw new RewriteException("has a file-scoped namespace, which Unity's C# 9 cannot compile");
		var types = root.Members.Where(m => m is not BaseNamespaceDeclarationSyntax).ToList();
		// Such a file cannot be wrapped; one the layout leaves where it is may
		// still get usings, which apply to both parts.
		if (namespaces.Count > 0 && types.Count > 0 && request.Namespace != null)
			throw new RewriteException("declares types both inside and outside a namespace");
		if (namespaces.Count > 1)
			throw new RewriteException("has more than one namespace declaration");

		// Renamed namespaces: the declaration and every using of them.
		foreach (var ns in namespaces)
		{
			var name = ns.Name.ToString();
			var renamed = request.RenameNamespace(name);
			if (request.Namespace != null && request.Namespace != renamed)
				throw new RewriteException($"declares namespace {name}, which the layout neither keeps nor renames to {request.Namespace}");
			if (renamed != name)
				edits.Add((ns.Name.SpanStart, ns.Name.Span.Length, renamed, 0));
		}
		foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
		{
			if (directive.Alias != null || directive.StaticKeyword.RawKind != 0 || directive.Name == null)
				continue;
			var name = directive.Name.ToString();
			var renamed = request.RenameNamespace(name);
			if (renamed != name)
				edits.Add((directive.Name.SpanStart, directive.Name.Span.Length, renamed, 0));
		}

		var depth = DirectiveDepths(root);
		int DepthAt(int position) => depth.Where(d => d.Position < position).Select(d => d.Delta).Sum();

		// The header: extern aliases, usings and assembly attributes.
		var header = root.Externs.Cast<SyntaxNode>().Concat(root.Usings).Concat(root.AttributeLists).OrderBy(n => n.SpanStart).ToList();
		var firstMember = root.Members.FirstOrDefault();
		var lastMember = root.Members.LastOrDefault();
		// #define and #undef must come before the first token, so the usings
		// and the namespace go after them.
		var defineEnd = root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DefineDirectiveTrivia) || t.IsKind(SyntaxKind.UndefDirectiveTrivia))
			.Select(t => t.FullSpan.End).DefaultIfEmpty(0).Max();
		var headerEnd = Math.Max(header.Count == 0 ? 0 : header[^1].FullSpan.End, defineEnd);
		var bodyEnd = text.Length;
		if (header.Count > 0 && (headerEnd == 0 || text[headerEnd - 1] != '\n'))
			throw new RewriteException("has code on the line of its last using directive");
		var region = false;
		var wrap = request.Namespace != null && namespaces.Count == 0 && types.Count > 0;
		string? unwrappable = null;
		if (DepthAt(headerEnd) > 0)
		{
			// An #if around the last usings: the namespace starts after its #endif.
			var level = DepthAt(headerEnd);
			foreach (var (position, delta, end, _) in depth.Where(d => d.Position >= headerEnd))
			{
				if (firstMember != null && position >= firstMember.SpanStart)
					break;
				level += delta;
				if (level == 0)
				{
					headerEnd = end;
					break;
				}
			}
			if (level != 0)
			{
				// Or one #if around the whole file (`#if UNITY_EDITOR` ... `#endif`):
				// the namespace goes inside it, after the usings and before its #endif.
				level = DepthAt(headerEnd);
				var closed = -1;
				foreach (var (position, delta, _, kind) in depth.Where(d => d.Position >= headerEnd))
				{
					if (level == 1 && kind is SyntaxKind.ElseDirectiveTrivia or SyntaxKind.ElifDirectiveTrivia)
						break;
					level += delta;
					if (level == 0)
					{
						closed = position;
						break;
					}
				}
				if (DepthAt(headerEnd) != 1 || closed < 0 || lastMember == null || closed < lastMember.FullSpan.End
					|| depth.Any(d => d.Position > closed && d.Delta != 0))
					unwrappable = "an #if region starts among the usings and ends among the types; the namespace's braces would cross it";
				else
				{
					bodyEnd = LineStart(text, closed);
					region = true;
				}
			}
		}

		if (wrap && unwrappable != null)
			throw new RewriteException(unwrappable);

		// Usings to add, after renames, without the ones the file has.
		var present = root.Usings.Where(u => u.Alias == null && u.StaticKeyword.RawKind == 0 && u.Name != null)
			.Select(u => request.RenameNamespace(u.Name!.ToString())).ToHashSet(StringComparer.Ordinal);
		var presentAliases = root.Usings.Where(u => u.Alias != null).Select(u => u.Alias!.Name.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);
		var added = request.Usings.Where(u => !present.Contains(u)).OrderBy(u => u, UsingOrder.Instance).ToList();
		var aliases = request.Aliases.Where(a => !presentAliases.Contains(a.Name)).OrderBy(a => a.Name, StringComparer.Ordinal).ToList();
		foreach (var (name, _) in request.Aliases.Where(a => presentAliases.Contains(a.Name)))
			throw new RewriteException($"needs the alias {name}, which the file already declares");
		if (added.Count > 0 || aliases.Count > 0)
		{
			// The usings to sort among: the unconditional ones, or, in a file inside
			// one #if, the ones inside it (a namespace may exist only where that #if
			// holds, as RiseAndSwine.TestSupport does in the Editor).
			var plain = root.Usings.Where(u => u.Alias == null && u.StaticKeyword.RawKind == 0 && u.Name != null && DepthAt(u.SpanStart) == (region ? 1 : 0)).ToList();
			var sorted = plain.Select(u => request.RenameNamespace(u.Name!.ToString())).ToList();
			var inOrder = sorted.Zip(sorted.Skip(1)).All(p => UsingOrder.Instance.Compare(p.First, p.Second) <= 0);
			var afterLast = plain.Count > 0 ? LineEnd(text, plain[^1].Span.End) : -1;
			string Line(string body) => "using " + body + ";" + eol;
			if (plain.Count > 0)
			{
				// Edits at one position are applied from the highest order down,
				// so the lowest order ends up first in the text.
				var order = -1000;
				foreach (var name in added)
				{
					var before = inOrder ? plain.FindIndex(u => UsingOrder.Instance.Compare(request.RenameNamespace(u.Name!.ToString()), name) > 0) : -1;
					var position = before >= 0 ? LineStart(text, plain[before].SpanStart) : afterLast;
					edits.Add((position, 0, Line(name), order++));
				}
				order = -500;
				foreach (var (name, target) in aliases)
					edits.Add((afterLast, 0, Line($"{name} = {target}"), order++));
			}
			else
			{
				var block = string.Concat(added.Select(Line)) + string.Concat(aliases.Select(a => Line($"{a.Name} = {a.Target}")));
				if (header.Count > 0)
					edits.Add((Math.Max(header[0].FullSpan.Start, defineEnd), 0, block, -2000));
				else
					edits.Add((defineEnd, 0, block + eol, -2000));
			}
		}

		foreach (var (position, prefix) in request.Qualifications ?? Array.Empty<(int, string)>())
		{
			var token = root.FindToken(position);
			if (token.SpanStart != position || !token.IsKind(SyntaxKind.IdentifierToken) || !IsQualifier(prefix))
				throw new RewriteException($"cannot qualify the token at {position} with {prefix}");
			edits.Add((position, 0, prefix, 1));
		}
		foreach (var (position, prefix) in request.Literals ?? Array.Empty<(int, string)>())
		{
			if (!IsLiteralStart(root, position) || !IsQualifier(prefix))
				throw new RewriteException($"cannot qualify the string at {position} with {prefix}");
			edits.Add((position, 0, prefix, 1));
		}
		if (wrap)
			Wrap(text, tree, request.Namespace!, headerEnd, bodyEnd, eol, unit, edits);

		var builder = new StringBuilder(text);
		foreach (var (position, length, insert, _) in edits.OrderByDescending(e => e.Position).ThenByDescending(e => e.Order))
		{
			builder.Remove(position, length);
			builder.Insert(position, insert);
		}
		return builder.ToString();
	}

	private static void Wrap(string text, SyntaxTree tree, string ns, int bodyStart, int bodyEnd, string eol, string unit,
		List<(int, int, string, int)> edits)
	{
		// The body without the blank lines around it.
		var coreStart = bodyStart;
		while (coreStart < bodyEnd)
		{
			var end = LineEnd(text, coreStart);
			if (!string.IsNullOrWhiteSpace(text[coreStart..end]))
				break;
			coreStart = end;
		}
		var coreEnd = bodyEnd;
		while (coreEnd > coreStart)
		{
			var start = LineStart(text, coreEnd - 1);
			if (!string.IsNullOrWhiteSpace(text[start..coreEnd]))
				break;
			coreEnd = start;
		}
		if (coreStart >= coreEnd)
			throw new RewriteException("has no types to wrap");
		var finalEol = text[coreEnd - 1] == '\n';
		var keep = ProtectedLineStarts(tree, text);
		edits.Add((coreStart, 0, "namespace " + ns + eol + "{" + eol, -1));
		for (var line = coreStart; line < coreEnd; line = LineEnd(text, line))
		{
			var end = LineEnd(text, line);
			if (string.IsNullOrWhiteSpace(text[line..end]) || text[line] == '#' || keep.Contains(line))
				continue;
			edits.Add((line, 0, unit, 0));
		}
		edits.Add((coreEnd, 0, finalEol ? "}" + eol : eol + "}", 0));
	}

	// Line starts inside a string literal or the text of an interpolated
	// string, in active code and in inactive #if branches.
	private static HashSet<int> ProtectedLineStarts(SyntaxTree tree, string text)
	{
		var spans = new List<(int Start, int End)>();
		var root = tree.GetRoot();
		foreach (var token in root.DescendantTokens(descendIntoTrivia: true))
		{
			if (IsStringText(token))
				spans.Add((token.SpanStart, token.Span.End));
		}
		foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
		{
			foreach (var token in SyntaxFactory.ParseTokens(trivia.ToFullString(), initialTokenPosition: trivia.FullSpan.Start))
			{
				if (IsStringText(token))
					spans.Add((token.SpanStart, token.Span.End));
			}
		}
		var result = new HashSet<int>();
		foreach (var (start, end) in spans)
		{
			for (var i = start; i < end; i++)
			{
				if (text[i] == '\n' && i + 1 < end)
					result.Add(i + 1);
			}
		}
		return result;
	}

	private static bool IsStringText(SyntaxToken token) =>
		token.IsKind(SyntaxKind.StringLiteralToken) || token.IsKind(SyntaxKind.InterpolatedStringTextToken)
		|| token.IsKind(SyntaxKind.CharacterLiteralToken) || token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken)
		|| token.IsKind(SyntaxKind.Utf8StringLiteralToken);

	// Every #if (+1), #elif and #else (0) and #endif (-1), with the position
	// after its line.
	private static List<(int Position, int Delta, int End, SyntaxKind Kind)> DirectiveDepths(SyntaxNode root)
	{
		var list = new List<(int, int, int, SyntaxKind)>();
		foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: false))
		{
			var delta = trivia.Kind() switch
			{
				SyntaxKind.IfDirectiveTrivia => 1,
				SyntaxKind.EndIfDirectiveTrivia => -1,
				SyntaxKind.ElseDirectiveTrivia or SyntaxKind.ElifDirectiveTrivia => 0,
				_ => (int?)null,
			};
			if (delta != null)
				list.Add((trivia.SpanStart, delta.Value, trivia.FullSpan.End, trivia.Kind()));
		}
		return list;
	}

	// Right after the opening quote of a string literal.
	public static bool IsLiteralStart(SyntaxNode root, int position)
	{
		var token = root.FindToken(position);
		return token.IsKind(SyntaxKind.StringLiteralToken) && token.SpanStart + (token.Text.StartsWith('@') ? 2 : 1) == position;
	}

	public static bool IsQualifier(string prefix) =>
		prefix.EndsWith('.') && Layout.IsNamespace(prefix[..^1]);

	public static string DetectEol(string text)
	{
		var lf = text.IndexOf('\n');
		return lf > 0 && text[lf - 1] == '\r' ? "\r\n" : "\n";
	}

	public static string DetectIndent(string text)
	{
		int tabs = 0, spaces = 0;
		foreach (var line in text.Split('\n'))
		{
			if (line.StartsWith('\t'))
				tabs++;
			else if (line.StartsWith("    ", StringComparison.Ordinal))
				spaces++;
		}
		return spaces > tabs ? "    " : "\t";
	}

	private static int LineStart(string text, int position)
	{
		var i = position;
		while (i > 0 && text[i - 1] != '\n')
			i--;
		return i;
	}

	private static int LineEnd(string text, int position)
	{
		var i = text.IndexOf('\n', position);
		return i < 0 ? text.Length : i + 1;
	}

	// System and System.* first, then ordinal.
	public sealed class UsingOrder : IComparer<string>
	{
		public static readonly UsingOrder Instance = new();

		public int Compare(string? x, string? y)
		{
			static int Group(string s) => s == "System" || s.StartsWith("System.", StringComparison.Ordinal) ? 0 : 1;
			var group = Group(x!).CompareTo(Group(y!));
			return group != 0 ? group : string.CompareOrdinal(x, y);
		}
	}
}
