using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NamespacePass;

namespace AssemblySplit;

// What the S step of H4d rewrites in C#, found by the compiler: every string
// literal of every assembly Unity compiles (Editor configuration) whose text
// names Assembly-CSharp, with the assembly it names after the split, and the
// string changes that makes in the IL (SourceProof il --strings). Written as
// JSON for tools/format/assembly_split.py, which edits the files and writes
// the allowlist.
//
// A literal is part of a constant: the literal alone, or the largest string
// constant expression around it ("Ns." + "T, Assembly-CSharp" folds into one
// ldstr). The constant decides the new assembly:
//   "T, Assembly-CSharp[, qualifiers]"   the planned assembly of type T
//   ", Assembly-CSharp"                  RiseAndSwine.Game (code appends it
//                                        to a type name it builds; every
//                                        such site names a Game type)
//   "Assembly-CSharp"                    RiseAndSwine.Game (code that finds
//                                        the game's assembly by name), except
//                                        in an InternalsVisibleTo, which stays
//                                        until the follow-up deletes it
// Any other text (a message, "…, Assembly-CSharp-Editor") is left as it is
// and listed. A literal in another attribute, a parameter default or an
// interpolated string is a problem: the allowlist cannot name it.
//
// The IL changes are one per place the compiler writes the constant: the
// ldstr of each topmost constant expression in code (a use of a const field
// or local is such an expression too), and the value of each const field.
// The initializer of a const writes no ldstr; an instance field initializer
// is copied into every constructor that does not call this(...). An entry
// names `Type::Member` for a method, accessor or constructor body, and the
// type (with its nested types) for anything compiled elsewhere: lambdas,
// local functions, iterators, async methods, field initializers.
internal static class Sites
{
	private const string From = "Assembly-CSharp";
	private const string InternalsVisibleTo = "System.Runtime.CompilerServices.InternalsVisibleToAttribute";

