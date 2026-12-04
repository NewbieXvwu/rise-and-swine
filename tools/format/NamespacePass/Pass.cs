using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NamespacePass;

// The pass over a whole workspace: which file goes where, which usings and
// aliases each file needs, the rewritten texts, and the proof that every name
// in every file of every assembly and configuration still binds to the same
// entity (under its new name). Nothing is written here (see Program).
//
// Refused, with the reason:
// - a layout entry that is not a first-party source, or a first-party file
//   under a layout root that the layout leaves out;
// - a namespace segment that is also the name of a type the sources can see
//   (inside RiseAndSwine.*, `Camera` would then find the namespace
//   RiseAndSwine.Camera before UnityEngine.Camera);
// - a partial type split over files the layout puts in different namespaces;
// - a third-party file that would need an edit;
// - a file the Rewriter cannot wrap (see Rewriter);
// - after the rewrite, any compile error, more warnings of any kind in a file
//   than before, or any name that binds to something else, in any
//   configuration, that an alias cannot fix;
// - a rewritten file that TextProof does not accept.
public static class Pass
{
	public sealed record TypeMove(string Assembly, string Old, string New);

	public sealed record Result(
		Dictionary<string, string> Outputs,
		Dictionary<string, string> Moves,
		List<TypeMove> Types,
		Dictionary<string, SortedSet<string>> Usings,
		Dictionary<string, SortedDictionary<string, string>> Aliases,
		Dictionary<string, SortedDictionary<int, string>> Qualifications,
		List<string> Problems,
		List<string> Notes);

