using System.Globalization;
using System.Text.RegularExpressions;

namespace NameCheck;

internal sealed class YamlDocument
{
	public int ClassId { get; init; }
	public long FileId { get; init; }
	public string TypeName { get; set; } = "";
	public int Line { get; init; }
	public List<YamlNode> Children { get; } = new();

	public YamlNode? Child(string key) => Children.FirstOrDefault(c => c.Key == key);
}

internal sealed class YamlNode
{
	public string Key { get; init; } = "";
	public string Value { get; init; } = "";
	public int Indent { get; init; }
	public int Line { get; init; }
	public bool IsSequenceItem { get; init; }
	public List<YamlNode> Children { get; } = new();
	public List<YamlNode> Items { get; } = new();

	public YamlNode? Child(string key) => Children.FirstOrDefault(c => c.Key == key);

	public string? ChildValue(string key) => Child(key)?.Value;
}

/// <summary>
/// A deliberately small Unity YAML reader. Unity's serializer emits a regular
/// subset of YAML (one mapping per document, two-space indentation, sequences
/// written at their key's indentation). We only need keys, scalar values and
/// the shape of nested mappings, not a full YAML implementation.
/// </summary>
internal static class UnityYaml
{
	private static readonly Regex Header = new(
		@"^--- !u!(?<class>\d+) &(?<id>-?\d+)(?<stripped> stripped)?\s*$",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex FlowGuid = new(
		@"\bguid:\s*(?<guid>[0-9a-fA-F]{32})",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex FlowFileId = new(
		@"\bfileID:\s*(?<id>-?\d+)",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static List<YamlDocument> Read(string path)
	{
		var lines = File.ReadLines(path).Select((text, index) => (text, index)).ToList();
		var documents = new List<YamlDocument>();
		var i = 0;
		while (i < lines.Count)
		{
			var header = Header.Match(lines[i].text);
			if (!header.Success)
			{
				i++;
				continue;
			}

			var doc = new YamlDocument
			{
				ClassId = int.Parse(header.Groups["class"].Value, CultureInfo.InvariantCulture),
				FileId = long.Parse(header.Groups["id"].Value, CultureInfo.InvariantCulture),
				Line = i + 1,
			};
			i++;

			// The line after the header is "<Type>:" at column 0.
			while (i < lines.Count && lines[i].text.Trim().Length == 0)
			{
				i++;
			}
			if (i >= lines.Count || (!lines[i].text.StartsWith("---", StringComparison.Ordinal) &&
									 !lines[i].text.EndsWith(':')))
			{
				documents.Add(doc);
				continue;
			}

			var typeLine = lines[i].text.TrimEnd();
			if (typeLine.EndsWith(':'))
			{
				doc.TypeName = typeLine[..^1].Trim();
			}
			i++;
			doc.Children.AddRange(ReadMapping(lines, ref i));
			documents.Add(doc);
		}
		return documents;
	}

	private static List<YamlNode> ReadMapping(List<(string text, int index)> lines, ref int i)
	{
		var result = new List<YamlNode>();
		var indent = Indent(lines[i].text);
		while (i < lines.Count)
		{
			var text = lines[i].text;
			if (text.StartsWith("---", StringComparison.Ordinal))
			{
				break;
			}
			if (text.Trim().Length == 0 || text.TrimStart().StartsWith('#'))
			{
				i++;
				continue;
			}
			var currentIndent = Indent(text);
			if (currentIndent < indent)
			{
				break;
			}
			if (currentIndent > indent)
			{
				// A continuation line of a block scalar, or malformed input.
				i++;
				continue;
			}
			if (text.TrimStart().StartsWith("- ", StringComparison.Ordinal) ||
				text.TrimEnd() == "-")
			{
				break;
			}

			var (key, value) = SplitKey(text.Trim());
			var node = new YamlNode
			{
				Key = key,
				Value = value,
				Indent = currentIndent,
				Line = lines[i].index + 1,
			};
			i++;

			ReadValue(lines, ref i, node);

			result.Add(node);
		}
		return result;
	}

	// Reads what belongs to a key: a nested mapping or sequence for an empty
	// value, nothing else but the body of a block scalar.
	private static void ReadValue(List<(string text, int index)> lines, ref int i, YamlNode node)
	{
		var indent = node.Indent;
		if (node.Value.Length == 0)
		{
			if (i < lines.Count && !lines[i].text.StartsWith("---", StringComparison.Ordinal))
			{
				var nextIndent = Indent(lines[i].text);
				var nextTrimmed = lines[i].text.TrimStart();
				if (nextIndent > indent)
				{
					if (nextTrimmed.StartsWith("- ", StringComparison.Ordinal) || nextTrimmed == "-")
					{
						node.Items.AddRange(ReadSequence(lines, ref i, nextIndent));
					}
					else
					{
						node.Children.AddRange(ReadMapping(lines, ref i));
					}
				}
				else if (nextIndent == indent &&
						 (nextTrimmed.StartsWith("- ", StringComparison.Ordinal) || nextTrimmed == "-"))
				{
					node.Items.AddRange(ReadSequence(lines, ref i, indent));
				}
			}
		}
		else if (node.Value is "|" or ">")
		{
			// Block scalar: skip its indented body.
			while (i < lines.Count && Indent(lines[i].text) > indent)
			{
				i++;
			}
		}
	}

	private static List<YamlNode> ReadSequence(List<(string text, int index)> lines, ref int i, int indent)
	{
		var result = new List<YamlNode>();
		while (i < lines.Count)
		{
			var text = lines[i].text;
			if (text.StartsWith("---", StringComparison.Ordinal) || Indent(text) != indent)
			{
				break;
			}
			var trimmed = text.TrimStart();
			if (!trimmed.StartsWith("- ", StringComparison.Ordinal) && trimmed != "-")
			{
				break;
			}

			var content = trimmed.Length > 1 ? trimmed[2..] : "";
			var item = new YamlNode
			{
				IsSequenceItem = true,
				Indent = indent,
				Line = lines[i].index + 1,
			};
			i++;

			if (content.Length > 0 && !content.StartsWith('{'))
			{
				var (key, value) = SplitKey(content);
				if (key.Length > 0 && value.Length > 0 || key.Length > 0 && content.Contains(':'))
				{
					var inline = new YamlNode
					{
						Key = key,
						Value = value,
						Indent = indent + 2,
						Line = item.Line,
					};
					item.Children.Add(inline);
					// What follows "- key:" belongs to that key, not to the
					// element: a sequence at the key's indentation or deeper
					// lines. The element's other keys come after it, back at
					// the key's indentation.
					ReadValue(lines, ref i, inline);
				}
				else
				{
					item = new YamlNode
					{
						IsSequenceItem = true,
						Value = content,
						Indent = indent,
						Line = item.Line,
					};
				}
			}
			else if (content.Length > 0)
			{
				item = new YamlNode
				{
					IsSequenceItem = true,
					Value = content,
					Indent = indent,
					Line = item.Line,
				};
			}

			while (i < lines.Count && !lines[i].text.StartsWith("---", StringComparison.Ordinal))
			{
				var childText = lines[i].text;
				var childIndent = Indent(childText);
				if (childIndent <= indent)
				{
					break;
				}
				var before = i;
				if (childText.TrimStart().StartsWith("- ", StringComparison.Ordinal) ||
					childText.TrimEnd() == "-")
				{
					item.Items.AddRange(ReadSequence(lines, ref i, childIndent));
				}
				else
				{
					item.Children.AddRange(ReadMapping(lines, ref i));
				}
				if (i == before)
				{
					i++;
				}
			}

			result.Add(item);
		}
		return result;
	}

	private static (string Key, string Value) SplitKey(string text)
	{
		var colon = text.IndexOf(':');
		if (colon < 0)
		{
			return (text, "");
		}
		return (text[..colon].Trim(), text[(colon + 1)..].Trim());
	}

	private static int Indent(string text)
	{
		var count = 0;
		while (count < text.Length && text[count] == ' ')
		{
			count++;
		}
		return count;
	}

	public static long? FileIdOf(string value)
	{
		var match = FlowFileId.Match(value);
		return match.Success ? long.Parse(match.Groups["id"].Value, CultureInfo.InvariantCulture) : null;
	}

	public static string? ScriptGuid(string value)
	{
		var match = FlowGuid.Match(value);
		return match.Success ? match.Groups["guid"].Value : null;
	}

	public static IEnumerable<YamlNode> Walk(YamlNode node)
	{
		yield return node;
		foreach (var child in node.Children)
		{
			foreach (var nested in Walk(child))
			{
				yield return nested;
			}
		}
		foreach (var item in node.Items)
		{
			foreach (var nested in Walk(item))
			{
				yield return nested;
			}
		}
	}
}
