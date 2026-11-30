using System.Text.Json;

namespace FormatShared;

// One local variable rename. File is repository-relative; Member is the
// MemberKey of the member the local is declared in; Line is the line of its
// declaration, needed only when Member has two locals called Old.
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
			if (string.IsNullOrEmpty(rename.File) || string.IsNullOrEmpty(rename.Member)
				|| string.IsNullOrEmpty(rename.Old) || string.IsNullOrEmpty(rename.New))
				throw new InvalidDataException($"{path}: every rename needs file, member, old and new: {rename}");
		}
		return renames;
	}
}
