using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace MoveStatics;

// One project: a compilation and its trees by repository-relative path.
internal sealed record Project(string Name, CSharpCompilation Compilation, Dictionary<string, SyntaxTree> Trees);

// The plan (tools/format/moves/*.json). The same file is also the input of
// the --member-moves IL proof, which reads owner, helpers, resets and delete;
// this tool reads newTypes, moves and delete and writes no mapping.
internal sealed class Plan
{
	public List<NewType> NewTypes { get; set; } = new();

	public List<Entry> Moves { get; set; } = new();

	// Documentation IDs of static members with no use left to delete with
	// the move (dead code the move would otherwise carry along).
	public List<string> Delete { get; set; } = new();

	public sealed class NewType
	{
		public string Name { get; set; } = "";

		public string File { get; set; } = "";

		public string Summary { get; set; } = "";

		// The new file's using directives (namespaces), or the file to copy them from.
		public List<string> Usings { get; set; } = new();

		public string UsingsFrom { get; set; } = "";
	}

	public sealed class Entry
	{
		public string Assembly { get; set; } = "";

		public string Old { get; set; } = "";

		public string New { get; set; } = "";

		// The new declaration's accessibility, when it changes.
		public string? Access { get; set; }

		// Locals of the moved member to rename (IL-neutral), old → new.
		public Dictionary<string, string>? Locals { get; set; }

		public string NewTypeName => Head(New)[..Head(New).LastIndexOf('.')];

		public string NewName => NameOf(New);

		public string OldName => NameOf(Old);

		private static string Head(string id)
		{
			var body = id[2..];
			var parameters = body.IndexOf('(');
			return parameters >= 0 ? body[..parameters] : body;
		}

		private static string NameOf(string id)
		{
			var name = Head(id)[(Head(id).LastIndexOf('.') + 1)..];
			var arity = name.IndexOf("``", StringComparison.Ordinal);
			return arity >= 0 ? name[..arity] : name;
		}
	}

	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
	};

	public static Plan Load(string path) =>
		JsonSerializer.Deserialize<Plan>(File.ReadAllText(path), Options) ?? throw new InvalidDataException($"{path} is not a move plan");
}

internal sealed class Result
{
	// Repository-relative path → new text (new files included).
	public Dictionary<string, string> Outputs { get; } = new(StringComparer.Ordinal);

	public List<string> NewFiles { get; } = new();

	public List<string> Problems { get; } = new();

	public List<string> Sites { get; } = new();

	public List<string> Notes { get; } = new();

	// Members the proof will report as changed, by design.
	public List<string> ExpectedDifferences { get; } = new();

	public Dictionary<string, int> SitesByMember { get; } = new(StringComparer.Ordinal);

	public int ReflectionSites { get; set; }

	// Uses of moved members inside deleted members, which go with them.
	public Dictionary<string, int> UsesDeleted { get; } = new(StringComparer.Ordinal);
}

