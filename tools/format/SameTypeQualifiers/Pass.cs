using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SameTypeQualifiers;

// One assembly in one configuration: what a qualifier binds to depends on both.
public sealed record Unit(string Configuration, CSharpCompilation Compilation);

// A qualifier found in some configuration: `BasePart.` in `BasePart.Direction`.
// Start is where the qualifier starts, Removed the text the rewrite deletes (the
// qualifier, the dot and the whitespace around it), Name the name that stays.
public sealed class Site(string file, int line, int start, TextSpan removed, string qualifier, string name)
{
	public string File { get; } = file;
	public int Line { get; } = line;
	public int Start { get; } = start;
	public TextSpan Removed { get; } = removed;
	public string Qualifier { get; } = qualifier;
	public string Name { get; } = name;

	public string? Left { get; set; }

	// The longer qualifier this one goes with: `A.` in `A.B.X` when `A.B.` goes.
	public Site? Within { get; set; }
}

public sealed record Result(List<Site> Sites, Dictionary<string, string> Texts, List<string> Problems);

// Drops a type's own name in front of its members and nested types where the
// shortened name binds to the same symbol in every configuration that compiles
// the site. See Program for the rules.
public static class Pass
{
	public const string ThirdParty = "Assets/Scripts/Assembly-CSharp/";

