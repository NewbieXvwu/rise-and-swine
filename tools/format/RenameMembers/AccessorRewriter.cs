using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace RenameMembers;

// `RenameMembers apply` for a mapping whose entries change a member's shape
// (MemberRename.Becomes, H5 step 4d): it writes what README's "Methods and
// fields that become properties" describes, only when check-accessors
// (AccessorChecks) refuses nothing, and the IL proof (compare_il.py
// --member-renames) is still what shows the result does what the code did.
//
// - A getter: `T GetX() => e;` becomes `T X => e;`, `{ return e; }` becomes
//   `=> e` (namecheck's block-getter rule; the compiler emits the same IL),
//   a longer body becomes `T X { get { ... } }`, a method without a body
//   `T X { get; }`. Its setter's body moves into the property as `set`
//   (`=> e;` for one expression), its parameter renamed to `value`, with
//   the setter's own accessibility when it is narrower, and its comments
//   above it; the setter method is deleted. Calls `x.GetX()` become `x.X`,
//   `x.SetX(v);` becomes `x.X = v;`, crefs follow.
// - A "property" field becomes `[SerializeField] private` (the attribute only
//   where Unity serialized it), renamed with [FormerlySerializedAs] and
//   [LevelDataName] as the entry asks, followed on the next line by
//   `public T X => field;`, or `{ get => field; set => field = value; }`
//   when code outside the type writes it; the property has the field's old
//   accessibility. Uses outside the type switch to the property, uses inside
//   it to the field's new name.
// - A "private" field (--allow-access) becomes private the same way, with no
//   property; its uses are renamed with it.
//
// It refuses, to be written by hand: a method with attributes, a setter with
// a documentation comment or a directive above it, a getter and setter
// indented differently, a body with a token that spans lines (a verbatim
// string), a brace that does not start its line, comments where text is
// removed (`GetX( /* none */ )`), a declaration of more than one field, a
// bare name that would mean something else as the new name, a setter body
// that already names `value` or spells its parameter (nameof ...), a getter
// or setter body with text in an inactive `#if` branch (the compiler never
// checks it, so the parameter rename and the caller-info checks cannot see
// it), a getter or setter body that leaves a caller-info argument to the
// compiler, a changed file with a [CallerLineNumber] call (its lines move),
// and anything the result does not compile without new errors or warnings,
// or where an identifier with an entry's name outside the rewritten text
// binds to something else (CompareBindings). Program then runs namecheck on
// the result, as for renames.
public static class AccessorRewriter
{
	// check is AccessorChecks.Check's result for the same entries, when the
	// caller has it already.
	public static MemberRenamer.Result Apply(IReadOnlyList<Project> projects, IReadOnlyList<MemberRename> entries, NameGuards? guards, string root,
		AccessorChecks.Result? check = null)
	{
		var outputs = new Dictionary<string, string>();
		var applied = new List<string>();
		check ??= AccessorChecks.Check(projects, entries, guards, root);
		if (check.Problems.Count > 0)
			return new MemberRenamer.Result(outputs, check.Problems, applied);
		var rewrite = new Rewrite(projects, check);
		rewrite.Run();
		var problems = rewrite.Problems;
		applied.AddRange(rewrite.Applied);
		if (problems.Count > 0)
			return new MemberRenamer.Result(outputs, problems, applied);

		var merged = rewrite.Edits.ToDictionary(e => e.Key, e => Merge(e.Value));
		var changed = merged.ToDictionary(e => e.Key, e => e.Key.WithChangedText(e.Key.GetText().WithChanges(e.Value)));
		// Lines move in a changed file, and with them every line number the
		// compiler passes to a [CallerLineNumber] parameter there.
		foreach (var tree in changed.Keys)
		{
			var model = check.Compilations.Values.First(c => c.SyntaxTrees.Contains(tree)).GetSemanticModel(tree);
			if (Rewrite.CallerInfo(tree.GetRoot(), model, "CallerLineNumberAttribute") is { } call)
				problems.Add($"{tree.FilePath}: {call} takes the caller's line number, and the change moves lines in this file; write it by hand");
		}
		if (problems.Count > 0)
			return new MemberRenamer.Result(outputs, problems, applied);
		var after = MemberRenamer.Compile(projects, tree => changed.TryGetValue(tree, out var newTree) ? newTree : tree);
		foreach (var project in projects)
		{
			var before = check.Compilations[project.Name];
			var compiled = after[project.Name];
			foreach (var error in compiled.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(10))
				problems.Add($"{project.Name}: after the change: {error}");
			// Warnings by code and file: lines move. The messages that were not
			// there before say which.
			var old = Warnings(before);
			foreach (var (key, count) in Warnings(compiled))
			{
				if (count <= old.GetValueOrDefault(key))
					continue;
				var oldMessages = before.GetDiagnostics().Where(d => d.Id == key.Id && d.Location.GetLineSpan().Path == key.Path).Select(d => d.GetMessage()).ToHashSet();
				var messages = compiled.GetDiagnostics().Where(d => d.Id == key.Id && d.Location.GetLineSpan().Path == key.Path && !oldMessages.Contains(d.GetMessage()))
					.Select(d => d.GetMessage());
				problems.Add($"{project.Name}: a new warning {key.Id} in {key.Path} after the change: {string.Join("; ", messages)}");
			}
			foreach (var tree in project.Trees)
			{
				var newTree = changed.GetValueOrDefault(tree) ?? tree;
				problems.AddRange(CompareBindings(tree, before, newTree, compiled, merged.GetValueOrDefault(tree) ?? new List<TextChange>(), check, rewrite.Names));
			}
		}
		if (problems.Count == 0)
		{
			foreach (var (tree, newTree) in changed)
				outputs[tree.FilePath] = newTree.GetText().ToString();
		}
		return new MemberRenamer.Result(outputs, problems, applied);
	}