// Moves static members of a type to other types of the same namespace and
// assembly, possibly renamed, and points every use at them (H3g-2: the
// WPFMonoBehaviour accessors to SceneObjects and GameData.Current).
//
// - A moved declaration keeps its text, comments and attributes. Inside it,
//   uses of moved members are rewritten like any other, locals may be renamed
//   (`locals`), a static member it reached by simple name through the old
//   type's base classes is qualified with the type that declares it
//   (`UnityEngine.Object.FindObjectsByType`), and its accessibility may
//   change (`access`).
// - Every use becomes `NewType.NewName` (just `NewName` inside the new type);
//   `nameof` of a moved member is refused, since its text would change.
// - The statements of the old type's [RuntimeInitializeOnLoadMethod] methods
//   that assign a moved field move with it into the new type's reset method,
//   made from the old one (same comment and attribute) when the new type has
//   none; an old reset method left empty is removed.
// - `typeof(Old).GetField("oldName", ...)` becomes `typeof(New).GetField("newName", ...)`,
//   and a string argument "Old.oldName" of the call around it (a label in a
//   message) becomes "New.newName". Every other string literal equal to an
//   old name is listed for review.
// - Refused: an instance member, a field declaration with several variables,
//   a new type in another namespace than the old one (the simple name would
//   not be in scope everywhere), a member that binds to nothing, a move from
//   or to a type with a static constructor or static initializers (and a
//   moved field with an initializer, which would give its new type one): a
//   use of the member would run another type initializer, or none, as the
//   proof (IlMoves) refuses too; a reset method split across several types
//   whose statements read anything, since Unity runs the new reset methods
//   in no fixed order.
// - Reflection is followed only as `typeof(Old).GetField/GetProperty/GetMethod`
//   with a string literal; `Type.GetType("Old")`, member lists, string
//   constants and interpolations are not, so a plan needs a manual sweep
//   for those (the listed strings are where to start).
internal static class Mover
{
	public static Result Apply(List<Project> projects, Plan plan, HashSet<string> files, Func<string, string> readFile)
	{
		var result = new Result();
		var moves = new Dictionary<ISymbol, Plan.Entry>(SymbolEqualityComparer.Default);
		Project? home = null;
		foreach (var entry in plan.Moves)
		{
			var project = projects.FirstOrDefault(p => p.Name == entry.Assembly);
			var symbol = project == null ? null : DocumentationCommentId.GetFirstSymbolForDeclarationId(entry.Old, project.Compilation);
			if (symbol == null)
			{
				result.Problems.Add($"{entry.Old}: not found in {entry.Assembly}");
				continue;
			}
			if (!symbol.IsStatic)
			{
				result.Problems.Add($"{entry.Old}: not static; only static members move");
				continue;
			}
			if (entry.Old[0] != entry.New[0] || Parameters(entry.Old) != Parameters(entry.New.Replace(entry.NewTypeName + "." + entry.NewName, "")))
			{
				result.Problems.Add($"{entry.Old} → {entry.New}: another kind or other parameters");
			}
			var oldNamespace = symbol.ContainingType.ContainingNamespace.ToDisplayString();
			var newNamespace = entry.NewTypeName.Contains('.') ? entry.NewTypeName[..entry.NewTypeName.LastIndexOf('.')] : "";
			if (oldNamespace != newNamespace)
			{
				result.Problems.Add($"{entry.New}: in another namespace than {symbol.ContainingType.ToDisplayString()}; the simple name would not be in scope at every use");
			}
			if (symbol.DeclaringSyntaxReferences.Length != 1)
			{
				result.Problems.Add($"{entry.Old}: declared in {symbol.DeclaringSyntaxReferences.Length} places");
				continue;
			}
			if (HasStaticInitializer(symbol.ContainingType))
			{
				result.Problems.Add($"{entry.Old}: {symbol.ContainingType.ToDisplayString()} has a static constructor or static initializers; a use of the moved member would no longer run it");
			}
			if (symbol.DeclaringSyntaxReferences[0].GetSyntax() is VariableDeclaratorSyntax { Initializer: not null } or PropertyDeclarationSyntax { Initializer: not null })
			{
				result.Problems.Add($"{entry.Old}: has an initializer, which would give {entry.NewTypeName} a static constructor");
			}
			moves[symbol] = entry;
			home ??= project;
		}
		if (result.Problems.Count > 0 || home == null)
		{
			return result;
		}
		var oldTypes = moves.Keys.Select(s => s.ContainingType).Distinct(SymbolEqualityComparer.Default).Cast<INamedTypeSymbol>().ToList();
		var newTypes = moves.Values.Select(e => e.NewTypeName).Distinct().ToList();
		foreach (var name in newTypes)
		{
			var existing = home.Compilation.GetTypeByMetadataName(name);
			var created = plan.NewTypes.FirstOrDefault(t => t.Name == name);
			if ((existing == null) == (created == null))
			{
				result.Problems.Add(existing == null ? $"{name}: neither exists nor is in newTypes" : $"{name}: exists and is in newTypes");
			}
			else if (existing != null && existing.DeclaringSyntaxReferences.Length != 1)
			{
				result.Problems.Add($"{name}: declared in several places");
			}
			else if (existing != null && HasStaticInitializer(existing))
			{
				result.Problems.Add($"{name}: has a static constructor or static initializers; a use of a member moved there would run it");
			}
		}
		if (result.Problems.Count > 0)
		{
			return result;
		}

		// Rewrites by file: text changes on the original text.
		var changes = new Dictionary<string, List<TextChange>>(StringComparer.Ordinal);
		void Change(string file, TextSpan span, string text) => (changes.TryGetValue(file, out var list) ? list : changes[file] = new()).Add(new TextChange(span, text));
		// Text added to each new type, in order: properties, methods, resets, fields.
		var added = newTypes.ToDictionary(n => n, _ => new List<(int Order, string Text)>(), StringComparer.Ordinal);
		// Reset statements by new type and the old reset method they come from.
		var resetsTo = newTypes.ToDictionary(n => n, _ => new List<(MethodDeclarationSyntax Method, string Statement)>(), StringComparer.Ordinal);
		var movedNodes = new List<(string File, SyntaxNode Node)>();
		foreach (var (symbol, entry) in moves)
		{
			var node = symbol.DeclaringSyntaxReferences[0].GetSyntax();
			MemberDeclarationSyntax declaration = node is VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax field } ? field : (MemberDeclarationSyntax)node;
			if (declaration is FieldDeclarationSyntax { Declaration.Variables.Count: > 1 })
			{
				result.Problems.Add($"{entry.Old}: declared with other fields in one statement");
				continue;
			}
			var file = Relative(home, declaration.SyntaxTree);
			movedNodes.Add((file, declaration));
		}
		if (result.Problems.Count > 0)
		{
			return result;
		}

