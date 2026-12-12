using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FormatShared;

// One member rename. Member is the member's documentation comment ID, as
// Roslyn's ISymbol.GetDocumentationCommentId() writes it
// ("P:WPFMonoBehaviour.animation", "M:Ns.Type.Method(System.Int32)",
// "F:Type.field", "M:Outer.Inner.Get``1(``0)"); Assembly is the assembly that
// declares it; New is the new name. FormerlySerializedAs asks for
// [FormerlySerializedAs("Old")] on a field Unity serializes, LevelDataName for
// [LevelDataName("Old")] on a field or property level data names (H3);
// RenameMembers inserts them and both proofs accept exactly them. I3 step (d)
// deleted [LevelDataName] with Rovio's binary level data: RenameMembers now
// refuses a mapping that asks for it, and the proofs still accept it so the
// mapping files of earlier commits prove those commits.
//
// Becomes turns the member into a property instead of renaming it (H5 step
// 4c, IlAccessors): "getter" makes a method without parameters the get
// accessor of the property New (`GetX()` -> `X { get; }`), "setter" makes a
// void method with one parameter its set accessor (`SetX(v)` -> `X { set; }`;
// the type must map a getter to New too), and "property" keeps a field as the
// private backing field of a new property New whose accessors only read and
// write it; Field, if given, renames that field too (with
// FormerlySerializedAs and LevelDataName as for a field rename), and then New
// may be the field's old name. "private" only makes a field private (with
// [SerializeField] where Unity serialized it), with no property: New is the
// field's name in the head, its old one or a new one (RenameMembers
// --allow-access). RenameMembers check-accessors refuses what cannot become a
// property or private; the IL proof shows that nothing else changed. The
// token proof does not accept these entries.
public sealed record MemberRename(string Assembly, string Member, string New, bool FormerlySerializedAs = false, bool LevelDataName = false,
	string? Becomes = null, string? Field = null)
{
	public const string Getter = "getter";
	public const string Setter = "setter";
	public const string Property = "property";
	public const string Private = "private";

	// The name of the field of a "property" or "private" entry in the head.
	public string FieldName => Becomes == Private ? New : Field ?? Old;

	// The member's name: the last segment of its ID, before any parameters or
	// generic arity.
	public string Old
	{
		get
		{
			var head = Head;
			var name = head[(head.LastIndexOf('.') + 1)..];
			var arity = name.IndexOf("``", StringComparison.Ordinal);
			return arity >= 0 ? name[..arity] : name;
		}
	}

	// The type that declares it, as a documentation ID writes it ("Ns.Type.Nested").
	public string Type => Head[..Math.Max(0, Head.LastIndexOf('.'))];

	public char Kind => Member[0];

	// The ID of the renamed member: what the head calls it.
	public string NewMember
	{
		get
		{
			var start = Head.LastIndexOf('.') + 3;
			return Member[..start] + New + Member[(start + Old.Length)..];
		}
	}

	// The ID without "X:" and without parameters.
	private string Head
	{
		get
		{
			var id = Member[2..];
			var parameters = id.IndexOf('(');
			return parameters >= 0 ? id[..parameters] : id;
		}
	}
}