	// Every identifier outside the edits whose name one of the entries brings
	// in or takes away binds as before, as MemberRenamer checks for renames,
	// or, if it named a mapped member, to what that member became there (its
	// property, or its field inside its type): a new property may otherwise
	// capture a name that meant something else. Identifiers inside the edits
	// are the ones the change rewrites; a setter's moved body is compared by
	// the IL proof.
	private static IEnumerable<string> CompareBindings(SyntaxTree oldTree, CSharpCompilation oldCompilation, SyntaxTree newTree, CSharpCompilation newCompilation,
		List<TextChange> changes, AccessorChecks.Result check, HashSet<string> names)
	{
		var tokens = oldTree.GetRoot().DescendantTokens(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.IdentifierToken) && names.Contains(t.ValueText)).ToList();
		if (tokens.Count == 0)
			yield break;
		var oldModel = oldCompilation.GetSemanticModel(oldTree);
		var newModel = newCompilation.GetSemanticModel(newTree);
		var entries = check.Symbols.ToDictionary(s => s.Value.OriginalDefinition, s => s.Key, SymbolEqualityComparer.Default);
		// Where the text at [start, end) is after the changes, or null when a
		// change replaces or splits it. An insertion at start goes before it.
		int? Map(int start, int end)
		{
			var shift = 0;
			foreach (var change in changes)
			{
				var span = change.Span;
				if (span.Length > 0 ? span.Start < end && span.End > start : span.Start > start && span.Start < end)
					return null;
				if (span.Length > 0 ? span.End <= start : span.Start <= start)
					shift += change.NewText!.Length - span.Length;
			}
			return start + shift;
		}
		string Key(ISymbol? symbol, SyntaxTree tree, bool old)
		{
			if (symbol == null)
				return "nothing";
			if (symbol is ILocalSymbol or IParameterSymbol or IRangeVariableSymbol or ILabelSymbol)
			{
				var reference = symbol.DeclaringSyntaxReferences.FirstOrDefault(r => r.SyntaxTree == tree);
				if (reference != null)
				{
					var at = reference.GetSyntax().ChildTokens().FirstOrDefault(t => t.IsKind(SyntaxKind.IdentifierToken)).SpanStart;
					return $"{symbol.Kind} {symbol.Name} declared at {(old ? Map(at, at + symbol.Name.Length)?.ToString() ?? "an edit" : at.ToString())}";
				}
			}
			return $"{symbol.Kind} {symbol.ContainingAssembly?.Name} {symbol.OriginalDefinition.GetDocumentationCommentId() ?? symbol.ToDisplayString()}";
		}
		var newRoot = newTree.GetRoot();
		foreach (var token in tokens)
		{
			if (Map(token.SpanStart, token.Span.End) is not { } position)
				continue;
			var where = $"{oldTree.FilePath}:{token.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
			var moved = newRoot.FindToken(position, findInsideTrivia: true);
			if (moved.SpanStart != position || moved.ValueText != token.ValueText)
			{
				yield return $"{where}: `{token.ValueText}` is not where the change should have left it";
				continue;
			}
			var before = Bound(token, oldModel);
			string expected;
			if (before?.OriginalDefinition is { } definition && entries.TryGetValue(definition, out var entry))
			{
				// A getter or setter is now its property; a field's use its
				// property outside the type, the field inside it.
				var name = Rewrite.Target(entry, token.Parent!, definition);
				var field = entry.Becomes == MemberRename.Private || (entry.Becomes == MemberRename.Property && name == entry.FieldName);
				expected = $"{(field ? SymbolKind.Field : SymbolKind.Property)} {definition.ContainingAssembly.Name} {(field ? "F" : "P")}:{entry.Type}.{name}";
			}
			else
				expected = Key(before, oldTree, true);
			var actual = Key(Bound(moved, newModel), newTree, false);
			if (expected != actual)
				yield return $"{where}: `{token.ValueText}` bound to {expected}, now to {actual}";
		}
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

