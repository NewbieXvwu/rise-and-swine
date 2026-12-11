using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SplitPartial;

// Moves member declarations of one type, verbatim, out of a file into a new
// `partial` file of the same type (the H3g P slices). Only what cannot change
// the compiled type moves: methods, properties with bodies, events with
// accessors, indexers and operators, each with its comments and attributes.
// Everything else stays and is refused with the reason:
//
// - fields, field-like events and auto-properties: the compiler emits a
//   type's fields in the order it reads their declarations, so moving one
//   (an auto-property's or event's backing field included) changes the
//   field order, the type's layout and what Unity serializes;
// - nested types: Unity's MonoScript table lists each file's types, nested
//   ones included, so a nested type in another file changes that table;
// - constructors and finalizers: the lifecycle stays with the fields whose
//   initializers the constructors run;
// - a member inside an `#if` (one an `#if` leaves out is not parsed as a
//   member at all), one with directives before it (they and any code an
//   `#if` leaves out there would move with it unnamed), or one whose text
//   opens or closes an `#if` or `#region` it does not close or open itself.
//
// The type's own declaration (with its attributes, base list and the
// MonoBehaviour's binding to the file named after it) never moves. The new
// file must be in the same folder (the same assembly, and the assembly split
// note's "no partial type across assemblies") and be named
// `<OuterType>.<Part>.cs`. It gets the original file's usings, the same
// namespace and type nesting with the same indentation, and `partial` on
// each type; the original gets `partial` where it lacks it. Both keep the
// original's line endings (the caller keeps its encoding mark).
public static class Splitter
{
	public sealed record Result(string Original, string Part, List<string> Moved, List<string> MadePartial, List<string> Problems);

