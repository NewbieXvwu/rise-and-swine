using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace ModernizeSyntax;

// The three forms of the namecheck syntax categories (tools/namecheck/README.md,
// "Old syntax forms"), by the category name.
internal enum Form
{
	BlockGetter,
	AnonymousDelegate,
	StringFormat,
}

internal sealed record Site(string File, int Line, Form Form, string? Skipped, string Text);

// Rewrites one file's sites as text edits, so everything outside a site keeps
// its bytes. A getter and a delegate keep their body text and only lose or
// gain the tokens around it, so a site inside them can be rewritten in the
// same run; a string.Format call is replaced whole, so a site inside its
// arguments is left for a second run.
internal static class Rewriter
{
	private static readonly Regex s_placeholder = new(@"^(?<index>[0-9]+)(?<rest>(,-?[0-9]+)?(:[^{}\\""]*)?)$", RegexOptions.CultureInvariant);

	public static string CategoryName(Form form) => form switch
	{
		Form.BlockGetter => "block-getter",
		Form.AnonymousDelegate => "anonymous-delegate",
		_ => "string-format",
	};

	// The sites of one file, the edits of those rewritten, and the rewritten
	// nodes the caller checks in the new compilation.
	public static (List<Site> Sites, List<TextChange> Edits, List<SyntaxNode> Rewritten) Plan(SemanticModel model, string file, ISet<Form> forms)
	{
		var sites = new List<Site>();
		var edits = new List<TextChange>();
		var rewritten = new List<SyntaxNode>();
		foreach (var node in model.SyntaxTree.GetRoot().DescendantNodes())
		{
			var (form, planned) = node switch
			{
				AccessorDeclarationSyntax { Body.Statements: [ReturnStatementSyntax { Expression: { } value }] } getter
					when getter.IsKind(SyntaxKind.GetAccessorDeclaration) => (Form.BlockGetter, Getter(getter, value)),
				AnonymousMethodExpressionSyntax anonymous => (Form.AnonymousDelegate, Delegate(anonymous, model)),
				InvocationExpressionSyntax invocation when LiteralFormat(invocation, model) is { } call =>
					(Form.StringFormat, Format(invocation, call, model)),
				_ => ((Form)(-1), default(Planned)),
			};
			if ((int)form < 0 || !forms.Contains(form))
				continue;
			var skipped = planned.Skipped;
			if (skipped == null && planned.Edits.Any(edit => edits.Any(other => Overlaps(edit.Span, other.Span))))
				skipped = "inside another site rewritten in this run; run the tool again";
			if (skipped == null)
			{
				edits.AddRange(planned.Edits);
				rewritten.Add(node);
			}
			var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
			sites.Add(new Site(file, line, form, skipped, Flat(node)));
		}
		return (sites, edits, rewritten);
	}

	public static string Apply(SourceText text, IEnumerable<TextChange> edits) => text.WithChanges(edits).ToString();

	// Where a position of the old text is in the new one, for a position no
	// edit covers (a delegate's body, a call's first token); an insertion at
	// the position goes before it.
	public static int Map(int position, IEnumerable<TextChange> edits) =>
		position + edits.Where(edit => edit.Span.End <= position).Sum(edit => edit.NewText!.Length - edit.Span.Length);

	private readonly record struct Planned(string? Skipped, TextChange[] Edits);

	private static Planned Skip(string reason) => new(reason, []);

	private static Planned Edit(params TextChange[] edits) => new(null, edits);

