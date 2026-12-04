using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NamespacePass;

// Checks a rewritten file against its original, independently of how the
// Rewriter made it: the head must be the base plus exactly what the pass
// may add.
//
// - The tokens of active code are the same, in order, except: the using
//   directives the pass added (the names it asked for), the `namespace N {`
//   and `}` of a wrapped file, and namespace names the layout renames, which
//   are compared under their new names.
// - Comments, directives and inactive code are the same, in order, except for
//   whitespace at the start of each line.
// - The encoding marks are the caller's (the bytes before the text) and the
//   line terminators are the same: every line ends as it did, and inserted
//   lines end like the file's first line.
public static class TextProof
{
	public static string? Check(string before, string after, CSharpParseOptions options, Rewriter.Request request)
	{
		// The qualifications the pass may insert, each a namespace and a dot
		// right before an identifier, are applied to the original first.
		foreach (var (position, prefix) in (request.Qualifications ?? Array.Empty<(int, string)>()).OrderByDescending(q => q.Position))
		{
			var token = CSharpSyntaxTree.ParseText(before, options).GetRoot().FindToken(position);
			if (token.SpanStart != position || !token.IsKind(SyntaxKind.IdentifierToken) || !Rewriter.IsQualifier(prefix))
				return $"has a qualification {prefix} that is not a namespace before an identifier";
		}
		foreach (var (position, prefix) in request.Literals ?? Array.Empty<(int, string)>())
		{
			if (!Rewriter.IsLiteralStart(CSharpSyntaxTree.ParseText(before, options).GetRoot(), position) || !Rewriter.IsQualifier(prefix))
				return $"has a namespace {prefix} inserted where no string literal starts";
		}
		var qualified = before;
		foreach (var (position, prefix) in (request.Qualifications ?? Array.Empty<(int, string)>()).Concat(request.Literals ?? Array.Empty<(int, string)>())
			.OrderByDescending(q => q.Position))
			qualified = qualified.Insert(position, prefix);
		var original = (CompilationUnitSyntax)CSharpSyntaxTree.ParseText(qualified, options).GetRoot();
		// What the Rewriter adds: the requested usings and aliases the original lacks.
		var present = original.Usings.Select(u => u.Alias == null && u.StaticKeyword.RawKind == 0 && u.Name != null
			? "using " + request.RenameNamespace(u.Name.ToString()) + ";" : u.ToString()).ToHashSet(StringComparer.Ordinal);
		var added = request.Usings.Select(u => $"using {u};").Concat(request.Aliases.Select(a => $"using {a.Name} = {a.Target};"))
			.Where(u => !present.Contains(u)).ToHashSet(StringComparer.Ordinal);
		var wrapped = request.Namespace != null && !original.Members.OfType<BaseNamespaceDeclarationSyntax>().Any() ? request.Namespace : null;
		var a = Flatten(original, request, added: null, wrapped: null);
		var b = Flatten(CSharpSyntaxTree.ParseText(after, options).GetRoot(), request, added, wrapped);
		for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
		{
			if (a[i] != b[i])
				return $"differs from the original at item {i}: `{Show(a[i])}` became `{Show(b[i])}`";
		}
		if (a.Count != b.Count)
			return $"has {b.Count} tokens and comments where the original has {a.Count}";
		var eol = Rewriter.DetectEol(before);
		var beforeEnds = LineEnds(before);
		var afterEnds = LineEnds(after);
		if (beforeEnds.Any(e => e != eol) || afterEnds.Any(e => e != eol))
		{
			// A file with mixed line terminators keeps each line's own: the
			// terminators other than the first line's must stay in the same order.
			var others = beforeEnds.Where(e => e != eol).ToList();
			if (!others.SequenceEqual(afterEnds.Where(e => e != eol)))
				return "changes a line terminator";
		}
		return null;
	}

	private static string Show(string s) => s.Length > 80 ? s[..80] + "..." : s;

	private static List<string> LineEnds(string text)
	{
		var list = new List<string>();
		for (var i = 0; i < text.Length; i++)
		{
			if (text[i] == '\n')
				list.Add(i > 0 && text[i - 1] == '\r' ? "\r\n" : "\n");
			else if (text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n'))
				list.Add("\r");
		}
		return list;
	}

	// Tokens as "kind text", names the layout renames as their new name, and
	// comments, directives and inactive text with each line's leading
	// whitespace removed. The added using directives and the wrapping
	// namespace's own tokens are left out, and must be there.
	private static List<string> Flatten(SyntaxNode root, Rewriter.Request request, HashSet<string>? added, string? wrapped)
	{
		var skip = new HashSet<SyntaxToken>();
		var renamedNames = new Dictionary<SyntaxToken, string>();
		var unit = (CompilationUnitSyntax)root;
		if (added != null)
		{
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (var directive in unit.Usings)
			{
				var text = directive.ToString();
				if (added.Contains(text) && seen.Add(text))
				{
					foreach (var token in directive.DescendantTokens())
						skip.Add(token);
				}
			}
			if (seen.Count != added.Count)
				skip.Add(default);
		}
		if (wrapped != null)
		{
			if (unit.Members is [NamespaceDeclarationSyntax ns] && ns.Name.ToString() == wrapped)
			{
				foreach (var token in ns.Name.DescendantTokens().Append(ns.NamespaceKeyword).Append(ns.OpenBraceToken).Append(ns.CloseBraceToken))
					skip.Add(token);
			}
			else
				skip.Add(default);
		}
		foreach (var name in root.DescendantNodes().Where(n => n is UsingDirectiveSyntax { Alias: null, StaticKeyword.RawKind: 0 } or BaseNamespaceDeclarationSyntax)
			.Select(n => n is UsingDirectiveSyntax u ? u.Name : ((BaseNamespaceDeclarationSyntax)n).Name))
		{
			if (name == null)
				continue;
			var tokens = name.DescendantTokens().ToList();
			if (tokens.Any(skip.Contains))
				continue;
			renamedNames[tokens[0]] = request.RenameNamespace(name.ToString());
			foreach (var token in tokens.Skip(1))
				skip.Add(token);
		}
		var list = new List<string>();
		if (skip.Contains(default))
			list.Add("(the pass's usings or namespace are missing)");
		foreach (var token in root.DescendantTokens(descendIntoTrivia: false))
		{
			foreach (var trivia in token.LeadingTrivia)
				AddTrivia(list, trivia);
			if (!skip.Contains(token))
				list.Add(renamedNames.TryGetValue(token, out var name) ? "name " + name : token.Kind() + " " + token.Text);
			foreach (var trivia in token.TrailingTrivia)
				AddTrivia(list, trivia);
		}
		return list;
	}

	private static void AddTrivia(List<string> list, SyntaxTrivia trivia)
	{
		if (trivia.IsKind(SyntaxKind.WhitespaceTrivia) || trivia.IsKind(SyntaxKind.EndOfLineTrivia))
			return;
		var text = trivia.ToFullString();
		var lines = text.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimStart(' ', '\t'));
		list.Add("trivia " + string.Join("\n", lines));
	}
}
