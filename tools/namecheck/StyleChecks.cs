using System.Diagnostics;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace NameCheck;

internal static class StyleChecks
{
	private const string Baseline = "tools/namecheck/known-style-debt.txt";
	private const string CategoryHeader = "# categories: ";
	// Every debt category the checks can report. The baseline's category line
	// keeps a category sealed after its last row is removed: only a category
	// the base baseline does not list at all is seeded from its measured rows.
	private static readonly string[] s_debtCategories =
	[
		"decompiler-local", "event-name", "field-name", "global-type", "magic-number", "method-name",
		"missing-summary", "numeric-readonly", "property-name", "public-unity-field",
		"struct-property-mutation", "type-name", "unity-null",
	];
	// A magic number is a run-time numeric value with no name. Zero and one
	// are bases (an index, a count), two is a pair and one half is a half;
	// every other value carries a domain decision and needs a name.
	private static readonly HashSet<double> s_allowedNumbers = new()
	{
		0d, 1d, -1d, 2d, 0.5d,
	};
	private static readonly string[] s_platforms =
		["UNITY_STANDALONE_OSX", "UNITY_STANDALONE_WIN", "UNITY_STANDALONE_LINUX", "UNITY_IOS", "UNITY_ANDROID", "UNITY_WEBGL"];
	// Unity calls these by name, so their spelling is not ours to choose; the
	// override exemption covers the virtual ones such as Editor.OnInspectorGUI.
	private static readonly HashSet<string> s_unityMessages = new(StringComparer.Ordinal) { "OnGUI", "OnSceneGUI" };
	private static readonly HashSet<string> s_numberedLocals = new(StringComparer.Ordinal)
	{
		"num", "flag", "array", "text", "obj", "list", "dictionary", "vector", "vector2", "vector3",
		"quaternion", "result", "value", "enumerator", "component", "item", "gameObject", "transform",
	};

	internal record struct Key(string File, string Rule)
	{
		public override readonly string ToString() => $"{File}|{Rule}";
	}

	internal record struct Hit(Key Key, int Offset, int Line, string Item);

