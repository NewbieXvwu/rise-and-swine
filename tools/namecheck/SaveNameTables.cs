using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// The save name tables (save DTOs note, H3e, check 3): the text a save key
/// or a saved value uses for an enum member. Each table is a static class in
/// RiseAndSwine.Saves with `public static SaveName Of(E value) => new
/// SaveName(value switch { … })`: one arm per member of E, each a member
/// pattern with a string literal, the literals distinct ignoring case (a
/// table's Parse ignores case), and a last arm `_ => ((int)value).ToString()`
/// for an undefined value, which Enum.ToString() writes as its number.
/// `new SaveName(…)` appears nowhere else but in LegacyPartIds.SaveName (the
/// resource IDs note, I2-5d), whose text is a row of the frozen part table
/// (LegacyPartIdTable) or, for a value without a row, the enum member name
/// the part keys were built from; `default(SaveName)`, whose text is null,
/// appears nowhere, so a save name is always a table's text. The enums are int enums, which the last arm casts. The
/// tables are snapshotted as `Table value = literal`, by number and not by
/// member name: renaming a member changes nothing, and editing a literal or
/// renumbering a member is a snapshot change.
/// </summary>
internal static class SaveNameTables
{
	private const string SavesNamespace = "RiseAndSwine.Saves";
	private const string SaveNameType = SavesNamespace + ".SaveName";
	private const string OfMethod = "Of";

	/// <summary>The name tables, by full name.</summary>
	public static readonly string[] Tables =
	[
		SavesNamespace + ".LootCrateSaveNames",
		SavesNamespace + ".LootCrateSlotStateSaveNames",
		SavesNamespace + ".PartTierSaveNames",
		SavesNamespace + ".ExperienceSaveNames",
	];

	private const string PartTableName = "RiseAndSwine.Parts.LegacyPartIds";
	private const string PartSaveNameMethod = "SaveName";

	// The parameter of each of the two LegacyPartIds.SaveName methods: a
	// part's ID, or the enum value for the keys only it can name (MAX).
	private static readonly string[] PartSaveNameParameters =
	[
		"RiseAndSwine.Modding.ResourceId",
		"RiseAndSwine.Parts.BasePart.PartType",
	];

	/// <summary>
	/// Whether a method is one of the two LegacyPartIds.SaveName methods,
	/// matched by their whole signature, whose result is a part's save name:
	/// the BasePart.PartType member name the part keys use. Another overload
	/// of the same name is neither a save name nor allowed to make one.
	/// </summary>
	public static bool IsPartSaveName(IMethodSymbol method) =>
		method.Name == PartSaveNameMethod && method.IsStatic && !method.IsGenericMethod &&
		method.ContainingType?.OriginalDefinition.ToDisplayString() == PartTableName &&
		method.ReturnType.ToDisplayString() == SaveNameType &&
		method.Parameters is [{ RefKind: RefKind.None, IsParams: false } parameter] &&
		PartSaveNameParameters.Contains(parameter.Type.ToDisplayString(), StringComparer.Ordinal);

	public static bool IsTable(ITypeSymbol? type) =>
		type != null && Tables.Contains(type.OriginalDefinition.ToDisplayString(), StringComparer.Ordinal);

	/// <summary>Whether a method is a table's Of, whose result is the table's text for a member.</summary>
	public static bool IsOf(IMethodSymbol method) => method.Name == OfMethod && IsTable(method.ContainingType);

