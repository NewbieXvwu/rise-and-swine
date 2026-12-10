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
public sealed record MemberRename(string Assembly, string Member, string New, bool FormerlySerializedAs = false, bool LevelDataName = false)
{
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
		if (rename.New == rename.Old)
			return $"the new name is the old one: {rename}";
		if (rename.FormerlySerializedAs && rename.Kind != 'F')
			return $"only a field can carry [FormerlySerializedAs]: {rename}";
		if (rename.LevelDataName && rename.Kind is not ('F' or 'P'))
			return $"only a field or property can carry [LevelDataName]: {rename}";
		return null;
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
