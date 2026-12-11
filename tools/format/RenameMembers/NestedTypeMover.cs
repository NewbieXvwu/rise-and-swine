using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace RenameMembers;

// Moves a nested type out of its declaring type to the top level of the same
// namespace, under a new name, and rewrites every name bound to it (the
// resource IDs note's I2-6: `BasePart.PartType` becomes `LegacyPartType`).
//
// The declaration moves, one indent level shallower, to just after the end
// of the type that declared it, in the same file, so the file list Unity
// compiles does not change. A use is rewritten by the symbol it binds to, in
// code and in crefs: `Outer.Inner` (also as `Derived.Inner`) becomes `New`,
// `Ns.Outer.Inner` becomes `Ns.New`, and a bare `Inner` inside the declaring
// type or a type derived from it becomes `New`. A `using` alias of the type
// keeps its own name; only its target is rewritten. Comments, strings and
// inactive `#if` code are not touched.
//
// The move is refused when:
// - the type is not nested, is generic or nested in a generic type, has more
//   than one declaration, is neither public nor internal (a top-level type
//   has no other accessibility), or the new name is taken in its namespace;
// - the declaration has a directive or a comment in front of it;
// - a use is the argument of `nameof` (its text is observable), binds to candidates only,
//   or is qualified by something other than the type's own namespace;
// - the old or the new name appears in an inactive `#if` branch;
// - the moved declaration names the type itself, in an attribute
//   (`[My(Kind.A)] enum Kind`), its base list or a member: the moved text is
//   copied as it is, and such a name would have to be rewritten and checked
//   where it lands (I2-6's `BasePart.PartType` has none);
// - after the move, any project does not compile, gains a warning, a
//   rewritten name does not bind to the moved type, the moved type differs
//   from the old one in kind, accessibility, attributes, base type or members,
//   or any other identifier binds to a different symbol than before (the old
//   type under its new name counting as the same).
public static class NestedTypeMover
{
	public sealed record Result(Dictionary<string, string> Outputs, List<string> Problems, List<string> Applied);

	public static Result Apply(IReadOnlyList<Project> projects, string metadataName, string newName)
	{
		var problems = new List<string>();
		var applied = new List<string>();
		var outputs = new Dictionary<string, string>();
		if (!SyntaxFacts.IsValidIdentifier(newName) || SyntaxFacts.GetKeywordKind(newName) != SyntaxKind.None)
		{
			problems.Add($"`{newName}` is not an identifier");
			return new Result(outputs, problems, applied);
		}
		var before = MemberRenamer.Compile(projects);
		foreach (var (name, compilation) in before)
		{
			foreach (var error in compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(5))
				problems.Add($"{name} does not compile before the move: {error}");
		}
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);

