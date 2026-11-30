using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace RenameLocals;

// A local variable declared in a member: the symbol, its declaring identifier
// token and where it is.
public sealed record LocalInfo(ILocalSymbol Symbol, SyntaxToken Identifier, string Member, int Line, string Kind);

// Renames local variables in one syntax tree of a compilation, or says why not.
//
// Only locals are renamed: declarations, `foreach`, `catch`, `out var`,
// pattern and deconstruction variables, `using` and `for` variables, also in
// lambdas and local functions. Parameters, fields, members, labels and query
// range variables are never found, so they cannot be renamed. Only identifier
// tokens bound to the local change; comments, strings and inactive `#if` code
// do not.
//
// A rename is refused when:
// - the new name is not a lowercase-initial identifier, or is a keyword or a
//   contextual keyword;
// - a symbol of that name is visible where the local is declared or used
//   (another local, a parameter, a field or other member, a type), so the new
//   name would collide or shadow;
// - the local's spelling is observable: an inferred anonymous-type member or
//   tuple element name, `nameof(local)`, or an argument for a parameter that a
//   [CallerArgumentExpression] parameter captures;
// - the old or the new name appears in an inactive `#if` branch of the member
//   (the rename could not follow there, or would collide there);
// - after all renames of the file, it does not compile, or any identifier in
//   it binds to a different symbol than before.
public static class Renamer
{
	public static List<LocalInfo> Locals(SyntaxTree tree, SemanticModel model)
	{
		var found = new List<LocalInfo>();
		foreach (var node in tree.GetRoot().DescendantNodes())
		{
			var (identifier, kind) = node switch
			{
				VariableDeclaratorSyntax declarator when declarator.Parent?.Parent is LocalDeclarationStatementSyntax
					or ForStatementSyntax or UsingStatementSyntax or FixedStatementSyntax => (declarator.Identifier, "local"),
				ForEachStatementSyntax forEach => (forEach.Identifier, "foreach"),
				CatchDeclarationSyntax { Identifier.RawKind: not 0 } catchDeclaration => (catchDeclaration.Identifier, "catch"),
				SingleVariableDesignationSyntax designation => (designation.Identifier, "designation"),
				_ => (default(SyntaxToken), ""),
			};
			if (kind.Length == 0 || identifier.ValueText.Length == 0)
				continue;
			if (model.GetDeclaredSymbol(node) is not ILocalSymbol local)
				continue;
			var member = MemberKey.Of(node);
			if (member == null)
				continue;
			found.Add(new LocalInfo(local, identifier, member, identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1, kind));
		}
		return found;
	}

	public sealed record Result(string? NewText, List<string> Problems, List<string> Applied);

	public static Result Apply(CSharpCompilation compilation, SyntaxTree tree, IReadOnlyList<Rename> renames)
	{
		var problems = new List<string>();
		var applied = new List<string>();
		var model = compilation.GetSemanticModel(tree);
		var root = tree.GetRoot();
		var locals = Locals(tree, model);
		var edits = new Dictionary<int, (SyntaxToken Token, string Name)>();
		foreach (var rename in renames)
		{
			var where = $"{rename.File}: {rename.Member}: {rename.Old} → {rename.New}";
			var invalid = RenameMapping.Check(rename);
			if (invalid != null)
			{
				problems.Add(invalid);
				continue;
			}
			var candidates = locals.Where(l => l.Member == rename.Member && l.Symbol.Name == rename.Old
				&& (rename.Line == null || l.Line == rename.Line)).ToList();
			if (candidates.Count == 0)
			{
				var there = locals.Where(l => l.Member == rename.Member).Select(l => $"{l.Symbol.Name} (line {l.Line})").ToList();
				problems.Add($"{where}: no such local; the member's locals are: {(there.Count == 0 ? "none (is the member key right?)" : string.Join(", ", there))}");
				continue;
			}
			if (candidates.Count > 1)
			{
				problems.Add($"{where}: {candidates.Count} locals have that name; give \"line\": one of {string.Join(", ", candidates.Select(c => c.Line))}");
				continue;
			}
			var target = candidates[0];
			List<SyntaxToken>? tokens = null;
			var problem = CheckName(rename.Old, rename.New)
				?? CheckInactive(target, rename)
				?? CheckUses(target, rename.New, root, model, out tokens);
			if (problem != null)
			{
				problems.Add($"{where} (line {target.Line}): {problem}");
				continue;
			}
			foreach (var token in tokens!)
			{
				if (edits.TryGetValue(token.SpanStart, out var existing) && existing.Name != rename.New)
					problems.Add($"{where}: line {token.GetLocation().GetLineSpan().StartLinePosition.Line + 1} is renamed twice");
				edits[token.SpanStart] = (token, rename.New);
			}
			applied.Add($"{rename.File}:{target.Line}: {rename.Member}: {rename.Old} → {rename.New} ({tokens!.Count - 1} uses)");
		}
		if (problems.Count > 0 || edits.Count == 0)
			return new Result(null, problems, applied);

		var text = tree.GetText().WithChanges(edits.Values.Select(e => new TextChange(e.Token.Span, e.Name)));
		var newTree = tree.WithChangedText(text);
		var newCompilation = compilation.ReplaceSyntaxTree(tree, newTree);
		var errors = newCompilation.GetSemanticModel(newTree).GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
		if (errors.Count > 0)
		{
			problems.AddRange(errors.Take(10).Select(e => $"{renames[0].File}: after the renames: {e}"));
			return new Result(null, problems, applied);
		}
		problems.AddRange(CompareBindings(tree, model, newTree, newCompilation.GetSemanticModel(newTree), renames[0].File));
		return new Result(problems.Count == 0 ? text.ToString() : null, problems, applied);
	}