// A member rename mapping file: a JSON array of member renames. The rename
// tool and both proofs read it.
public static class MemberRenameMapping
{
	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
	};

	public static List<MemberRename> Load(string path)
	{
		var renames = JsonSerializer.Deserialize<List<MemberRename>>(File.ReadAllText(path), Options)
			?? throw new InvalidDataException($"{path} is not a JSON array of member renames");
		foreach (var rename in renames)
		{
			var problem = Check(rename);
			if (problem != null)
				throw new InvalidDataException($"{path}: {problem}");
		}
		if (renames.GroupBy(r => (r.Assembly, r.Member)).FirstOrDefault(g => g.Count() > 1) is { } twice)
			throw new InvalidDataException($"{path}: {twice.Key.Member} is renamed twice");
		// Renames and members that change shape are different commits with
		// different proofs (the token proof and the IL proof).
		if (renames.Any(r => r.Becomes == null) && renames.FirstOrDefault(r => r.Becomes != null) is { } shaped)
			throw new InvalidDataException($"{path}: {shaped.Member} becomes a {shaped.Becomes}, and the mapping also has plain renames; put them in a mapping of their own");
		// One property per type and name, made of at most one getter and one
		// setter, or of one field; a setter needs a getter.
		foreach (var property in renames.Where(r => r.Becomes is not (null or MemberRename.Private)).GroupBy(r => (r.Assembly, r.Type, r.New)))
		{
			var kinds = property.Select(r => r.Becomes!).ToList();
			if (kinds.Count != kinds.Distinct().Count() || (kinds.Contains(MemberRename.Property) && kinds.Count > 1))
				throw new InvalidDataException($"{path}: the property {property.Key.Type}.{property.Key.New} is made of more than one getter, setter or field");
			if (kinds.Contains(MemberRename.Setter) && !kinds.Contains(MemberRename.Getter))
				throw new InvalidDataException($"{path}: the setter of {property.Key.Type}.{property.Key.New} needs a getter mapped to the same property");
		}
		return renames;
	}

	public static string? Check(MemberRename rename)
	{
		if (string.IsNullOrEmpty(rename.Assembly) || string.IsNullOrEmpty(rename.Member) || string.IsNullOrEmpty(rename.New))
			return $"every rename needs assembly, member and new: {rename}";
		if (rename.Member.Length < 3 || rename.Member[1] != ':' || "PFME".IndexOf(rename.Member[0]) < 0)
			return $"member must be a documentation ID of a property, field, method or event (P:, F:, M:, E:): {rename}";
		if (rename.Type.Length == 0)
			return $"member must name its type: {rename}";
		if (rename.Kind == 'P' && rename.Member.Contains('('))
			return $"an indexer has no name to rename: {rename}";
		if (!SyntaxFacts.IsValidIdentifier(rename.New) || rename.New.StartsWith('@')
			|| SyntaxFacts.GetKeywordKind(rename.New) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(rename.New) != SyntaxKind.None)
			return $"the new name is not an identifier that needs no '@': {rename}";
		if (rename.Becomes != null)
			return CheckAccessor(rename);
		if (rename.Field != null)
			return $"only a \"property\" entry renames a field with \"field\": {rename}";
		if (rename.New == rename.Old)
			return $"the new name is the old one: {rename}";
		if (rename.FormerlySerializedAs && rename.Kind != 'F')
			return $"only a field can carry [FormerlySerializedAs]: {rename}";
		if (rename.LevelDataName && rename.Kind is not ('F' or 'P'))
			return $"only a field or property can carry [LevelDataName]: {rename}";
		return null;
	}

	// An entry that turns a member into a property: a method into its getter
	// or setter, or a field into its backing field.
	private static string? CheckAccessor(MemberRename rename)
	{
		var parameters = rename.Member.IndexOf('(');
		var count = parameters < 0 ? 0 : ParameterCount(rename.Member[(parameters + 1)..^1]);
		switch (rename.Becomes)
		{
			case MemberRename.Getter or MemberRename.Setter:
				if (rename.Kind != 'M')
					return $"only a method becomes a {rename.Becomes}: {rename}";
				if (rename.Member.Contains("``", StringComparison.Ordinal))
					return $"a generic method cannot become an accessor: {rename}";
				if (rename.Becomes == MemberRename.Getter && count != 0)
					return $"a getter takes no parameters: {rename}";
				if (rename.Becomes == MemberRename.Setter && count != 1)
					return $"a setter takes exactly one parameter: {rename}";
				if (rename.Member.EndsWith("@)", StringComparison.Ordinal))
					return $"a setter takes its parameter by value: {rename}";
				if (rename.Field != null || rename.FormerlySerializedAs || rename.LevelDataName)
					return $"\"field\", \"formerlySerializedAs\" and \"levelDataName\" go with \"property\": {rename}";
				return null;
			case MemberRename.Property:
				if (rename.Kind != 'F')
					return $"only a field becomes the backing field of a property: {rename}";
				// The property may take the field's old name when the field
				// is renamed (a PascalCase field: `Speed` -> `m_speed` and `Speed`).
				if ((rename.New == rename.Old && rename.Field == null) || rename.New == rename.Field)
					return $"the property needs a name of its own, not its field's: {rename}";
				if (rename.Field != null && (!SyntaxFacts.IsValidIdentifier(rename.Field) || rename.Field.StartsWith('@')
					|| SyntaxFacts.GetKeywordKind(rename.Field) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(rename.Field) != SyntaxKind.None))
					return $"the field's new name is not an identifier that needs no '@': {rename}";
				if (rename.Field == rename.Old)
					return $"the field's new name is the old one; leave \"field\" out: {rename}";
				if ((rename.FormerlySerializedAs || rename.LevelDataName) && rename.Field == null)
					return $"\"formerlySerializedAs\" and \"levelDataName\" go with a renamed field (\"field\"): {rename}";
				return null;
			case MemberRename.Private:
				if (rename.Kind != 'F')
					return $"only a field becomes private without a property: {rename}";
				if (rename.Field != null)
					return $"a \"private\" entry renames its field with \"new\", not \"field\": {rename}";
				if ((rename.FormerlySerializedAs || rename.LevelDataName) && rename.New == rename.Old)
					return $"\"formerlySerializedAs\" and \"levelDataName\" go with a renamed field: {rename}";
				return null;
			default:
				return $"\"becomes\" is \"{MemberRename.Getter}\", \"{MemberRename.Setter}\", \"{MemberRename.Property}\" or \"{MemberRename.Private}\": {rename}";
		}
	}

	// The parameters in a documentation ID's list, counted at the commas
	// outside generic arguments and array bounds.
	private static int ParameterCount(string list)
	{
		if (list.Length == 0)
			return 0;
		var depth = 0;
		var count = 1;
		foreach (var c in list)
		{
			if (c is '{' or '[')
				depth++;
			else if (c is '}' or ']')
				depth--;
			else if (c == ',' && depth == 0)
				count++;
		}
		return count;
	}

	// The documentation comment ID of the type a declaration is in, without "T:".
	public static string TypeId(SyntaxNode node)
	{
		var parts = new List<string>();
		foreach (var ancestor in node.Ancestors())
		{
			if (ancestor is BaseTypeDeclarationSyntax type)
				parts.Add(type.Identifier.ValueText + (type is TypeDeclarationSyntax { TypeParameterList: { } list } ? "`" + list.Parameters.Count : ""));
			else if (ancestor is BaseNamespaceDeclarationSyntax ns)
				parts.Add(ns.Name.ToString());
		}
		parts.Reverse();
		return string.Join(".", parts);
	}

	// `[Name("old")]` as a rename inserts it: one attribute, no target, the
	// one string literal argument. The name may be qualified or end in Attribute.
	public static bool IsInsertedAttribute(AttributeListSyntax list, string name, string old)
	{
		if (list.Target != null || list.Attributes.Count != 1)
			return false;
		var attribute = list.Attributes[0];
		var simple = attribute.Name switch
		{
			QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
			AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
			SimpleNameSyntax plain => plain.Identifier.ValueText,
			_ => "",
		};
		return (simple == name || simple == name + "Attribute")
			&& attribute.ArgumentList is { Arguments: [{ NameEquals: null, NameColon: null, Expression: LiteralExpressionSyntax literal }] }
			&& literal.IsKind(SyntaxKind.StringLiteralExpression) && literal.Token.ValueText == old;
	}

	// The namespaces of the two attributes a rename may insert.
	public const string SerializationNamespace = "UnityEngine.Serialization";
	public const string LevelDataNameNamespace = "RiseAndSwine.Core";

	public static bool IsSerializationUsing(UsingDirectiveSyntax directive) => IsUsing(directive, SerializationNamespace);

	// A plain `using Namespace;`: no alias, `static` or `global`.
	public static bool IsUsing(UsingDirectiveSyntax directive, string ns) =>
		directive.Alias == null && directive.StaticKeyword.RawKind == 0 && directive.GlobalKeyword.RawKind == 0
		&& directive.Name?.ToString() == ns;
}