	// get { return value; } → get => value; and a getter-only property or
	// indexer → Type Name => value;. The compiler emits the same accessor.
	private static Planned Getter(AccessorDeclarationSyntax getter, ExpressionSyntax value)
	{
		if (value.ToString().Contains('\n'))
			return Skip("the returned expression spans lines");
		var accessors = (AccessorListSyntax)getter.Parent!;
		var whole = accessors.Accessors.Count == 1 && getter.AttributeLists.Count == 0 && getter.Modifiers.Count == 0
			&& accessors.Parent is PropertyDeclarationSyntax { Initializer: null } or IndexerDeclarationSyntax;
		var anchor = !whole ? getter.Keyword : accessors.Parent switch
		{
			PropertyDeclarationSyntax property => property.Identifier,
			IndexerDeclarationSyntax indexer => indexer.ParameterList.CloseBracketToken,
			_ => throw new InvalidOperationException("unreachable"),
		};
		var end = whole ? accessors.CloseBraceToken : getter.Body!.CloseBraceToken;
		// Every token between the anchor and the end goes, apart from the
		// returned expression: none may carry a comment or a directive.
		var removed = (whole ? accessors : (SyntaxNode)getter).DescendantTokens()
			.Where(token => token.SpanStart >= anchor.Span.End && !value.Span.Contains(token.Span));
		if (!Plain(anchor.TrailingTrivia) || !Plain(value.GetFirstToken().LeadingTrivia) || !Plain(value.GetLastToken().TrailingTrivia)
			|| removed.Any(token => !Plain(token.LeadingTrivia) || token != end && !Plain(token.TrailingTrivia)))
			return Skip("a comment or directive in the getter");
		return Edit(new TextChange(TextSpan.FromBounds(anchor.Span.End, value.SpanStart), " => "),
			new TextChange(TextSpan.FromBounds(value.Span.End, end.Span.End), ";"));
	}

	// delegate (int x) { ... } → (int x) => { ... }; delegate { ... } →
	// () => { ... } for a delegate type without parameters. The compiler
	// emits the same method for an anonymous method and a lambda. A cast
	// needs a lambda in parentheses.
	private static Planned Delegate(AnonymousMethodExpressionSyntax anonymous, SemanticModel model)
	{
		var keyword = anonymous.DelegateKeyword;
		// compare_il.py showed it (2026-12-09): inside a lambda, the compiler
		// caches the delegates the lambda creates in a field of the closure
		// class (<>9__N); inside an anonymous method it does not, so the IL
		// differs.
		if (anonymous.Block.DescendantNodes().Any(inner => inner is AnonymousFunctionExpressionSyntax))
			return Skip("creates another anonymous function: as a lambda, the compiler would cache that delegate in the closure");
		var open = anonymous.Parent is CastExpressionSyntax ? "(" : "";
		var close = open.Length > 0 ? new[] { new TextChange(new TextSpan(anonymous.Span.End, 0), ")") } : [];
		if (open.Length > 0 && anonymous.Modifiers.Count > 0)
			return Skip("a cast of an async or static anonymous method");
		if (anonymous.ParameterList == null)
		{
			var parameters = (model.GetTypeInfo(anonymous).ConvertedType as INamedTypeSymbol)?.DelegateInvokeMethod?.Parameters.Length;
			if (parameters == null)
				return Skip("no delegate type to convert to");
			if (parameters > 0)
				return Skip($"no parameter list, and the delegate type takes {parameters}: a lambda would have to name them");
			return Edit([new TextChange(keyword.Span, open + (keyword.TrailingTrivia.Count == 0 ? "() => " : "() =>")), .. close]);
		}
		// The edit removes everything from the keyword to the parameter list,
		// so a comment on its own line before the list (the list's leading
		// trivia) would go too.
		if (!Plain(keyword.TrailingTrivia) || !Plain(anonymous.ParameterList.GetLeadingTrivia()))
			return Skip("a comment after delegate");
		return Edit([new TextChange(TextSpan.FromBounds(keyword.SpanStart, anonymous.ParameterList.SpanStart), open),
			new TextChange(new TextSpan(anonymous.ParameterList.Span.End, 0),
				anonymous.ParameterList.CloseParenToken.TrailingTrivia.Count == 0 ? " => " : " =>"), .. close]);
	}

	// The call namecheck counts: string.Format with a literal format and the
	// arguments written out.
	public static IInvocationOperation? LiteralFormat(InvocationExpressionSyntax invocation, SemanticModel model) =>
		model.GetOperation(invocation) is IInvocationOperation
		{
			TargetMethod: { Name: "Format", IsStatic: true, ContainingType.SpecialType: SpecialType.System_String } method,
		} call
		&& method.Parameters.FirstOrDefault()?.Type.SpecialType == SpecialType.System_String
		&& call.Arguments.FirstOrDefault(argument => argument.Parameter?.Ordinal == 0)?.Value.Syntax is LiteralExpressionSyntax literal
		&& literal.IsKind(SyntaxKind.StringLiteralExpression)
		&& !call.Arguments.Any(argument => argument.ArgumentKind == ArgumentKind.Explicit && argument.Parameter?.IsParams == true)
			? call : null;