	private static Dictionary<(string Id, string Path), int> Warnings(CSharpCompilation compilation) =>
		compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Warning)
			.GroupBy(d => (d.Id, d.Location.GetLineSpan().Path ?? ""))
			.ToDictionary(g => g.Key, g => g.Count());

	// The changes of one tree in order, inserts at one position joined in
	// the order they were made.
	private static List<TextChange> Merge(List<TextChange> changes)
	{
		var merged = new List<TextChange>();
		foreach (var change in changes.Select((c, i) => (Change: c, Index: i)).OrderBy(c => c.Change.Span.Start).ThenBy(c => c.Change.Span.Length).ThenBy(c => c.Index)
			.Select(c => c.Change))
		{
			if (merged.Count > 0 && merged[^1].Span.Length == 0 && change.Span.Start == merged[^1].Span.Start)
			{
				merged[^1] = new TextChange(change.Span, merged[^1].NewText + change.NewText);
				continue;
			}
			merged.Add(change);
		}
		return merged;
	}

	private sealed class Rewrite
	{
		private readonly IReadOnlyList<Project> m_projects;
		private readonly AccessorChecks.Result m_check;
		private readonly Dictionary<ISymbol, MemberRename> m_entries = new(SymbolEqualityComparer.Default);
		private readonly HashSet<string> m_names = new(StringComparer.Ordinal);
		// The setter of each getter, by the getter's entry.
		private readonly Dictionary<MemberRename, MemberRename> m_setters = new();
		private readonly Dictionary<MemberRename, int> m_uses = new();
		private readonly List<(SyntaxTree Tree, SemanticModel Model, SyntaxNode Node, MemberRename Entry)> m_declarations = new();

		public List<string> Problems { get; } = new();
		public List<string> Applied { get; } = new();
		// Every name an entry brings in or takes away.
		public HashSet<string> Names { get; } = new(StringComparer.Ordinal);
		public Dictionary<SyntaxTree, List<TextChange>> Edits { get; } = new();

		public Rewrite(IReadOnlyList<Project> projects, AccessorChecks.Result check)
		{
			m_projects = projects;
			m_check = check;
			foreach (var (entry, symbol) in check.Symbols)
			{
				m_entries[symbol.OriginalDefinition] = entry;
				m_names.Add(entry.Old);
				Names.UnionWith(new[] { entry.Old, entry.New, entry.FieldName, "get_" + entry.New, "set_" + entry.New });
				m_uses[entry] = 0;
			}
			foreach (var setter in check.Symbols.Keys.Where(e => e.Becomes == MemberRename.Setter))
			{
				var getter = check.Symbols.Keys.First(e => e.Becomes == MemberRename.Getter && e.Assembly == setter.Assembly && e.Type == setter.Type && e.New == setter.New);
				m_setters[getter] = setter;
			}
		}

		public void Run()
		{
			foreach (var project in m_projects)
			{
				var compilation = m_check.Compilations[project.Name];
				foreach (var tree in project.Trees)
				{
					if (!m_names.Any(n => tree.GetText().ToString().Contains(n, StringComparison.Ordinal)))
						continue;
					var model = compilation.GetSemanticModel(tree);
					foreach (var node in tree.GetRoot().DescendantNodes(descendIntoTrivia: true))
					{
						switch (node)
						{
							case SimpleNameSyntax name when m_names.Contains(name.Identifier.ValueText):
								if (Entry(model.GetSymbolInfo(name).Symbol) is { } used)
									Use(tree, model, name, used);
								break;
							case MethodDeclarationSyntax method when m_names.Contains(method.Identifier.ValueText):
								if (Entry(model.GetDeclaredSymbol(method)) is { } declared)
									m_declarations.Add((tree, model, method, declared));
								break;
							case VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax } variable when m_names.Contains(variable.Identifier.ValueText):
								if (Entry(model.GetDeclaredSymbol(variable)) is { } field)
									m_declarations.Add((tree, model, variable, field));
								break;
						}
					}
				}
			}
			// Text in a disabled `#if` branch is trivia, not tokens: neither the
			// setter's parameter rename nor CallerInfo below sees it, and a
			// player where the branch is active could fail to compile or bind
			// another name. Refuse the whole body; the author rewrites it with
			// the branch active.
			foreach (var (_, _, node, _) in m_declarations.Where(d => d.Node is MethodDeclarationSyntax))
			{
				var method = (MethodDeclarationSyntax)node;
				var body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
				if (body == null)
					continue;
				var disabled = body.DescendantTrivia(descendIntoTrivia: true).FirstOrDefault(t => t.IsKind(SyntaxKind.DisabledTextTrivia));
				if (disabled.RawKind == 0)
					continue;
				var line = disabled.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
				Refuse(method.Identifier, $"its body has text in an inactive #if branch (from line {line}), which the compiler does not check");
			}
			// A getter's or setter's body that leaves a caller-info argument to
			// the compiler: the member's name and its lines change.
			foreach (var (tree, model, node, entry) in m_declarations.Where(d => d.Node is MethodDeclarationSyntax))
			{
				if (CallerInfo(node, model, "CallerMemberNameAttribute", "CallerFilePathAttribute", "CallerLineNumberAttribute") is { } call)
					Refuse(((MethodDeclarationSyntax)node).Identifier, $"its body calls {call}, whose value would change");
			}
			if (Problems.Count > 0)
				return;
			// Setters first: their bodies move into their getters' properties.
			var setterTexts = new Dictionary<MemberRename, string>();
			foreach (var (tree, model, node, entry) in m_declarations.Where(d => d.Entry.Becomes == MemberRename.Setter))
			{
				if (SetterText(tree, model, (MethodDeclarationSyntax)node, entry) is { } text)
					setterTexts[entry] = text;
			}
			foreach (var (tree, model, node, entry) in m_declarations.Where(d => d.Entry.Becomes != MemberRename.Setter))
			{
				if (node is MethodDeclarationSyntax method)
					Getter(tree, method, entry, m_setters.TryGetValue(entry, out var setter) ? setterTexts.GetValueOrDefault(setter) : null,
						m_setters.ContainsKey(entry));
				else
					FieldDeclaration(tree, model, (VariableDeclaratorSyntax)node, entry);
			}
			InsertUsings();
			foreach (var (entry, count) in m_uses)
			{
				var what = entry.Becomes switch
				{
					MemberRename.Getter => $"the getter of {entry.New}",
					MemberRename.Setter => $"the setter of {entry.New}",
					MemberRename.Property => $"the field {entry.FieldName} of the property {entry.New}",
					_ => $"the private field {entry.New}",
				};
				Applied.Add($"{entry.Assembly} {entry.Member} → {what}: {count} uses");
			}
		}

		// A call in node that leaves an argument with one of the caller-info
		// attributes to the compiler, as text, or null.
		internal static string? CallerInfo(SyntaxNode node, SemanticModel model, params string[] attributes)
		{
			foreach (var call in node.DescendantNodesAndSelf().Where(n => n is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax
				or ElementAccessExpressionSyntax or ImplicitElementAccessSyntax or ElementBindingExpressionSyntax or ConstructorInitializerSyntax))
			{
				var arguments = model.GetOperation(call) switch
				{
					Microsoft.CodeAnalysis.Operations.IInvocationOperation invocation => invocation.Arguments,
					Microsoft.CodeAnalysis.Operations.IObjectCreationOperation creation => creation.Arguments,
					Microsoft.CodeAnalysis.Operations.IPropertyReferenceOperation indexer => indexer.Arguments,
					_ => default,
				};
				if (arguments.IsDefault)
					continue;
				var argument = arguments.FirstOrDefault(a => a.ArgumentKind == Microsoft.CodeAnalysis.Operations.ArgumentKind.DefaultValue
					&& a.Parameter?.GetAttributes().Any(x => attributes.Contains(x.AttributeClass?.Name)) == true);
				if (argument != null)
					return $"{argument.Parameter!.ContainingSymbol.ToDisplayString()} at line {call.GetLocation().GetLineSpan().StartLinePosition.Line + 1} "
						+ $"(its parameter {argument.Parameter.Name} is a caller-info parameter)";
			}
			return null;
		}

		private MemberRename? Entry(ISymbol? symbol) => symbol == null ? null : m_entries.GetValueOrDefault(symbol.OriginalDefinition);

		private void Edit(SyntaxTree tree, TextSpan span, string text)
		{
			if (!Edits.TryGetValue(tree, out var list))
				Edits[tree] = list = new List<TextChange>();
			list.Add(new TextChange(span, text));
		}

		private void Refuse(SyntaxNodeOrToken at, string why) =>
			Problems.Add($"{at.GetLocation()!.GetLineSpan().Path}:{at.GetLocation()!.GetLineSpan().StartLinePosition.Line + 1}: {why}; write it by hand");

		// A use of a mapped member: a call, a field access, or a cref.
		private void Use(SyntaxTree tree, SemanticModel model, SimpleNameSyntax name, MemberRename entry)
		{
			m_uses[entry]++;
			var symbol = m_check.Symbols[entry];
			if (name.Parent is NameMemberCrefSyntax cref)
			{
				Edit(tree, name.Identifier.Span, Target(entry, name, symbol));
				if (entry.Becomes is MemberRename.Getter or MemberRename.Setter && cref.Parameters != null)
					Edit(tree, cref.Parameters.Span, "");
				return;
			}
			var target = Target(entry, name, symbol);
			if (target != name.Identifier.ValueText && Collision(model, name, target, symbol) is { } collision)
			{
				Refuse(name, collision);
				return;
			}
			if (target != name.Identifier.ValueText)
			{
				Edit(tree, name.Identifier.Span, target);
				// A field renamed on its own type (a "private" or "property"
				// entry) needs no `this.` unless the simple name would bind to
				// a local or parameter (AGENTS.md, "Code style").
				if (entry.Kind == 'F' && target == entry.FieldName && MemberRenamer.NeedlessThis(name, model, target) is { } prefix)
					Edit(tree, prefix, "");
			}
			if (entry.Becomes is not (MemberRename.Getter or MemberRename.Setter))
				return;
			SyntaxNode expression = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access
				: name.Parent is MemberBindingExpressionSyntax binding ? binding : name;
			if (expression.Parent is not InvocationExpressionSyntax { ArgumentList: var arguments })
			{
				Refuse(name, "not a call");
				return;
			}
			if (entry.Becomes == MemberRename.Getter)
			{
				if (arguments.ToString() != "()")
					Refuse(name, "the call's parentheses hold more than nothing");
				else
					Edit(tree, arguments.Span, "");
				return;
			}
			var argument = arguments.Arguments.Single();
			var open = TextSpan.FromBounds(arguments.OpenParenToken.SpanStart, argument.Expression.SpanStart);
			var close = TextSpan.FromBounds(argument.Expression.Span.End, arguments.CloseParenToken.Span.End);
			if (!Plain(tree, open, "(" + (argument.NameColon?.ToString() ?? "")) || !Plain(tree, close, ")"))
			{
				Refuse(name, "the setter call has comments in its parentheses");
				return;
			}
			Edit(tree, open, " = ");
			Edit(tree, close, "");
		}

		// The name a use takes: the property's outside a field's type (and
		// for an accessor), the field's new name inside it.
		internal static string Target(MemberRename entry, SyntaxNode use, ISymbol symbol) => entry.Becomes switch
		{
			MemberRename.Getter or MemberRename.Setter => entry.New,
			MemberRename.Private => entry.New,
			_ => Inside(use, symbol.ContainingType) ? entry.FieldName : entry.New,
		};

		private static bool Inside(SyntaxNode use, INamedTypeSymbol type) =>
			use.Ancestors().OfType<BaseTypeDeclarationSyntax>().Any(t => type.DeclaringSyntaxReferences.Any(r => r.SyntaxTree == use.SyntaxTree && r.Span == t.Span));

		// A bare name that would bind to something else under the new name.
		// A method mapped to the same property (a setter's getter, under the
		// property's name) becomes that property: it is no collision.
		private string? Collision(SemanticModel model, SimpleNameSyntax name, string target, ISymbol symbol)
		{
			if (name.Parent is MemberAccessExpressionSyntax access && access.Name == name || name.Parent is MemberBindingExpressionSyntax)
				return null;
			var found = model.LookupSymbols(name.SpanStart, name: target).Where(s => !SymbolEqualityComparer.Default.Equals(s.OriginalDefinition, symbol.OriginalDefinition)
				&& !(Entry(s) is { Becomes: MemberRename.Getter or MemberRename.Setter } same && same.New == target)).ToList();
			return found.Count == 0 ? null : $"`{target}` already means {found[0].ToDisplayString()} where {name.Identifier.ValueText} is used";
		}

		// Whether the text of span is the expected tokens with whitespace only.
		private static bool Plain(SyntaxTree tree, TextSpan span, string expected) =>
			string.Concat(tree.GetText().ToString(span).Where(c => !char.IsWhiteSpace(c))) == string.Concat(expected.Where(c => !char.IsWhiteSpace(c)));

		// The line's indentation before a token, or null when the token does
		// not start its line; and the line break of that line.
		private static (string? Indent, string Break) Line(SyntaxTree tree, SyntaxToken token)
		{
			var text = tree.GetText();
			var line = text.Lines.GetLineFromPosition(token.SpanStart);
			var before = text.ToString(TextSpan.FromBounds(line.Start, token.SpanStart));
			var lineBreak = text.ToString(TextSpan.FromBounds(line.End, line.EndIncludingLineBreak));
			return (before.All(c => c is ' ' or '\t') ? before : null, lineBreak.Length > 0 ? lineBreak : "\n");
		}

		// The text of a node with the edits inside it applied; the edits are
		// taken out of the tree's list (the node moves or goes).
		private string Moved(SyntaxTree tree, TextSpan span)
		{
			var inside = Edits.TryGetValue(tree, out var list) ? list.Where(e => span.Contains(e.Span)).ToList() : new List<TextChange>();
			foreach (var change in inside)
				list!.Remove(change);
			var text = SourceText.From(tree.GetText().ToString(span));
			return text.WithChanges(Merge(inside.Select(c => new TextChange(new TextSpan(c.Span.Start - span.Start, c.Span.Length), c.NewText!)).ToList())).ToString();
		}

		// Lines after the first get one more indentation (blank lines stay blank).
		private static string Indented(string text, string lineBreak) =>
			string.Join(lineBreak, text.Split(lineBreak).Select((line, i) => i == 0 || line.Trim().Length == 0 ? line : "\t" + line));

		private static bool SpansLines(SyntaxNode node) =>
			node.DescendantTokens().Any(t => t.Span.Length > 0 && t.SyntaxTree!.GetText().Lines.GetLineFromPosition(t.SpanStart).End < t.Span.End);

		// The `set` accessor a setter method becomes, with the edits inside it,
		// and the method's deletion.
		private string? SetterText(SyntaxTree tree, SemanticModel model, MethodDeclarationSyntax method, MemberRename entry)
		{
			if (method.AttributeLists.Count > 0 || method.ParameterList.Parameters[0].AttributeLists.Count > 0)
			{
				Refuse(method.Identifier, "the setter has attributes");
				return null;
			}
			var trivia = method.GetLeadingTrivia();
			if (trivia.Any(t => t.IsDirective || t.HasStructure || t.IsKind(SyntaxKind.DisabledTextTrivia)))
			{
				Refuse(method.Identifier, "a documentation comment or a directive is above the setter");
				return null;
			}
			var (indent, lineBreak) = Line(tree, method.GetFirstToken());
			if (indent == null)
			{
				Refuse(method.Identifier, "the setter does not start its line");
				return null;
			}
			// The parameter becomes `value`.
			var parameter = model.GetDeclaredSymbol(method.ParameterList.Parameters[0])!;
			var body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
			if (body != null && parameter.Name != "value")
			{
				if (body.DescendantTokens().Any(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == "value"))
				{
					Refuse(method.Identifier, "the setter's body already names `value`");
					return null;
				}
				foreach (var use in body.DescendantNodes().OfType<IdentifierNameSyntax>().Where(n => n.Identifier.ValueText == parameter.Name))
				{
					if (!SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(use).Symbol, parameter))
						continue;
					// nameof(v), `new { v }`, `(v, 1)` and an argument
					// [CallerArgumentExpression] captures spell the name.
					if (MemberRenamer.Observable(use, model) is { } observable)
					{
						Refuse(use, $"the setter's parameter {observable}, and it would be spelled `value`");
						return null;
					}
					Edit(tree, use.Identifier.Span, "value");
				}
			}
			var getter = m_setters.First(s => s.Value == entry).Key;
			var getterSymbol = (IMethodSymbol)m_check.Symbols[getter];
			var setterSymbol = (IMethodSymbol)m_check.Symbols[entry];
			var access = getterSymbol.DeclaredAccessibility == setterSymbol.DeclaredAccessibility ? ""
				: string.Join(" ", method.Modifiers.Where(m => SyntaxFacts.IsAccessibilityModifier(m.Kind())).Select(m => m.Text)) + " ";
			var comments = string.Concat(trivia.Where(t => t.IsKind(SyntaxKind.SingleLineCommentTrivia) || t.IsKind(SyntaxKind.MultiLineCommentTrivia))
				.Select(t => t.ToString() + lineBreak + "\t" + indent));
			string text;
			switch (method)
			{
				// An abstract or interface setter: `{ get; set; }`, on one line.
				case { Body: null, ExpressionBody: null }:
					if (comments.Length > 0)
					{
						Refuse(method.Identifier, "comments above an abstract setter would break `{ get; set; }`");
						return null;
					}
					text = $"{access}set";
					break;
				case { ExpressionBody: { } arrow }:
					text = $"{access}set => {Moved(tree, arrow.Expression.Span)};";
					break;
				case { Body: { Statements: [ExpressionStatementSyntax statement] } block }
					when Plain(tree, TextSpan.FromBounds(block.SpanStart, statement.Expression.SpanStart), "{")
						&& Plain(tree, TextSpan.FromBounds(statement.Expression.Span.End, block.Span.End), ";}"):
					text = $"{access}set => {Moved(tree, statement.Expression.Span)};";
					break;
				case { Body: { } block }:
					if (SpansLines(block) || Line(tree, block.OpenBraceToken).Indent != indent || Line(tree, block.CloseBraceToken).Indent != indent)
					{
						Refuse(method.Identifier, "the setter's body has a brace that does not start its line or a token that spans lines");
						return null;
					}
					text = $"{access}set{lineBreak}\t{indent}{Indented(Moved(tree, block.Span), lineBreak)}";
					break;
				default:
					return null;
			}
			// Everything else in the method goes with it: what is left of the
			// edits inside it would be lost.
			if (Edits.TryGetValue(tree, out var left) && left.Any(e => method.FullSpan.Contains(e.Span)))
			{
				Refuse(method.Identifier, "the setter's signature or comments name a member that changes");
				return null;
			}
			Edit(tree, method.FullSpan, "");
			m_setterIndents[entry] = indent;
			return comments + text;
		}

		private readonly Dictionary<MemberRename, string> m_setterIndents = new();

		// The getter's declaration becomes the property's, with its setter's
		// `set` (setter, when hasSetter; null when the setter was refused). An
		// abstract or interface setter's text is its `set` alone.
		private void Getter(SyntaxTree tree, MethodDeclarationSyntax method, MemberRename entry, string? setter, bool hasSetter)
		{
			if (hasSetter && setter == null)
				return;
			if (method.AttributeLists.Count > 0)
			{
				Refuse(method.Identifier, "the getter has attributes, which go on its `get`");
				return;
			}
			var (indent, lineBreak) = Line(tree, method.GetFirstToken());
			if (indent == null)
			{
				Refuse(method.Identifier, "the getter does not start its line");
				return;
			}
			if (hasSetter && m_setterIndents.GetValueOrDefault(m_setters[entry]) != indent)
			{
				Refuse(method.Identifier, "the getter and its setter are indented differently");
				return;
			}
			if (method.ParameterList.ToString() != "()")
			{
				Refuse(method.Identifier, "the getter's parentheses hold more than nothing");
				return;
			}
			Edit(tree, method.Identifier.Span, entry.New);
			var set = setter == null ? "" : $"{lineBreak}\t{indent}{setter}";
			switch (method)
			{
				case { Body: null, ExpressionBody: null }:
					if (!Plain(tree, TextSpan.FromBounds(method.ParameterList.SpanStart, method.SemicolonToken.Span.End), "();"))
					{
						Refuse(method.Identifier, "comments between the getter's parentheses and its semicolon");
						return;
					}
					Edit(tree, TextSpan.FromBounds(method.ParameterList.SpanStart, method.SemicolonToken.Span.End),
						setter == null ? " { get; }" : $" {{ get; {setter}; }}");
					break;
				case { ExpressionBody: { } arrow } when !Plain(tree, TextSpan.FromBounds(method.ParameterList.SpanStart, arrow.SpanStart), "()"):
					Refuse(method.Identifier, "comments between the getter's parentheses and its `=>`");
					return;
				case { ExpressionBody: not null } when setter == null:
					Edit(tree, method.ParameterList.Span, "");
					break;
				case { ExpressionBody: { } arrow }:
					Edit(tree, TextSpan.FromBounds(method.ParameterList.SpanStart, arrow.SpanStart), $"{lineBreak}{indent}{{{lineBreak}\t{indent}get ");
					Edit(tree, new TextSpan(method.SemicolonToken.Span.End, 0), $"{set}{lineBreak}{indent}}}");
					break;
				case { Body: { Statements: [ReturnStatementSyntax { Expression: { } value }] } block }
					when Plain(tree, TextSpan.FromBounds(method.ParameterList.SpanStart, value.SpanStart), "(){return")
						&& Plain(tree, TextSpan.FromBounds(value.Span.End, block.Span.End), ";}"):
					Edit(tree, TextSpan.FromBounds(method.ParameterList.SpanStart, value.SpanStart),
						setter == null ? " => " : $"{lineBreak}{indent}{{{lineBreak}\t{indent}get => ");
					Edit(tree, TextSpan.FromBounds(value.Span.End, block.Span.End), setter == null ? ";" : $";{set}{lineBreak}{indent}}}");
					break;
				case { Body: { } block }:
					if (SpansLines(block) || Line(tree, block.OpenBraceToken).Indent != indent || Line(tree, block.CloseBraceToken).Indent != indent)
					{
						Refuse(method.Identifier, "the getter's body has a brace that does not start its line or a token that spans lines");
						return;
					}
					Edit(tree, method.ParameterList.Span, "");
					Edit(tree, new TextSpan(block.SpanStart, 0), $"{{{lineBreak}\t{indent}get{lineBreak}\t{indent}");
					var text = tree.GetText();
					var first = text.Lines.GetLineFromPosition(block.SpanStart).LineNumber;
					var last = text.Lines.GetLineFromPosition(block.CloseBraceToken.SpanStart).LineNumber;
					for (var line = first + 1; line <= last; line++)
					{
						if (text.Lines[line].ToString().Trim().Length > 0)
							Edit(tree, new TextSpan(text.Lines[line].Start, 0), "\t");
					}
					Edit(tree, new TextSpan(block.Span.End, 0), $"{set}{lineBreak}{indent}}}");
					break;
			}
		}

		// A field that becomes private: modifiers, attributes, its name, the
		// property after it, the usings the attributes need.
		private void FieldDeclaration(SyntaxTree tree, SemanticModel model, VariableDeclaratorSyntax variable, MemberRename entry)
		{
			var declaration = (FieldDeclarationSyntax)variable.Parent!.Parent!;
			if (declaration.Declaration.Variables.Count != 1)
			{
				Refuse(variable.Identifier, "the declaration declares other fields too; split it first");
				return;
			}
			var (indent, lineBreak) = Line(tree, declaration.GetFirstToken());
			var accessModifiers = declaration.Modifiers.Where(m => SyntaxFacts.IsAccessibilityModifier(m.Kind())).ToList();
			if (indent == null || accessModifiers.Count == 0)
			{
				Refuse(variable.Identifier, "the declaration does not start its line, or has no accessibility modifier");
				return;
			}
			var symbol = (IFieldSymbol)m_check.Symbols[entry];
			// [FormerlySerializedAs] brings `using UnityEngine.Serialization;`
			// as a rename does. The others are written with their namespace
			// when the file does not import it: a new `using UnityEngine;` or
			// `using RiseAndSwine.Core;` could bring extension methods that
			// change what a call binds to.
			var attributes = new List<string>();
			if (entry.FieldName != entry.Old && entry.FormerlySerializedAs)
			{
				attributes.Add($"[FormerlySerializedAs(\"{entry.Old}\")]");
				Using(tree, declaration, MemberRenameMapping.SerializationNamespace, lineBreak);
			}
			if (entry.FieldName != entry.Old && entry.LevelDataName)
				attributes.Add($"[{Qualified(declaration, MemberRenameMapping.LevelDataNameNamespace)}LevelDataName(\"{entry.Old}\")]");
			if (m_check.SerializeField.Contains(entry))
				attributes.Add($"[{Qualified(declaration, "UnityEngine")}SerializeField]");
			var first = declaration.Modifiers[0];
			var startsLine = Line(tree, first).Indent != null;
			if (attributes.Count > 0)
				Edit(tree, new TextSpan(first.SpanStart, 0), string.Concat(attributes.Select(a => a + (startsLine ? lineBreak + indent : " "))));
			var oldAccess = string.Join(" ", accessModifiers.Select(m => m.Text));
			Edit(tree, accessModifiers[0].Span, "private");
			foreach (var extra in accessModifiers.Skip(1))
				Edit(tree, TextSpan.FromBounds(extra.SpanStart, extra.TrailingTrivia.Span.End), "");
			if (entry.FieldName != entry.Old)
				Edit(tree, variable.Identifier.Span, entry.FieldName);
			if (entry.Becomes != MemberRename.Property)
				return;
			var field = entry.FieldName;
			var type = declaration.Declaration.Type.ToString();
			var isStatic = symbol.IsStatic ? "static " : "";
			var body = m_check.Written.Contains(entry) ? $" {{ get => {field}; set => {field} = value; }}" : $" => {field};";
			var line = tree.GetText().Lines.GetLineFromPosition(declaration.Span.End);
			Edit(tree, new TextSpan(line.End, 0), $"{lineBreak}{indent}{oldAccess} {isStatic}{type} {entry.New}{body}");
		}

		private readonly HashSet<(SyntaxTree, string)> m_usings = new();

		// Whether the declaration sees the namespace's types by their simple
		// names: it is in the namespace, or a using in scope names it.
		private static bool Imports(MemberDeclarationSyntax declaration, string ns) =>
			(string.Join(".", declaration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString())) + ".")
				.StartsWith(ns + ".", StringComparison.Ordinal)
			|| declaration.Ancestors().SelectMany(a => a switch
			{
				CompilationUnitSyntax unit => unit.Usings,
				BaseNamespaceDeclarationSyntax n => n.Usings,
				_ => default,
			}).Any(u => MemberRenameMapping.IsUsing(u, ns));

		private static string Qualified(MemberDeclarationSyntax declaration, string ns) => Imports(declaration, ns) ? "" : ns + ".";

		// `using Namespace;` once per file, unless the declaration imports it
		// already, before the first plain using that sorts after it, or after
		// the last one.
		private void Using(SyntaxTree tree, MemberDeclarationSyntax declaration, string ns, string lineBreak)
		{
			if (Imports(declaration, ns) || !m_usings.Add((tree, ns)))
				return;
			var text = tree.GetText();
			var usings = ((CompilationUnitSyntax)tree.GetRoot()).Usings;
			var following = usings.FirstOrDefault(u => u.Alias == null && u.StaticKeyword.RawKind == 0 && string.CompareOrdinal(u.Name?.ToString(), ns) > 0);
			var at = following != null ? text.Lines.GetLineFromPosition(following.SpanStart).Start
				: usings.Count > 0 ? text.Lines.GetLineFromPosition(usings[^1].Span.End).EndIncludingLineBreak : 0;
			m_newUsings.Add((tree, at, ns, lineBreak));
		}

		// The usings to insert: by position, then by name, so two usings
		// inserted at one line are in order.
		private readonly List<(SyntaxTree Tree, int At, string Namespace, string Break)> m_newUsings = new();

		private void InsertUsings()
		{
			foreach (var (tree, at, ns, lineBreak) in m_newUsings.OrderBy(u => u.At).ThenBy(u => u.Namespace, StringComparer.Ordinal))
				Edit(tree, new TextSpan(at, 0), $"using {ns};{lineBreak}");
		}
	}
}