	// sibling reads a file of the file's folder by name (null when it does not exist).
	public static Result Split(string text, string file, string typeName, string target, IReadOnlyList<string> selectors,
		Func<string, string?>? sibling = null)
	{
		var problems = new List<string>();
		var moved = new List<string>();
		var madePartial = new List<string>();
		Result Fail() => new(text, "", moved, madePartial, problems);

		var directory = Path.GetDirectoryName(file.Replace('\\', '/')) ?? "";
		if ((Path.GetDirectoryName(target.Replace('\\', '/')) ?? "") != directory)
			problems.Add($"{target}: a part file goes in the folder of {file} (the same assembly)");
		var tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest), file);
		var root = tree.GetCompilationUnitRoot();
		if (root.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error) is { } error)
		{
			problems.Add($"{file}: does not parse: {error}");
			return Fail();
		}
		var types = root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(t => FullName(t) == typeName).ToList();
		if (types.Count != 1)
		{
			problems.Add($"{file}: declares {typeName} {types.Count} times; name one type declaration (namespaces and outer types joined with '.')");
			return Fail();
		}
		var type = types[0];
		var chain = type.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Reverse().ToList();
		var outer = chain[0].Identifier.ValueText;
		var targetName = Path.GetFileName(target);
		var part = targetName.Length > outer.Length + 4 && targetName.StartsWith(outer + ".", StringComparison.Ordinal)
			&& targetName.EndsWith(".cs", StringComparison.Ordinal)
			? targetName[(outer.Length + 1)..^3] : "";
		// Unity binds a component or ScriptableObject declared in several files
		// to the file named after its class; a single file of another name
		// works only while it is the only one. So the type must have that file
		// when it is split: the file split from, or one beside it that
		// declares the type.
		var primary = Path.GetFileName(file) == outer + ".cs" ? null : sibling?.Invoke(outer + ".cs");
		if (Path.GetFileName(file) != outer + ".cs" && (primary == null
			|| !CSharpSyntaxTree.ParseText(primary, new CSharpParseOptions(LanguageVersion.Latest)).GetCompilationUnitRoot()
				.DescendantNodes().OfType<TypeDeclarationSyntax>().Any(t => FullName(t) == FullName(chain[0]))))
			problems.Add($"{file}: {outer} is split only from {outer}.cs or beside an {outer}.cs that declares it: Unity binds a component "
				+ "declared in several files to the file named after its class");
		if (part.Length == 0 || part.Split('.').Any(p => p.Length == 0 || !p.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')))
			problems.Add($"{target}: a part file of {outer} is named {outer}.<Part>.cs, so the file named after the type keeps its declaration and sorts beside it");
		if (root.DescendantTrivia().Any(t => t.IsKind(SyntaxKind.DefineDirectiveTrivia) || t.IsKind(SyntaxKind.UndefDirectiveTrivia)))
			problems.Add($"{file}: has #define or #undef, which the part file would not have");
		if (ConditionalDepth(root, type.SpanStart) > 0)
			problems.Add($"{typeName}: is declared inside #if, which the part file would not have");

		var selected = new List<MemberDeclarationSyntax>();
		foreach (var selector in selectors)
		{
			var matches = type.Members.Where(m => Matches(m, selector)).ToList();
			if (matches.Count == 0)
				problems.Add($"{typeName}: has no member {selector} in {file} (code inside #if is not moved)");
			selected.AddRange(matches.Where(m => !selected.Contains(m)));
		}
		foreach (var member in selected.OrderBy(m => m.SpanStart))
		{
			if (Refusal(member, root) is { } reason)
				problems.Add($"{typeName}.{Describe(member)}: {reason}");
			else
				moved.Add(Describe(member));
		}
		if (problems.Count > 0)
			return Fail();
		selected.Sort((a, b) => a.SpanStart.CompareTo(b.SpanStart));

		var eol = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
		var cuts = new List<(int Start, int End, string Insert)>();
		foreach (var member in selected)
		{
			cuts.Add((member.FullSpan.Start, member.FullSpan.End, ""));
			// A member removed right after the brace leaves the next line
			// where the brace's first member was: without the blank lines
			// that separated it from the removed one.
			var index = type.Members.IndexOf(member);
			if (type.Members.Take(index).All(selected.Contains))
			{
				var next = type.Members.Skip(index + 1).FirstOrDefault(m => !selected.Contains(m));
				var leading = next?.GetLeadingTrivia() ?? type.CloseBraceToken.LeadingTrivia;
				if (BlankLinesEnd(leading) is { } end && end > (next?.FullSpan.Start ?? type.CloseBraceToken.FullSpan.Start))
					cuts.Add((next?.FullSpan.Start ?? type.CloseBraceToken.FullSpan.Start, end, ""));
			}
		}
		foreach (var declaration in chain.Where(d => !d.Modifiers.Any(SyntaxKind.PartialKeyword)))
		{
			cuts.Add((declaration.Keyword.SpanStart, declaration.Keyword.SpanStart, "partial "));
			madePartial.Add(declaration.Identifier.ValueText);
		}
		var original = new StringBuilder(text);
		foreach (var (start, end, insert) in cuts.Distinct().OrderByDescending(c => c.Start).ThenByDescending(c => c.End))
			original.Remove(start, end - start).Insert(start, insert);

		var builder = new StringBuilder();
		var usings = root.Externs.Cast<SyntaxNode>().Concat(root.Usings).ToList();
		if (usings.Count > 0)
			builder.Append(Lines(text, usings[0].SpanStart, usings[^1].Span.End, eol)).Append(eol).Append(eol);
		var namespaces = type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().ToList();
		foreach (var ns in namespaces)
		{
			var indent = Indentation(text, ns.NamespaceKeyword.SpanStart);
			if (ns is FileScopedNamespaceDeclarationSyntax)
				builder.Append($"{indent}namespace {ns.Name};").Append(eol).Append(eol);
			else
				builder.Append($"{indent}namespace {ns.Name}").Append(eol).Append(indent).Append('{').Append(eol);
			var inner = ns.Externs.Cast<SyntaxNode>().Concat(ns.Usings).ToList();
			if (inner.Count > 0)
				builder.Append(Lines(text, inner[0].SpanStart, inner[^1].Span.End, eol)).Append(eol).Append(eol);
		}
		foreach (var declaration in chain)
		{
			var indent = Indentation(text, declaration.Keyword.SpanStart);
			var modifiers = declaration.Modifiers.Where(m => !m.IsKind(SyntaxKind.PartialKeyword)).Select(m => m.Text + " ");
			var keyword = declaration is RecordDeclarationSyntax { ClassOrStructKeyword.RawKind: not 0 } record
				? $"record {record.ClassOrStructKeyword.Text}" : declaration.Keyword.Text;
			builder.Append(indent).Append(string.Concat(modifiers)).Append("partial ").Append(keyword).Append(' ')
				.Append(declaration.Identifier.Text).Append(declaration.TypeParameterList?.ToString() ?? "").Append(eol)
				.Append(indent).Append('{').Append(eol);
		}
		for (var i = 0; i < selected.Count; i++)
		{
			var member = selected[i].ToFullString();
			if (i == 0 && BlankLinesEnd(selected[i].GetLeadingTrivia()) is { } end)
				member = member[(end - selected[i].FullSpan.Start)..];
			builder.Append(member);
			if (!member.EndsWith('\n'))
				builder.Append(eol);
		}
		foreach (var declaration in Enumerable.Reverse(chain))
			builder.Append(Indentation(text, declaration.Keyword.SpanStart)).Append('}').Append(eol);
		foreach (var ns in Enumerable.Reverse(namespaces).OfType<NamespaceDeclarationSyntax>())
			builder.Append(Indentation(text, ns.NamespaceKeyword.SpanStart)).Append('}').Append(eol);
		var partText = builder.ToString();
		if (!text.EndsWith('\n'))
			partText = partText[..^eol.Length];

		Verify(text, original.ToString(), partText, typeName, selected, problems);
		return new Result(original.ToString(), partText, moved, madePartial, problems);
	}

	// The full name a selector's type is given by: namespaces and outer types joined with '.'.
	public static string FullName(BaseTypeDeclarationSyntax type) =>
		string.Join(".", type.AncestorsAndSelf().Reverse().Select(n => n switch
		{
			BaseNamespaceDeclarationSyntax ns => ns.Name.ToString(),
			BaseTypeDeclarationSyntax t => t.Identifier.ValueText,
			_ => null,
		}).Where(n => n != null));

	// A selector is a member's name (every overload) or its name with the
	// parameter types as written (`Find(int,ref Vector3)`), whitespace removed.
	private static bool Matches(MemberDeclarationSyntax member, string selector)
	{
		if (Name(member) is not { } names)
			return false;
		var open = selector.IndexOf('(');
		if (open < 0)
			return names.Contains(selector);
		return names.Contains(selector[..open]) && Parameters(member) is { } parameters
			&& parameters.Replace(" ", "") == selector[open..].Replace(" ", "");
	}

	private static string[]? Name(MemberDeclarationSyntax member) => member switch
	{
		MethodDeclarationSyntax m => new[] { m.Identifier.ValueText },
		PropertyDeclarationSyntax p => new[] { p.Identifier.ValueText },
		EventDeclarationSyntax e => new[] { e.Identifier.ValueText },
		IndexerDeclarationSyntax => new[] { "this" },
		OperatorDeclarationSyntax o => new[] { "operator" + o.OperatorToken.ValueText },
		ConversionOperatorDeclarationSyntax c => new[] { c.ImplicitOrExplicitKeyword.ValueText + " operator " + c.Type },
		BaseFieldDeclarationSyntax f => f.Declaration.Variables.Select(v => v.Identifier.ValueText).ToArray(),
		ConstructorDeclarationSyntax c => new[] { c.Identifier.ValueText, ".ctor" },
		DestructorDeclarationSyntax d => new[] { "~" + d.Identifier.ValueText },
		BaseTypeDeclarationSyntax t => new[] { t.Identifier.ValueText },
		DelegateDeclarationSyntax d => new[] { d.Identifier.ValueText },
		_ => null,
	};

	private static string? Parameters(MemberDeclarationSyntax member)
	{
		var list = member switch
		{
			BaseMethodDeclarationSyntax m => m.ParameterList.Parameters,
			IndexerDeclarationSyntax i => i.ParameterList.Parameters,
			_ => (SeparatedSyntaxList<ParameterSyntax>?)null,
		};
		return list == null ? null : "(" + string.Join(",", list.Value.Select(p =>
			string.Concat(p.Modifiers.Select(m => m.Text + " ")) + (p.Type == null ? "" : string.Concat(p.Type.DescendantTokens().Select(t => t.Text))))) + ")";
	}

	private static string Describe(MemberDeclarationSyntax member) => (Name(member)?.FirstOrDefault() ?? member.Kind().ToString()) + (Parameters(member) ?? "");

	private static string? Refusal(MemberDeclarationSyntax member, CompilationUnitSyntax root)
	{
		switch (member)
		{
			case FieldDeclarationSyntax:
				return "a field stays in its file: moving it changes the field order";
			case EventFieldDeclarationSyntax:
				return "a field-like event has a compiler-generated field: moving it changes the field order";
			case PropertyDeclarationSyntax { Initializer: not null }:
			case PropertyDeclarationSyntax { AccessorList: { } accessors } when accessors.Accessors.Any(a => a.Body == null && a.ExpressionBody == null)
				&& !((PropertyDeclarationSyntax)member).Modifiers.Any(m => m.IsKind(SyntaxKind.AbstractKeyword) || m.IsKind(SyntaxKind.ExternKeyword)):
				return "an auto-property has a compiler-generated backing field: moving it changes the field order";
			case BaseTypeDeclarationSyntax or DelegateDeclarationSyntax:
				return "a nested type stays in its file: Unity's MonoScript table lists each file's nested types";
			case ConstructorDeclarationSyntax or DestructorDeclarationSyntax:
				return "constructors and finalizers stay with the fields";
			case IncompleteMemberSyntax or GlobalStatementSyntax:
				return "not a member declaration";
		}
		if (ConditionalDepth(root, member.SpanStart) > 0)
			return "is inside #if, which the part file would not have";
		// Code an #if leaves out is trivia before the next member: it would
		// move without being named.
		if (member.GetLeadingTrivia().Any(t => t.IsDirective || t.IsKind(SyntaxKind.DisabledTextTrivia)))
			return "has preprocessor directives before it (#if, #region ...), which stay where they are; move it by hand";
		var depth = 0;
		var regions = 0;
		foreach (var directive in member.DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsDirective && t.SpanStart >= member.Span.Start))
		{
			depth += directive.Kind() switch { SyntaxKind.IfDirectiveTrivia => 1, SyntaxKind.EndIfDirectiveTrivia => -1, _ => 0 };
			regions += directive.Kind() switch { SyntaxKind.RegionDirectiveTrivia => 1, SyntaxKind.EndRegionDirectiveTrivia => -1, _ => 0 };
			if (depth < 0 || regions < 0)
				break;
		}
		if (depth != 0 || regions != 0)
			return "its text opens or closes an #if or #region it does not close or open itself";
		return null;
	}

	// How many #if blocks are open at a position of the file.
	private static int ConditionalDepth(CompilationUnitSyntax root, int position)
	{
		var depth = 0;
		foreach (var directive in root.DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsDirective && t.SpanStart < position))
			depth += directive.Kind() switch { SyntaxKind.IfDirectiveTrivia => 1, SyntaxKind.EndIfDirectiveTrivia => -1, _ => 0 };
		return depth;
	}

	// The end of the blank lines a leading trivia list starts with (after
	// their last line break), or null when it starts with none.
	private static int? BlankLinesEnd(SyntaxTriviaList leading)
	{
		int? end = null;
		foreach (var trivia in leading)
		{
			if (trivia.IsKind(SyntaxKind.EndOfLineTrivia))
				end = trivia.FullSpan.End;
			else if (!trivia.IsKind(SyntaxKind.WhitespaceTrivia))
				break;
		}
		return end;
	}

	// The whitespace a line starts with.
	private static string Indentation(string text, int position)
	{
		var start = text.LastIndexOf('\n', Math.Max(0, position - 1)) + 1;
		var end = start;
		while (end < text.Length && (text[end] == ' ' || text[end] == '\t'))
			end++;
		return text[start..end];
	}

	// Whole lines from the line of start to the line of end, without the last line break.
	private static string Lines(string text, int start, int end, string eol)
	{
		var first = text.LastIndexOf('\n', Math.Max(0, start - 1)) + 1;
		var last = text.IndexOf('\n', end);
		var lines = last < 0 ? text[first..] : text[first..(last + 1)];
		return lines.EndsWith(eol, StringComparison.Ordinal) ? lines[..^eol.Length] : lines.TrimEnd('\n');
	}

	// Both files parse, the original's type keeps every member that did not
	// move in order and unchanged, and the part has exactly the moved ones.
	private static void Verify(string before, string original, string part, string typeName, List<MemberDeclarationSyntax> selected, List<string> problems)
	{
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var beforeType = CSharpSyntaxTree.ParseText(before, options).GetCompilationUnitRoot().DescendantNodes().OfType<TypeDeclarationSyntax>()
			.Single(t => FullName(t) == typeName);
		foreach (var (label, text, expected) in new[]
		{
			("the original", original, beforeType.Members.Where(m => !selected.Any(s => s.FullSpan == m.FullSpan))),
			("the part", part, (IEnumerable<MemberDeclarationSyntax>)selected),
		})
		{
			var root = CSharpSyntaxTree.ParseText(text, options).GetCompilationUnitRoot();
			if (root.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error) is { } error)
			{
				problems.Add($"{label} would not parse: {error}");
				continue;
			}
			var types = root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(t => FullName(t) == typeName).ToList();
			if (types.Count != 1 || !types[0].Modifiers.Any(SyntaxKind.PartialKeyword)
				|| !types[0].Members.Select(m => m.ToString()).SequenceEqual(expected.Select(m => m.ToString())))
				problems.Add($"{label} would not declare {typeName} as partial with exactly the expected members");
		}
	}
}