	// string.Format("{0} of {1}", a, b) → $"{a} of {b}". C# 9 lowers an
	// interpolated string to the same string.Format call, with the same
	// format text, unless every hole is a plain string (then string.Concat)
	// or there is none (then a constant); those calls are left.
	private static Planned Format(InvocationExpressionSyntax invocation, IInvocationOperation call, SemanticModel model)
	{
		var arguments = invocation.ArgumentList.Arguments;
		if (arguments.Any(argument => argument.NameColon != null || !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
			return Skip("a named or ref argument");
		if (invocation.DescendantTrivia().Any(trivia => !IsBlank(trivia)))
			return Skip("a comment or directive in the call");
		var literal = (LiteralExpressionSyntax)arguments[0].Expression;
		var values = arguments.Skip(1).Select(argument => argument.Expression).ToList();
		if (values.Count == 0)
			return Skip("no arguments: an interpolated string would be a constant");
		var text = literal.Token.Text;
		var verbatim = text.StartsWith('@');
		var body = text[(verbatim ? 2 : 1)..^1];
		if (!verbatim && Regex.IsMatch(body, @"\\[uUx]"))
			return Skip("a \\u or \\x escape in the format");
		var built = new StringBuilder();
		var next = 0;
		var plainHoles = true;
		for (var i = 0; i < body.Length; i++)
		{
			var c = body[i];
			if (c == '{' && i + 1 < body.Length && body[i + 1] == '{' || c == '}' && i + 1 < body.Length && body[i + 1] == '}')
			{
				built.Append(c, 2);
				i++;
				continue;
			}
			if (c == '}')
				return Skip("an unmatched } in the format");
			if (c != '{')
			{
				// An escape is copied whole, so \" is not read as the end.
				if (c == '\\' && !verbatim && i + 1 < body.Length)
					built.Append(c).Append(body[++i]);
				else
					built.Append(c);
				continue;
			}
			var close = body.IndexOf('}', i);
			if (close < 0)
				return Skip("an unmatched { in the format");
			var match = s_placeholder.Match(body[(i + 1)..close]);
			if (!match.Success)
				return Skip($"the placeholder {body[i..(close + 1)]} is not {{index[,alignment][:format]}} as an interpolation writes it");
			if (int.Parse(match.Groups["index"].Value) != next || next >= values.Count)
				return Skip("the placeholders do not use each argument once, in order");
			var hole = Hole(values[next]);
			if (hole == null)
				return Skip($"argument {next} cannot be written in an interpolation hole as it is");
			plainHoles &= match.Groups["rest"].Length == 0;
			built.Append('{').Append(hole).Append(match.Groups["rest"].Value).Append('}');
			next++;
			i = close;
		}
		if (next != values.Count)
			return Skip($"argument {next} is not in the format");
		if (plainHoles && values.All(value => model.GetTypeInfo(value).Type?.SpecialType == SpecialType.System_String))
			return Skip("every argument is a string: an interpolated string compiles to string.Concat");
		return Edit(new TextChange(invocation.Span, (verbatim ? "$@\"" : "$\"") + built + "\""));
	}

	// An argument as an interpolation hole: one line, no quotes, braces or
	// backslashes, and in parentheses when a colon would end the hole.
	private static string? Hole(ExpressionSyntax value)
	{
		var text = value.ToString();
		if (text.IndexOfAny(['\n', '\r', '"', '\'', '{', '}', '\\']) >= 0)
			return null;
		return text.Contains(':') && value is not ParenthesizedExpressionSyntax ? $"({text})" : text;
	}

	// Two edits that cannot both apply: overlapping spans, an insertion
	// inside the other's span, or an insertion where the other starts.
	private static bool Overlaps(TextSpan a, TextSpan b) =>
		a.Start < b.End && b.Start < a.End
		|| a.Length == 0 && b.Start < a.Start && a.Start < b.End
		|| b.Length == 0 && a.Start < b.Start && b.Start < a.End
		|| a.Start == b.Start && (a.Length == 0 || b.Length == 0);

	private static bool IsBlank(SyntaxTrivia trivia) =>
		trivia.IsKind(SyntaxKind.WhitespaceTrivia) || trivia.IsKind(SyntaxKind.EndOfLineTrivia);

	private static bool Plain(SyntaxTriviaList trivia) => trivia.All(IsBlank);

	private static string Flat(SyntaxNode node)
	{
		var text = Regex.Replace(node.ToString(), @"\s+", " ");
		return text.Length > 120 ? text[..117] + "..." : text;
	}
}