	public static Result Run(Workspace workspace, Layout layout, IReadOnlySet<string> editable, IReadOnlyList<string> scopes,
		IReadOnlyDictionary<string, string> texts, bool allowThirdParty = false, int maxRounds = 4)
	{
		var problems = new List<string>();
		var notes = new List<string>();
		var outputs = new Dictionary<string, string>(StringComparer.Ordinal);
		var usings = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
		var aliases = new Dictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
		var qualifications = new Dictionary<string, SortedDictionary<int, string>>(StringComparer.Ordinal);
		var moves = layout.ByFile.Where(f => f.Value.NewPath != f.Key).ToDictionary(f => f.Key, f => f.Value.NewPath, StringComparer.Ordinal);
		Result Done() => new(outputs, moves, new List<TypeMove>(), usings, aliases, qualifications, problems, notes);

		var sources = workspace.AllSources.ToHashSet(StringComparer.Ordinal);
		foreach (var file in layout.ByFile.Keys)
		{
			if (!sources.Contains(file))
				problems.Add($"{file}: in the layout, but no assembly compiles it");
			else if (!editable.Contains(file))
				problems.Add($"{file}: in the layout, but it is third-party code, which the pass does not touch");
		}
		foreach (var file in editable.Where(f => scopes.Any(s => f.StartsWith(s, StringComparison.Ordinal)) && !layout.ByFile.ContainsKey(f)))
			problems.Add($"{file}: first-party code under {scopes.First(s => file.StartsWith(s, StringComparison.Ordinal))} that the layout does not place");
		foreach (var (from, to) in moves)
		{
			if (sources.Contains(to) || File.Exists(Path.Combine(workspace.Root, to)))
				problems.Add($"{from}: its new path {to} is taken");
		}
		if (problems.Count > 0)
			return Done();

		var before = workspace.Configurations.ToDictionary(c => c.Name, c => workspace.Compile(c, texts));
		foreach (var (configuration, compilations) in before)
		{
			foreach (var (name, compilation) in compilations)
			{
				foreach (var error in compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(3))
					problems.Add($"{configuration}/{name} does not compile before the pass: {error}");
			}
		}
		if (problems.Count > 0)
			return Done();

		var typeMap = TypeMap(workspace, layout, before, problems, out _);
		var types = typeMap.Select(t => new TypeMove(t.Key.Assembly, t.Key.Name, t.Value)).OrderBy(t => t.Assembly, StringComparer.Ordinal)
			.ThenBy(t => t.Old, StringComparer.Ordinal).ToList();
		Result Finish() => new(outputs, moves, types, usings, aliases, qualifications, problems, notes);
		if (problems.Count > 0)
			return Finish();
		Bindings.TypeRename oldToNew = (assembly, name) => typeMap.TryGetValue((assembly, name), out var renamed) ? renamed : name;
		Bindings.NamespaceRename oldNamespaces = layout.RenamedNamespace;
		Bindings.TypeRename same = (_, name) => name;
		Bindings.NamespaceRename sameNamespace = name => name;

		CheckSegments(before["editor"], layout, typeMap.Values, problems);
		if (problems.Count > 0)
			return Finish();

		// The namespaces each file needs, in every configuration.
		var configurationsOf = workspace.Projects.ToDictionary(p => p.Name, p => workspace.Configurations.Count(c => c.Defines.ContainsKey(p.Name)));
		var inactive = new Dictionary<(string File, int Position), (string Mention, int Count)>();
		var mentions = new Mentions(typeMap, layout);
		foreach (var compilations in before.Values)
		{
			foreach (var compilation in compilations.Values)
			{
				foreach (var tree in compilation.SyntaxTrees)
				{
					var file = Relative(workspace.Root, tree.FilePath);
					var model = compilation.GetSemanticModel(tree);
					foreach (var node in Bindings.Names(tree.GetRoot()))
					{
						if (Bindings.NeedsImport(model, node) is not { } type || !typeMap.TryGetValue((type.ContainingAssembly.Name, FullName(type)), out var newName))
							continue;
						var ns = newName[..newName.LastIndexOf('.')];
						if (!Visible(ns, ContainerAfter(node, file, layout)))
							Add(usings, file, ns);
					}
					// A using static or an alias names its target from the
					// compilation unit, where a usings the pass adds does not help.
					foreach (var directive in tree.GetRoot().DescendantNodes().OfType<UsingDirectiveSyntax>()
						.Where(d => (d.Alias != null || d.StaticKeyword.RawKind != 0) && d.Name != null))
					{
						var target = model.GetSymbolInfo(directive.Name!).Symbol;
						var top = target as INamedTypeSymbol;
						while (top?.ContainingType != null)
							top = top.ContainingType;
						if (top != null && typeMap.TryGetValue((top.ContainingAssembly.Name, FullName(top.OriginalDefinition)), out var moved) && moved != FullName(top.OriginalDefinition)
							|| target is INamespaceSymbol { IsGlobalNamespace: false } ns && layout.RenamedNamespace(ns.ToDisplayString()) != ns.ToDisplayString())
							problems.Add($"{file}:{Line(directive)}: `{directive}` names a type or namespace the pass moves; the pass does not rewrite using static or alias targets, so write it by hand first");
					}
					// Code that this configuration does not compile.
					foreach (var trivia in tree.GetRoot().DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
					{
						foreach (var (position, mention) in mentions.In(trivia))
						{
							var key = (file, position);
							inactive[key] = (mention, inactive.TryGetValue(key, out var seen) ? seen.Count + 1 : 1);
						}
					}
				}
			}
		}
		var projectOf = workspace.Projects.SelectMany(p => p.Sources.Select(s => (s, p.Name))).ToDictionary(x => x.s, x => x.Name, StringComparer.Ordinal);
		foreach (var ((file, position), (mention, count)) in inactive.OrderBy(i => i.Key.File, StringComparer.Ordinal).ThenBy(i => i.Key.Position))
		{
			// Inactive in every configuration that compiles the file: no
			// compiler checks it, so the pass cannot prove a rewrite of it.
			if (count == configurationsOf[projectOf[file]])
				problems.Add($"{file}:{LineAt(texts[file], position)}: code that no configuration compiles mentions {mention}; rewrite it by hand (or check it with that branch's defines) before the pass");
		}

		// String literals that name a moved type the way Type.GetType reads it
		// ("PhysicsReplay, Assembly-CSharp"; tests cannot reference
		// Assembly-CSharp, so they find its types by name).
		var (literals, literalProblems) = TypeNameLiterals(workspace, before, typeMap);
		problems.AddRange(literalProblems);
		if (literals.Count > 0)
			notes.Add($"{literals.Values.Sum(l => l.Count)} string literals in {literals.Count} files that Type.GetType or Assembly.GetType reads name a moved type and get its namespace");
		if (problems.Count > 0)
			return Finish();

		for (var round = 1; ; round++)
		{
			outputs.Clear();
			var roundProblems = new List<string>();
			foreach (var file in workspace.AllSources)
			{
				var target = layout.ByFile.TryGetValue(file, out var placed) ? placed.Namespace : null;
				var needs = usings.TryGetValue(file, out var u) ? u : new SortedSet<string>(StringComparer.Ordinal);
				var fileAliases = aliases.TryGetValue(file, out var a) ? a.Select(p => (p.Key, p.Value)).ToList() : new List<(string, string)>();
				var fileQualifications = qualifications.TryGetValue(file, out var q) ? q.Select(p => (p.Key, p.Value)).ToList() : new List<(int, string)>();
				var fileLiterals = literals.TryGetValue(file, out var l) ? l.Select(p => (p.Key, p.Value)).ToList() : new List<(int, string)>();
				var request = new Rewriter.Request(target, needs, fileAliases, layout.RenamedNamespace, fileQualifications, fileLiterals);
				var options = ParseOptions(workspace, file);
				string text;
				try
				{
					text = Rewriter.Rewrite(texts[file], options, request);
				}
				catch (RewriteException e)
				{
					roundProblems.Add($"{file}: {e.Message}");
					continue;
				}
				if (text == texts[file])
					continue;
				if (!editable.Contains(file))
				{
					var message = $"{file}: third-party code would need {Describe(request)}; the pass does not edit it";
					if (!allowThirdParty)
					{
						roundProblems.Add(message);
						continue;
					}
					if (round == 1)
						notes.Add("BLOCKER (allowed for a dry run): " + message);
				}
				var proof = TextProof.Check(texts[file], text, options, request);
				if (proof != null)
					roundProblems.Add($"{file}: the rewrite {proof}");
				outputs[file] = text;
			}
			if (roundProblems.Count > 0)
			{
				problems.AddRange(roundProblems);
				return Finish();
			}

			var afterTexts = texts.ToDictionary(t => t.Key, t => outputs.TryGetValue(t.Key, out var changed) ? changed : t.Value, StringComparer.Ordinal);
			var newAliases = 0;
			var deferred = new List<string>();
			foreach (var configuration in workspace.Configurations)
			{
				var after = workspace.Compile(configuration, afterTexts, layout.NewPath);
				foreach (var (name, compilation) in after)
				{
					var baseCompilation = before[configuration.Name][name];
					foreach (var error in compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(20))
						roundProblems.Add($"{configuration.Name}/{name}: {Relative(workspace.Root, error.Location.SourceTree?.FilePath ?? "")}: does not compile after the pass: {error.GetMessage()}");
					var warningsBefore = Warnings(workspace.Root, baseCompilation, f => f);
					var warningsAfter = Warnings(workspace.Root, compilation, f => moves.FirstOrDefault(m => m.Value == f).Key ?? f);
					foreach (var (key, count) in warningsAfter.Where(w => w.Value > warningsBefore.GetValueOrDefault(w.Key)))
						roundProblems.Add($"{configuration.Name}/{name}: {key.File}: {count - warningsBefore.GetValueOrDefault(key)} more {key.Id} warning(s) after the pass");

					var afterTrees = compilation.SyntaxTrees.ToDictionary(t => Relative(workspace.Root, t.FilePath), StringComparer.Ordinal);
					foreach (var tree in baseCompilation.SyntaxTrees)
					{
						var file = Relative(workspace.Root, tree.FilePath);
						var afterTree = afterTrees[layout.NewPath(file)];
						var baseModel = baseCompilation.GetSemanticModel(tree);
						var afterModel = compilation.GetSemanticModel(afterTree);
						var a = Bindings.Names(tree.GetRoot(), baseModel);
						var b = Bindings.Names(afterTree.GetRoot(), afterModel);
						if (a.Count != b.Count)
						{
							roundProblems.Add($"{configuration.Name}: {file}: {a.Count} names before the pass, {b.Count} after");
							continue;
						}
						for (var i = 0; i < a.Count; i++)
						{
							if (a[i].Identifier.ValueText != b[i].Identifier.ValueText)
							{
								roundProblems.Add($"{configuration.Name}: {file}: name {i} is `{a[i].Identifier.ValueText}` before and `{b[i].Identifier.ValueText}` after");
								break;
							}
							var was = Bindings.Of(baseModel, a[i], oldToNew, oldNamespaces);
							var now = Bindings.Of(afterModel, b[i], same, sameNamespace);
							if (was == now)
								continue;
							var line = a[i].GetLocation().GetLineSpan().StartLinePosition.Line + 1;
							// Only a type argument changed: fixing the argument fixes this.
							if (Bindings.Definition(baseModel, a[i], oldToNew, oldNamespaces) is { } definition
								&& definition == Bindings.Definition(afterModel, b[i], same, sameNamespace))
							{
								deferred.Add($"{configuration.Name}: {file}:{line}: `{a[i]}` binds to {was} before and {now} after");
								continue;
							}
							var fix = FixFor(baseModel, a[i], typeMap);
							var fixedBefore = fix?.Alias is { } alias && aliases.TryGetValue(file, out var had) && had.ContainsKey(alias.Name)
								|| fix?.Qualify is { } qualify && qualifications.TryGetValue(file, out var done) && done.ContainsKey(qualify.Position);
							if (fix == null || fixedBefore || !(editable.Contains(file) || allowThirdParty))
							{
								roundProblems.Add($"{configuration.Name}: {file}:{line}: `{a[i]}` binds to {was} before and {now} after{(fixedBefore ? ", even with the fix" : "")}");
								continue;
							}
							if (fix.Value.Alias is { } newAlias)
							{
								if (!aliases.TryGetValue(file, out var fileAliases))
									aliases[file] = fileAliases = new SortedDictionary<string, string>(StringComparer.Ordinal);
								fileAliases[newAlias.Name] = newAlias.Target;
							}
							else if (fix.Value.Qualify is { } newQualification)
							{
								if (!qualifications.TryGetValue(file, out var fileQualifications))
									qualifications[file] = fileQualifications = new SortedDictionary<int, string>();
								fileQualifications[newQualification.Position] = newQualification.Prefix;
							}
							newAliases++;
						}
					}
				}
			}
			if (newAliases > 0 && round < maxRounds)
			{
				notes.Add($"round {round}: {newAliases} alias(es) or qualification(s) added for names the pass made ambiguous");
				continue;
			}
			problems.AddRange(roundProblems.Concat(deferred).Distinct());
			return Finish();
		}
	}

	private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

	private static int LineAt(string text, int position) => text.Take(Math.Min(position, text.Length)).Count(c => c == '\n') + 1;

	// The literals a GetType call reads that name a moved type, by file: the
	// position after the opening quote and the namespace to write there. A
	// literal counts when it is the name argument of Type.GetType or
	// Assembly.GetType, or the value of a constant used only there. Refused: a
	// literal in "Type, Assembly" form that names a moved type but is used for
	// something else, and one the pass would have to write through an escape.
	public static (Dictionary<string, SortedDictionary<int, string>> Fixes, List<string> Problems) TypeNameLiterals(Workspace workspace,
		Dictionary<string, Dictionary<string, CSharpCompilation>> before, Dictionary<(string Assembly, string Name), string> typeMap)
	{
		var fixes = new Dictionary<string, SortedDictionary<int, string>>(StringComparer.Ordinal);
		var problems = new List<string>();
		var byOldName = typeMap.Where(t => t.Key.Name != t.Value).GroupBy(t => t.Key.Name).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
		foreach (var compilations in before.Values)
		{
			foreach (var compilation in compilations.Values)
			{
				Dictionary<ISymbol, List<IdentifierNameSyntax>>? references = null;
				foreach (var tree in compilation.SyntaxTrees)
				{
					var file = Relative(workspace.Root, tree.FilePath);
					var model = compilation.GetSemanticModel(tree);
					foreach (var literal in tree.GetRoot().DescendantNodes().OfType<LiteralExpressionSyntax>().Where(l => l.IsKind(SyntaxKind.StringLiteralExpression)))
					{
						var value = literal.Token.ValueText;
						var qualified = QualifiedTypeName(value);
						var outer = qualified?.Outer ?? value.Split('+')[0];
						var target = qualified is { } q ? typeMap.TryGetValue(q, out var n) && n != q.Outer ? n : null
							: byOldName.TryGetValue(outer, out var candidates) && candidates.Count == 1 && IsTypeName(value) ? candidates[0].Value : null;
						if (target == null)
							continue;
						var read = ReadByGetType(literal, model, compilation, ref references);
						var line = Line(literal);
						if (!read)
						{
							if (qualified != null)
								problems.Add($"{file}:{line}: \"{value}\" names the moved type {outer} as Type.GetType reads it, but it is not only read by Type.GetType or Assembly.GetType; write it by hand");
							continue;
						}
						var token = literal.Token;
						var verbatim = token.Text.StartsWith('@');
						if (token.Text[(verbatim ? 2 : 1)..^1] != value)
						{
							problems.Add($"{file}:{line}: \"{value}\" names the moved type {outer} through an escape sequence; write it by hand");
							continue;
						}
						if (!fixes.TryGetValue(file, out var list))
							fixes[file] = list = new SortedDictionary<int, string>();
						list[token.SpanStart + (verbatim ? 2 : 1)] = target[..(target.Length - outer.Length)];
					}
				}
			}
		}
		return (fixes, problems.Distinct().ToList());
	}

	private static bool IsTypeName(string value) =>
		value.Length > 0 && value.Split('+').All(part => part.Split('.').All(p => p.Length > 0 && (char.IsLetter(p[0]) || p[0] == '_') && p.All(c => char.IsLetterOrDigit(c) || c is '_' or '`')));

	// Whether a string expression only ever reaches the name parameter of
	// Type.GetType or Assembly.GetType: directly, or as a constant's value.
	private static bool ReadByGetType(ExpressionSyntax expression, SemanticModel model, CSharpCompilation compilation,
		ref Dictionary<ISymbol, List<IdentifierNameSyntax>>? references)
	{
		if (IsGetTypeName(expression, model))
			return true;
		if (expression.Parent is not EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator }
			|| model.GetDeclaredSymbol(declarator) is not { } symbol
			|| symbol is not (IFieldSymbol { IsConst: true } or ILocalSymbol { IsConst: true }))
			return false;
		if (references == null)
		{
			references = new Dictionary<ISymbol, List<IdentifierNameSyntax>>(SymbolEqualityComparer.Default);
			foreach (var tree in compilation.SyntaxTrees)
			{
				var treeModel = compilation.GetSemanticModel(tree);
				foreach (var name in tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>())
				{
					if (treeModel.GetSymbolInfo(name).Symbol is IFieldSymbol { IsConst: true } or ILocalSymbol { IsConst: true })
					{
						var referenced = treeModel.GetSymbolInfo(name).Symbol!;
						if (!references.TryGetValue(referenced, out var list))
							references[referenced] = list = new List<IdentifierNameSyntax>();
						list.Add(name);
					}
				}
			}
		}
		return references.TryGetValue(symbol, out var uses) && uses.Count > 0
			&& uses.All(use => IsGetTypeName(use, compilation.GetSemanticModel(use.SyntaxTree)));
	}