	// compile turns the texts of every file (repository-relative path -> text)
	// into the units that compile the given files; pathOf names a file's tree.
	public static Result Run(Func<IReadOnlyDictionary<string, string>, List<Unit>> compile, IReadOnlyDictionary<string, string> texts,
		IReadOnlyCollection<string> files, Func<string, string> pathOf)
	{
		var problems = new List<string>();
		var wanted = files.Where(f => !f.StartsWith(ThirdParty, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
		problems.AddRange(files.Where(f => !wanted.Contains(f)).Select(f => $"{f}: third-party code is never rewritten"));
		var units = compile(texts);
		var byPath = wanted.ToDictionary(pathOf, f => f, StringComparer.Ordinal);
		// The trees of each file, one per configuration that compiles it.
		var trees = new Dictionary<string, List<(Unit Unit, SyntaxTree Tree)>>(StringComparer.Ordinal);
		foreach (var unit in units)
		{
			foreach (var tree in unit.Compilation.SyntaxTrees)
			{
				if (byPath.TryGetValue(tree.FilePath, out var file))
					(trees.TryGetValue(file, out var list) ? list : trees[file] = new()).Add((unit, tree));
			}
		}
		problems.AddRange(wanted.Where(f => !trees.ContainsKey(f)).Select(f => $"{f}: no assembly compiles this file"));
		var used = units.Where(u => u.Compilation.SyntaxTrees.Any(t => byPath.ContainsKey(t.FilePath))).ToList();
		problems.AddRange(Errors(used).Select(e => $"{e.Unit.Configuration} {e.Unit.Compilation.AssemblyName}: does not compile here ({e.Errors.Count} errors, first: {e.Errors[0]}); the semantic model cannot be trusted"));
		if (problems.Count > 0)
			return new(new(), new(), problems);

		// Every qualifier any configuration finds, with the reasons it is left.
		var sites = new Dictionary<(string File, TextSpan Removed), Site>();
		var found = new HashSet<(string File, TextSpan Removed, string Configuration)>();
		foreach (var (file, list) in trees.OrderBy(p => p.Key, StringComparer.Ordinal))
		{
			foreach (var (unit, tree) in list)
			{
				var model = unit.Compilation.GetSemanticModel(tree);
				foreach (var (site, foundReason) in Find(model, file))
				{
					var reason = foundReason;
					var key = (file, site.Removed);
					if (!sites.TryGetValue(key, out var known))
						sites[key] = known = site;
					found.Add((file, site.Removed, unit.Configuration));
					if (reason != null)
						known.Left ??= reason;
				}
			}
		}
		// A configuration that compiles the file but not the site, though the
		// site is in its active code, sees different syntax there.
		foreach (var site in sites.Values.Where(s => s.Left == null))
		{
			foreach (var (unit, tree) in trees[site.File])
			{
				if (!found.Contains((site.File, site.Removed, unit.Configuration)) && !Inactive(tree, site.Start))
					site.Left = $"not the same qualifier in {unit.Configuration}";
			}
		}
		// Rewrite, compile every configuration again and compare what each
		// shortened name binds to; leave the sites that differ and try again.
		// A qualifier inside a longer one that goes, `A.` in `A.B.X` when `A.B.`
		// goes, goes with it; if the longer one is left, the shorter one is
		// tried on its own in the next round.
		var outputs = new Dictionary<string, string>(StringComparer.Ordinal);
		for (var round = 0; ; round++)
		{
			var active = new List<Site>();
			foreach (var site in sites.Values.Where(s => s.Left == null).OrderByDescending(s => s.Removed.Length).ThenBy(s => s.Start))
			{
				site.Within = active.FirstOrDefault(a => a.File == site.File && a.Removed.Contains(site.Removed));
				if (site.Within == null)
					active.Add(site);
			}
			var edited = new Dictionary<string, string>(texts, StringComparer.Ordinal);
			outputs.Clear();
			foreach (var group in active.GroupBy(s => s.File))
			{
				var text = SourceText.From(texts[group.Key]);
				outputs[group.Key] = edited[group.Key] = text.WithChanges(group.Select(s => new TextChange(s.Removed, ""))).ToString();
			}
			if (active.Count == 0)
				break;
			var failed = Verify(compile(edited), trees, byPath, active, problems);
			if (problems.Count > 0 || failed == 0)
				break;
			if (round == 4)
			{
				problems.Add("the rewrite still changes bindings after five rounds");
				break;
			}
		}
		return new(sites.Values.OrderBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Start).ThenBy(s => s.Removed.End).ToList(), outputs, problems);
	}

	// Every qualifier in front of a member access or qualified name in active
	// code that names the type containing the site or one enclosing it, with
	// the reason to leave it, if any.
	private static IEnumerable<(Site Site, string? Reason)> Find(SemanticModel model, string file)
	{
		foreach (var node in model.SyntaxTree.GetRoot().DescendantNodes())
		{
			var (qualifier, dot, name) = node switch
			{
				MemberAccessExpressionSyntax access when access.IsKind(SyntaxKind.SimpleMemberAccessExpression) && IsName(access.Expression)
					=> (access.Expression, access.OperatorToken, access.Name),
				QualifiedNameSyntax qualified => ((ExpressionSyntax)qualified.Left, qualified.DotToken, qualified.Right),
				_ => (null, default, null),
			};
			if (qualifier == null || name == null)
				continue;
			if (model.GetSymbolInfo(qualifier).Symbol is not INamedTypeSymbol type || !Enclosing(model, node.SpanStart).Contains(type, SymbolEqualityComparer.Default))
				continue;
			var removed = TextSpan.FromBounds(qualifier.SpanStart, name.SpanStart);
			var site = new Site(file, node.GetLocation().GetLineSpan().StartLinePosition.Line + 1, node.SpanStart, removed,
				qualifier.ToString(), name.ToString());
			yield return (site, Reason(model, node, qualifier, dot, name));
		}
	}

	private static string? Reason(SemanticModel model, SyntaxNode node, ExpressionSyntax qualifier, SyntaxToken dot, SimpleNameSyntax name)
	{
		if (node.Ancestors().Any(a => a is AttributeSyntax))
			return "in an attribute";
		if (node.Ancestors().OfType<InvocationExpressionSyntax>().Any(i => IsNameof(model, i)))
			return "in nameof";
		var trivia = qualifier.DescendantTokens().SelectMany((t, i) => i == 0 ? t.TrailingTrivia : t.LeadingTrivia.Concat(t.TrailingTrivia))
			.Concat(dot.LeadingTrivia).Concat(dot.TrailingTrivia).Concat(name.GetLeadingTrivia()).ToList();
		if (trivia.Any(t => t.IsKind(SyntaxKind.EndOfLineTrivia)))
			return "the qualifier spans lines";
		if (trivia.Any(t => !t.IsKind(SyntaxKind.WhitespaceTrivia)))
			return "a comment or directive in the qualifier";
		return null;
	}

	// `nameof(x)` the operator, not a method called nameof.
	private static bool IsNameof(SemanticModel model, InvocationExpressionSyntax invocation) =>
		invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" } && model.GetSymbolInfo(invocation.Expression).Symbol == null
		&& model.GetConstantValue(invocation).HasValue;

	// A name, or a dotted chain of names (no `this`, `base` or predefined type).
	private static bool IsName(ExpressionSyntax expression) => expression switch
	{
		NameSyntax => true,
		MemberAccessExpressionSyntax access => access.IsKind(SyntaxKind.SimpleMemberAccessExpression) && IsName(access.Expression),
		_ => false,
	};

	// The type containing a position and the types enclosing it.
	private static List<INamedTypeSymbol> Enclosing(SemanticModel model, int position)
	{
		var types = new List<INamedTypeSymbol>();
		var symbol = model.GetEnclosingSymbol(position);
		for (var type = symbol as INamedTypeSymbol ?? symbol?.ContainingType; type != null; type = type.ContainingType)
			types.Add(type);
		return types;
	}

	private static bool Inactive(SyntaxTree tree, int position)
	{
		var trivia = tree.GetRoot().FindTrivia(position, findInsideTrivia: false);
		return trivia.IsKind(SyntaxKind.DisabledTextTrivia) && trivia.Span.Contains(position);
	}

	private static List<(Unit Unit, List<Diagnostic> Errors)> Errors(List<Unit> units)
	{
		var results = new List<Diagnostic>[units.Count];
		Parallel.For(0, units.Count, i =>
			results[i] = units[i].Compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList());
		return units.Select((unit, i) => (unit, results[i])).Where(r => r.Item2.Count > 0).ToList();
	}

	// Checks the rewritten compilations: they compile, each file parses to the
	// same tree with the qualifiers dropped, and each shortened name and the
	// expression around it bind to what the qualified one did. Marks the sites
	// that fail and returns how many did.
	private static int Verify(List<Unit> rewritten, Dictionary<string, List<(Unit Unit, SyntaxTree Tree)>> before,
		Dictionary<string, string> byPath, List<Site> active, List<string> problems)
	{
		var failed = 0;
		void Fail(Site site, string reason)
		{
			if (site.Left != null)
				return;
			site.Left = reason;
			failed++;
		}
		var bySite = active.GroupBy(s => s.File).ToDictionary(g => g.Key, g => g.OrderBy(s => s.Start).ToList(), StringComparer.Ordinal);
		var after = new Dictionary<(string File, string Configuration), (Unit Unit, SyntaxTree Tree)>();
		foreach (var unit in rewritten)
		{
			foreach (var tree in unit.Compilation.SyntaxTrees)
			{
				if (byPath.TryGetValue(tree.FilePath, out var file) && bySite.ContainsKey(file))
					after[(file, unit.Configuration)] = (unit, tree);
			}
		}
		var used = after.Values.Select(v => v.Unit).Distinct().ToList();
		// An error on a site's line leaves the site (the rewrite keeps every
		// line where it was); any other error refuses the whole rewrite.
		foreach (var (unit, errors) in Errors(used))
		{
			foreach (var error in errors)
			{
				var path = error.Location.SourceTree?.FilePath;
				var line = error.Location.GetLineSpan().StartLinePosition.Line + 1;
				var onLine = path != null && byPath.TryGetValue(path, out var file) && bySite.TryGetValue(file, out var list)
					? list.Where(s => s.Line == line).ToList() : new List<Site>();
				if (onLine.Count == 0)
					problems.Add($"{unit.Configuration} {unit.Compilation.AssemblyName}: the rewrite does not compile: {error}");
				foreach (var site in onLine)
					Fail(site, $"the rewrite does not compile in {unit.Configuration}: {error.GetMessage()}");
			}
		}
		foreach (var (file, list) in bySite)
		{
			foreach (var (unit, oldTree) in before[file])
			{
				var (newUnit, newTree) = after[(file, unit.Configuration)];
				var oldModel = unit.Compilation.GetSemanticModel(oldTree);
				var newModel = newUnit.Compilation.GetSemanticModel(newTree);
				var oldRoot = oldTree.GetRoot();
				var newRoot = newTree.GetRoot();
				var here = new List<(Site Site, SyntaxNode Old, SimpleNameSyntax New)>();
				foreach (var site in list)
				{
					if (Inactive(oldTree, site.Start))
						continue;
					var old = oldRoot.FindToken(site.Start).Parent!.AncestorsAndSelf()
						.First(n => n is MemberAccessExpressionSyntax or QualifiedNameSyntax && n.SpanStart == site.Start && Name(n).SpanStart == site.Removed.End);
					var shortened = newRoot.FindToken(Map(site.Start, list)).Parent as SimpleNameSyntax;
					if (shortened == null || shortened.ToString() != site.Name)
					{
						Fail(site, $"the shortened name parses differently in {unit.Configuration}");
						continue;
					}
					here.Add((site, old, shortened));
				}
				// The same syntax tree once the qualifiers are dropped. Each
				// place where the trees differ leaves the sites it covers; one
				// that covers no site refuses the rewrite.
				var expected = oldRoot.ReplaceNodes(here.Select(h => h.Old), (old, _) => Name(old).WithTriviaFrom(old));
				var differences = new List<TextSpan>();
				Differences(expected, newRoot, differences);
				foreach (var difference in differences)
				{
					var covered = here.Where(h => difference.Contains(h.New.Span) || h.New.Span.Contains(difference)).ToList();
					if (covered.Count == 0)
						problems.Add($"{file}:{newTree.GetLineSpan(difference).StartLinePosition.Line + 1}: the rewritten file parses differently in {unit.Configuration}, at no site");
					foreach (var (site, _, _) in covered)
						Fail(site, $"the code parses differently without the qualifier in {unit.Configuration}");
				}
				foreach (var (site, old, shortened) in here)
				{
					var was = Describe(oldModel.GetSymbolInfo(old).Symbol);
					var now = newModel.GetSymbolInfo(shortened).Symbol;
					if (Describe(now) != was)
					{
						Fail(site, Captured(site.Name, now, unit.Configuration));
						continue;
					}
					var outerOld = Describe(old.Parent == null ? null : oldModel.GetSymbolInfo(old.Parent).Symbol);
					var outerNew = Describe(shortened.Parent == null ? null : newModel.GetSymbolInfo(shortened.Parent).Symbol);
					if (outerOld != outerNew)
						Fail(site, $"the expression around it binds to {outerNew} instead of {outerOld} in {unit.Configuration}");
				}
			}
		}
		return failed;
	}

	private static SimpleNameSyntax Name(SyntaxNode node) => node switch
	{
		MemberAccessExpressionSyntax access => access.Name,
		QualifiedNameSyntax qualified => qualified.Right,
		_ => throw new InvalidOperationException(node.ToString()),
	};

	// The smallest nodes or tokens where two trees differ in kind, shape or
	// token text, as spans of the second. Trivia is not compared.
	private static void Differences(SyntaxNodeOrToken a, SyntaxNodeOrToken b, List<TextSpan> spans)
	{
		if (a.RawKind != b.RawKind || a.IsToken != b.IsToken)
		{
			spans.Add(b.Span);
			return;
		}
		if (a.IsToken)
		{
			if (a.AsToken().Text != b.AsToken().Text)
				spans.Add(b.Span);
			return;
		}
		var left = a.ChildNodesAndTokens();
		var right = b.ChildNodesAndTokens();
		if (left.Count != right.Count)
		{
			spans.Add(b.Span);
			return;
		}
		for (var i = 0; i < left.Count; i++)
			Differences(left[i], right[i], spans);
	}

	// Where a site's position is once the qualifiers before it are gone.
	private static int Map(int position, List<Site> sites) =>
		position - sites.Where(s => s.Removed.End <= position).Sum(s => s.Removed.Length);

	private static readonly SymbolDisplayFormat s_format = new(
		globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Included,
		typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
		genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
		memberOptions: SymbolDisplayMemberOptions.IncludeContainingType | SymbolDisplayMemberOptions.IncludeParameters
			| SymbolDisplayMemberOptions.IncludeType | SymbolDisplayMemberOptions.IncludeRef | SymbolDisplayMemberOptions.IncludeExplicitInterface,
		parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeParamsRefOut,
		miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

	private static string Describe(ISymbol? symbol) => symbol == null ? "nothing" : $"{symbol.Kind} {symbol.ToDisplayString(s_format)}";

	private static string Captured(string name, ISymbol? symbol, string configuration) => symbol switch
	{
		null => $"`{name}` alone does not bind in {configuration}",
		ILocalSymbol or IParameterSymbol or IRangeVariableSymbol => $"the {symbol.Kind.ToString().ToLowerInvariant()} `{name}` would capture the name in {configuration}",
		ITypeParameterSymbol => $"the type parameter `{name}` would capture the name in {configuration}",
		_ => $"`{name}` alone binds to {Describe(symbol)} in {configuration}",
	};
}
