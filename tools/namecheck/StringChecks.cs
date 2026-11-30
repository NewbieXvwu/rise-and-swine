using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// String names that the game looks up at run time. A snapshot makes adding
/// or removing one a reviewed change; message names are also checked against
/// the methods that could receive them.
/// </summary>
internal static class StringChecks
{
	private static readonly HashSet<string> MessageMethods = new(StringComparer.Ordinal)
	{
		"SendMessage", "SendMessageUpwards", "BroadcastMessage",
	};

	private static readonly HashSet<string> InvokeMethods = new(StringComparer.Ordinal)
	{
		"Invoke", "CancelInvoke", "StartCoroutine",
	};

	private static readonly HashSet<string> PlayerPrefsMethods = new(StringComparer.Ordinal)
	{
		"SetInt", "SetFloat", "SetString", "GetInt", "GetFloat", "GetString",
		"HasKey", "DeleteKey", "DeleteAll",
	};

	private static readonly HashSet<string> KeyValueMethods = new(StringComparer.Ordinal)
	{
		"SetInt", "SetFloat", "SetString", "SetBool", "GetInt", "GetFloat",
		"GetString", "GetBool", "HasKey", "DeleteKey", "AddToInt", "Get", "Set",
	};

	private static readonly HashSet<string> XmlMethodNames = new(StringComparer.Ordinal)
	{
		"WriteStartElement", "WriteAttributeString", "Element", "Elements", "Attribute",
	};

	private static readonly HashSet<string> XmlAttributeNames = new(StringComparer.Ordinal)
	{
		"XmlRoot", "XmlElement", "XmlAttribute", "XmlArray", "XmlArrayItem",
	};

	private sealed class Occurrence
	{
		public required string Name { get; init; }
		public required string Path { get; init; }
		public int Line { get; init; }
	}

	public static void Run(string root, CodeModel model, Config config, List<string> problems, bool updateSnapshots)
	{
		var categories = new Dictionary<string, Dictionary<string, Occurrence>>(StringComparer.Ordinal)
		{
			["send-messages"] = new(StringComparer.Ordinal),
			["invokes"] = new(StringComparer.Ordinal),
			["playerprefs"] = new(StringComparer.Ordinal),
			["gameprogress"] = new(StringComparer.Ordinal),
			["usersettings"] = new(StringComparer.Ordinal),
			["xml-names"] = new(StringComparer.Ordinal),
			["wpf-names"] = new(StringComparer.Ordinal),
			["event-enums"] = new(StringComparer.Ordinal),
		};

		// Prefabs and scenes store these enums as numbers, so a reordered or
		// renumbered member silently changes what every stored number means.
		// The name/number pairs are snapshotted. They are labelled by role, not
		// by type name, so moving an enum into a namespace changes nothing.
		// YamlChecks reports it when the enums cannot be found or evaluated.
		if (EventEnums.Find(model, new List<string>()) is { } eventEnums)
		{
			foreach (var (member, value) in eventEnums.EventValues)
			{
				Add(categories["event-enums"], $"event {member.Name} = {value}", eventEnums.EventType.FilePath, member.Line);
			}
			foreach (var (member, value) in eventEnums.UiValues)
			{
				Add(categories["event-enums"], $"ui-event {member.Name} = {value}", eventEnums.UiType.FilePath, member.Line);
			}
		}

		var scripts = Path.Combine(root, "Assets", "Scripts");
		if (!Directory.Exists(scripts))
		{
			return;
		}
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		foreach (var file in Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
					 .OrderBy(p => p, StringComparer.Ordinal))
		{
			var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, path: file);
			var relative = CodeModel.Relative(root, file);
			var fileName = Path.GetFileName(file);
			var unit = tree.GetCompilationUnitRoot();

			foreach (var invocation in unit.DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				var method = InvokedName(invocation);
				if (method == null)
				{
					continue;
				}
				if (PlayerPrefsMethods.Contains(method) && IsMemberAccess(invocation, "PlayerPrefs"))
				{
					// Collected below with constants resolved.
					continue;
				}
				var first = FirstLiteral(invocation);
				if (first == null)
				{
					continue;
				}
				var (name, line) = first.Value;
				if (name.Length == 0)
				{
					continue;
				}

				if (MessageMethods.Contains(method))
				{
					Add(categories["send-messages"], name, relative, line);
				}
				else if (InvokeMethods.Contains(method))
				{
					Add(categories["invokes"], name, relative, line);
				}
				else if (KeyValueMethods.Contains(method) && IsMemberAccess(invocation, "GameProgress"))
				{
					Add(categories["gameprogress"], name, relative, line);
				}
				else if (KeyValueMethods.Contains(method) && IsMemberAccess(invocation, "UserSettings"))
				{
					Add(categories["usersettings"], name, relative, line);
				}
				else if (KeyValueMethods.Contains(method) && IsSettingsDataAccess(invocation))
				{
					Add(categories[fileName == "UserSettings.cs" ? "usersettings" : "gameprogress"],
						name, relative, line);
				}
				else if ((fileName == "SettingsData.cs" || fileName == "AchievementData.cs") &&
						 XmlMethodNames.Contains(method) && WritesXml(invocation))
				{
					Add(categories["xml-names"], name, relative, line);
				}
			}

			if (fileName == "WPFPrefs.cs")
			{
				foreach (var literal in unit.DescendantNodes().OfType<LiteralExpressionSyntax>())
				{
					if (literal.IsKind(SyntaxKind.StringLiteralExpression) &&
						literal.Token.ValueText.Length > 1 &&
						literal.Token.ValueText.Any(char.IsLetter))
					{
						Add(categories["wpf-names"], literal.Token.ValueText, relative,
							literal.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
					}
				}
			}

			if (fileName is "ContraptionDataset.cs" or "GhostPlayer.cs" or "PlayerPreferences.cs")
			{
				foreach (var attribute in unit.DescendantNodes().OfType<AttributeSyntax>())
				{
					if (!XmlAttributeNames.Contains(AttributeShortName(attribute)) ||
						attribute.ArgumentList == null)
					{
						continue;
					}
					foreach (var argument in attribute.ArgumentList.Arguments)
					{
						if (argument.Expression is LiteralExpressionSyntax literal &&
							literal.IsKind(SyntaxKind.StringLiteralExpression) &&
							literal.Token.ValueText.Length > 0)
						{
							Add(categories["wpf-names"], literal.Token.ValueText, relative,
								literal.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
						}
					}
				}
			}
		}

		// PlayerPrefs keys are often const fields (HatchManager.InstallIdKey),
		// so they come from PlayerPrefsChecks, which resolves constants.
		// Unresolvable keys are reported there.
		foreach (var use in PlayerPrefsChecks.Collect(root).Uses)
		{
			if (use.Key is { Length: > 0 })
			{
				Add(categories["playerprefs"], use.Key, use.Path, use.Line);
			}
		}

		foreach (var (category, occurrences) in categories)
		{
			var names = occurrences.Keys.OrderBy(n => n, StringComparer.Ordinal).ToList();
			if (updateSnapshots)
			{
				WriteSnapshot(config.ExpectedPath(category), names);
				continue;
			}

			var expected = config.Expected(category);
			foreach (var name in names)
			{
				if (!expected.Contains(name))
				{
					var occurrence = occurrences[name];
					problems.Add($"{occurrence.Path}: {category} string \"{name}\" is new; add it to tools/namecheck/expected/{category}.txt deliberately (line {occurrence.Line})");
				}
			}
			foreach (var name in expected.OrderBy(n => n, StringComparer.Ordinal))
			{
				if (!occurrences.ContainsKey(name))
				{
					problems.Add($"tools/namecheck/expected/{category}.txt: \"{name}\" is listed but no longer used");
				}
			}
		}

		// A message with no receiver is silently dropped by SendMessage
		// (DontRequireReceiver is used everywhere). Check the names globally,
		// not per call site, because the receiver can be any component.
		foreach (var category in new[] { "send-messages", "invokes" })
		{
			foreach (var occurrence in categories[category].Values.OrderBy(o => o.Name, StringComparer.Ordinal))
			{
				if (!model.HasMethodAnywhere(occurrence.Name))
				{
					problems.Add($"{occurrence.Path}: {category} \"{occurrence.Name}\" has no receiver method anywhere (line {occurrence.Line})");
				}
			}
		}
	}

	private static void Add(
		Dictionary<string, Occurrence> occurrences,
		string name,
		string path,
		int line)
	{
		if (!occurrences.ContainsKey(name))
		{
			occurrences[name] = new Occurrence { Name = name, Path = path, Line = line };
		}
	}

	private static void WriteSnapshot(string path, IEnumerable<string> names)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		var header = "# Generated by `dotnet run --project tools/namecheck -- --update-snapshots`.\n" +
					 "# Reviewed names that are looked up by string at run time. Keep sorted.\n";
		var lines = names.ToList();
		var body = lines.Count == 0 ? "" : string.Join("\n", lines) + "\n";
		File.WriteAllText(path, header + body, new System.Text.UTF8Encoding(false));
	}

