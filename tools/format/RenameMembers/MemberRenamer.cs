using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace RenameMembers;

// One assembly to compile: its sources, metadata references, the other
// projects it references by name, and its options.
public sealed record Project(
	string Name,
	IReadOnlyList<SyntaxTree> Trees,
	IReadOnlyList<MetadataReference> References,
	IReadOnlyList<string> ProjectReferences,
	CSharpCompilationOptions Options);

// Renames members (properties, fields, methods, events) by the symbol every
// identifier binds to, across all the projects that can see them, or says
// why not.
//
// Every identifier, cref and declaration bound to a renamed member changes;
// comments, strings and inactive `#if` code do not. A `new` modifier that no
// longer hides anything after the rename (CS0109) is removed with it.
//
// A rename is refused when:
// - the member is not declared in source of the named assembly, or is
//   virtual, abstract, an override, or implements an interface member (all of
//   them would have to be renamed together);
// - a member of the new name exists on the declaring type, a base type or a
//   derived type, or a local, parameter or member of that name is visible
//   where the member is used by a simple name;
// - a use is ambiguous (binds to candidates only) or observable: `nameof`;
// - the old name appears in an inactive `#if` branch (rename it by hand with
//   the branch active, in a separate commit);
// - after all renames, any project does not compile, has a warning it did not
//   have, or any identifier binds to a different symbol than before, other
//   than the renamed members' new names.
public static class MemberRenamer
{
	public sealed record Result(Dictionary<string, string> Outputs, List<string> Problems, List<string> Applied);

	public static Dictionary<string, CSharpCompilation> Compile(IReadOnlyList<Project> projects, Func<SyntaxTree, SyntaxTree>? replace = null)
	{
		var byName = projects.ToDictionary(p => p.Name);
		var built = new Dictionary<string, CSharpCompilation>();
		CSharpCompilation Build(Project project, HashSet<string> visiting)
		{
			if (built.TryGetValue(project.Name, out var done))
				return done;
			if (!visiting.Add(project.Name))
				throw new InvalidOperationException($"projects reference each other in a cycle at {project.Name}");
			var references = project.References.ToList();
			foreach (var name in project.ProjectReferences)
				references.Add(Build(byName[name], visiting).ToMetadataReference());
			var trees = replace == null ? project.Trees : project.Trees.Select(replace).ToList();
			var compilation = CSharpCompilation.Create(project.Name, trees, references, project.Options);
			built[project.Name] = compilation;
			return compilation;
		}
		foreach (var project in projects)
			Build(project, new HashSet<string>());
		return built;
	}

	public static Result Apply(IReadOnlyList<Project> projects, IReadOnlyList<MemberRename> renames)
	{
		var problems = new List<string>();
		var applied = new List<string>();
		var outputs = new Dictionary<string, string>();
		var before = Compile(projects);
		foreach (var (name, compilation) in before)
		{
			foreach (var error in compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(5))
				problems.Add($"{name} does not compile before the renames: {error}");
		}
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);