		var deleted = new List<SyntaxNode>();
		foreach (var id in plan.Delete)
		{
			var symbol = DocumentationCommentId.GetFirstSymbolForDeclarationId(id, home.Compilation);
			if (symbol is not { IsStatic: true } || symbol.DeclaringSyntaxReferences.Length != 1)
			{
				result.Problems.Add($"{id}: not a static member declared once in {home.Name}");
				continue;
			}
			var uses = Pipeline.Uses(projects, id);
			if (uses > 0)
			{
				result.Problems.Add($"{id}: still has {uses} uses; only dead members are deleted");
				continue;
			}
			var declaration = symbol.DeclaringSyntaxReferences[0].GetSyntax();
			deleted.Add(declaration);
			Change(Relative(home, declaration.SyntaxTree), Removal(declaration), "");
			result.ExpectedDifferences.Add($"{symbol.ContainingType.Name}.{symbol.Name}: deleted, it had no use");
		}

		foreach (var project in projects)
		{
			foreach (var (file, tree) in project.Trees)
			{
				if (!files.Contains(file))
				{
					continue;
				}
				var model = project.Compilation.GetSemanticModel(tree);
				var root = tree.GetRoot();
				var local = project == home ? moves : MovesIn(project, plan);
				var inMoved = movedNodes.Where(m => m.File == file && m.Node.SyntaxTree == tree).Select(m => m.Node).ToList();
				var resets = ResetStatements(root, model, moves, oldTypes);
				foreach (var name in root.DescendantNodes().OfType<SimpleNameSyntax>())
				{
					if (inMoved.Any(m => m.FullSpan.Contains(name.Span)) || resets.Any(r => r.Statement.FullSpan.Contains(name.Span)))
					{
						continue;
					}
					if (deleted.Any(d => d.SyntaxTree == tree && d.FullSpan.Contains(name.Span)))
					{
						if (model.GetSymbolInfo(name).Symbol?.OriginalDefinition is { } gone && local.TryGetValue(gone, out var goneEntry))
							result.UsesDeleted[goneEntry.Old] = result.UsesDeleted.GetValueOrDefault(goneEntry.Old) + 1;
						continue;
					}
					if (Site(name, model, local, insideType: null, result, file) is { } site)
					{
						Change(file, site.Span, site.Text);
					}
				}
				Reflection(root, model, local, file, Change, result);
				foreach (var declaration in inMoved)
				{
					var symbol = moves.Keys.First(s => s.DeclaringSyntaxReferences[0].GetSyntax() is var n && (n == declaration || n.Parent?.Parent == declaration));
					var entry = moves[symbol];
					var member = (MemberDeclarationSyntax)declaration;
					if (member.GetLeadingTrivia().Any(t => t.GetStructure() is IfDirectiveTriviaSyntax) && ConditionalEnd(member) == null)
					{
						result.Problems.Add($"{file}:{member.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {entry.Old}: inside conditional directives that cannot move with it; move it by hand");
						continue;
					}
					var text = Declaration(member, symbol, entry, model, moves, result, file);
					var order = declaration switch { PropertyDeclarationSyntax => 0, MethodDeclarationSyntax => 1, _ => 3 };
					added[entry.NewTypeName].Add((order, text));
					Change(file, Removal(declaration), "");
				}
				foreach (var group in resets.GroupBy(r => r.Method))
				{
					// Several reset methods run in no fixed order, so a split is
					// only safe when no statement reads anything.
					var destinations = group.Select(r => moves[r.Field].NewTypeName).Distinct().Count()
						+ (group.Count() == group.Key.Body!.Statements.Count ? 0 : 1);
					if (destinations > 1)
					{
						foreach (var reset in group.Where(r => !ReadsNothing(((AssignmentExpressionSyntax)r.Statement.Expression).Right)))
						{
							result.Problems.Add($"{file}:{reset.Statement.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: `{reset.Statement}` reads state, and "
								+ $"{group.Key.Identifier.ValueText} would be split into reset methods Unity runs in no fixed order; split it by hand");
						}
					}
					foreach (var reset in group)
					{
						var entry = moves[reset.Field];
						var statement = Rewrite(reset.Statement, model, moves, entry.NewTypeName, result, file, locals: null);
						resetsTo[entry.NewTypeName].Add((group.Key, statement));
						if (group.Count() != group.Key.Body!.Statements.Count)
						{
							Change(file, Removal(reset.Statement), "");
						}
					}
					if (group.Count() == group.Key.Body!.Statements.Count)
					{
						Change(file, Removal(group.Key), "");
						var first = moves[group.First().Field].NewTypeName;
						result.ExpectedDifferences.Add($"{first}.{group.Key.Identifier.ValueText}: the reset of {group.Key.Identifier.ValueText} with only the statements of the fields that moved to {first}");
						foreach (var other in group.Select(r => moves[r.Field].NewTypeName).Distinct().Where(t => t != first))
						{
							result.ExpectedDifferences.Add($"{other}.{group.Key.Identifier.ValueText}: a new reset method for the fields that moved to {other}");
						}
					}
				}
			}
		}
		if (result.Problems.Count > 0)
		{
			return result;
		}

