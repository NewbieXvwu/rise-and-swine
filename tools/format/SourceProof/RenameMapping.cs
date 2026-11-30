using System.Text.Json;

namespace FormatShared;

// One local variable rename. File is repository-relative; Member is the
// MemberKey of the member the local is declared in; Line is the line of its
// declaration, needed only when Member has two locals called Old. Old is the
// local's name as `RenameLocals list` prints it: `int` for a local written
// `@int`, never with the `@`.
public sealed record Rename(string File, string Member, string Old, string New, int? Line = null);

// A rename mapping file: a JSON array of renames, as written by hand or by an
// agent from `RenameLocals list`. The rename tool and the token proof read it.
public static class RenameMapping
{
	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
	};

	public static List<Rename> Load(string path)
	{
		var renames = JsonSerializer.Deserialize<List<Rename>>(File.ReadAllText(path), Options)
			?? throw new InvalidDataException($"{path} is not a JSON array of renames");
		foreach (var rename in renames)
		{
			var problem = Check(rename);
			if (problem != null)
				throw new InvalidDataException($"{path}: {problem}");
		}
		return renames;
	}

	public static string? Check(Rename rename)
	{
		if (string.IsNullOrEmpty(rename.File) || string.IsNullOrEmpty(rename.Member)
			|| string.IsNullOrEmpty(rename.Old) || string.IsNullOrEmpty(rename.New))
			return $"every rename needs file, member, old and new: {rename}";
		if (rename.Old.StartsWith('@') || rename.New.StartsWith('@'))
			return $"write a local's name without the verbatim '@' (\"int\" for @int): {rename}";
		return null;
	}
}
