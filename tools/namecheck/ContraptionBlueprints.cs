using System.Numerics;
using System.Xml;

namespace NameCheck;

/// <summary>
/// Every part in a contraption blueprint under Assets (the levels'
/// `Assets/TextAsset/*_contraption*.bytes`, `Resources/menucontraptions`;
/// not test fixtures) is a part: its `partType` number is a member of `BasePart.PartType` other
/// than `Unknown` and `MAX`. The game casts the number to the enum without
/// checking it: an undefined one is dropped by `GameMode` and throws in
/// `LevelManager` and `MenuContraptionController`. I2 (the resource IDs note)
/// maps these numbers through a frozen table, so a number outside it must
/// not appear in the data first.
/// </summary>
internal static class ContraptionBlueprints
{
	// The XML XmlSerializer writes for ContraptionDataset (expected/wpf-names.txt
	// pins these names).
	private const string RootElement = "ContraptionDataset";
	private const string UnitElement = "ContraptionDatasetUnit";
	private const string PartTypeAttribute = "partType";

	private const string PartTypeName = "BasePart.PartType";

	// Members that are not parts.
	private static readonly HashSet<string> NotParts = new(StringComparer.Ordinal) { "Unknown", "MAX" };

	public static void Run(string root, CodeModel model, List<string> problems)
	{
		if (model.ByNameWithoutNamespace(PartTypeName) is not { IsEnum: true } partType ||
			model.EnumValues(partType, problems) is not { } values)
		{
			problems.Add($"Assets/Scripts: enum {PartTypeName} not found; contraption blueprints store its numbers (update {nameof(ContraptionBlueprints)}.{nameof(PartTypeName)} if it moved)");
			return;
		}
		var parts = values.Where(v => !NotParts.Contains(v.Member.Name)).Select(v => v.Value).ToHashSet();
		var assets = Path.Combine(root, "Assets");
		if (!Directory.Exists(assets))
		{
			return;
		}
		var blueprints = 0;
		foreach (var file in Directory.EnumerateFiles(assets, "*.bytes", SearchOption.AllDirectories)
					 .Where(p => !YamlChecks.IsTestFixture(root, p))
					 .OrderBy(p => p, StringComparer.Ordinal))
		{
			if (!LooksLikeXml(file))
			{
				continue;
			}
			var relative = CodeModel.Relative(root, file);
			try
			{
				using var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
				var lineInfo = (IXmlLineInfo)reader;
				if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != RootElement)
				{
					continue;
				}
				blueprints++;
				while (reader.Read())
				{
					if (reader.NodeType != XmlNodeType.Element || reader.LocalName != UnitElement)
					{
						continue;
					}
					var line = lineInfo.LineNumber;
					var text = reader.GetAttribute(PartTypeAttribute);
					if (text == null)
					{
						problems.Add($"{relative}:{line}: a {UnitElement} has no {PartTypeAttribute}; XmlSerializer reads it as 0 ({PartTypeName}.Unknown), which is not a part");
					}
					else if (!BigInteger.TryParse(text.Trim(), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var number))
					{
						problems.Add($"{relative}:{line}: {PartTypeAttribute}=\"{text}\" is not an integer");
					}
					else if (!parts.Contains(number))
					{
						problems.Add($"{relative}:{line}: {PartTypeAttribute}=\"{text}\" is not a part: only the members of {PartTypeName} other than {string.Join(" and ", NotParts.Order(StringComparer.Ordinal))} are");
					}
				}
			}
			catch (XmlException e)
			{
				problems.Add($"{relative}: cannot parse XML: {e.Message}");
			}
		}
		// The format would have changed, or the files moved out of Assets.
		if (blueprints == 0)
		{
			problems.Add($"Assets: no contraption blueprint (a .bytes file with a <{RootElement}> root) found");
		}
	}

	// Level data and other binary .bytes are not XML: only a file whose first
	// character after a BOM and white space is '<' is parsed.
	private static bool LooksLikeXml(string path)
	{
		using var stream = File.OpenRead(path);
		var head = new byte[64];
		var count = stream.Read(head, 0, head.Length);
		var i = count >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF ? 3 : 0;
		while (i < count && head[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
		{
			i++;
		}
		return i < count && head[i] == (byte)'<';
	}
}
