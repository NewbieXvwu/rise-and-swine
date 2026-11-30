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
			["part-types"] = new(StringComparer.Ordinal),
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

		// Contraption XML (WPFPrefs) stores a part as the integer value of
		// BasePart.PartType, so the name/number pairs are snapshotted like the
		// event enums.
		if (model.ResolveQualifiedTypeName(PartTypeName, null) is { IsEnum: true } partType)
		{
			foreach (var (member, value) in model.EnumValues(partType, problems) ?? Array.Empty<(ModelEnumMember, System.Numerics.BigInteger)>())
			{
				Add(categories["part-types"], $"{member.Name} = {value}", partType.FilePath, member.Line);
			}
		}
		else
		{
			problems.Add($"Assets/Scripts: enum {PartTypeName} not found; contraption XML stores its numbers (update {nameof(StringChecks)}.{nameof(PartTypeName)} if it moved)");
		}

		var scripts = Path.Combine(root, "Assets", "Scripts");
		if (!Directory.Exists(scripts))
		{
			return;
		}
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var units = Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
			.OrderBy(p => p, StringComparer.Ordinal)
			.Select(file => (File: file, Unit: CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, path: file).GetCompilationUnitRoot()))
			.ToList();
		var constants = ConstantStrings(units.Select(u => u.Unit));
		var keys = new SaveKeys(constants, new ExpressionTypes(model));
		foreach (var (file, unit) in units)
		{
			var relative = CodeModel.Relative(root, file);
			var fileName = Path.GetFileName(file);

			foreach (var invocation in unit.DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				var method = InvokedName(invocation);
				if (method == null)
				{
					continue;
				}
				if (PlayerPrefsMethods.Contains(method) && IsMemberAccess(invocation, "PlayerPrefs"))
				{
					// Keys are often const fields (HatchManager.InstallIdKey), so
					// constants are resolved here, unlike the other categories.
					if (FirstConstant(invocation, constants) is { } key && key.Name.Length > 0)
					{
						Add(categories["playerprefs"], key.Name, relative, key.Line);
					}
					continue;
				}
				if (SaveKeyCategory(method, invocation, fileName) is { } keyCategory)
				{
					// Progress.dat and Settings.xml keys: literals, constants and
					// the families built from them (see SaveKeys).
					if (invocation.ArgumentList.Arguments.Count > 0)
					{
						var argument = invocation.ArgumentList.Arguments[0].Expression;
						var keyLine = argument.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
						foreach (var key in keys.Patterns(argument))
						{
							Add(categories[keyCategory], key, relative, keyLine);
						}
					}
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
				foreach (var (name, line) in XmlSerializerDefaultNames(unit))
				{
					Add(categories["wpf-names"], name, relative, line);
				}
				foreach (var attribute in unit.DescendantNodes().OfType<AttributeSyntax>())
				{
					if (!XmlAttributeNames.Any(name => CodeModel.IsAttribute(attribute, name)) ||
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

		foreach (var type in keys.Enums.OrderBy(t => t.FullName, StringComparer.Ordinal))
		{
			// A key built from an enum's ToString() changes when a member is
			// renamed, so the names are part of the snapshot.
			foreach (var member in type.EnumMembers)
			{
				Add(categories["gameprogress"], $"enum {SaveKeys.Display(type)}: {member.Name}", type.FilePath, member.Line);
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

	private const string PartTypeName = "BasePart.PartType";

	// "gameprogress" or "usersettings" for a key/value call on GameProgress,
	// UserSettings or their SettingsData (m_data), otherwise null.
	private static string? SaveKeyCategory(string method, InvocationExpressionSyntax invocation, string fileName)
	{
		if (!KeyValueMethods.Contains(method))
		{
			return null;
		}
		if (IsMemberAccess(invocation, "GameProgress"))
		{
			return "gameprogress";
		}
		if (IsMemberAccess(invocation, "UserSettings"))
		{
			return "usersettings";
		}
		if (IsSettingsDataAccess(invocation))
		{
			return fileName == "UserSettings.cs" ? "usersettings" : "gameprogress";
		}
		return null;
	}

	// The names XmlSerializer gives public members that have no naming
	// attribute: the member name, and for a list or array without
	// [XmlArrayItem] the element type's name. XmlSerializer ignores non-public
	// members, so ContraptionDataset's element names come from its public
	// ContraptionDatasetList property, not from the protected field the
	// [XmlArray] attribute is on.
	private static IEnumerable<(string Name, int Line)> XmlSerializerDefaultNames(CompilationUnitSyntax unit)
	{
		foreach (var member in unit.DescendantNodes().OfType<MemberDeclarationSyntax>())
		{
			if (!member.Modifiers.Any(SyntaxKind.PublicKeyword) || member.Modifiers.Any(SyntaxKind.StaticKeyword) ||
				member.Modifiers.Any(SyntaxKind.ConstKeyword))
			{
				continue;
			}
			var attributes = member.AttributeLists.SelectMany(l => l.Attributes).ToList();
			if (attributes.Any(a => CodeModel.IsAttribute(a, "XmlIgnore")))
			{
				continue;
			}
			TypeSyntax type;
			IEnumerable<SyntaxToken> names;
			switch (member)
			{
				case FieldDeclarationSyntax field:
					type = field.Declaration.Type;
					names = field.Declaration.Variables.Select(v => v.Identifier);
					break;
				case PropertyDeclarationSyntax property:
					type = property.Type;
					names = new[] { property.Identifier };
					// A get-only property is serialized only when it is a
					// collection, which XmlSerializer fills in place.
					if (property.AccessorList?.Accessors.Any(a => a.IsKind(SyntaxKind.SetAccessorDeclaration)) != true &&
						type is not (ArrayTypeSyntax or GenericNameSyntax { Identifier.ValueText: "List" }))
					{
						continue;
					}
					break;
				default:
					continue;
			}
			var named = attributes.Any(a => (CodeModel.IsAttribute(a, "XmlElement") || CodeModel.IsAttribute(a, "XmlAttribute") ||
											 CodeModel.IsAttribute(a, "XmlArray")) && a.ArgumentList?.Arguments.Count > 0);
			foreach (var name in names)
			{
				if (!named)
				{
					yield return (name.ValueText, name.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
				}
			}
			var element = type switch
			{
				ArrayTypeSyntax array => array.ElementType,
				GenericNameSyntax { Identifier.ValueText: "List", TypeArgumentList.Arguments.Count: 1 } list => list.TypeArgumentList.Arguments[0],
				QualifiedNameSyntax { Right: GenericNameSyntax { Identifier.ValueText: "List", TypeArgumentList.Arguments.Count: 1 } list } => list.TypeArgumentList.Arguments[0],
				_ => null,
			};
			if (element != null && !attributes.Any(a => CodeModel.IsAttribute(a, "XmlArrayItem") && a.ArgumentList?.Arguments.Count > 0))
			{
				yield return (element.ToString().Split('.').Last(), type.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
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

	// (declaring type's simple name, field name) -> value of every
	// `const string` field initialised with a literal.
	internal static Dictionary<(string Type, string Field), string> ConstantStrings(IEnumerable<CompilationUnitSyntax> units)
	{
		var constants = new Dictionary<(string Type, string Field), string>();
		foreach (var unit in units)
		{
			foreach (var field in unit.DescendantNodes().OfType<FieldDeclarationSyntax>())
			{
				if (!field.Modifiers.Any(SyntaxKind.ConstKeyword) || field.Parent is not BaseTypeDeclarationSyntax type)
				{
					continue;
				}
				foreach (var variable in field.Declaration.Variables)
				{
					if (variable.Initializer?.Value is LiteralExpressionSyntax literal &&
						literal.IsKind(SyntaxKind.StringLiteralExpression))
					{
						constants[(type.Identifier.ValueText, variable.Identifier.ValueText)] = literal.Token.ValueText;
					}
				}
			}
		}
		return constants;
	}

	// The first argument as a string literal, `Const` (a constant of this or
	// an outer type) or `Type.Const`.
	private static (string Name, int Line)? FirstConstant(
		InvocationExpressionSyntax invocation,
		Dictionary<(string Type, string Field), string> constants)
	{
		if (invocation.ArgumentList.Arguments.Count == 0)
		{
			return null;
		}
		var expression = Unwrap(invocation.ArgumentList.Arguments[0].Expression);
		var line = expression.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
		return ConstantValue(expression, constants) is { } value ? (value, line) : null;
	}

	/// <summary>A string literal, `Const` (a constant of this or an outer type) or `Type.Const`.</summary>
	internal static string? ConstantValue(
		ExpressionSyntax expression,
		Dictionary<(string Type, string Field), string> constants)
	{
		expression = Unwrap(expression);
		switch (expression)
		{
			case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
				return literal.Token.ValueText;
			case IdentifierNameSyntax identifier:
				foreach (var type in expression.Ancestors().OfType<BaseTypeDeclarationSyntax>())
				{
					if (constants.TryGetValue((type.Identifier.ValueText, identifier.Identifier.ValueText), out var value))
					{
						return value;
					}
				}
				return null;
			case MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax owner } access
				when constants.TryGetValue((owner.Identifier.ValueText, access.Name.Identifier.ValueText), out var member):
				return member;
			default:
				return null;
		}
	}

	private static ExpressionSyntax Unwrap(ExpressionSyntax expression)
	{
		while (expression is ParenthesizedExpressionSyntax parenthesized)
		{
			expression = parenthesized.Expression;
		}
		return expression;
	}

}