	public static int Run(Workspace workspace, Groups groups, IReadOnlyDictionary<string, string> texts, string output)
	{
		var configuration = workspace.Configurations[0];
		var compilations = workspace.Compile(configuration, texts);
		var game = compilations.TryGetValue(From, out var found) ? found
			: throw new InvalidDataException("Unity compiles no Assembly-CSharp: run this on a revision before the split");
		var edits = new List<Dictionary<string, object>>();
		var strings = new List<Dictionary<string, object>>();
		var kept = new List<string>();
		var problems = new List<string>();
		foreach (var (project, compilation) in compilations.OrderBy(c => c.Key, StringComparer.Ordinal))
		{
			foreach (var tree in compilation.SyntaxTrees)
			{
				var path = Graph.Relative(workspace.Root, tree.FilePath);
				var model = compilation.GetSemanticModel(tree);
				foreach (var line in DisabledNames(tree.GetText().ToString(), ((CSharpParseOptions)tree.Options).PreprocessorSymbolNames))
					problems.Add($"{path}:{line}: a string in an #if branch the Editor does not compile names {From}; the split cannot list it in the proof's allowlist, so rewrite it by hand first (typeof, or out of the #if)");
				foreach (var node in tree.GetRoot().DescendantNodes())
				{
					var where = $"{path}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
					if (node is InterpolatedStringTextSyntax text && Names(text.TextToken.ValueText))
						problems.Add($"{where}: an interpolated string names {From}; write it as a literal");
					if (node is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal && Names(literal.Token.ValueText))
						Literal(literal, path, where, model, game, groups, workspace.Root, edits, kept, problems);
					if (node is ExpressionSyntax expression && Topmost(expression, model) is { } value && Names(value) && Emits(expression, model))
						Ldstr(expression, value, project, where, model, game, groups, workspace.Root, strings, problems);
					if (node is VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax field } declarator
						&& field.Modifiers.Any(SyntaxKind.ConstKeyword)
						&& model.GetDeclaredSymbol(declarator) is IFieldSymbol { ConstantValue: string constant } symbol && Names(constant))
					{
						var target = Target(constant, game, groups, workspace.Root, where, problems);
						if (target != null)
							strings.Add(Entry(project, CecilName(symbol.ContainingType) + "::" + symbol.Name, constant, Replace(constant, target), where));
					}
				}
			}
		}
		strings = Widen(strings);
		var types = new List<Dictionary<string, object>>();
		foreach (var type in AllTypes(game.Assembly.GlobalNamespace).Where(t => t.ContainingType == null))
		{
			var paths = type.DeclaringSyntaxReferences.Select(r => Graph.Relative(workspace.Root, r.SyntaxTree.FilePath)).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
			if (paths.Count == 0)
				continue;
			var group = Graph.GroupOf(type, workspace.Root, groups, null);
			types.Add(new Dictionary<string, object> { ["name"] = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", ""), ["group"] = group ?? "", ["paths"] = paths });
		}
		var result = new Dictionary<string, object>
		{
			["edits"] = edits,
			["strings"] = strings,
			["kept"] = kept,
			["problems"] = problems,
			["types"] = types,
		};
		File.WriteAllText(output, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
		Console.WriteLine($"{edits.Count} literals to rewrite, {strings.Count} IL string changes, {kept.Count} kept, {problems.Count} problems, {types.Count} types: {output}");
		foreach (var line in kept)
			Console.WriteLine("  kept: " + line);
		foreach (var line in problems)
			Console.WriteLine("  problem: " + line);
		return problems.Count == 0 ? 0 : 1;
	}

	// An entry for a whole type covers its members and nested types too: an
	// entry inside it with the same text would be counted twice, so every
	// entry is widened to the outermost type-level entry of the same text
	// that contains it (a type-level entry for a nested type included), in
	// whatever order the entries came.
	internal static List<Dictionary<string, object>> Widen(List<Dictionary<string, object>> strings)
	{
		var wide = strings.Where(s => !((string)s["member"]).Contains("::", StringComparison.Ordinal))
			.Select(s => ((string)s["assembly"], (string)s["member"], (string)s["old"])).Distinct().ToList();
		foreach (var entry in strings)
		{
			var member = (string)entry["member"];
			var outermost = wide.Where(w => w.Item1 == (string)entry["assembly"] && w.Item3 == (string)entry["old"]
					&& (member == w.Item2 || member.StartsWith(w.Item2 + "::", StringComparison.Ordinal) || member.StartsWith(w.Item2 + "/", StringComparison.Ordinal)))
				.Select(w => w.Item2).OrderBy(w => w.Length).FirstOrDefault();
			if (outermost != null)
				entry["member"] = outermost;
		}
		return strings;
	}

	// The checks of Widen and the name rules that need no compilation
	// (`AssemblySplit self-test`).
	internal static int SelfTest()
	{
		var failures = 0;
		void Check(string name, bool ok)
		{
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} sites: {name}");
			failures += ok ? 0 : 1;
		}
		Dictionary<string, object> E(string member) => new() { ["assembly"] = "A", ["member"] = member, ["old"] = "T, Assembly-CSharp", ["new"] = "T, RiseAndSwine.Game", ["where"] = "" };
		var widened = Widen(new List<Dictionary<string, object>> { E("T/N"), E("T/N::F"), E("T"), E("T::G"), E("U::H") }).Select(e => (string)e["member"]).ToList();
		Check("every entry is widened to the outermost type-level scope, whatever the order", widened.SequenceEqual(new[] { "T", "T", "T", "T", "U::H" }));
		var other = Widen(new List<Dictionary<string, object>> { E("T"), new() { ["assembly"] = "A", ["member"] = "T::F", ["old"] = "X, Assembly-CSharp", ["new"] = "X, RiseAndSwine.Game", ["where"] = "" } });
		Check("an entry of another text keeps its member", (string)other[1]["member"] == "T::F");
		Check("a name without the space after the comma is qualified", Kind("Ns.T,Assembly-CSharp") == "qualified" && Kind("Ns.T ,  Assembly-CSharp, Version=1.0.0.0") == "qualified");
		Check("Assembly-CSharp-Editor is not the split assembly", !Names("T, Assembly-CSharp-Editor") && Kind("T, Assembly-CSharp-Editor") == null);
		Check("a disabled branch's string is found", DisabledNames("#if FOO\nvar t = System.Type.GetType(\"T,Assembly-CSharp\");\n#endif\n").Count == 1);
		Check("a disabled branch without such a string is not", DisabledNames("#if FOO\nvar t = \"Assembly-CSharp-Editor\";\n#endif\n").Count == 0);
		Console.WriteLine(failures == 0 ? "AssemblySplit self-test passed." : $"AssemblySplit self-test failed ({failures}).");
		return failures == 0 ? 0 : 1;
	}

	// The lines of the #if branches a parse leaves out (disabled text) that
	// hold a string naming Assembly-CSharp. The scan above binds strings with
	// the Editor's symbols; one in a branch only a player compiles is never
	// bound, so it is reported instead of being left as it is.
	internal static List<int> DisabledNames(string source, IEnumerable<string>? symbols = null)
	{
		var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(preprocessorSymbols: symbols));
		var lines = new List<int>();
		foreach (var trivia in tree.GetRoot().DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
		{
			var start = trivia.GetLocation().GetLineSpan().StartLinePosition.Line;
			var text = trivia.ToFullString().Split('\n');
			for (var i = 0; i < text.Length; i++)
			{
				if (text[i].Contains('"') && Names(text[i]))
					lines.Add(start + i + 1);
			}
		}
		return lines;
	}

	// The text names Assembly-CSharp itself, not Assembly-CSharp-Editor or
	// -firstpass.
	private static bool Names(string text)
	{
		for (var at = text.IndexOf(From, StringComparison.Ordinal); at >= 0; at = text.IndexOf(From, at + 1, StringComparison.Ordinal))
		{
			var end = at + From.Length;
			if (end == text.Length || text[end] != '-')
				return true;
		}
		return false;
	}

	// Replaces each Assembly-CSharp (not -Editor) in text.
	private static string Replace(string text, string assembly)
	{
		var result = new System.Text.StringBuilder();
		var start = 0;
		for (var at = text.IndexOf(From, StringComparison.Ordinal); at >= 0; at = text.IndexOf(From, at + 1, StringComparison.Ordinal))
		{
			var end = at + From.Length;
			if (end < text.Length && text[end] == '-')
				continue;
			result.Append(text, start, at - start).Append(assembly);
			start = end;
		}
		return result.Append(text, start, text.Length - start).ToString();
	}

	private static void Literal(LiteralExpressionSyntax literal, string path, string where, SemanticModel model, CSharpCompilation game,
		Groups groups, string root, List<Dictionary<string, object>> edits, List<string> kept, List<string> problems)
	{
		var constant = Topmost(literal, model) ?? literal.Token.ValueText;
		var inAttribute = literal.Ancestors().OfType<AttributeSyntax>().FirstOrDefault();
		if (inAttribute != null)
		{
			var attribute = model.GetTypeInfo(inAttribute).Type?.ToDisplayString();
			if (attribute == InternalsVisibleTo && constant == From)
				kept.Add($"{where}: {literal.Token.Text} (an InternalsVisibleTo the follow-up deletes)");
			else
				problems.Add($"{where}: {literal.Token.Text} is an attribute argument, which the allowlist cannot name");
			return;
		}
		if (literal.Ancestors().OfType<ParameterSyntax>().Any())
		{
			problems.Add($"{where}: {literal.Token.Text} is a parameter default, which the allowlist cannot name");
			return;
		}
		var target = Target(constant, game, groups, root, where, problems);
		if (target == null)
		{
			if (Kind(constant) == null)
				kept.Add($"{where}: {literal.Token.Text}");
			return;
		}
		var span = literal.Token.GetLocation().GetLineSpan().StartLinePosition;
		edits.Add(new Dictionary<string, object>
		{
			["path"] = path,
			["line"] = span.Line + 1,
			["column"] = span.Character,
			["old"] = literal.Token.Text,
			["new"] = Replace(literal.Token.Text, target),
		});
	}

	// "qualified" for "T, Assembly-CSharp[, …]", "fragment" for ", Assembly-CSharp…",
	// "bare" for "Assembly-CSharp", null for other text.
	private static string? Kind(string text)
	{
		if (text == From)
			return "bare";
		var comma = text.IndexOf(',');
		if (comma < 0)
			return null;
		var rest = text[(comma + 1)..].TrimStart();
		var next = rest.IndexOf(',');
		var assembly = (next < 0 ? rest : rest[..next]).Trim();
		if (assembly != From)
			return null;
		return text[..comma].Trim().Length == 0 ? "fragment" : "qualified";
	}

	// The assembly a constant naming Assembly-CSharp names after the split,
	// or null when it is left as it is.
	private static string? Target(string text, CSharpCompilation game, Groups groups, string root, string where, List<string> problems)
	{
		switch (Kind(text))
		{
			case "bare":
			case "fragment":
				return Groups.Game;
			case "qualified":
				var typeName = text[..text.IndexOf(',')].Trim();
				var type = game.GetTypeByMetadataName(typeName);
				if (type == null)
				{
					problems.Add($"{where}: \"{text}\" names no type of {From}");
					return null;
				}
				for (var outer = type; outer.ContainingType != null; outer = outer.ContainingType)
					type = outer.ContainingType;
				var group = Graph.GroupOf(type, root, groups, null);
				if (group is not (Groups.Game or Groups.Desktop))
				{
					problems.Add($"{where}: \"{text}\" names {typeName}, which the split puts in {group ?? "no assembly"}");
					return null;
				}
				return group;
			default:
				return null;
		}
	}

	// The string value of the largest constant expression around expression,
	// when expression is a string constant; null otherwise. A constant inside
	// a larger non-string constant (a folded comparison) is not one.
	private static string? Topmost(ExpressionSyntax expression, SemanticModel model)
	{
		if (model.GetConstantValue(expression) is not { HasValue: true, Value: string })
			return null;
		var top = expression;
		while (top.Parent is ExpressionSyntax parent && model.GetConstantValue(parent).HasValue)
			top = parent;
		return model.GetConstantValue(top) is { HasValue: true, Value: string value } ? value : null;
	}

	// Whether the compiler writes this expression's constant as an ldstr: it
	// is the topmost constant expression, in code, not the initializer of a
	// const, an attribute argument or a parameter default.
	private static bool Emits(ExpressionSyntax expression, SemanticModel model)
	{
		// Part of a larger constant (a folded concatenation, the name of a
		// qualified const).
		if (expression.Parent is ExpressionSyntax parent && model.GetConstantValue(parent).HasValue)
			return false;
		if (expression.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Parent: var holder } } }
			&& holder is FieldDeclarationSyntax { Modifiers: var fieldModifiers } && fieldModifiers.Any(SyntaxKind.ConstKeyword)
			|| expression.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Parent: LocalDeclarationStatementSyntax local } } }
			&& local.IsConst)
			return false;
		return !expression.Ancestors().Any(a => a is AttributeSyntax or ParameterSyntax);
	}

	private static void Ldstr(ExpressionSyntax expression, string value, string project, string where, SemanticModel model, CSharpCompilation game,
		Groups groups, string root, List<Dictionary<string, object>> strings, List<string> problems)
	{
		var target = Target(value, game, groups, root, where, problems);
		if (target == null)
			return;
		var (member, copies) = Member(expression, model, where, problems);
		if (member == null)
			return;
		for (var i = 0; i < copies; i++)
			strings.Add(Entry(project, member, value, Replace(value, target), where));
	}

	private static Dictionary<string, object> Entry(string assembly, string member, string old, string updated, string where) => new()
	{
		["assembly"] = assembly,
		["member"] = member,
		["old"] = old,
		["new"] = updated,
		["where"] = where,
	};

	// The allowlist member of the method the compiler writes expression into,
	// and how many copies it writes there.
	private static (string? Member, int Copies) Member(ExpressionSyntax expression, SemanticModel model, string where, List<string> problems)
	{
		var owner = expression.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
		if (owner == null || model.GetDeclaredSymbol(owner) is not INamedTypeSymbol type)
		{
			problems.Add($"{where}: a constant outside any type");
			return (null, 0);
		}
		var typeName = CecilName(type);
		foreach (var ancestor in expression.Ancestors())
		{
			switch (ancestor)
			{
				case AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or QueryExpressionSyntax:
					return (typeName, 1);
				case MethodDeclarationSyntax method:
					return method.ExplicitInterfaceSpecifier != null || method.Modifiers.Any(SyntaxKind.AsyncKeyword) || Yields(method)
						? (typeName, 1) : (typeName + "::" + method.Identifier.Text, 1);
				case OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax or IndexerDeclarationSyntax or EventDeclarationSyntax:
					return (typeName, 1);
				case AccessorDeclarationSyntax accessor when accessor.Parent?.Parent is PropertyDeclarationSyntax property:
					return property.ExplicitInterfaceSpecifier != null || Yields(accessor)
						? (typeName, 1) : (typeName + "::" + accessor.Keyword.Text + "_" + property.Identifier.Text, 1);
				case ArrowExpressionClauseSyntax { Parent: PropertyDeclarationSyntax property }:
					return property.ExplicitInterfaceSpecifier != null ? (typeName, 1) : (typeName + "::get_" + property.Identifier.Text, 1);
				case ConstructorDeclarationSyntax constructor:
					return (typeName + "::" + (constructor.Modifiers.Any(SyntaxKind.StaticKeyword) ? ".cctor" : ".ctor"), 1);
				case PropertyDeclarationSyntax or FieldDeclarationSyntax:
					// An initializer: a static one runs once in .cctor, an
					// instance one is copied into every constructor that does
					// not call this(...).
					var isStatic = ancestor is PropertyDeclarationSyntax p ? p.Modifiers.Any(SyntaxKind.StaticKeyword)
						: ((FieldDeclarationSyntax)ancestor).Modifiers.Any(SyntaxKind.StaticKeyword);
					if (isStatic || owner is not TypeDeclarationSyntax declaration)
						return (typeName, 1);
					var constructors = type.InstanceConstructors.Count(c => c.DeclaringSyntaxReferences.Length == 0
						|| c.DeclaringSyntaxReferences.All(r => r.GetSyntax() is not ConstructorDeclarationSyntax { Initializer.ThisOrBaseKeyword.RawKind: (int)SyntaxKind.ThisKeyword }));
					return (typeName, Math.Max(1, constructors));
			}
		}
		problems.Add($"{where}: no method for a constant");
		return (null, 0);
	}

	private static bool Yields(SyntaxNode body) => body.DescendantNodes(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
		.Any(n => n is YieldStatementSyntax);

	// Cecil's full name: "Ns.Outer/Inner`1".
	private static string CecilName(INamedTypeSymbol type)
	{
		if (type.ContainingType != null)
			return CecilName(type.ContainingType) + "/" + type.MetadataName;
		var ns = type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString() + ".";
		return ns + type.MetadataName;
	}

	private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceOrTypeSymbol container)
	{
		foreach (var member in container.GetMembers())
		{
			if (member is INamespaceSymbol ns)
			{
				foreach (var type in AllTypes(ns))
					yield return type;
			}
			else if (member is INamedTypeSymbol type)
			{
				yield return type;
				foreach (var nested in AllTypes(type))
					yield return nested;
			}
		}
	}
}