	/// <summary>
	/// The snapshot lines of every table, with the problems of check 3 added
	/// to <paramref name="problems"/>.
	/// </summary>
	public static IEnumerable<(string Name, string Path, int Line)> Collect(string root, CodeModel model, List<string> problems)
	{
		var found = new HashSet<string>(StringComparer.Ordinal);
		var lines = new List<(string, string, int)>();
		foreach (var tree in model.SyntaxTrees.OrderBy(tree => tree.FilePath, StringComparer.Ordinal))
		{
			if (model.Semantics(tree) is not { } semantic)
			{
				continue;
			}
			var relative = CodeModel.Relative(root, tree.FilePath);
			var unit = tree.GetRoot();
			foreach (var type in unit.DescendantNodes().OfType<ClassDeclarationSyntax>())
			{
				if (semantic.GetDeclaredSymbol(type) is { } table && IsTable(table))
				{
					found.Add(table.ToDisplayString());
					lines.AddRange(CheckTable(type, table, semantic, relative, problems));
				}
			}
			// `new SaveName(…)`, and `default(SaveName)` or a `default` that
			// becomes one, whose text is null.
			foreach (var creation in unit.DescendantNodes().Where(node => node is BaseObjectCreationExpressionSyntax or DefaultExpressionSyntax ||
						 node.IsKind(SyntaxKind.DefaultLiteralExpression)))
			{
				var made = semantic.GetTypeInfo(creation);
				if ((made.ConvertedType ?? made.Type)?.ToDisplayString() == SaveNameType && !InTableOf(creation, semantic) &&
					!(creation is BaseObjectCreationExpressionSyntax && InPartSaveName(creation, semantic)))
				{
					problems.Add($"{relative}:{Line(creation)}: `{Text(creation)}` makes a SaveName outside a name table's Of or LegacyPartIds.SaveName; take the text from a table ({nameof(SaveNameTables)})");
				}
			}
		}
		foreach (var missing in Tables.Where(name => !found.Contains(name)))
		{
			problems.Add($"Assets/Scripts: save name table {missing} not found; update {nameof(SaveNameTables)}.{nameof(Tables)} if it moved");
		}
		return lines;
	}