		// The renamed symbols, by documentation ID and declaring assembly.
		var targets = new Dictionary<(string Assembly, string Id), MemberRename>();
		foreach (var rename in renames)
		{
			var problem = MemberRenameMapping.Check(rename) ?? CheckTarget(before, rename);
			if (problem != null)
				problems.Add($"{rename.Member}: {problem}");
			else
				targets[(rename.Assembly, rename.Member)] = rename;
		}
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);

		MemberRename? Target(ISymbol? symbol)
		{
			if (symbol == null || symbol.ContainingAssembly == null)
				return null;
			var definition = symbol.OriginalDefinition;
			var id = definition.GetDocumentationCommentId();
			return id != null && targets.TryGetValue((definition.ContainingAssembly.Name, id), out var rename) ? rename : null;
		}

		// Every token to rename, per tree, and the declarations renamed.
		var edits = new Dictionary<SyntaxTree, Dictionary<int, (TextSpan Span, string Name)>>();
		var declarations = new List<(SyntaxTree Tree, int Position, MemberRename Rename)>();
		var uses = renames.ToDictionary(r => r, _ => 0);
		var oldNames = renames.Select(r => r.Old).ToHashSet(StringComparer.Ordinal);
		foreach (var project in projects)
		{
			var compilation = before[project.Name];
			foreach (var tree in project.Trees)
			{
				var model = compilation.GetSemanticModel(tree);
				var root = tree.GetRoot();
				foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
				{
					foreach (var token in SyntaxFactory.ParseTokens(trivia.ToString()).Where(t => t.IsKind(SyntaxKind.IdentifierToken) && oldNames.Contains(t.ValueText)))
					{
						var line = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
						problems.Add($"{tree.FilePath}: `{token.ValueText}` appears in an inactive #if branch (from line {line}); check it by hand with that branch active");
					}
				}
				foreach (var node in root.DescendantNodes(descendIntoTrivia: true))
				{
					SyntaxToken identifier;
					ISymbol? symbol;
					switch (node)
					{
						case SimpleNameSyntax simple when oldNames.Contains(simple.Identifier.ValueText):
						{
							identifier = simple.Identifier;
							var info = model.GetSymbolInfo(simple);
							symbol = info.Symbol;
							if (symbol == null && info.CandidateSymbols.Any(c => Target(c) != null))
							{
								problems.Add($"{Where(identifier)}: `{identifier.ValueText}` binds to candidates only ({info.CandidateReason})");
								continue;
							}
							if (Target(symbol) != null && simple.Ancestors().OfType<InvocationExpressionSyntax>().Any(i =>
								i.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" } && model.GetSymbolInfo(i).Symbol == null))
							{
								problems.Add($"{Where(identifier)}: `{identifier.ValueText}` is used in nameof, so its spelling is observable");
								continue;
							}
							break;
						}
						case PropertyDeclarationSyntax property when oldNames.Contains(property.Identifier.ValueText):
							identifier = property.Identifier;
							symbol = model.GetDeclaredSymbol(property);
							break;
						case MethodDeclarationSyntax method when oldNames.Contains(method.Identifier.ValueText):
							identifier = method.Identifier;
							symbol = model.GetDeclaredSymbol(method);
							break;
						case EventDeclarationSyntax e when oldNames.Contains(e.Identifier.ValueText):
							identifier = e.Identifier;
							symbol = model.GetDeclaredSymbol(e);
							break;
						case VariableDeclaratorSyntax variable when oldNames.Contains(variable.Identifier.ValueText)
							&& variable.Parent?.Parent is BaseFieldDeclarationSyntax:
							identifier = variable.Identifier;
							symbol = model.GetDeclaredSymbol(variable);
							break;
						default:
							continue;
					}
					var rename = Target(symbol);
					if (rename == null)
						continue;
					if (node is SimpleNameSyntax use)
					{
						var collision = UseCollision(use, model, rename);
						if (collision != null)
						{
							problems.Add($"{Where(identifier)}: {collision}");
							continue;
						}
					}
					else
					{
						declarations.Add((tree, identifier.SpanStart, rename));
					}
					if (!edits.TryGetValue(tree, out var treeEdits))
						edits[tree] = treeEdits = new Dictionary<int, (TextSpan, string)>();
					treeEdits[identifier.SpanStart] = (identifier.Span, rename.New);
					uses[rename]++;
				}
			}
		}
		foreach (var (rename, count) in uses)
			applied.Add($"{rename.Assembly} {rename.Member} → {rename.New}: {count} identifiers");
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);

		// Rename, then drop the `new` of a renamed declaration that hides
		// nothing now.
		var renamed = edits.ToDictionary(e => e.Key, e => e.Key.WithChangedText(e.Key.GetText().WithChanges(e.Value.Values.Select(v => new TextChange(v.Span, v.Name)))));
		SyntaxTree Renamed(SyntaxTree tree) => renamed.TryGetValue(tree, out var changed) ? changed : tree;
		var after = Compile(projects, Renamed);
		var drops = new Dictionary<SyntaxTree, List<TextChange>>();
		foreach (var (tree, position, rename) in declarations)
		{
			var newTree = Renamed(tree);
			var compilation = after.Values.First(c => c.SyntaxTrees.Contains(newTree));
			var declaration = newTree.GetRoot().FindToken(position).Parent!.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().First();
			var newModifier = declaration.Modifiers.FirstOrDefault(m => m.IsKind(SyntaxKind.NewKeyword));
			if (newModifier == default)
				continue;
			var hidesNothing = compilation.GetSemanticModel(newTree).GetDiagnostics(declaration.Span)
				.Any(d => d.Id == "CS0109");
			if (!hidesNothing)
				continue;
			if (!drops.TryGetValue(tree, out var changes))
				drops[tree] = changes = new List<TextChange>();
			changes.Add(new TextChange(TextSpan.FromBounds(newModifier.SpanStart, newModifier.TrailingTrivia.Span.End), ""));
			applied.Add($"{Where(newModifier)}: `new` removed from {rename.Member}, which hides nothing as {rename.New}");
		}
		foreach (var (tree, changes) in drops)
			renamed[tree] = Renamed(tree).WithChangedText(Renamed(tree).GetText().WithChanges(changes));
		after = Compile(projects, Renamed);

		foreach (var project in projects)
		{
			var oldCompilation = before[project.Name];
			var newCompilation = after[project.Name];
			foreach (var error in newCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(10))
				problems.Add($"{project.Name}: after the renames: {error}");
			var oldWarnings = Warnings(oldCompilation);
			foreach (var warning in Warnings(newCompilation).Where(w => !oldWarnings.Contains(w)))
				problems.Add($"{project.Name}: new warning after the renames: {warning}");
			foreach (var tree in project.Trees)
				problems.AddRange(CompareBindings(tree, oldCompilation.GetSemanticModel(tree), Renamed(tree), newCompilation.GetSemanticModel(Renamed(tree)), targets));
		}
		if (problems.Count == 0)
		{
			foreach (var tree in renamed.Keys)
				outputs[tree.FilePath] = Renamed(tree).GetText().ToString();
		}
		return new Result(outputs, problems, applied);
	}

	private static string Where(SyntaxToken token)
	{
		var span = token.GetLocation().GetLineSpan();
		return $"{span.Path}:{span.StartLinePosition.Line + 1}";
	}

	private static string? CheckTarget(Dictionary<string, CSharpCompilation> compilations, MemberRename rename)
	{
		if (!compilations.TryGetValue(rename.Assembly, out var compilation))
			return $"no project is called {rename.Assembly}";
		var symbol = DocumentationCommentId.GetFirstSymbolForDeclarationId(rename.Member, compilation);
		if (symbol == null || !SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, compilation.Assembly))
			return $"{rename.Assembly} declares no such member";
		if (symbol.IsVirtual || symbol.IsAbstract || symbol.IsOverride)
			return "virtual, abstract and override members are not supported";
		var type = symbol.ContainingType;
		if (type.AllInterfaces.SelectMany(i => i.GetMembers()).Any(m => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(m), symbol)))
			return "it implements an interface member";
		// The new name must be free on the type, its bases and every type
		// derived from it in any project.
		foreach (var current in BaseChain(type))
		{
			var clash = current.GetMembers(rename.New).FirstOrDefault();
			if (clash != null)
				return $"`{rename.New}` is already {clash.ToDisplayString()}";
		}
		foreach (var other in compilations.Values)
		{
			foreach (var derived in AllTypes(other.Assembly.GlobalNamespace).Where(t => BaseChain(t).Skip(1).Any(b => SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, type.OriginalDefinition))))
			{
				var clash = derived.GetMembers(rename.New).FirstOrDefault();
				if (clash != null)
					return $"`{rename.New}` is already {clash.ToDisplayString()}, in a derived type";
			}
		}
		return null;
	}

	// Where a simple name is used, the new name must not mean something else:
	// `x.New` looks in x's type, a bare `New` in scope.
	private static string? UseCollision(SimpleNameSyntax use, SemanticModel model, MemberRename rename)
	{
		var position = use.SpanStart;
		if (use.Parent is MemberAccessExpressionSyntax access && access.Name == use)
		{
			var container = model.GetTypeInfo(access.Expression).Type;
			var found = container == null ? default : model.LookupSymbols(position, container, rename.New);
			return found.IsDefaultOrEmpty ? null : $"`{rename.New}` already means {found[0].ToDisplayString()} on {container}";
		}
		if (use.Parent is MemberBindingExpressionSyntax || use.Parent is QualifiedNameSyntax || use.Parent is AliasQualifiedNameSyntax)
			return null;
		var visible = model.LookupSymbols(position, name: rename.New);
		return visible.IsDefaultOrEmpty ? null : $"`{rename.New}` would collide with or shadow {visible[0].Kind.ToString().ToLowerInvariant()} {visible[0].ToDisplayString()}";
	}

	private static IEnumerable<INamedTypeSymbol> BaseChain(INamedTypeSymbol? type)
	{
		for (var current = type; current != null; current = current.BaseType)
			yield return current;
	}

	private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
	{
		foreach (var type in ns.GetTypeMembers())
		{
			yield return type;
			foreach (var nested in Nested(type))
				yield return nested;
		}
		foreach (var child in ns.GetNamespaceMembers())
		{
			foreach (var type in AllTypes(child))
				yield return type;
		}
	}

	private static IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol type)
	{
		foreach (var nested in type.GetTypeMembers())
		{
			yield return nested;
			foreach (var deeper in Nested(nested))
				yield return deeper;
		}
	}

	private static HashSet<string> Warnings(CSharpCompilation compilation) =>
		compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Warning)
			.Select(d => $"{d.Id} {d.Location.GetLineSpan().Path}:{d.Location.GetLineSpan().StartLinePosition.Line + 1}")
			.ToHashSet(StringComparer.Ordinal);

	// Every identifier (also in crefs) binds to the same symbol before and
	// after, a renamed member to itself under its new name. Locals, parameters,
	// range variables and labels are compared by the position of their
	// declaring identifier among the tree's identifiers, which no rename
	// moves.
	private static IEnumerable<string> CompareBindings(SyntaxTree oldTree, SemanticModel oldModel, SyntaxTree newTree, SemanticModel newModel,
		Dictionary<(string Assembly, string Id), MemberRename> targets)
	{
		var oldTokens = Identifiers(oldTree);
		var newTokens = Identifiers(newTree);
		if (oldTokens.Count != newTokens.Count)
		{
			yield return $"{oldTree.FilePath}: the number of identifiers changed";
			yield break;
		}
		var oldIndex = Index(oldTokens);
		var newIndex = Index(newTokens);
		for (var i = 0; i < oldTokens.Count; i++)
		{
			var beforeSymbol = Bound(oldTokens[i], oldModel);
			var expected = Key(beforeSymbol, oldTree, oldIndex);
			var rename = beforeSymbol?.OriginalDefinition is { ContainingAssembly: not null } definition
				&& definition.GetDocumentationCommentId() is { } id
				&& targets.TryGetValue((definition.ContainingAssembly.Name, id), out var found) ? found : null;
			if (rename != null)
				expected = $"renamed {rename.Assembly} {rename.Member} → {rename.New}";
			var afterSymbol = Bound(newTokens[i], newModel);
			var actual = Key(afterSymbol, newTree, newIndex);
			if (rename != null && afterSymbol?.OriginalDefinition is { ContainingAssembly: not null } newDefinition
				&& newDefinition.ContainingAssembly.Name == rename.Assembly
				&& newDefinition.GetDocumentationCommentId() == rename.Member[..2] + rename.Type + "." + rename.New + Parameters(rename.Member))
				actual = $"renamed {rename.Assembly} {rename.Member} → {rename.New}";
			if (expected != actual)
				yield return $"{oldTree.FilePath}:{oldTokens[i].GetLocation().GetLineSpan().StartLinePosition.Line + 1}: `{oldTokens[i].ValueText}` bound to {expected}, now to {actual}";
		}
	}

	private static string Parameters(string id)
	{
		var open = id.IndexOf('(');
		return open < 0 ? "" : id[open..];
	}

	private static List<SyntaxToken> Identifiers(SyntaxTree tree) =>
		tree.GetRoot().DescendantTokens(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.IdentifierToken)).ToList();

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
}