	public static void Run(string root, bool write, string? baseRef, List<string> problems, List<string> notices)
	{
		var options = CSharpParseOptions.Default.WithPreprocessorSymbols("UNITY_EDITOR");
		// Tracked and untracked, not ignored, so a file is checked before and
		// after `git add`; GameCode.ProjectFiles also drops a tracked file
		// deleted from the working tree.
		var sources = GameCode.ProjectFiles(root)
			.Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal))
			.Select(relative => (Relative: relative, Path: Path.Combine(root, relative))).Where(file => File.Exists(file.Path)).ToArray();
		var vendored = GameCode.VendoredGlobs(root).Select(glob => (glob, GameCode.Glob(glob))).ToList();
		var firstParty = sources.Where(file => GameCode.ExclusionReason(root, file.Relative, vendored) == null)
			.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
		var trees = sources.Select(file => CSharpSyntaxTree.ParseText(Sources.Read(file.Path), options, file.Path)).ToArray();
		var hits = Scan(root, trees, firstParty).ToLookup(hit => hit.Key.Rule switch
		{
			"formerly-serialized-as" or "level-data-name" => "alias",
			"unresolved-unity-type" => "error",
			_ => "debt",
		});
		problems.AddRange(hits["error"].Select(Diagnostic));
		notices.Add($"H3 transition attributes: [FormerlySerializedAs] {hits["alias"].Count(hit => hit.Key.Rule == "formerly-serialized-as")}; [LevelDataName] {hits["alias"].Count(hit => hit.Key.Rule == "level-data-name")}.");

		var path = Path.Combine(root, Baseline);
		var exists = File.Exists(path);
		if (!exists && !write)
		{
			problems.Add($"{Baseline}: missing baseline");
			return;
		}
		string[] currentLines = exists ? File.ReadAllLines(path) : [];
		var actual = hits["debt"].ToLookup(hit => hit.Key);
		var allowed = ParseBaseline(currentLines, Baseline, problems);
		var categories = Categories(currentLines, allowed);
		// The base's allowance, carried to each file's current path, is the
		// ceiling: the checked-in file may only lose rows, and the writer may
		// only write what the base already allowed. A category the base does
		// not list at all is the one exception: that is a new rule being
		// seeded with its measured rows. A category the base lists stays
		// sealed even after its last row is removed.
		if (baseRef != null && ReadGitBaseline(root, baseRef, Baseline) is { } oldLines)
		{
			var moves = Renames(root, baseRef);
			var previous = new Dictionary<Key, int>();
			foreach (var (key, count) in ParseBaseline(oldLines, $"{baseRef}:{Baseline}", problems))
			{
				var moved = key with { File = moves.GetValueOrDefault(key.File, key.File) };
				if (!previous.TryAdd(moved, count))
				{
					problems.Add($"{moved}: duplicate baseline entry after file move");
				}
			}
			var baseCategories = Categories(oldLines, previous);
			if (write)
			{
				allowed = previous;
				foreach (var group in actual)
				{
					if (!baseCategories.Contains(group.Key.Rule))
					{
						allowed[group.Key] = group.Count();
					}
				}
			}
			else
			{
				foreach (var (key, count) in allowed.Where(entry => entry.Value > previous.GetValueOrDefault(entry.Key)))
				{
					if (baseCategories.Contains(key.Rule))
					{
						problems.Add($"{Baseline}: baseline grew for {key} ({previous.GetValueOrDefault(key)} → {count})");
					}
				}
			}
			categories.UnionWith(baseCategories);
		}
		else if (write)
		{
			// The base has no baseline yet (first setup): nothing to ratchet against.
			allowed = actual.ToDictionary(group => group.Key, group => group.Count());
		}
		categories.UnionWith(actual.Select(group => group.Key.Rule));
		categories.UnionWith(s_debtCategories);
		Compare(actual, allowed, Baseline, problems, write);
		if (write && problems.Count == 0)
		{
			var rows = actual.OrderBy(group => group.Key.ToString(), StringComparer.Ordinal)
				.Select(group => $"{group.Key}|{group.Count().ToString(CultureInfo.InvariantCulture)}");
			File.WriteAllText(path, "# path|category|count; generated by NameCheck --write-style-baseline\n" +
				CategoryHeader + string.Join(' ', categories.OrderBy(name => name, StringComparer.Ordinal)) + "\n" +
				string.Concat(rows.Select(row => row + "\n")));
		}
	}

	internal static void Compare(ILookup<Key, Hit> actual, IReadOnlyDictionary<Key, int> allowed,
		string baseline, List<string> problems, bool write)
	{
		foreach (var group in actual)
		{
			var limit = allowed.GetValueOrDefault(group.Key);
			if (group.Count() > limit)
			{
				foreach (var hit in group.OrderBy(hit => hit.Offset))
				{
					problems.Add($"{Diagnostic(hit)} ({group.Count()} found, {limit} allowed)");
				}
			}
		}
		if (write)
		{
			return;
		}
		foreach (var (key, count) in allowed)
		{
			var remaining = actual[key].Count();
			if (remaining < count)
			{
				problems.Add($"{key}: {count} → {remaining}; regenerate {baseline} with --write-style-baseline");
			}
		}
	}

	private static Dictionary<Key, int> ParseBaseline(IEnumerable<string> lines, string file, List<string> problems)
	{
		var entries = new Dictionary<Key, int>();
		foreach (var line in lines.Where(line => line.Length > 0 && !line.StartsWith('#')))
		{
			var columns = line.Split('|');
			if (columns.Length != 3 || columns[0].Length == 0 || columns[1].Length == 0
				|| !int.TryParse(columns[2], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
				|| count <= 0
				|| !entries.TryAdd(new Key(columns[0], columns[1]), count))
			{
				problems.Add($"{file}: invalid or duplicate baseline entry: {line}");
			}
		}
		return entries;
	}

	// The categories a baseline names: the header's list plus every row's
	// category. A header written by this writer lists every known category,
	// including one whose last row was removed, so the category stays sealed.
	private static HashSet<string> Categories(IEnumerable<string> lines, IEnumerable<KeyValuePair<Key, int>> rows)
	{
		var categories = new HashSet<string>(rows.Select(row => row.Key.Rule), StringComparer.Ordinal);
		foreach (var line in lines)
		{
			if (line.StartsWith(CategoryHeader, StringComparison.Ordinal))
			{
				categories.UnionWith(line[CategoryHeader.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries));
			}
		}
		return categories;
	}

	private static string Diagnostic(Hit hit) => $"{hit.Key.File}:{hit.Line}: {hit.Key.Rule}: {hit.Item}";

	internal static Dictionary<string, string> Renames(string root, string baseRef)
	{
		var columns = Git(root, "diff", "-M", "--name-status", "-z", baseRef, "--", "Assets/")
			.Split('\0', StringSplitOptions.RemoveEmptyEntries);
		var moves = new Dictionary<string, string>(StringComparer.Ordinal);
		for (var index = 0; index < columns.Length;)
		{
			var status = columns[index++];
			var path = columns[index++];
			if (status.StartsWith('R'))
			{
				moves.Add(path, columns[index++]);
			}
		}
		foreach (var (before, after) in moves.ToArray())
		{
			if (before.EndsWith(".cs.meta", StringComparison.Ordinal) && after.EndsWith(".cs.meta", StringComparison.Ordinal)
				&& !File.Exists(Path.Combine(root, before[..^5])) && File.Exists(Path.Combine(root, after[..^5])))
			{
				moves[before[..^5]] = after[..^5];
			}
		}
		return moves;
	}

	internal static string[]? ReadGitBaseline(string root, string baseRef, string relative) =>
		Git(root, "ls-tree", "--name-only", baseRef, "--", relative).Length == 0
			? null : Git(root, "show", $"{baseRef}:{relative}").ReplaceLineEndings("\n").Split('\n');

	internal static string Git(string root, params string[] args)
	{
		var start = new ProcessStartInfo("git")
		{
			WorkingDirectory = root, RedirectStandardOutput = true, UseShellExecute = false,
		};
		foreach (var arg in args)
		{
			start.ArgumentList.Add(arg);
		}
		using var process = Process.Start(start)!;
		var contents = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		return process.ExitCode == 0 ? contents : throw new InvalidOperationException($"git {string.Join(' ', args)} failed");
	}

	internal static IReadOnlyCollection<Hit> Scan(string root, SyntaxTree[] trees, HashSet<string> firstPartyPaths)
	{
		var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
		var references = new[] { "System.Private.CoreLib.dll", "System.Runtime.dll", "System.Linq.dll", "System.Collections.dll",
			"System.Xml.XDocument.dll", "System.Private.Xml.Linq.dll", "System.Private.Xml.dll", "System.Net.Primitives.dll",
			"System.Net.Sockets.dll" }
			.Select(file => MetadataReference.CreateFromFile(Path.Combine(runtime, file)));
		var compilation = CSharpCompilation.Create("StyleCheck", trees.Append(CSharpSyntaxTree.ParseText(StyleUnityApi.Source, path: "<StyleUnityApi>")),
			references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		var firstParty = trees.Where(tree => firstPartyPaths.Contains(tree.FilePath));
		var hits = new Dictionary<(string File, string Rule, int Offset), Hit>();
		var style = new StyleSemantics(compilation, firstPartyPaths);
		foreach (var tree in firstParty)
		{
			Collect(root, compilation.GetSemanticModel(tree), style, hits);
		}

		var conditionalTrees = trees.Where(tree => tree.GetRoot().DescendantTrivia()
			.Any(trivia => trivia.IsKind(SyntaxKind.IfDirectiveTrivia))).ToArray();
		if (conditionalTrees.Length == 0)
		{
			return hits.Values;
		}
		var variants = s_platforms.SelectMany(platform => new[]
			{ new[] { platform, "UNITY_EDITOR" }, new[] { platform, "ENABLE_IL2CPP", "DEVELOPMENT_BUILD" } }).Prepend([]);
		foreach (var symbols in variants)
		{
			var options = CSharpParseOptions.Default.WithPreprocessorSymbols(symbols);
			var replacements = conditionalTrees.Select(tree => (Before: tree,
				After: CSharpSyntaxTree.ParseText(tree.GetText(), options, tree.FilePath))).ToArray();
			var variant = compilation.RemoveSyntaxTrees(conditionalTrees).AddSyntaxTrees(replacements.Select(pair => pair.After));
			var variantStyle = new StyleSemantics(variant, firstPartyPaths);
			foreach (var (before, after) in replacements)
			{
				if (firstPartyPaths.Contains(before.FilePath))
				{
					Collect(root, variant.GetSemanticModel(after), variantStyle, hits);
				}
			}
		}
		return hits.Values;
	}

	private static void Collect(string root, SemanticModel semantic, StyleSemantics style,
		Dictionary<(string File, string Rule, int Offset), Hit> hits)
	{
		var file = CodeModel.Relative(root, semantic.SyntaxTree.FilePath);
		foreach (var node in semantic.SyntaxTree.GetRoot().DescendantNodes())
		{
			switch (node)
			{
				case BaseTypeDeclarationSyntax or DelegateDeclarationSyntax:
					if (semantic.GetDeclaredSymbol(node) is INamedTypeSymbol type)
					{
						CheckName(type.Name, "type-name", type);
						if (type.ContainingNamespace.IsGlobalNamespace)
						{
							Add(node, "global-type", type.ToDisplayString());
						}
						if (type.DeclaredAccessibility == Accessibility.Public && type.DeclaringSyntaxReferences[0].Span == node.Span
							&& type.DeclaringSyntaxReferences[0].SyntaxTree == node.SyntaxTree && !HasSummary(type))
						{
							Add(node, "missing-summary", type.ToDisplayString());
						}
					}
					break;
				case VariableDeclaratorSyntax or EnumMemberDeclarationSyntax:
					if (semantic.GetDeclaredSymbol(node) is IFieldSymbol field)
					{
						if (!ValidFieldName(field))
						{
							Add(node, "field-name", field.ToDisplayString());
						}
						if (field.DeclaredAccessibility == Accessibility.Public && !field.IsConst && !field.IsReadOnly)
						{
							if (style.UnityType(field.ContainingType, field: true, out var missing))
							{
								Add(node, "public-unity-field", field.ToDisplayString());
							}
							CheckBinding(node, field.ToDisplayString(), missing);
						}
						if (node is VariableDeclaratorSyntax { Initializer.Value: { } value } && field.IsStatic && field.IsReadOnly
							&& field.DeclaredAccessibility is Accessibility.Private or Accessibility.Internal
							&& field.Type.SpecialType is >= SpecialType.System_SByte and <= SpecialType.System_Double
							&& semantic.GetConstantValue(value).HasValue && semantic.ClassifyConversion(value, field.Type).IsImplicit
							&& !field.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == "System.ThreadStaticAttribute")
							&& !style.WrittenInStaticConstructor(field))
						{
							Add(node, "numeric-readonly", field.ToDisplayString());
						}
					}
					else if (node is VariableDeclaratorSyntax variable)
					{
						if (semantic.GetDeclaredSymbol(node) is IEventSymbol eventField)
						{
							CheckName(variable.Identifier.ValueText, "event-name", eventField);
						}
						else
						{
							CheckLocal(variable.Identifier);
						}
					}
					break;
				case PropertyDeclarationSyntax property:
					CheckName(property.Identifier.ValueText, "property-name", semantic.GetDeclaredSymbol(property));
					break;
				case MethodDeclarationSyntax method:
					CheckName(method.Identifier.ValueText, "method-name", semantic.GetDeclaredSymbol(method));
					break;
				case EventDeclarationSyntax customEvent:
					CheckName(customEvent.Identifier.ValueText, "event-name", semantic.GetDeclaredSymbol(customEvent));
					break;
				case ForEachStatementSyntax loop:
					CheckLocal(loop.Identifier);
					break;
				case CatchDeclarationSyntax handler:
					CheckLocal(handler.Identifier);
					break;
				case SingleVariableDesignationSyntax designation:
					CheckLocal(designation.Identifier);
					break;
				case FromClauseSyntax from:
					CheckLocal(from.Identifier);
					break;
				case LetClauseSyntax let:
					CheckLocal(let.Identifier);
					break;
				case JoinClauseSyntax join:
					CheckLocal(join.Identifier);
					break;
				case JoinIntoClauseSyntax into:
					CheckLocal(into.Identifier);
					break;
				case QueryContinuationSyntax continuation:
					CheckLocal(continuation.Identifier);
					break;
				case AttributeSyntax attribute when semantic.GetSymbolInfo(attribute).Symbol is IMethodSymbol constructor:
					if (constructor.ContainingType.Name == "LevelDataNameAttribute")
					{
						Add(attribute, "level-data-name", attribute.ToString());
					}
					else if (constructor.ContainingType.ToDisplayString() == "UnityEngine.Serialization.FormerlySerializedAsAttribute")
					{
						Add(attribute, "formerly-serialized-as", attribute.ToString());
					}
					break;
				case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NumericLiteralExpression)
					&& !AllowedNumber(literal) && !ExemptNumber(literal, semantic):
					Add(literal, "magic-number", MagicNumberText(literal));
					break;
				case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax } invocation:
					if (semantic.GetOperation(invocation) is IInvocationOperation call && StyleSemantics.MutatesCopy(call))
					{
						Add(invocation, "struct-property-mutation", SiteText(invocation));
					}
					break;
			}

			var operand = node switch
			{
				ConditionalAccessExpressionSyntax conditional => conditional.Expression,
				BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.CoalesceExpression) => binary.Left,
				AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression) => assignment.Left,
				IsPatternExpressionSyntax pattern when IsNullPattern(pattern.Pattern) => pattern.Expression,
				CaseSwitchLabelSyntax label when label.Value.IsKind(SyntaxKind.NullLiteralExpression) => label.FirstAncestorOrSelf<SwitchStatementSyntax>()?.Expression,
				CasePatternSwitchLabelSyntax label when IsNullPattern(label.Pattern) => label.FirstAncestorOrSelf<SwitchStatementSyntax>()?.Expression,
				SwitchExpressionArmSyntax arm when IsNullPattern(arm.Pattern) => (arm.Parent as SwitchExpressionSyntax)?.GoverningExpression,
				_ => null,
			};
			if (operand != null)
			{
				var type = semantic.GetTypeInfo(operand).Type;
				if (type != null)
				{
					if (style.UnityType(type, field: false, out var missing))
					{
						Add(node, "unity-null", SiteText(node));
					}
					CheckBinding(node, SiteText(operand), missing);
				}
			}

			void CheckLocal(SyntaxToken identifier)
			{
				if (IsDecompilerLocal(identifier.ValueText) && semantic.GetDeclaredSymbol(node) is ILocalSymbol or IRangeVariableSymbol)
				{
					Add(node, "decompiler-local", identifier.ValueText);
				}
			}
			void CheckName(string name, string rule, ISymbol? symbol)
			{
				if (!ValidName(name, camel: false) && symbol != null && !symbol.IsOverride
					&& !(symbol is IMethodSymbol && s_unityMessages.Contains(name) && style.UnityType(symbol.ContainingType, field: false, out _)))
				{
					Add(node, rule, symbol.ToDisplayString());
				}
			}
		}

		void Add(SyntaxNode node, string rule, string item) => hits.TryAdd((file, rule, node.SpanStart),
			new Hit(new Key(file, rule), node.SpanStart, node.GetLocation().GetLineSpan().StartLinePosition.Line + 1, item));
		void CheckBinding(SyntaxNode node, string item, string? missing)
		{
			if (missing != null)
			{
				Add(node, "unresolved-unity-type", $"cannot bind '{item}' for the Unity inheritance check: missing type '{missing}' or a member signature in StyleUnityApi.cs");
			}
		}
	}

	private static bool ValidFieldName(IFieldSymbol field)
	{
		var name = field.Name;
		var prefix = field switch
		{
			{ IsConst: true } => "",
			{ IsStatic: true, DeclaredAccessibility: Accessibility.Private } => "s_",
			{ IsStatic: false, DeclaredAccessibility: Accessibility.Private or Accessibility.Protected
				or Accessibility.ProtectedAndInternal or Accessibility.ProtectedOrInternal } => "m_",
			_ => "",
		};
		return name.StartsWith(prefix, StringComparison.Ordinal) && ValidName(name.AsSpan(prefix.Length), camel: prefix.Length > 0);
	}

	private static bool ValidName(ReadOnlySpan<char> name, bool camel)
	{
		if (name.IsEmpty || !(camel ? char.IsLower(name[0]) : char.IsUpper(name[0])))
		{
			return false;
		}
		var capitals = 0;
		for (var index = 0; index < name.Length; index++)
		{
			var letter = name[index];
			if (!char.IsLetterOrDigit(letter))
			{
				return false;
			}
			if (char.IsUpper(letter))
			{
				capitals++;
				if (capitals > 2 && !(capitals == 3 && index + 1 < name.Length && char.IsLower(name[index + 1])))
				{
					return false;
				}
			}
			else
			{
				capitals = 0;
			}
		}
		return true;
	}
	private static bool IsDecompilerLocal(string name)
	{
		var end = name.Length;
		while (end > 0 && char.IsAsciiDigit(name[end - 1]))
		{
			end--;
		}
		return name[..end] is "num" or "flag" || end < name.Length && s_numberedLocals.Contains(name[..end]);
	}

	private static bool HasSummary(INamedTypeSymbol type) => type.DeclaringSyntaxReferences.Any(reference =>
		reference.GetSyntax().GetLeadingTrivia().Any(trivia => trivia.GetStructure() is DocumentationCommentTriviaSyntax doc
			&& doc.Content.OfType<XmlElementSyntax>().Any(element => element.StartTag.Name.LocalName.ValueText == "summary"
				&& element.Content.Any(part => !string.IsNullOrWhiteSpace(part.ToString().Replace("///", ""))))));

	private static bool IsNullPattern(PatternSyntax pattern) => pattern switch
	{
		ConstantPatternSyntax constant => constant.Expression.IsKind(SyntaxKind.NullLiteralExpression),
		ParenthesizedPatternSyntax parenthesized => IsNullPattern(parenthesized.Pattern),
		UnaryPatternSyntax negated when negated.IsKind(SyntaxKind.NotPattern) => IsNullPattern(negated.Pattern),
		BinaryPatternSyntax binary => IsNullPattern(binary.Left) || IsNullPattern(binary.Right),
		RecursivePatternSyntax { Type: null, PositionalPatternClause: null, PropertyPatternClause.Subpatterns.Count: 0 } => true,
		_ => false,
	};

	private static string SiteText(SyntaxNode node) => node.NormalizeWhitespace(" ", " ").ToString().ReplaceLineEndings(" ");

	private static bool AllowedNumber(LiteralExpressionSyntax literal) =>
		NumericValue(literal) is { } value && s_allowedNumbers.Contains(value);

	// A numeric literal's value, with any unary minus or plus around it: -1 is
	// allowed and -2 is not. Parentheses do not hide the sign.
	private static double? NumericValue(LiteralExpressionSyntax literal)
	{
		if (literal.Token.Value is not { } token)
		{
			return null;
		}
		double value;
		try
		{
			value = Convert.ToDouble(token, CultureInfo.InvariantCulture);
		}
		catch (Exception e) when (e is InvalidCastException or OverflowException)
		{
			return null;
		}
		for (SyntaxNode node = literal; ;)
		{
			switch (node.Parent)
			{
				case ParenthesizedExpressionSyntax parenthesized:
					node = parenthesized;
					continue;
				case PrefixUnaryExpressionSyntax minus when minus.IsKind(SyntaxKind.UnaryMinusExpression):
					value = -value;
					node = minus;
					continue;
				case PrefixUnaryExpressionSyntax plus when plus.IsKind(SyntaxKind.UnaryPlusExpression):
					node = plus;
					continue;
				default:
					return value;
			}
		}
	}

	private static string MagicNumberText(LiteralExpressionSyntax literal) =>
		(NumericValue(literal) is < 0 ? "-" : "") + literal.Token.Text;

	// The literal is a declaration point, not a run-time value. A lambda in a
	// static readonly initializer is run-time code and does not qualify.
	private static bool ExemptNumber(LiteralExpressionSyntax literal, SemanticModel semantic)
	{
		if (literal.Ancestors().Any(node => node is AttributeArgumentSyntax or EnumMemberDeclarationSyntax))
		{
			return true;
		}
		foreach (var declarator in literal.Ancestors().OfType<VariableDeclaratorSyntax>())
		{
			if (declarator.Initializer == null || !declarator.Initializer.Span.Contains(literal.Span)
				|| literal.Ancestors().TakeWhile(node => node != declarator.Initializer)
					.Any(node => node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
			{
				continue;
			}
			switch (semantic.GetDeclaredSymbol(declarator))
			{
				case IFieldSymbol { IsConst: true }:
				case ILocalSymbol { IsConst: true }:
				case IFieldSymbol { IsStatic: true, IsReadOnly: true }:
					return true;
			}
		}
		return literal.Ancestors().OfType<InitializerExpressionSyntax>()
			.Any(initializer => (initializer.IsKind(SyntaxKind.ArrayInitializerExpression)
				|| initializer.IsKind(SyntaxKind.CollectionInitializerExpression)) && PureTable(initializer));
	}

	// A pure table has only literal elements: numbers, strings, booleans,
	// null, signs, casts, parentheses and nested tables. One computed element
	// makes it a run-time expression, whose literals count.
	private static bool PureTable(InitializerExpressionSyntax initializer) =>
		initializer.Expressions.All(PureTableElement);

	private static bool PureTableElement(ExpressionSyntax element) => element switch
	{
		LiteralExpressionSyntax => true,
		PrefixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.UnaryMinusExpression)
			|| unary.IsKind(SyntaxKind.UnaryPlusExpression) => PureTableElement(unary.Operand),
		ParenthesizedExpressionSyntax parenthesized => PureTableElement(parenthesized.Expression),
		CastExpressionSyntax cast => PureTableElement(cast.Expression),
		InitializerExpressionSyntax initializer when initializer.IsKind(SyntaxKind.ComplexElementInitializerExpression)
			=> initializer.Expressions.All(PureTableElement),
		InitializerExpressionSyntax initializer => PureTable(initializer),
		ArrayCreationExpressionSyntax array => array.Initializer != null && PureTable(array.Initializer),
		ImplicitArrayCreationExpressionSyntax array => PureTable(array.Initializer),
		_ => false,
	};
}