		foreach (var (file, list) in changes)
		{
			var original = SourceText.From(readFile(file));
			try
			{
				result.Outputs[file] = original.WithChanges(list.OrderBy(c => c.Span.Start)).ToString();
			}
			catch (ArgumentException e)
			{
				result.Problems.Add($"{file}: overlapping edits ({e.Message})");
			}
		}

		// Destination types: a new file, or members added before the closing brace.
		foreach (var name in newTypes)
		{
			var members = Members(added[name], resetsTo[name]);
			var created = plan.NewTypes.FirstOrDefault(t => t.Name == name);
			if (created != null)
			{
				result.Outputs[created.File] = NewFile(created, created.Usings.Count > 0 ? "" : readFile(created.UsingsFrom), members);
				result.NewFiles.Add(created.File);
				continue;
			}
			var type = (TypeDeclarationSyntax)home.Compilation.GetTypeByMetadataName(name)!.DeclaringSyntaxReferences[0].GetSyntax();
			var file = Relative(home, type.SyntaxTree);
			var text = result.Outputs.TryGetValue(file, out var changed) ? changed : readFile(file);
			if (result.Outputs.ContainsKey(file) && changes[file].Any(c => c.Span.Start >= type.CloseBraceToken.FullSpan.Start))
			{
				result.Problems.Add($"{file}: edits after {name}'s closing brace; add its members by hand");
				continue;
			}
			var position = type.CloseBraceToken.FullSpan.Start + changes.GetValueOrDefault(file, new()).Where(c => c.Span.End <= type.CloseBraceToken.FullSpan.Start).Sum(c => c.NewText!.Length - c.Span.Length);
			result.Outputs[file] = text[..position] + members + text[position..];
		}
		return result;
	}

	// Members text for a destination: properties, methods, reset methods (one per
	// old reset, with its statements), fields; each after a blank line.
	private static string Members(List<(int Order, string Text)> added, List<(MethodDeclarationSyntax Method, string Statement)> resets)
	{
		var builder = new StringBuilder();
		foreach (var (_, text) in added.Where(a => a.Order < 2).OrderBy(a => a.Order))
		{
			builder.Append('\n').Append(Trimmed(text));
		}
		foreach (var reset in resets.GroupBy(r => r.Method))
		{
			var (before, after) = ResetMethodText(reset.Key);
			builder.Append('\n').Append(Trimmed(before + string.Concat(reset.Select(r => r.Statement)) + after));
		}
		foreach (var (_, text) in added.Where(a => a.Order == 3))
		{
			builder.Append('\n').Append(Trimmed(text));
		}
		return builder.ToString();
	}

	// The #endif of the one conditional block a moved declaration sits alone
	// in: #if is in the declaration's leading trivia and #endif in the next
	// token's, so both move with it and both leave the source with it.
	private static EndIfDirectiveTriviaSyntax? ConditionalEnd(MemberDeclarationSyntax declaration)
	{
		var directives = declaration.GetLeadingTrivia().Select(t => t.GetStructure()).OfType<DirectiveTriviaSyntax>().ToList();
		var ifDirective = directives.OfType<IfDirectiveTriviaSyntax>().LastOrDefault();
		if (ifDirective == null)
			return null;
		// An #else or #elif branch holds code that would move out with the block.
		var related = ifDirective.GetRelatedDirectives().ToList();
		var endIf = related.OfType<EndIfDirectiveTriviaSyntax>().SingleOrDefault();
		if (endIf == null || related.Any(d => d is ElifDirectiveTriviaSyntax or ElseDirectiveTriviaSyntax) || endIf.SpanStart < declaration.Span.End)
			return null;
		// The block may hold comments and directives, but only this declaration.
		var block = TextSpan.FromBounds(ifDirective.FullSpan.Start, endIf.FullSpan.End);
		var members = declaration.SyntaxTree.GetRoot().DescendantNodes(block).OfType<MemberDeclarationSyntax>()
			.Where(m => block.Contains(m.Span)).ToList();
		return members.Count == 1 && members[0] == declaration ? endIf : null;
	}

	// A declaration's text without blank lines before it, ending in one newline.
	private static string Trimmed(string text)
	{
		var lines = text.Split('\n').ToList();
		while (lines.Count > 0 && lines[0].Trim().Length == 0)
			lines.RemoveAt(0);
		while (lines.Count > 0 && lines[^1].Trim().Length == 0)
			lines.RemoveAt(lines.Count - 1);
		return string.Join('\n', lines) + "\n";
	}

	private static string NewFile(Plan.NewType type, string usingsFrom, string members)
	{
		var unit = CSharpSyntaxTree.ParseText(usingsFrom).GetCompilationUnitRoot();
		// Game scripts start with a byte order mark (CLAUDE.md: keep the encoding).
		var bom = "﻿";
		var usings = type.Usings.Count > 0 ? string.Concat(type.Usings.Select(u => $"using {u};\n"))
			: string.Concat(unit.Usings.Select(u => u.WithoutTrivia().ToFullString() + "\n"));
		var dot = type.Name.LastIndexOf('.');
		var summary = string.Concat(type.Summary.Split('\n').Select(line => "\t/// " + line + "\n"));
		return $"{bom}{usings}\nnamespace {type.Name[..dot]}\n{{\n\t/// <summary>\n{summary}\t/// </summary>\n\tpublic static class {type.Name[(dot + 1)..]}\n\t{{{members.TrimEnd('\n')}\n\t}}\n}}\n";
	}

	// The reset method's text before and after its statements.
	private static (string Before, string After) ResetMethodText(MethodDeclarationSyntax method)
	{
		var full = method.ToFullString();
		var start = method.FullSpan.Start;
		var open = method.Body!.OpenBraceToken.FullSpan.End - start;
		var close = method.Body.CloseBraceToken.FullSpan.Start - start;
		return (full[..open], full[close..]);
	}

	// The span to delete for a member or statement: its full span, so its
	// leading trivia (comments, indentation) goes with it. A member that moves
	// in its #if block takes the block's #endif with it, and the member after
	// that block leaves the #endif where it is.
	private static TextSpan Removal(SyntaxNode node)
	{
		var span = node.FullSpan;
		if (node is not MemberDeclarationSyntax member)
			return span;
		var previousEnd = member.GetLeadingTrivia().Select(t => t.GetStructure()).OfType<EndIfDirectiveTriviaSyntax>().LastOrDefault();
		if (previousEnd != null)
			span = TextSpan.FromBounds(previousEnd.FullSpan.End, span.End);
		if (ConditionalEnd(member) is { } endIf)
			span = TextSpan.FromBounds(span.Start, Math.Max(span.End, endIf.FullSpan.End));
		return span;
	}

	private sealed record Reset(MethodDeclarationSyntax Method, ExpressionStatementSyntax Statement, ISymbol Field);

	private static List<Reset> ResetStatements(SyntaxNode root, SemanticModel model, Dictionary<ISymbol, Plan.Entry> moves, List<INamedTypeSymbol> oldTypes)
	{
		var resets = new List<Reset>();
		foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
		{
			if (method.Body == null || !method.AttributeLists.SelectMany(l => l.Attributes).Any(a => a.Name.ToString().EndsWith("RuntimeInitializeOnLoadMethod", StringComparison.Ordinal))
				|| model.GetDeclaredSymbol(method) is not { } symbol || !oldTypes.Contains(symbol.ContainingType, SymbolEqualityComparer.Default))
			{
				continue;
			}
			foreach (var statement in method.Body.Statements.OfType<ExpressionStatementSyntax>())
			{
				if (statement.Expression is AssignmentExpressionSyntax assignment && model.GetSymbolInfo(assignment.Left).Symbol is IFieldSymbol field
					&& moves.ContainsKey(field.OriginalDefinition))
				{
					resets.Add(new Reset(method, statement, field.OriginalDefinition));
				}
			}
		}
		return resets;
	}

	// A use of a moved member: the span to replace and its new text.
	private static (TextSpan Span, string Text)? Site(SimpleNameSyntax name, SemanticModel model, Dictionary<ISymbol, Plan.Entry> moves,
		string? insideType, Result result, string file)
	{
		var symbol = model.GetSymbolInfo(name).Symbol?.OriginalDefinition;
		if (symbol == null || !moves.TryGetValue(symbol, out var entry))
		{
			return null;
		}
		var line = name.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
		if (name.Ancestors().OfType<InvocationExpressionSyntax>().Any(i => i.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }))
		{
			result.Problems.Add($"{file}:{line}: {name} inside nameof; its text would change");
			return null;
		}
		var newName = entry.NewName + (name is GenericNameSyntax generic ? generic.TypeArgumentList.ToString() : "");
		var simpleType = entry.NewTypeName[(entry.NewTypeName.LastIndexOf('.') + 1)..];
		var text = insideType == entry.NewTypeName ? newName : simpleType + "." + newName;
		var receiver = name.Parent is MemberAccessExpressionSyntax qualified && qualified.Name == name ? qualified.Expression
			: name.Parent is QualifiedNameSyntax q && q.Right == name ? q.Left
			: null;
		var span = receiver == null ? name.Span : name.Parent!.Span;
		// A receiver that names the old type with its namespace (`Game.Core.Base`,
		// `global::Base`) keeps the qualification: the new type is in the
		// same namespace, which may not be in scope here.
		if (receiver != null && model.GetSymbolInfo(receiver).Symbol is INamedTypeSymbol named && SymbolEqualityComparer.Default.Equals(named, symbol.ContainingType))
		{
			var prefix = receiver switch
			{
				MemberAccessExpressionSyntax access => access.Expression + ".",
				QualifiedNameSyntax qualifiedName => qualifiedName.Left + ".",
				AliasQualifiedNameSyntax alias => alias.Alias + "::",
				_ => "",
			};
			if (prefix.Length > 0)
				text = prefix + simpleType + "." + newName;
		}
		var written = span != name.Span ? name.Parent!.ToString() : name.ToString();
		result.Sites.Add($"{file}:{line}\t{written} → {text}");
		result.SitesByMember[entry.Old] = result.SitesByMember.GetValueOrDefault(entry.Old) + 1;
		return (span, text);
	}

	// A node rewritten for its new place: uses of moved members, locals, and
	// static members reached by simple name through the old type's bases.
	private static string Rewrite(SyntaxNode node, SemanticModel model, Dictionary<ISymbol, Plan.Entry> moves, string newType, Result result, string file,
		Dictionary<string, string>? locals, INamedTypeSymbol? oldType = null, List<TextChange>? extra = null)
	{
		var edits = new List<TextChange>(extra ?? new());
		foreach (var name in node.DescendantNodes().OfType<SimpleNameSyntax>())
		{
			if (Site(name, model, moves, newType, result, file) is { } site)
			{
				edits.Add(new TextChange(site.Span, site.Text));
				continue;
			}
			var symbol = model.GetSymbolInfo(name).Symbol;
			if (locals != null && symbol is ILocalSymbol local && locals.TryGetValue(local.Name, out var renamed))
			{
				edits.Add(new TextChange(name.Identifier.Span, renamed));
				continue;
			}
			if (oldType != null && symbol is { IsStatic: true } && !moves.ContainsKey(symbol.OriginalDefinition) && symbol is not ITypeSymbol
				&& !(name.Parent is MemberAccessExpressionSyntax access && access.Name == name) && !(name.Parent is QualifiedNameSyntax q && q.Right == name)
				&& InheritedBy(oldType, symbol.ContainingType))
			{
				// The old type and its namespace's types by simple name, as at the old place.
				var qualifier = SymbolEqualityComparer.Default.Equals(symbol.ContainingType.ContainingNamespace, oldType.ContainingNamespace)
					? symbol.ContainingType.Name : symbol.ContainingType.ToDisplayString();
				edits.Add(new TextChange(name.Span, qualifier + "." + name));
			}
		}
		if (locals != null)
		{
			foreach (var declarator in node.DescendantNodes().OfType<VariableDeclaratorSyntax>())
			{
				if (model.GetDeclaredSymbol(declarator) is ILocalSymbol local && locals.TryGetValue(local.Name, out var renamed))
				{
					edits.Add(new TextChange(declarator.Identifier.Span, renamed));
				}
			}
		}
		var start = node.FullSpan.Start;
		var text = SourceText.From(node.ToFullString());
		return text.WithChanges(edits.Select(e => new TextChange(new TextSpan(e.Span.Start - start, e.Span.Length), e.NewText!)).OrderBy(e => e.Span.Start)).ToString();
	}

	private static bool InheritedBy(INamedTypeSymbol type, INamedTypeSymbol declaring)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current, declaring))
				return true;
		}
		return false;
	}

	// A moved declaration's text: rewritten, renamed, with its new accessibility.
	private static string Declaration(MemberDeclarationSyntax declaration, ISymbol symbol, Plan.Entry entry, SemanticModel model,
		Dictionary<ISymbol, Plan.Entry> moves, Result result, string file)
	{
		var identifier = declaration switch
		{
			PropertyDeclarationSyntax property => property.Identifier,
			MethodDeclarationSyntax method => method.Identifier,
			FieldDeclarationSyntax field => field.Declaration.Variables[0].Identifier,
			_ => throw new InvalidDataException($"{entry.Old}: a {declaration.Kind()} cannot move"),
		};
		var edits = new List<TextChange> { new(identifier.Span, entry.NewName) };
		if (entry.Access != null)
		{
			var access = declaration.Modifiers.Where(m => m.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.InternalKeyword).ToList();
			if (access.Count == 0)
				edits.Add(new TextChange(new TextSpan(declaration.Modifiers[0].SpanStart, 0), entry.Access + " "));
			else
				edits.Add(new TextChange(TextSpan.FromBounds(access[0].SpanStart, access[^1].Span.End), entry.Access));
		}
		var text = Rewrite(declaration, model, moves, entry.NewTypeName, result, file, entry.Locals, symbol.ContainingType, edits);
		// A declaration right after an #if block carries that block's #endif in
		// its leading trivia; the block stays in the source, so leave it there.
		if (declaration.GetLeadingTrivia().Select(t => t.GetStructure()).OfType<EndIfDirectiveTriviaSyntax>().LastOrDefault() is { } previousEnd)
			text = text[(previousEnd.FullSpan.End - declaration.FullSpan.Start)..];
		if (ConditionalEnd(declaration) is { } endIf)
		{
			var directive = endIf.ToFullString();
			text += directive.EndsWith("\n", StringComparison.Ordinal) ? directive : directive + "\n";
		}
		return text;
	}

	// typeof(Old).GetField("oldName", ...) and the "Old.oldName" label beside it.
	private static void Reflection(SyntaxNode root, SemanticModel model, Dictionary<ISymbol, Plan.Entry> moves, string file,
		Action<string, TextSpan, string> change, Result result)
	{
		var names = moves.ToDictionary(m => (m.Key.ContainingType.ToDisplayString(), m.Key.Name), m => (Symbol: m.Key, Entry: m.Value));
		foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
		{
			if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetField" or "GetProperty" or "GetMethod" } access
				|| access.Expression is not TypeOfExpressionSyntax typeOf
				|| call.ArgumentList.Arguments.FirstOrDefault()?.Expression is not LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal
				|| model.GetSymbolInfo(typeOf.Type).Symbol is not INamedTypeSymbol type
				|| !names.TryGetValue((type.ToDisplayString(), literal.Token.ValueText), out var moved))
			{
				continue;
			}
			var newType = moved.Entry.NewTypeName[(moved.Entry.NewTypeName.LastIndexOf('.') + 1)..];
			var line = call.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
			change(file, typeOf.Type.Span, newType);
			change(file, literal.Span, "\"" + moved.Entry.NewName + "\"");
			result.Sites.Add($"{file}:{line}\treflection: typeof({typeOf.Type}).{access.Name}(\"{literal.Token.ValueText}\") → typeof({newType}).{access.Name}(\"{moved.Entry.NewName}\")");
			result.ReflectionSites++;
			var method = call.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member && model.GetDeclaredSymbol(member) is { } declared ? declared.ToDisplayString() : file;
			result.ExpectedDifferences.Add($"{method}: finds the moved field by its new type and name ({file}:{line})");
			var label = type.Name + "." + literal.Token.ValueText;
			if (call.Parent?.Parent?.Parent is InvocationExpressionSyntax outer)
			{
				foreach (var argument in outer.ArgumentList.Arguments.Select(a => a.Expression).OfType<LiteralExpressionSyntax>().Where(l => l.Token.ValueText == label))
				{
					change(file, argument.Span, "\"" + newType + "." + moved.Entry.NewName + "\"");
				}
			}
		}
		foreach (var literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>().Where(l => l.IsKind(SyntaxKind.StringLiteralExpression)))
		{
			if (moves.Keys.Any(s => s.Name == literal.Token.ValueText)
				&& !(literal.Parent?.Parent?.Parent is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: TypeOfExpressionSyntax } }))
			{
				result.Notes.Add($"{file}:{literal.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: the string \"{literal.Token.ValueText}\" names a moved member; review");
			}
		}
	}

	private static string Relative(Project project, SyntaxTree tree) => project.Trees.First(t => t.Value == tree).Key;

	// The moves as a project's own symbols: the home project's declarations,
	// or the symbols another project binds to through its reference.
	private static Dictionary<ISymbol, Plan.Entry> MovesIn(Project project, Plan plan)
	{
		var moves = new Dictionary<ISymbol, Plan.Entry>(SymbolEqualityComparer.Default);
		foreach (var entry in plan.Moves)
		{
			if (DocumentationCommentId.GetFirstSymbolForDeclarationId(entry.Old, project.Compilation) is { } symbol)
				moves[symbol.OriginalDefinition] = entry;
		}
		return moves;
	}

	// Whether using a static member of the type can run a type initializer:
	// an explicit static constructor, or a static field or auto-property with
	// an initializer (constants excepted).
	private static bool HasStaticInitializer(INamedTypeSymbol type) =>
		type.StaticConstructors.Any(c => !c.IsImplicitlyDeclared)
		|| type.GetMembers().Any(m => m.IsStatic && m is not IFieldSymbol { IsConst: true } && m.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is
			VariableDeclaratorSyntax { Initializer: not null } or PropertyDeclarationSyntax { Initializer: not null }));

	// A reset value that reads nothing: a literal, default, or a new object
	// with no arguments.
	private static bool ReadsNothing(ExpressionSyntax expression) => expression switch
	{
		LiteralExpressionSyntax or DefaultExpressionSyntax => true,
		ObjectCreationExpressionSyntax { Initializer: null } creation => creation.ArgumentList is null or { Arguments.Count: 0 },
		ImplicitObjectCreationExpressionSyntax { Initializer: null, ArgumentList.Arguments.Count: 0 } => true,
		_ => false,
	};

	private static string Parameters(string id) => id.Contains('(') ? id[id.IndexOf('(')..] : "";
}
