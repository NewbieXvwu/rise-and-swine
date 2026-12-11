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
// longer hides anything after the rename (CS0109) is removed with it. A
// `this.` before a renamed field is dropped when the new name is not shadowed
// there by a local, parameter, range variable or local function, as AGENTS.md
// asks ("No `this.` unless needed"); the binding comparison below refuses the
// rename if the simple name would bind to something else after all. When the
// mapping asks, `[FormerlySerializedAs("Old")]` or `[LevelDataName("Old")]`
// goes on a line of its own above the declaration, with
// `using UnityEngine.Serialization;` among the file's usings if it is missing.
//
// A rename is refused when:
// - the member is not declared in source of the named assembly, or is
//   virtual, abstract, an override, or implements an interface member (all of
//   them would have to be renamed together);
// - a member of the new name exists on the declaring type, a base type or a
//   derived type, or a local, parameter or member of that name is visible
//   where the member is used by a simple name;
// - a use is ambiguous (binds to candidates only) or observable: `nameof`,
//   an inferred anonymous-type member or tuple element name, an argument a
//   [CallerArgumentExpression] captures, an expression tree; or the member
//   passes its own name to a [CallerMemberName] parameter;
// - the old or the new name appears, as an identifier or in a string, in an
//   inactive `#if` branch (rename it by hand with the branch active, in a
//   separate commit);
// - NameGuards refuses it (H3: names stored in data, and the batch's scope);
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

	public static Result Apply(IReadOnlyList<Project> projects, IReadOnlyList<MemberRename> renames, NameGuards? guards = null, string repository = "")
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
			var problem = (rename.Becomes != null ? $"it becomes a {rename.Becomes}, which is checked by check-accessors and made by hand" : null)
				?? MemberRenameMapping.Check(rename) ?? CheckTarget(before, rename, out var symbol)
				?? guards?.Check(rename, symbol!, before, repository);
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
		var thisDrops = new Dictionary<MemberRename, int>();
		var oldNames = renames.Select(r => r.Old).ToHashSet(StringComparer.Ordinal);
		var anyNames = renames.SelectMany(r => new[] { r.Old, r.New }).ToHashSet(StringComparer.Ordinal);
		foreach (var project in projects)
		{
			var compilation = before[project.Name];
			foreach (var tree in project.Trees)
			{
				var model = compilation.GetSemanticModel(tree);
				var root = tree.GetRoot();
				foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
				{
					// The C# tokenizer reads the inactive text, so a name inside a
					// string ("count" in a GetField call) is seen as well as an
					// identifier, and a comment is not.
					var tokens = SyntaxFactory.ParseTokens(trivia.ToString()).ToList();
					var line = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
					foreach (var token in tokens.Where(t => InactiveNames(t).Any(anyNames.Contains)))
					{
						var name = InactiveNames(token).First(anyNames.Contains);
						var what = token.IsKind(SyntaxKind.IdentifierToken) ? $"`{name}`" : $"the string \"{name}\"";
						problems.Add($"{tree.FilePath}: {what} appears in an inactive #if branch (from line {line}); check it by hand with that branch active");
					}
					foreach (var problem in InactiveReflection(tokens, anyNames))
						problems.Add($"{tree.FilePath}: in the inactive #if branch from line {line}, {problem}; check it by hand with that branch active");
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
							if (Target(symbol) != null && Observable(simple, model) is { } observable)
							{
								problems.Add($"{Where(identifier)}: `{identifier.ValueText}` {observable}, so its spelling is observable");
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
					TextSpan? thisSpan = null;
					if (node is SimpleNameSyntax use)
					{
						var collision = UseCollision(use, model, rename);
						if (collision != null)
						{
							problems.Add($"{Where(identifier)}: {collision}");
							continue;
						}
						// A field reached through `this.` keeps it only when
						// the new name would bind to something in scope.
						if (symbol is IFieldSymbol)
							thisSpan = NeedlessThis(use, model, rename.New);
					}
					else
					{
						declarations.Add((tree, identifier.SpanStart, rename));
					}
					if (!edits.TryGetValue(tree, out var treeEdits))
						edits[tree] = treeEdits = new Dictionary<int, (TextSpan, string)>();
					if (thisSpan is { } prefix)
					{
						treeEdits[prefix.Start] = (prefix, "");
						thisDrops[rename] = thisDrops.GetValueOrDefault(rename) + 1;
					}
					treeEdits[identifier.SpanStart] = (identifier.Span, rename.New);
					uses[rename]++;
				}
			}
		}
		foreach (var (rename, count) in uses)
			applied.Add($"{rename.Assembly} {rename.Member} → {rename.New}: {count} identifiers");
		foreach (var (rename, count) in thisDrops)
			applied.Add($"{rename.Assembly} {rename.Member} → {rename.New}: {count} `this.` dropped");
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);

		// The requested attributes go on lines of their own above the renamed
		// declarations, with the using FormerlySerializedAs needs.
		var insertions = new Dictionary<SyntaxTree, SortedDictionary<int, string>>();
		void Insert(SyntaxTree tree, int line, string text)
		{
			if (!insertions.TryGetValue(tree, out var lines))
				insertions[tree] = lines = new SortedDictionary<int, string>();
			lines[line] = lines.GetValueOrDefault(line, "") + text;
		}
		var usingAdded = new HashSet<(SyntaxTree, string)>();
		foreach (var (tree, position, rename) in declarations.Where(d => d.Rename.FormerlySerializedAs || d.Rename.LevelDataName))
		{
			var text = tree.GetText();
			var declaration = tree.GetRoot().FindToken(position).Parent!.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().First();
			var first = declaration.GetFirstToken();
			var line = text.Lines.GetLineFromPosition(first.SpanStart);
			var indent = text.ToString(TextSpan.FromBounds(line.Start, first.SpanStart));
			if (indent.Trim(' ', '\t').Length > 0)
			{
				problems.Add($"{Where(first)}: the declaration of {rename.Member} does not start its line, so its attribute would not have a line of its own");
				continue;
			}
			var end = text.ToString(TextSpan.FromBounds(line.End, line.EndIncludingLineBreak));
			if (rename.FormerlySerializedAs)
				Insert(tree, line.LineNumber, $"{indent}[FormerlySerializedAs(\"{rename.Old}\")]{end}");
			if (rename.LevelDataName)
				Insert(tree, line.LineNumber, $"{indent}[LevelDataName(\"{rename.Old}\")]{end}");
			// Code inside RiseAndSwine.Core (or a namespace nested in it) sees
			// LevelDataName without a using. This one goes first: two usings
			// inserted at the same line keep the order of these calls.
			if (rename.LevelDataName && !InCoreNamespace(declaration))
				InsertUsing(tree, declaration, MemberRenameMapping.LevelDataNameNamespace, end);
			if (rename.FormerlySerializedAs)
				InsertUsing(tree, declaration, MemberRenameMapping.SerializationNamespace, end);
		}

		static bool InCoreNamespace(SyntaxNode node) =>
			(string.Join(".", node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(ns => ns.Name.ToString())) + ".")
				.StartsWith(MemberRenameMapping.LevelDataNameNamespace + ".", StringComparison.Ordinal);

		// Adds `using Namespace;` once per file when no using in scope of the
		// declaration names it, before the first plain using that sorts after
		// it, or after the last one.
		void InsertUsing(SyntaxTree tree, MemberDeclarationSyntax declaration, string ns, string end)
		{
			if (!usingAdded.Add((tree, ns)) || declaration.Ancestors().SelectMany(a => a switch
				{
					CompilationUnitSyntax unit => unit.Usings,
					BaseNamespaceDeclarationSyntax n => n.Usings,
					_ => default,
				}).Any(u => MemberRenameMapping.IsUsing(u, ns)))
				return;
			var text = tree.GetText();
			var usings = ((CompilationUnitSyntax)tree.GetRoot()).Usings;
			var following = usings.FirstOrDefault(u => u.Alias == null && u.StaticKeyword.RawKind == 0
				&& string.CompareOrdinal(u.Name?.ToString(), ns) > 0);
			var at = following != null ? text.Lines.GetLineFromPosition(following.SpanStart).LineNumber
				: usings.Count > 0 ? text.Lines.GetLineFromPosition(usings[^1].Span.End).LineNumber + 1 : 0;
			var anchor = text.Lines[Math.Min(at, text.Lines.Count - 1)];
			var usingEnd = text.ToString(TextSpan.FromBounds(anchor.End, anchor.EndIncludingLineBreak));
			Insert(tree, at, $"using {ns};" + (usingEnd.Length > 0 ? usingEnd : end));
		}
		if (problems.Count > 0)
			return new Result(outputs, problems, applied);

		// The changes to each tree: renamed identifiers and inserted lines.
		var changes = new Dictionary<SyntaxTree, List<TextChange>>();
		foreach (var tree in edits.Keys.Concat(insertions.Keys).Distinct())
		{
			var list = edits.TryGetValue(tree, out var treeEdits) ? treeEdits.Values.Select(v => new TextChange(v.Span, v.Name)).ToList() : new List<TextChange>();
			if (insertions.TryGetValue(tree, out var lines))
			{
				var text = tree.GetText();
				list.AddRange(lines.Select(l => new TextChange(new TextSpan(l.Key < text.Lines.Count ? text.Lines[l.Key].Start : text.Length, 0), l.Value)));
			}
			changes[tree] = list.OrderBy(c => c.Span.Start).ThenBy(c => c.Span.Length).ToList();
		}
		// The lines inserted into each renamed tree, by their line number there.
		var inserted = new Dictionary<SyntaxTree, SortedSet<int>>();
		foreach (var (tree, lines) in insertions)
		{
			var numbers = new SortedSet<int>();
			var shift = 0;
			foreach (var (line, text) in lines)
			{
				var count = SourceText.From(text).Lines.Count - 1;
				for (var k = 0; k < count; k++)
					numbers.Add(line + shift + k);
				shift += count;
			}
			inserted[tree] = numbers;
		}
		// Where a position of the old tree is in the renamed one.
		int Map(SyntaxTree tree, int position) =>
			position + (changes.TryGetValue(tree, out var list) ? list.Where(c => c.Span.Start < position || (c.Span.Length == 0 && c.Span.Start == position)).Sum(c => c.NewText!.Length - c.Span.Length) : 0);

		// Rename, then drop the `new` of a renamed declaration that hides
		// nothing now.
		var renamed = changes.ToDictionary(e => e.Key, e => e.Key.WithChangedText(e.Key.GetText().WithChanges(e.Value)));
		SyntaxTree Renamed(SyntaxTree tree) => renamed.TryGetValue(tree, out var changed) ? changed : tree;
		var after = Compile(projects, Renamed);
		var drops = new Dictionary<SyntaxTree, List<TextChange>>();
		foreach (var (tree, position, rename) in declarations)
		{
			var newTree = Renamed(tree);
			var compilation = after.Values.First(c => c.SyntaxTrees.Contains(newTree));
			var declaration = newTree.GetRoot().FindToken(Map(tree, position)).Parent!.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().First();
			var newModifier = declaration.Modifiers.FirstOrDefault(m => m.IsKind(SyntaxKind.NewKeyword));
			if (newModifier == default)
				continue;
			var hidesNothing = compilation.GetSemanticModel(newTree).GetDiagnostics(declaration.Span)
				.Any(d => d.Id == "CS0109");
			if (!hidesNothing)
				continue;
			if (!drops.TryGetValue(tree, out var treeDrops))
				drops[tree] = treeDrops = new List<TextChange>();
			treeDrops.Add(new TextChange(TextSpan.FromBounds(newModifier.SpanStart, newModifier.TrailingTrivia.Span.End), ""));
			applied.Add($"{Where(newModifier)}: `new` removed from {rename.Member}, which hides nothing as {rename.New}");
		}
		foreach (var (tree, treeDrops) in drops)
			renamed[tree] = Renamed(tree).WithChangedText(Renamed(tree).GetText().WithChanges(treeDrops));
		after = Compile(projects, Renamed);
		foreach (var (tree, lines) in inserted)
		{
			applied.Add($"{tree.FilePath}: inserted {string.Join(", ", lines.Select(l => "line " + (l + 1)))}");
			var newTree = Renamed(tree);
			var model = after.Values.First(c => c.SyntaxTrees.Contains(newTree)).GetSemanticModel(newTree);
			foreach (var attribute in newTree.GetRoot().DescendantNodes().OfType<AttributeSyntax>()
				.Where(a => lines.Contains(a.GetLocation().GetLineSpan().StartLinePosition.Line)))
			{
				var bound = model.GetSymbolInfo(attribute).Symbol?.ContainingType.ToDisplayString();
				if (bound is not ("UnityEngine.Serialization.FormerlySerializedAsAttribute" or "RiseAndSwine.Core.LevelDataNameAttribute"))
					problems.Add($"{tree.FilePath}:{attribute.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: the inserted attribute binds to {bound ?? "nothing"}");
			}
		}

		foreach (var project in projects)
		{
			var oldCompilation = before[project.Name];
			var newCompilation = after[project.Name];
			foreach (var error in newCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(10))
				problems.Add($"{project.Name}: after the renames: {error}");
			var oldWarnings = Warnings(oldCompilation, _ => null);
			var newWarnings = Warnings(newCompilation, path => project.Trees.FirstOrDefault(t => t.FilePath == path) is { } tree && inserted.TryGetValue(tree, out var lines) ? lines : null);
			foreach (var warning in newWarnings.Where(w => !oldWarnings.Contains(w)))
				problems.Add($"{project.Name}: new warning after the renames: {warning}");
			foreach (var tree in project.Trees)
				problems.AddRange(CompareBindings(tree, oldCompilation.GetSemanticModel(tree), Renamed(tree), newCompilation.GetSemanticModel(Renamed(tree)), targets,
					inserted.GetValueOrDefault(tree)));
		}
		if (problems.Count == 0)
		{
			foreach (var tree in renamed.Keys)
				outputs[tree.FilePath] = Renamed(tree).GetText().ToString();
		}
		return new Result(outputs, problems, applied);
	}

	// Calls that find members by name (always), and those that take one only
	// when given a string (Invoke and coroutines take delegates too).
	private static readonly HashSet<string> NameCalls = new(StringComparer.Ordinal)
	{
		"GetField", "GetProperty", "GetMethod", "GetMember", "GetEvent", "GetNestedType", "InvokeMember", "GetRuntimeField", "GetRuntimeProperty",
		"GetRuntimeMethod", "GetRuntimeEvent", "GetDeclaredField", "GetDeclaredProperty", "GetDeclaredMethod", "GetDeclaredMethods", "GetDeclaredEvent",
		"GetDeclaredNestedType", "SendMessage", "SendMessageUpwards", "BroadcastMessage", "InvokeRepeating", "CancelInvoke", "IsInvoking",
		"FindProperty", "FindPropertyRelative",
	};

	private static readonly HashSet<string> ListCalls = new(StringComparer.Ordinal)
	{
		"GetFields", "GetProperties", "GetMethods", "GetMembers", "GetEvents", "GetNestedTypes", "GetRuntimeFields", "GetRuntimeProperties",
		"GetRuntimeMethods", "GetRuntimeEvents",
	};

	private static readonly HashSet<string> MaybeNameCalls = new(StringComparer.Ordinal) { "Invoke", "StartCoroutine", "StopCoroutine" };

	// Reflection in inactive code, read from its tokens (there is no semantic
	// model there): a call that lists members, or takes a name that is not a
	// single string literal (a concatenation, a variable), may reach any
	// member, so it refuses every rename; a literal given with IgnoreCase in
	// the arguments is compared ignoring case.
	private static IEnumerable<string> InactiveReflection(List<SyntaxToken> tokens, HashSet<string> names)
	{
		for (var i = 0; i + 1 < tokens.Count; i++)
		{
			var name = tokens[i].ValueText;
			if (!tokens[i].IsKind(SyntaxKind.IdentifierToken) || !tokens[i + 1].IsKind(SyntaxKind.OpenParenToken)
				|| !(NameCalls.Contains(name) || ListCalls.Contains(name) || MaybeNameCalls.Contains(name)))
				continue;
			// The arguments, split at the commas outside nested brackets.
			var arguments = new List<List<SyntaxToken>> { new() };
			var depth = 0;
			for (var k = i + 2; k < tokens.Count; k++)
			{
				var kind = tokens[k].Kind();
				if (kind is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken or SyntaxKind.OpenBraceToken)
					depth++;
				else if (kind is SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken or SyntaxKind.CloseBraceToken && depth-- == 0)
					break;
				if (kind == SyntaxKind.CommaToken && depth == 0)
					arguments.Add(new List<SyntaxToken>());
				else
					arguments[^1].Add(tokens[k]);
			}
			var first = arguments[0];
			var ignoreCase = arguments.Skip(1).SelectMany(a => a).Any(t => t.ValueText == "IgnoreCase");
			if (ListCalls.Contains(name))
			{
				yield return $"{name}() lists members";
				continue;
			}
			if (first.Count == 0)
				continue;
			var literal = first.Count == 1 && first[0].IsKind(SyntaxKind.StringLiteralToken);
			var stringy = first.Any(t => t.Kind() is SyntaxKind.StringLiteralToken or SyntaxKind.InterpolatedStringToken);
			if (MaybeNameCalls.Contains(name) && !stringy)
				continue;
			if (!literal)
				yield return $"{name}({string.Concat(first.Select(t => t.Text))}) finds members by a name that is not a single string literal";
			else if (ignoreCase && names.FirstOrDefault(n => string.Equals(n, first[0].ValueText, StringComparison.OrdinalIgnoreCase)) is { } match)
				yield return $"{name}(\"{first[0].ValueText}\") ignores case and matches `{match}`";
		}
	}

	// The names an identifier or a string token of inactive code holds: for an
	// interpolated string, its text parts and the identifiers in its holes.
	internal static IEnumerable<string> InactiveNames(SyntaxToken token)
	{
		switch (token.Kind())
		{
			case SyntaxKind.IdentifierToken or SyntaxKind.StringLiteralToken or SyntaxKind.Utf8StringLiteralToken
				or SyntaxKind.SingleLineRawStringLiteralToken or SyntaxKind.MultiLineRawStringLiteralToken:
				return new[] { token.ValueText };
			case SyntaxKind.InterpolatedStringToken:
				return SyntaxFactory.ParseExpression(token.Text).DescendantTokens()
					.Where(t => t.IsKind(SyntaxKind.InterpolatedStringTextToken) || t.IsKind(SyntaxKind.IdentifierToken)).Select(t => t.ValueText);
			default:
				return Array.Empty<string>();
		}
	}

	internal static string Where(SyntaxToken token)
	{
		var span = token.GetLocation().GetLineSpan();
		return $"{span.Path}:{span.StartLinePosition.Line + 1}";
	}

	private static string? CheckTarget(Dictionary<string, CSharpCompilation> compilations, MemberRename rename, out ISymbol? symbol) =>
		CheckMember(compilations, rename, out symbol) ?? CheckNewName(compilations, rename, symbol!);

	// Whether the member can be renamed at all: it is declared in source of
	// the assembly, is not virtual, abstract or an override, implements no
	// interface member (also for a derived type), and does not pass its own
	// name to a [CallerMemberName] parameter.
	internal static string? CheckMember(IReadOnlyDictionary<string, CSharpCompilation> compilations, MemberRename rename, out ISymbol? symbol)
	{
		symbol = null;
		if (!compilations.TryGetValue(rename.Assembly, out var compilation))
			return $"no project is called {rename.Assembly}";
		symbol = DocumentationCommentId.GetFirstSymbolForDeclarationId(rename.Member, compilation);
		if (symbol == null || !SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, compilation.Assembly))
			return $"{rename.Assembly} declares no such member";
		if (symbol.IsVirtual || symbol.IsAbstract || symbol.IsOverride)
			return "virtual, abstract and override members are not supported";
		var target = symbol;
		// On a type derived from a generic base the implementation is the
		// constructed member (B<int>.Run), so definitions are compared.
		bool Implements(INamedTypeSymbol type) =>
			type.AllInterfaces.SelectMany(i => i.GetMembers()).Any(m =>
				SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(m)?.OriginalDefinition, target.OriginalDefinition));
		var declaring = symbol.ContainingType;
		if (Implements(declaring) || Derived(compilations, declaring).Any(Implements))
			return "it implements an interface member";
		if (CallerMemberName(symbol, compilation) is { } line)
			return $"line {line} passes its name to a [CallerMemberName] parameter";
		return null;
	}

	// The new name must be free on the type, its bases and every type derived
	// from it in any project, and not be the type's name or a type parameter's.
	private static string? CheckNewName(IReadOnlyDictionary<string, CSharpCompilation> compilations, MemberRename rename, ISymbol symbol)
	{
		var type = symbol.ContainingType;
		if (type.Name == rename.New || type.TypeParameters.Any(p => p.Name == rename.New))
			return $"`{rename.New}` is the name of {type.ToDisplayString()} or one of its type parameters";
		foreach (var current in BaseChain(type))
		{
			var clash = current.GetMembers(rename.New).FirstOrDefault();
			if (clash != null)
				return $"`{rename.New}` is already {clash.ToDisplayString()}";
		}
		foreach (var derived in Derived(compilations, type))
		{
			var clash = derived.GetMembers(rename.New).FirstOrDefault();
			if (clash != null)
				return $"`{rename.New}` is already {clash.ToDisplayString()}, in a derived type";
		}
		return null;
	}

	internal static IEnumerable<INamedTypeSymbol> Derived(IReadOnlyDictionary<string, CSharpCompilation> compilations, INamedTypeSymbol type) =>
		compilations.Values.SelectMany(c => NameGuards.AllTypes(c.Assembly.GlobalNamespace))
			.Where(t => BaseChain(t).Skip(1).Any(b => SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, type.OriginalDefinition)));

	// Why a use of a renamed member makes its spelling observable, or null.
	internal static string? Observable(SimpleNameSyntax use, SemanticModel model)
	{
		// `new { x.Old }` and `(x.Old, y)` name the member and the element after it.
		SyntaxNode expression = use.Parent is MemberAccessExpressionSyntax access && access.Name == use ? access : use;
		if (expression.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null })
			return "names an anonymous-type member";
		if (expression.Parent is ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax })
			return "names a tuple element";
		foreach (var ancestor in use.Ancestors())
		{
			if (ancestor is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } nameofCall
				&& model.GetSymbolInfo(nameofCall).Symbol == null)
				return "is used in nameof";
			if (ancestor is ArgumentSyntax argument && model.GetOperation(argument) is Microsoft.CodeAnalysis.Operations.IArgumentOperation { Parameter: { } parameter }
				&& parameter.ContainingSymbol is IMethodSymbol method
				&& method.Parameters.Any(p => p.GetAttributes().Any(a => a.AttributeClass?.Name == "CallerArgumentExpressionAttribute"
					&& a.ConstructorArguments.FirstOrDefault().Value as string == parameter.Name)))
				return $"is in an argument [CallerArgumentExpression] of {method.ToDisplayString()} captures";
			if (ancestor is LambdaExpressionSyntax lambda
				&& model.GetTypeInfo(lambda).ConvertedType is INamedTypeSymbol { Name: "Expression" } converted
				&& converted.ContainingNamespace.ToDisplayString() == "System.Linq.Expressions")
				return "is in an expression tree";
			if (ancestor is MemberDeclarationSyntax)
				break;
		}
		return null;
	}

	// The line where the member's own code calls a method, constructor or
	// indexer with a [CallerMemberName] parameter it leaves to the compiler,
	// or null.
	private static int? CallerMemberName(ISymbol symbol, CSharpCompilation compilation)
	{
		foreach (var reference in symbol.DeclaringSyntaxReferences)
		{
			var model = compilation.GetSemanticModel(reference.SyntaxTree);
			foreach (var node in reference.GetSyntax().DescendantNodes()
				.Where(n => n is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax or ElementAccessExpressionSyntax or ImplicitElementAccessSyntax
					or ElementBindingExpressionSyntax))
			{
				var arguments = model.GetOperation(node) switch
				{
					Microsoft.CodeAnalysis.Operations.IInvocationOperation invocation => invocation.Arguments,
					Microsoft.CodeAnalysis.Operations.IObjectCreationOperation creation => creation.Arguments,
					Microsoft.CodeAnalysis.Operations.IPropertyReferenceOperation indexer => indexer.Arguments,
					_ => default,
				};
				if (!arguments.IsDefault && arguments.Any(a => a.ArgumentKind == Microsoft.CodeAnalysis.Operations.ArgumentKind.DefaultValue
					&& a.Parameter?.GetAttributes().Any(x => x.AttributeClass?.Name == "CallerMemberNameAttribute") == true))
					return node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
			}
		}
		return null;
	}

	// The span of a `this.` before a renamed field that a simple name needs no
	// more, or null when the node is not the name of a member access through
	// `this` or the new name would bind to something else. The accessor
	// rewriter calls this too, for a field it renames.
	internal static TextSpan? NeedlessThis(SimpleNameSyntax use, SemanticModel model, string name) =>
		use.Parent is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax self } access && access.Name == use
			&& !Shadowed(use, model, name) ? TextSpan.FromBounds(self.SpanStart, access.OperatorToken.Span.End) : null;

	// Whether a simple name with the new name would bind to something in scope
	// at the use instead of the renamed field: a local, a parameter, a range
	// variable or a local function. A local declared later in an enclosing
	// block is in that block's declaration space too, so a use before it would
	// not compile without `this.` (CS0841), even when lookup at the use does
	// not show it yet.
	private static bool Shadowed(SimpleNameSyntax use, SemanticModel model, string name)
	{
		if (model.LookupSymbols(use.SpanStart, name: name).Any(s => s is ILocalSymbol or IParameterSymbol or IRangeVariableSymbol
			|| s is IMethodSymbol { MethodKind: MethodKind.LocalFunction }))
			return true;
		foreach (var block in use.Ancestors().OfType<BlockSyntax>())
		{
			if (block.Statements.Any(statement => Declares(statement, name)))
				return true;
		}
		foreach (var section in use.Ancestors().OfType<SwitchSectionSyntax>())
		{
			if (section.Statements.Any(statement => Declares(statement, name)))
				return true;
		}
		return false;
	}

	private static bool Declares(StatementSyntax statement, string name) => statement switch
	{
		LocalDeclarationStatementSyntax declaration => declaration.Declaration.Variables.Any(v => v.Identifier.ValueText == name
			|| v.DescendantNodes(n => n != v.Initializer).OfType<SingleVariableDesignationSyntax>().Any(d => d.Identifier.ValueText == name)),
		LocalFunctionStatementSyntax function => function.Identifier.ValueText == name,
		_ => false,
	};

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

	internal static IEnumerable<INamedTypeSymbol> BaseChain(INamedTypeSymbol? type)
	{
		for (var current = type; current != null; current = current.BaseType)
			yield return current;
	}

	// Each warning as "id path:line", with the line it has without the
	// inserted lines of its file (a warning on an inserted line is new).
	private static HashSet<string> Warnings(CSharpCompilation compilation, Func<string, SortedSet<int>?> inserted) =>
		compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Warning)
			.Select(d =>
			{
				var span = d.Location.GetLineSpan();
				var line = span.StartLinePosition.Line;
				var lines = span.Path == null ? null : inserted(span.Path);
				var old = lines == null ? line : lines.Contains(line) ? -1 : line - lines.Count(l => l < line);
				return $"{d.Id} {span.Path}:{(old < 0 ? "inserted" : (old + 1).ToString())}";
			})
			.ToHashSet(StringComparer.Ordinal);

	// Every identifier (also in crefs) binds to the same symbol before and
	// after, a renamed member to itself under its new name. Locals, parameters,
	// range variables and labels are compared by the position of their
	// declaring identifier among the tree's identifiers, which no rename
	// moves. The identifiers on lines the rename inserted are left out.
	private static IEnumerable<string> CompareBindings(SyntaxTree oldTree, SemanticModel oldModel, SyntaxTree newTree, SemanticModel newModel,
		Dictionary<(string Assembly, string Id), MemberRename> targets, SortedSet<int>? inserted)
	{
		var oldTokens = Identifiers(oldTree);
		var newTokens = Identifiers(newTree).Where(t => inserted == null || !inserted.Contains(t.GetLocation().GetLineSpan().StartLinePosition.Line)).ToList();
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
