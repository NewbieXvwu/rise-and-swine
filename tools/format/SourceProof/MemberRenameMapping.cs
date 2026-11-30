using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;

namespace FormatShared;

// One member rename. Member is the member's documentation comment ID, as
// Roslyn's ISymbol.GetDocumentationCommentId() writes it
// ("P:WPFMonoBehaviour.animation", "M:Ns.Type.Method(System.Int32)",
// "F:Type.field"); Assembly is the assembly that declares it; New is the new
// name.
public sealed record MemberRename(string Assembly, string Member, string New)
{
	// The member's name: the last segment of its ID, before any parameters.
	public string Old
	{
		get
		{
			var id = Member[2..];
			var parameters = id.IndexOf('(');
			if (parameters >= 0)
				id = id[..parameters];
			return id[(id.LastIndexOf('.') + 1)..];
		}
	}

	// The type that declares it, as a documentation ID writes it ("Ns.Type.Nested").
	public string Type
	{
		get
		{
			var id = Member[2..];
			var parameters = id.IndexOf('(');
			if (parameters >= 0)
				id = id[..parameters];
			return id[..Math.Max(0, id.LastIndexOf('.'))];
		}
	}

	public char Kind => Member[0];
}

// A member rename mapping file: a JSON array of member renames. The rename
// tool and the IL proof read it.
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
		if (!SyntaxFacts.IsValidIdentifier(rename.New) || rename.New.StartsWith('@')
			|| SyntaxFacts.GetKeywordKind(rename.New) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(rename.New) != SyntaxKind.None)
			return $"the new name is not an identifier that needs no '@': {rename}";
		if (rename.New == rename.Old)
			return $"the new name is the old one: {rename}";
		return null;
	}
}