	private static string? CheckName(string oldName, string newName)
	{
		if (newName == oldName)
			return "the new name is the old one";
		if (!SyntaxFacts.IsValidIdentifier(newName) || newName.StartsWith('@'))
			return "the new name is not an identifier";
		if (SyntaxFacts.GetKeywordKind(newName) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(newName) != SyntaxKind.None)
			return "the new name is a C# keyword or contextual keyword";
		if (!char.IsLower(newName[0]))
			return "a local's name starts with a lowercase letter (camelCase)";
		return null;
	}

	private static string? CheckInactive(LocalInfo target, Rename rename)
	{
		var member = target.Identifier.Parent!.AncestorsAndSelf()
			.LastOrDefault(a => MemberKey.Of(a) == target.Member && a is MemberDeclarationSyntax or AccessorDeclarationSyntax);
		if (member == null)
			return null;
		foreach (var trivia in member.DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
		{
			foreach (var token in SyntaxFactory.ParseTokens(trivia.ToString()))
			{
				if (token.IsKind(SyntaxKind.IdentifierToken) && (token.ValueText == rename.Old || token.ValueText == rename.New))
				{
					var line = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
					return $"`{token.ValueText}` appears in an inactive #if branch of the member (from line {line}); rename it by hand with that branch active";
				}
			}
		}
		return null;
	}

	// The declaration and every use of the local, or why the new name cannot be used.
	private static string? CheckUses(LocalInfo target, string newName, SyntaxNode root, SemanticModel model, out List<SyntaxToken>? tokens)
	{
		tokens = new List<SyntaxToken> { target.Identifier };
		foreach (var name in root.DescendantNodes().OfType<IdentifierNameSyntax>())
		{
			if (name.Identifier.ValueText != target.Symbol.Name
				|| !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name).Symbol, target.Symbol))
				continue;
			var observable = Observable(name, model);
			if (observable != null)
			{
				tokens = null;
				return $"line {name.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {observable}";
			}
			tokens.Add(name.Identifier);
		}
		foreach (var token in tokens)
		{
			var visible = model.LookupSymbols(token.SpanStart, name: newName);
			if (visible.Length > 0)
			{
				var symbol = visible[0];
				var line = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
				tokens = null;
				return $"line {line}: `{newName}` would collide with or shadow the {symbol.Kind.ToString().ToLowerInvariant()} {symbol.ToDisplayString()}";
			}
		}
		return null;
	}

	// Why this use of the local makes its name observable, or null.
	private static string? Observable(IdentifierNameSyntax name, SemanticModel model)
	{
		if (name.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null })
			return "it names an anonymous-type member (`new { local }`)";
		if (name.Parent is ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax })
			return "it names a tuple element (`(local, ...)`)";
		foreach (var ancestor in name.Ancestors())
		{
			if (ancestor is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } nameofCall
				&& model.GetSymbolInfo(nameofCall).Symbol == null)
				return "it is used in nameof";
			if (ancestor is ArgumentSyntax argument && model.GetOperation(argument) is IArgumentOperation { Parameter: { } parameter }
				&& parameter.ContainingSymbol is IMethodSymbol method
				&& method.Parameters.Any(p => p.GetAttributes().Any(a =>
					a.AttributeClass?.Name == "CallerArgumentExpressionAttribute"
					&& a.ConstructorArguments.FirstOrDefault().Value as string == parameter.Name)))
				return $"its text is captured by [CallerArgumentExpression] of {method.ToDisplayString()}";
			if (ancestor is MemberDeclarationSyntax)
				break;
		}
		return null;
	}

	// Every identifier binds to the same symbol before and after; locals and
	// parameters of this tree are compared by the position of their declaring
	// token in the token stream, which a rename does not move.
	private static IEnumerable<string> CompareBindings(SyntaxTree oldTree, SemanticModel oldModel, SyntaxTree newTree, SemanticModel newModel, string file)
	{
		var oldTokens = oldTree.GetRoot().DescendantTokens().ToList();
		var newTokens = newTree.GetRoot().DescendantTokens().ToList();
		if (oldTokens.Count != newTokens.Count)
		{
			yield return $"{file}: the token count changed";
			yield break;
		}
		var oldIndex = Index(oldTokens);
		var newIndex = Index(newTokens);
		for (var i = 0; i < oldTokens.Count; i++)
		{
			if (!oldTokens[i].IsKind(SyntaxKind.IdentifierToken))
				continue;
			var before = Key(Bound(oldTokens[i], oldModel), oldTree, oldIndex);
			var after = Key(Bound(newTokens[i], newModel), newTree, newIndex);
			if (before != after)
				yield return $"{file}:{oldTokens[i].GetLocation().GetLineSpan().StartLinePosition.Line + 1}: `{oldTokens[i].ValueText}` bound to {before}, now to {after}";
		}
	}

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
					return $"{symbol.Kind} declared at token {position}";
			}
		}
		return $"{symbol.Kind} {symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}";
	}
}