		var owners = before.Where(c => c.Value.GetTypeByMetadataName(metadataName) is { } t
			&& SymbolEqualityComparer.Default.Equals(t.ContainingAssembly, c.Value.Assembly)).Select(c => c.Key).ToList();
		if (owners.Count != 1)
		{
			problems.Add(owners.Count == 0 ? $"no project declares {metadataName}" : $"{metadataName} is declared in {string.Join(", ", owners)}");
			return new Result(outputs, problems, applied);
		}
		var owner = owners[0];
		var target = before[owner].GetTypeByMetadataName(metadataName)!;
		var outer = target.ContainingType;
		if (outer == null)
			problems.Add($"{metadataName} is not a nested type");
		else if (target.IsGenericType || outer.IsGenericType || outer.ContainingType != null)
			problems.Add($"{metadataName} is generic, nested in a generic type or nested more than one level deep");
		else if (target.DeclaringSyntaxReferences.Length != 1 || outer.DeclaringSyntaxReferences.Length != 1)
			problems.Add($"{metadataName} or the type declaring it has more than one declaration");
		else if (target.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal))
			problems.Add($"{metadataName} is {target.DeclaredAccessibility}, which a top-level type cannot be");
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);
		var ns = target.ContainingNamespace;
		var newMetadataName = ns.IsGlobalNamespace ? newName : ns.ToDisplayString() + "." + newName;
		foreach (var (name, compilation) in before)
		{
			if (compilation.GetTypeByMetadataName(newMetadataName) is { } taken)
				problems.Add($"{newMetadataName} already exists in {name} ({taken.ContainingAssembly.Name})");
		}
		if (outer!.GetTypeMembers(newName).Length > 0)
			problems.Add($"{outer.ToDisplayString()} already has a member type {newName}");
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);

		string TargetId(INamedTypeSymbol type) => type.ContainingAssembly.Name + " " + type.OriginalDefinition.GetDocumentationCommentId();
		var targetId = TargetId(target);
		bool IsTarget(ISymbol? symbol) => symbol is INamedTypeSymbol named && named.ContainingAssembly != null && TargetId(named) == targetId;

		// The declaration: whole lines, from its first token (an attribute
		// included) to the end of the line of its last.
		var declaration = (BaseTypeDeclarationSyntax)target.DeclaringSyntaxReferences[0].GetSyntax();
		var outerDeclaration = (TypeDeclarationSyntax)outer.DeclaringSyntaxReferences[0].GetSyntax();
		var declarationTree = declaration.SyntaxTree;
		var declarationText = declarationTree.GetText();
		if (declaration.GetLeadingTrivia().Any(t => !t.IsKind(SyntaxKind.WhitespaceTrivia) && !t.IsKind(SyntaxKind.EndOfLineTrivia)))
			problems.Add($"{Where(declaration.GetFirstToken())}: the declaration of {metadataName} has a comment or directive in front of it; move it by hand");
		var firstLine = declarationText.Lines.GetLineFromPosition(declaration.SpanStart);
		var lastLine = declarationText.Lines.GetLineFromPosition(declaration.Span.End);
		var outerLastLine = declarationText.Lines.GetLineFromPosition(outerDeclaration.Span.End);
		if (declarationText.ToString(TextSpan.FromBounds(firstLine.Start, declaration.SpanStart)).Trim(' ', '\t').Length > 0
			|| declarationText.ToString(TextSpan.FromBounds(declaration.Span.End, lastLine.End)).Trim(' ', '\t').Length > 0
			|| declarationText.ToString(TextSpan.FromBounds(outerDeclaration.Span.End, outerLastLine.End)).Trim(' ', '\t').Length > 0)
			problems.Add($"{Where(declaration.GetFirstToken())}: the declaration of {metadataName} or the end of {outer.Name} shares a line with other code");
		// One blank line goes with it: the one after it, or else the one before.
		var removedFirst = firstLine.LineNumber;
		var removedLast = lastLine.LineNumber;
		bool Blank(int line) => line >= 0 && line < declarationText.Lines.Count && declarationText.Lines[line].ToString().Trim(' ', '\t').Length == 0;
		if (Blank(removedLast + 1))
			removedLast++;
		else if (Blank(removedFirst - 1))
			removedFirst--;
		var removed = TextSpan.FromBounds(declarationText.Lines[removedFirst].Start, declarationText.Lines[removedLast].EndIncludingLineBreak);
		var lineBreak = declarationText.ToString(TextSpan.FromBounds(lastLine.End, lastLine.EndIncludingLineBreak));
		if (lineBreak.Length == 0)
			lineBreak = "\n";

		// Every use, by tree: the span of the node to replace and its new text.
		var edits = new Dictionary<SyntaxTree, List<(TextSpan Span, string Text, int NameOffset)>>();
		var inactiveNames = new HashSet<string>(StringComparer.Ordinal) { target.Name, newName };
		var uses = 0;
		foreach (var project in projects)
		{
			var compilation = before[project.Name];
			foreach (var tree in project.Trees)
			{
				var model = compilation.GetSemanticModel(tree);
				var root = tree.GetRoot();
				foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
				{
					if (SyntaxFactory.ParseTokens(trivia.ToString()).Any(t => t.IsKind(SyntaxKind.IdentifierToken) && inactiveNames.Contains(t.ValueText)))
						problems.Add($"{tree.FilePath}:{trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: `{target.Name}` or `{newName}` appears in an inactive #if branch; move it by hand with that branch active");
				}
				foreach (var simple in root.DescendantNodes(descendIntoTrivia: true).OfType<SimpleNameSyntax>())
				{
					if (simple.Identifier.ValueText != target.Name)
						continue;
					var info = model.GetSymbolInfo(simple);
					if (info.Symbol == null && info.CandidateSymbols.Any(IsTarget))
					{
						problems.Add($"{Where(simple.Identifier)}: `{target.Name}` binds to candidates only ({info.CandidateReason})");
						continue;
					}
					if (!IsTarget(info.Symbol))
						continue;
					if (simple is GenericNameSyntax)
					{
						problems.Add($"{Where(simple.Identifier)}: `{target.Name}` has type arguments");
						continue;
					}
					// The node the use replaces, and what qualifies the declaring type in it.
					SyntaxNode replaced = simple;
					SyntaxNode? qualifier = null;
					var problem = (string?)null;
					switch (simple.Parent)
					{
						case QualifiedNameSyntax qualified when qualified.Right == simple:
							replaced = qualified;
							problem = Qualifier(qualified.Left, model, out qualifier);
							break;
						case MemberAccessExpressionSyntax access when access.Name == simple:
							replaced = access;
							problem = Qualifier(access.Expression, model, out qualifier);
							break;
						case NameMemberCrefSyntax { Parent: QualifiedCrefSyntax cref } member when member.Name == simple && cref.Member == member:
							replaced = cref;
							problem = Qualifier(cref.Container, model, out qualifier);
							break;
						case AliasQualifiedNameSyntax:
							problem = "is alias-qualified";
							break;
					}
					// `nameof(Outer.Inner)` is the type's name; `nameof(Outer.Inner.Member)` is not.
					if (problem == null && replaced.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax
						{ Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } call } } && model.GetSymbolInfo(call).Symbol == null)
						problem = "is the argument of nameof, so its spelling is observable";
					if (problem == null && qualifier != null && !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(qualifier).Symbol, ns))
						problem = $"is qualified by `{qualifier}`, which is not {ns.ToDisplayString()}";
					if (problem != null)
					{
						problems.Add($"{Where(simple.Identifier)}: `{replaced}` {problem}");
						continue;
					}
					var prefix = qualifier == null ? "" : qualifier + ".";
					if (!edits.TryGetValue(tree, out var list))
						edits[tree] = list = new List<(TextSpan, string, int)>();
					list.Add((replaced.Span, prefix + newName, prefix.Length));
					uses++;
				}
			}
		}
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);
		foreach (var (tree, list) in edits)
		{
			// A use is never inside another (a type name has no type name in it),
			// and none may be inside the moved declaration.
			list.Sort((a, b) => a.Span.Start.CompareTo(b.Span.Start));
			for (var i = 1; i < list.Count; i++)
			{
				if (list[i].Span.Start < list[i - 1].Span.End)
					problems.Add($"{tree.FilePath}: two uses overlap at {list[i].Span}");
			}
			if (tree == declarationTree && list.Any(e => removed.OverlapsWith(e.Span)))
				problems.Add($"{tree.FilePath}: the declaration of {metadataName} names itself (in an attribute, its base list or a member); move it by hand");
		}
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);

		// The moved declaration: one tab shallower, under its new name.
		var moved = new System.Text.StringBuilder();
		for (var line = firstLine.LineNumber; line <= lastLine.LineNumber; line++)
		{
			var text = declarationText.Lines[line].ToString();
			if (declarationText.Lines[line].Span.Contains(declaration.Identifier.Span))
			{
				var column = declaration.Identifier.SpanStart - declarationText.Lines[line].Start;
				text = text[..column] + newName + text[(column + declaration.Identifier.Span.Length)..];
			}
			if (text.Trim(' ', '\t').Length > 0)
			{
				if (!text.StartsWith('\t'))
				{
					problems.Add($"{declarationTree.FilePath}:{line + 1}: the declaration is not indented with tabs");
					break;
				}
				text = text[1..];
			}
			moved.Append(text).Append(declarationText.ToString(TextSpan.FromBounds(declarationText.Lines[line].End, declarationText.Lines[line].EndIncludingLineBreak)) is { Length: > 0 } end ? end : lineBreak);
		}
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);
		var insertAt = outerLastLine.EndIncludingLineBreak;
		var insertion = (outerLastLine.EndIncludingLineBreak == outerLastLine.End ? lineBreak : "") + lineBreak + moved;

		// The new trees, with where each rewritten name and the declaration are now.
		var renamed = new Dictionary<SyntaxTree, SyntaxTree>();
		var newSpans = new Dictionary<SyntaxTree, List<(TextSpan Span, int NameOffset, bool Declaration)>>();
		foreach (var tree in edits.Keys.Append(declarationTree).Distinct())
		{
			var changes = edits.GetValueOrDefault(tree, new()).Select(e => (Change: new TextChange(e.Span, e.Text), e.NameOffset, Declaration: false)).ToList();
			if (tree == declarationTree)
			{
				changes.Add((new TextChange(removed, ""), 0, false));
				changes.Add((new TextChange(new TextSpan(insertAt, 0), insertion), 0, true));
			}
			changes.Sort((a, b) => a.Change.Span.Start.CompareTo(b.Change.Span.Start));
			var spans = new List<(TextSpan, int, bool)>();
			var shift = 0;
			foreach (var (change, offset, isDeclaration) in changes)
			{
				var start = change.Span.Start + shift;
				if (change.NewText!.Length > 0)
					spans.Add((new TextSpan(start, change.NewText.Length), offset, isDeclaration));
				shift += change.NewText.Length - change.Span.Length;
			}
			renamed[tree] = tree.WithChangedText(tree.GetText().WithChanges(changes.Select(c => c.Change)));
			newSpans[tree] = spans;
		}
		SyntaxTree Renamed(SyntaxTree tree) => renamed.TryGetValue(tree, out var changed) ? changed : tree;
		var after = MemberRenamer.Compile(projects, Renamed);

		var moverType = after[owner].GetTypeByMetadataName(newMetadataName);
		if (moverType == null || moverType.ContainingType != null)
		{
			problems.Add($"{owner} has no top-level {newMetadataName} after the move");
			return new Result(outputs, problems, applied);
		}
		problems.AddRange(CompareTypes(target, moverType));
		var newId = TargetId(moverType);
		foreach (var project in projects)
		{
			var oldCompilation = before[project.Name];
			var newCompilation = after[project.Name];
			foreach (var error in newCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(10))
				problems.Add($"{project.Name}: after the move: {error}");
			var oldWarnings = WarningCounts(oldCompilation);
			foreach (var (key, count) in WarningCounts(newCompilation).Where(w => w.Value > oldWarnings.GetValueOrDefault(w.Key)))
				problems.Add($"{project.Name}: new warning after the move: {key} ({oldWarnings.GetValueOrDefault(key)} → {count})");
			foreach (var tree in project.Trees)
			{
				var newTree = Renamed(tree);
				var newModel = newCompilation.GetSemanticModel(newTree);
				var spans = newSpans.GetValueOrDefault(tree, new());
				// Every rewritten name binds to the moved type.
				foreach (var (span, offset, isDeclaration) in spans.Where(s => !s.Declaration))
				{
					var token = newTree.GetRoot().FindToken(span.Start + offset, findInsideTrivia: true);
					var bound = token.Parent is SimpleNameSyntax name ? newModel.GetSymbolInfo(name).Symbol : null;
					if (!(bound is INamedTypeSymbol named && named.ContainingAssembly != null && TargetId(named) == newId))
						problems.Add($"{tree.FilePath}:{newTree.GetText().Lines.GetLineFromPosition(span.Start).LineNumber + 1}: `{newTree.GetText().ToString(span)}` binds to {bound?.ToDisplayString() ?? "nothing"}, not the moved type");
				}
				var oldExcluded = edits.GetValueOrDefault(tree, new()).Select(e => e.Span).ToList();
				if (tree == declarationTree)
					oldExcluded.Add(removed);
				problems.AddRange(CompareBindings(tree, oldCompilation.GetSemanticModel(tree), oldExcluded, newTree, newModel,
					spans.Select(s => s.Span).ToList(), Regex.Escape(target.ToDisplayString()), newMetadataName));
			}
		}
		if (problems.Count == 0)
		{
			foreach (var (tree, newTree) in renamed)
				outputs[tree.FilePath] = newTree.GetText().ToString();
			applied.Add($"{metadataName} → {newMetadataName}: declaration moved in {declarationTree.FilePath}, {uses} uses in {edits.Count} files");
		}
		return new Result(outputs, problems, applied);
	}

	// Why the qualifier of a use cannot be rewritten, or null; `qualifier` is
	// what qualifies the declaring type (null when nothing does).
	private static string? Qualifier(SyntaxNode left, SemanticModel model, out SyntaxNode? qualifier)
	{
		qualifier = null;
		if (model.GetSymbolInfo(left).Symbol is not INamedTypeSymbol)
			return "is not qualified by a type";
		switch (left)
		{
			case IdentifierNameSyntax:
				return null;
			case QualifiedNameSyntax q:
				qualifier = q.Left;
				return null;
			case MemberAccessExpressionSyntax m:
				qualifier = m.Expression;
				return null;
			case QualifiedCrefSyntax c:
				qualifier = c.Container;
				return null;
			default:
				return $"is qualified by `{left}`, which the tool does not rewrite";
		}
	}

	// The moved type must be the old one under its new name.
	private static IEnumerable<string> CompareTypes(INamedTypeSymbol before, INamedTypeSymbol after)
	{
		if (before.TypeKind != after.TypeKind || before.DeclaredAccessibility != after.DeclaredAccessibility
			|| before.IsStatic != after.IsStatic || before.IsAbstract != after.IsAbstract || before.IsSealed != after.IsSealed)
			yield return $"the moved type is {after.DeclaredAccessibility} {after.TypeKind}, was {before.DeclaredAccessibility} {before.TypeKind}";
		if (before.BaseType?.ToDisplayString() != after.BaseType?.ToDisplayString()
			|| before.EnumUnderlyingType?.ToDisplayString() != after.EnumUnderlyingType?.ToDisplayString())
			yield return "the moved type has another base or underlying type";
		static string Attributes(ISymbol s) => string.Join(", ", s.GetAttributes().Select(a => a.ToString()));
		if (Attributes(before) != Attributes(after))
			yield return $"the moved type's attributes changed: [{Attributes(before)}] → [{Attributes(after)}]";
		static List<string> Members(INamedTypeSymbol t) => t.GetMembers().Select(m => m switch
		{
			IFieldSymbol f => $"{f.DeclaredAccessibility} {f.Name} = {(f.HasConstantValue ? f.ConstantValue : "")} [{Attributes(f)}]",
			_ => $"{m.Kind} {m.DeclaredAccessibility} {m.Name}",
		}).ToList();
		var oldMembers = Members(before);
		var newMembers = Members(after);
		if (!oldMembers.SequenceEqual(newMembers))
			yield return $"the moved type's members changed: first difference at {oldMembers.Zip(newMembers).TakeWhile(p => p.First == p.Second).Count()}";
	}

	private static Dictionary<string, int> WarningCounts(CSharpCompilation compilation) =>
		compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Warning)
			.GroupBy(d => $"{d.Id} {d.Location.GetLineSpan().Path}")
			.ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

	// Every identifier outside the rewritten and moved text binds to the same
	// symbol before and after, the old type's name in a symbol's description
	// read as the new one. Locals and parameters are compared by the position
	// of their declaring identifier among the compared identifiers.
	private static IEnumerable<string> CompareBindings(SyntaxTree oldTree, SemanticModel oldModel, List<TextSpan> oldExcluded,
		SyntaxTree newTree, SemanticModel newModel, List<TextSpan> newExcluded, string oldName, string newName)
	{
		var oldTokens = Identifiers(oldTree, oldExcluded);
		var newTokens = Identifiers(newTree, newExcluded);
		if (oldTokens.Count != newTokens.Count)
		{
			yield return $"{oldTree.FilePath}: the number of identifiers outside the rewritten text changed ({oldTokens.Count} → {newTokens.Count})";
			yield break;
		}
		var rename = new Regex(oldName + @"(?![\w])");
		var oldIndex = Index(oldTokens);
		var newIndex = Index(newTokens);
		for (var i = 0; i < oldTokens.Count; i++)
		{
			var expected = rename.Replace(Key(Bound(oldTokens[i], oldModel), oldTree, oldIndex), newName);
			var actual = Key(Bound(newTokens[i], newModel), newTree, newIndex);
			if (oldTokens[i].ValueText != newTokens[i].ValueText || expected != actual)
				yield return $"{oldTree.FilePath}:{oldTokens[i].GetLocation().GetLineSpan().StartLinePosition.Line + 1}: `{oldTokens[i].ValueText}` bound to {expected}, now `{newTokens[i].ValueText}` to {actual}";
		}
	}

	private static List<SyntaxToken> Identifiers(SyntaxTree tree, List<TextSpan> excluded) =>
		tree.GetRoot().DescendantTokens(descendIntoTrivia: true)
			.Where(t => t.IsKind(SyntaxKind.IdentifierToken) && !excluded.Any(s => s.Contains(t.Span)))
			.ToList();

	private static Dictionary<int, int> Index(List<SyntaxToken> tokens)
	{
		var index = new Dictionary<int, int>();
		for (var i = 0; i < tokens.Count; i++)
			index[tokens[i].SpanStart] = i;
		return index;
	}

	private static ISymbol? Bound(SyntaxToken token, SemanticModel model)
	{
		var parent = token.Parent;
		if (parent is SimpleNameSyntax)
		{
			var info = model.GetSymbolInfo(parent);
			return info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
		}
		return parent == null ? null : model.GetDeclaredSymbol(parent);
	}

	private static string Key(ISymbol? symbol, SyntaxTree tree, Dictionary<int, int> index)
	{
		if (symbol == null)
			return "nothing";
		if (symbol is ILocalSymbol or IParameterSymbol or IRangeVariableSymbol or ILabelSymbol)
		{
			var reference = symbol.DeclaringSyntaxReferences.FirstOrDefault(r => r.SyntaxTree == tree);
			if (reference != null)
			{
				var identifier = reference.GetSyntax().ChildTokens().FirstOrDefault(t => t.IsKind(SyntaxKind.IdentifierToken));
				if (index.TryGetValue(identifier.SpanStart, out var position))
					return $"{symbol.Kind} declared at identifier {position}";
			}
		}
		return $"{symbol.Kind} {symbol.ContainingAssembly?.Name} {symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)} {symbol.OriginalDefinition.GetDocumentationCommentId()}";
	}

	private static string Where(SyntaxToken token)
	{
		var span = token.GetLocation().GetLineSpan();
		return $"{span.Path}:{span.StartLinePosition.Line + 1}";
	}
}