	private static string? InvokedName(InvocationExpressionSyntax invocation)
	{
		return invocation.Expression switch
		{
			IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
			GenericNameSyntax generic => generic.Identifier.ValueText,
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
			MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
			_ => null,
		};
	}

	private static bool IsSettingsDataAccess(InvocationExpressionSyntax invocation)
	{
		if (invocation.Expression is not MemberAccessExpressionSyntax access)
		{
			return false;
		}
		var receiver = access.Expression.ToString();
		return receiver == "m_data" || receiver.EndsWith(".m_data", StringComparison.Ordinal);
	}

	private static bool IsMemberAccess(InvocationExpressionSyntax invocation, string typeName)
	{
		if (invocation.Expression is not MemberAccessExpressionSyntax access)
		{
			return false;
		}
		return access.Expression is IdentifierNameSyntax identifier &&
			   identifier.Identifier.ValueText == typeName;
	}

	private static bool WritesXml(InvocationExpressionSyntax invocation)
	{
		var method = InvokedName(invocation);
		if (method is "Element" or "Elements" or "Attribute")
		{
			// Only XDocument/XElement-style calls on a value, not our own
			// methods that happen to be called Element.
			return invocation.Expression is MemberAccessExpressionSyntax;
		}
		return true;
	}

	private static (string Name, int Line)? FirstLiteral(InvocationExpressionSyntax invocation)
	{
		var arguments = invocation.ArgumentList.Arguments;
		if (arguments.Count == 0)
		{
			return null;
		}
		var expression = Unwrap(arguments[0].Expression);
		if (expression is LiteralExpressionSyntax literal &&
			literal.IsKind(SyntaxKind.StringLiteralExpression))
		{
			return (literal.Token.ValueText, literal.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
		}
		// nameof(...) is compiler-checked, so it does not belong in a snapshot.
		return null;
	}

	private static ExpressionSyntax Unwrap(ExpressionSyntax expression)
	{
		while (expression is ParenthesizedExpressionSyntax parenthesized)
		{
			expression = parenthesized.Expression;
		}
		return expression;
	}

	private static string AttributeShortName(AttributeSyntax attribute)
	{
		var name = attribute.Name.ToString();
		var last = name.Split('.').Last();
		return last.EndsWith("Attribute", StringComparison.Ordinal) ? last[..^9] : last;
	}
}