	private static bool IsGetTypeName(ExpressionSyntax expression, SemanticModel model) =>
		expression.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax call } list } argument
		&& list.Arguments.IndexOf(argument) == 0
		&& model.GetSymbolInfo(call).Symbol is IMethodSymbol { Name: "GetType" } method
		&& method.ContainingType.ToDisplayString() is "System.Type" or "System.Reflection.Assembly"
		&& method.Parameters.Length > 0 && method.Parameters[0].Type.SpecialType == SpecialType.System_String;

	// Every top-level type declared in a placed file, by assembly and full
	// metadata name, and its new full name; declaredIn: the file of each.
	public static Dictionary<(string Assembly, string Name), string> TypeMap(Workspace workspace, Layout layout,
		Dictionary<string, Dictionary<string, CSharpCompilation>> compilationsByConfiguration, List<string> problems,
		out Dictionary<(string Assembly, string Name), string> declaredIn)
	{
		var typeMap = new Dictionary<(string Assembly, string Name), string>();
		declaredIn = new Dictionary<(string, string), string>();
		foreach (var compilations in compilationsByConfiguration.Values)
		{
			foreach (var compilation in compilations.Values)
			{
				foreach (var tree in compilation.SyntaxTrees)
				{
					var file = Relative(workspace.Root, tree.FilePath);
					if (!layout.ByFile.TryGetValue(file, out var target))
						continue;
					var model = compilation.GetSemanticModel(tree);
					foreach (var declaration in tree.GetRoot().DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
						.Where(n => n is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax))
					{
						if (model.GetDeclaredSymbol(declaration) is not INamedTypeSymbol type || type.ContainingType != null)
							continue;
						var key = (compilation.AssemblyName!, FullName(type));
						var newName = target.Namespace + "." + type.MetadataName;
						if (typeMap.TryGetValue(key, out var existing) && existing != newName)
							problems.Add($"{file}: {key.Item2} is a partial type that the layout puts in {target.Namespace} here and elsewhere in {existing[..existing.LastIndexOf('.')]} ({declaredIn[key]})");
						typeMap[key] = newName;
						declaredIn.TryAdd(key, file);
					}
				}
			}
		}
		return typeMap;
	}

	// "Outer+Inner, Assembly" (Type.GetType's form): the assembly and the
	// top-level type, or null for any other string.
	public static (string Assembly, string Outer)? QualifiedTypeName(string value)
	{
		var comma = value.IndexOf(", ", StringComparison.Ordinal);
		if (comma <= 0)
			return null;
		var assembly = value[(comma + 2)..];
		var outer = value[..comma].Split('+')[0];
		bool Name(string s) => s.Length > 0 && s.Split('.').All(p => p.Length > 0 && (char.IsLetter(p[0]) || p[0] == '_') && p.All(c => char.IsLetterOrDigit(c) || c is '_' or '`'));
		return Name(outer) && value[..comma].Split('+').All(Name) && assembly.Length > 0 && assembly.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_')
			? (assembly, outer) : null;
	}

	// What gives a type name its old meaning back: a using alias for a
	// non-generic type named without a qualifier, else its namespace written
	// in front of it (a generic type, or `global::Sprite`).
	private static ((string Name, string Target)? Alias, (int Position, string Prefix)? Qualify)? FixFor(SemanticModel model, SimpleNameSyntax node,
		Dictionary<(string, string), string> typeMap)
	{
		var globalQualified = node.Parent is AliasQualifiedNameSyntax a && a.Name == node && a.Alias.Identifier.IsKind(SyntaxKind.GlobalKeyword);
		if (!globalQualified && (node.Parent is QualifiedNameSyntax q && q.Right == node || node.Parent is MemberAccessExpressionSyntax m && m.Name == node
			|| node.Parent is AliasQualifiedNameSyntax))
			return null;
		var symbol = model.GetSymbolInfo(node).Symbol;
		if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor && node.Parent is AttributeSyntax)
			symbol = constructor.ContainingType;
		if (symbol is not INamedTypeSymbol type || type.ContainingType != null || node.IsVar
			|| type.Name != node.Identifier.ValueText && type.Name != node.Identifier.ValueText + "Attribute")
			return null;
		type = type.OriginalDefinition;
		var full = FullName(type);
		var target = typeMap.TryGetValue((type.ContainingAssembly.Name, full), out var renamed) ? renamed : full;
		var ns = target.Contains('.') ? target[..target.LastIndexOf('.')] : "";
		if (!globalQualified && type.Arity == 0)
			return ((node.Identifier.ValueText, target[..(target.LastIndexOf('.') + 1)] + type.Name), null);
		return ns.Length == 0 ? null : (null, (node.Identifier.SpanStart, ns + "."));
	}

	private static Dictionary<(string File, string Id), int> Warnings(string root, CSharpCompilation compilation, Func<string, string> file)
	{
		var counts = new Dictionary<(string, string), int>();
		foreach (var warning in compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Warning))
		{
			var key = (file(Relative(root, warning.Location.SourceTree?.FilePath ?? "")), warning.Id);
			counts[key] = counts.GetValueOrDefault(key) + 1;
		}
		return counts;
	}

	// No namespace segment of the layout may be a type name the sources can
	// see by its simple name: the global namespace, the namespaces any using
	// imports, and the moved types.
	private static void CheckSegments(Dictionary<string, CSharpCompilation> compilations, Layout layout, IEnumerable<string> movedTypes, List<string> problems)
	{
		var imported = compilations.Values.SelectMany(c => c.SyntaxTrees).SelectMany(t => t.GetRoot().DescendantNodes().OfType<UsingDirectiveSyntax>())
			.Where(u => u.Alias == null && u.Name != null).Select(u => u.Name!.ToString()).ToHashSet(StringComparer.Ordinal);
		var typeNames = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var compilation in compilations.Values)
		{
			void Visit(INamespaceSymbol ns)
			{
				var name = ns.IsGlobalNamespace ? "" : ns.ToDisplayString();
				if (ns.IsGlobalNamespace || imported.Contains(name))
				{
					// Only a name without type arguments can find a namespace.
					foreach (var type in ns.GetTypeMembers().Where(t => t.Arity == 0))
						typeNames.TryAdd(type.Name, (name.Length > 0 ? name + "." : "") + type.Name);
				}
				foreach (var child in ns.GetNamespaceMembers())
				{
					var childName = child.ToDisplayString();
					if (imported.Any(i => i == childName || i.StartsWith(childName + ".", StringComparison.Ordinal)))
						Visit(child);
				}
			}
			Visit(compilation.GlobalNamespace);
		}
		foreach (var moved in movedTypes.Where(m => !m.Contains('`')))
			typeNames.TryAdd(moved[(moved.LastIndexOf('.') + 1)..], moved);
		foreach (var ns in layout.Namespaces.Select(e => e.Namespace).Distinct())
		{
			foreach (var segment in ns.Split('.'))
			{
				if (typeNames.TryGetValue(segment, out var type))
					problems.Add($"namespace {ns}: the segment {segment} is also the type {type}; inside RiseAndSwine.* the simple name {segment} would find the namespace");
			}
		}
	}

	// The namespace a name is in after the pass: the layout's for a placed
	// file, else the namespaces around it, renamed.
	private static string ContainerAfter(SyntaxNode? node, string file, Layout layout, string? text = null, int position = 0)
	{
		if (layout.ByFile.TryGetValue(file, out var target))
			return target.Namespace;
		if (node == null)
		{
			var root = CSharpSyntaxTree.ParseText(text!).GetRoot();
			node = root.FindToken(Math.Min(position, root.FullSpan.End - 1)).Parent ?? root;
		}
		var names = node.AncestorsAndSelf().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString());
		return layout.RenamedNamespace(string.Join(".", names));
	}

	private static bool Visible(string ns, string container) =>
		container == ns || container.StartsWith(ns + ".", StringComparison.Ordinal);

	private static void Add(Dictionary<string, SortedSet<string>> map, string file, string ns)
	{
		if (!map.TryGetValue(file, out var set))
			map[file] = set = new SortedSet<string>(StringComparer.Ordinal);
		set.Add(ns);
	}

	private static string Describe(Rewriter.Request request) =>
		string.Join(", ", new[]
		{
			request.Usings.Count > 0 ? "using " + string.Join(", ", request.Usings) : null,
			request.Aliases.Count > 0 ? "aliases " + string.Join(", ", request.Aliases.Select(a => a.Name)) : null,
			request.Namespace != null ? "namespace " + request.Namespace : null,
		}.Where(s => s != null)) is { Length: > 0 } s ? s : "a namespace rename";

	public static CSharpParseOptions ParseOptions(Workspace workspace, string file)
	{
		var project = workspace.Projects.First(p => p.Sources.Contains(file));
		return new CSharpParseOptions(project.Language, DocumentationMode.Parse, SourceCodeKind.Regular, project.Defines);
	}

	public static string FullName(INamedTypeSymbol type) =>
		type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + type.MetadataName : type.MetadataName;

	public static string Relative(string root, string path) =>
		path.Length == 0 ? "" : Path.GetRelativePath(root, path).Replace('\\', '/');
}