	private static bool InPartSaveName(SyntaxNode node, SemanticModel semantic) =>
		node.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } method &&
		semantic.GetDeclaredSymbol(method) is { } symbol && IsPartSaveName(symbol);

	private static bool InTableOf(SyntaxNode node, SemanticModel semantic) =>
		node.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } method &&
		semantic.GetDeclaredSymbol(method) is { } symbol && IsOf(symbol);

	private static List<(string, string, int)> CheckTable(ClassDeclarationSyntax type, INamedTypeSymbol table, SemanticModel semantic, string relative, List<string> problems)
	{
		var name = table.Name;
		var lines = new List<(string, string, int)>();
		if (!type.Modifiers.Any(SyntaxKind.StaticKeyword))
		{
			problems.Add($"{relative}:{Line(type)}: save name table {name} must be a static class");
		}
		var ofs = type.Members.OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.ValueText == OfMethod).ToList();
		if (ofs.Count != 1)
		{
			problems.Add($"{relative}:{Line(type)}: save name table {name} must have one {OfMethod} method, not {ofs.Count}");
			return lines;
		}
		var of = ofs[0];
		if (semantic.GetDeclaredSymbol(of) is not { } symbol || !symbol.IsStatic || symbol.DeclaredAccessibility != Accessibility.Public ||
			symbol.ReturnType.ToDisplayString() != SaveNameType || symbol.Parameters.Length != 1 ||
			symbol.Parameters[0].Type is not INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType.SpecialType: SpecialType.System_Int32 } enumType)
		{
			// An int enum: the fallback arm writes `(int)value`.
			problems.Add($"{relative}:{Line(of)}: {name}.{OfMethod} must be `public static SaveName {OfMethod}(<int enum> value)`");
			return lines;
		}
		var parameter = symbol.Parameters[0];
		if (of.ExpressionBody?.Expression is not ObjectCreationExpressionSyntax { ArgumentList.Arguments: [{ Expression: SwitchExpressionSyntax arms }] } ||
			semantic.GetSymbolInfo(arms.GoverningExpression).Symbol is not IParameterSymbol governing ||
			!SymbolEqualityComparer.Default.Equals(governing, parameter))
		{
			problems.Add($"{relative}:{Line(of)}: {name}.{OfMethod} must be `=> new SaveName({parameter.Name} switch {{ … }})`");
			return lines;
		}
		var members = enumType.GetMembers().OfType<IFieldSymbol>().Where(field => field.HasConstantValue).ToList();
		var seen = new Dictionary<IFieldSymbol, string>(SymbolEqualityComparer.Default);
		var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		for (var index = 0; index < arms.Arms.Count; index++)
		{
			var arm = arms.Arms[index];
			var last = index == arms.Arms.Count - 1;
			if (last && arm.Pattern is DiscardPatternSyntax && arm.WhenClause == null)
			{
				if (!IsNumber(arm.Expression, parameter, semantic))
				{
					problems.Add($"{relative}:{Line(arm)}: {name}.{OfMethod}: the last arm must be `_ => ((int){parameter.Name}).ToString()`, the text Enum.ToString() gives an undefined value");
				}
				continue;
			}
			if (arm.WhenClause != null || MemberPattern(arm.Pattern) is not { } pattern ||
				semantic.GetSymbolInfo(pattern).Symbol is not IFieldSymbol member ||
				!SymbolEqualityComparer.Default.Equals(member.ContainingType, enumType))
			{
				problems.Add($"{relative}:{Line(arm)}: {name}.{OfMethod}: `{Text(arm.Pattern)}` must be one member of {enumType.Name}, without `when`");
				continue;
			}
			if (arm.Expression is not LiteralExpressionSyntax literal || !literal.IsKind(SyntaxKind.StringLiteralExpression))
			{
				problems.Add($"{relative}:{Line(arm)}: {name}.{OfMethod}: {member.Name} must map to one string literal, not `{Text(arm.Expression)}`");
				continue;
			}
			var text = literal.Token.ValueText;
			if (!seen.TryAdd(member, text))
			{
				problems.Add($"{relative}:{Line(arm)}: {name}.{OfMethod}: {member.Name} has more than one arm");
				continue;
			}
			if (text.Length == 0 || text.Contains(',') || text != text.Trim())
			{
				problems.Add($"{relative}:{Line(arm)}: {name}.{OfMethod}: \"{text}\" for {member.Name} must be non-empty, without commas or surrounding spaces");
			}
			if (texts.TryGetValue(text, out var other))
			{
				problems.Add($"{relative}:{Line(arm)}: {name}.{OfMethod}: \"{text}\" for {member.Name} is also the text of {other}, ignoring case");
			}
			else
			{
				texts[text] = member.Name;
			}
			var value = Convert.ToString(member.ConstantValue, CultureInfo.InvariantCulture);
			lines.Add(($"{name} {value} = {text}", relative, Line(arm)));
		}
		if (arms.Arms.LastOrDefault()?.Pattern is not DiscardPatternSyntax)
		{
			problems.Add($"{relative}:{Line(arms)}: {name}.{OfMethod} must end with `_ => ((int){parameter.Name}).ToString()`");
		}
		foreach (var member in members.Where(member => !seen.ContainsKey(member)))
		{
			problems.Add($"{relative}:{Line(arms)}: {name}.{OfMethod} has no arm for {enumType.Name}.{member.Name}");
		}
		return lines;
	}

	// `E.Member`, which the parser can read as a type pattern.
	private static SyntaxNode? MemberPattern(PatternSyntax pattern) => pattern switch
	{
		ConstantPatternSyntax constant => constant.Expression,
		TypePatternSyntax type => type.Type,
		_ => null,
	};

	// `((int)value).ToString()`, with value the table's parameter.
	private static bool IsNumber(ExpressionSyntax expression, IParameterSymbol parameter, SemanticModel semantic) =>
		expression is InvocationExpressionSyntax
		{
			ArgumentList.Arguments.Count: 0,
			Expression: MemberAccessExpressionSyntax
			{
				Name.Identifier.ValueText: "ToString",
				Expression: ParenthesizedExpressionSyntax { Expression: CastExpressionSyntax { Type: PredefinedTypeSyntax cast } number },
			},
		} &&
		cast.Keyword.IsKind(SyntaxKind.IntKeyword) &&
		SymbolEqualityComparer.Default.Equals(semantic.GetSymbolInfo(number.Expression).Symbol, parameter);

	private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

	private static string Text(SyntaxNode node) => node.NormalizeWhitespace(" ", " ").ToString().ReplaceLineEndings(" ");
}
