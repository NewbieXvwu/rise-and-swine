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

	// The key/value methods whose second argument is the value stored.
	private static readonly HashSet<string> SetValueMethods = new(StringComparer.Ordinal)
	{
		"SetInt", "SetFloat", "SetString", "SetBool", "AddToInt", "Set",
	};

	private static readonly HashSet<string> XmlMethodNames = new(StringComparer.Ordinal)
	{
		"WriteStartElement", "WriteAttributeString", "Element", "Elements", "Attribute",
	};

	private sealed class Occurrence
	{
		public required string Name { get; init; }
		public required string Path { get; init; }
		public int Line { get; init; }
	}

	/// <summary>
	/// Every save key call site with the patterns of its key, one line each:
	/// `path|Type.Member#n|Method|patterns`, where n counts the member's save
	/// calls from 0 and the patterns are SaveKeys' (`{}` for run-time text,
	/// `{Type}` for an enum's ToString()), including keys that are only `{}`.
	/// A migration to the key catalogues must leave the listing unchanged: a
	/// key family gives the patterns of the expression it replaced, with the
	/// call site's arguments.
	/// </summary>
	public static List<string> KeySites(string root, CodeModel model, Config config)
	{
		var sites = new List<string>();
		Run(root, model, config, new List<string>(), updateSnapshots: false, sites);
		return sites;
	}

	public static void Run(string root, CodeModel model, Config config, List<string> problems, bool updateSnapshots, List<string>? keySites = null)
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
			["baked-level-enums"] = new(StringComparer.Ordinal),
			["press-actions"] = new(StringComparer.Ordinal),
			["frozen-enums"] = new(StringComparer.Ordinal),
			["save-enum-names"] = new(StringComparer.Ordinal),
		};

		// The text the save uses for enum members, by table and number
		// (SaveNameTables, save DTOs note check 3).
		foreach (var (name, path, line) in SaveNameTables.Collect(root, model, problems))
		{
			Add(categories["save-enum-names"], name, path, line);
		}

		// A button's PressAction stores its Kind as a number in prefabs and
		// scenes (PressActionChecks).
		foreach (var (name, path, line) in PressActionChecks.KindSnapshot(model))
		{
			Add(categories["press-actions"], name, path, line);
		}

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
		if (model.ByNameWithoutNamespace(PartTypeName) is { IsEnum: true } partType)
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

		// Level data stores a record's data type as a byte, a baked level
		// (BakedLevel, Assets/LevelBaked) the engine values a record sets, and
		// a level loader prefab its data source, as numbers.
		foreach (var (label, typeName) in BakedLevelEnums)
		{
			if (model.ByNameWithoutNamespace(typeName) is { IsEnum: true } bakedEnum)
			{
				foreach (var (member, value) in model.EnumValues(bakedEnum, problems) ?? Array.Empty<(ModelEnumMember, System.Numerics.BigInteger)>())
				{
					Add(categories["baked-level-enums"], $"{label} {member.Name} = {value}", bakedEnum.FilePath, member.Line);
				}
			}
			else
			{
				problems.Add($"Assets/Scripts: enum {typeName} not found; baked levels store its numbers (update {nameof(StringChecks)}.{nameof(BakedLevelEnums)} if it moved)");
			}
		}

		// Enums that stay closed to mods (resource IDs note, I2): their numbers
		// are array indices, bit masks, arithmetic and configuration integers,
		// so a renumbered member changes what every stored number means.
		foreach (var (label, typeName) in FrozenEnums)
		{
			if (model.ByNameWithoutNamespace(typeName) is { IsEnum: true } frozenEnum)
			{
				foreach (var (member, value) in model.EnumValues(frozenEnum, problems) ?? Array.Empty<(ModelEnumMember, System.Numerics.BigInteger)>())
				{
					Add(categories["frozen-enums"], $"{label} {member.Name} = {value}", frozenEnum.FilePath, member.Line);
				}
			}
			else
			{
				problems.Add($"Assets/Scripts: enum {typeName} not found; its numbers are frozen (update {nameof(StringChecks)}.{nameof(FrozenEnums)} if it moved)");
			}
		}

		var scripts = Path.Combine(root, "Assets", "Scripts");
		if (!Directory.Exists(scripts))
		{
			return;
		}
		// The model's own trees, so SaveKeys can bind them with its semantic model.
		var units = model.SyntaxTrees
			.OrderBy(t => t.FilePath, StringComparer.Ordinal)
			.Select(tree => (File: tree.FilePath, Unit: tree.GetCompilationUnitRoot()))
			.ToList();
		var constants = ConstantStrings(units.Select(u => u.Unit));
		var keys = new SaveKeys(constants, new ExpressionTypes(model), model, units.Select(u => u.Unit), identities: keySites != null);
		// Game methods with a save call in them, for the calls that pass the
		// key's parts through their parameters (see SaveKeys.PatternsThrough).
		var wrappers = new Dictionary<MethodDeclarationSyntax, List<(string Category, ExpressionSyntax Key)>>();
		foreach (var (file, unit) in units)
		{
			var relative = CodeModel.Relative(root, file);
			var fileName = Path.GetFileName(file);
			var siteCounts = new Dictionary<string, int>(StringComparer.Ordinal);
			var semantic = model.Semantics(unit.SyntaxTree);
			// The argument a call passes to a [SaveKey] parameter, bound by name
			// or position (`SetBool(value: true, key: ...)`), on any receiver.
			List<(IMethodSymbol Method, IParameterSymbol Parameter, ExpressionSyntax Key)> Bound(SyntaxNode call) =>
				semantic == null ? new() : SaveKeySources.KeyArguments(semantic, call);
			// One row per key argument; a call with several names each one.
			void BoundSites(SyntaxNode call, string label)
			{
				var bound = Bound(call);
				foreach (var (_, parameter, key) in bound)
				{
					Site(call, bound.Count > 1 ? $"{label}({parameter.Name})" : label, key);
				}
			}
			void Site(SyntaxNode invocation, string method, ExpressionSyntax key)
			{
				if (keySites == null)
				{
					return;
				}
				var scope = SiteScope(invocation);
				siteCounts.TryGetValue(scope, out var n);
				siteCounts[scope] = n + 1;
				keySites.Add($"{relative}|{scope}#{n}|{method}|{string.Join(" ; ", keys.AllPatterns(key))}");
			}

			foreach (var invocation in unit.DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				var method = InvokedName(invocation);
				if (method == null)
				{
					continue;
				}
				if (PlayerPrefsMethods.Contains(method) && IsMemberAccess(invocation, "PlayerPrefs"))
				{
					if (invocation.ArgumentList.Arguments.Count > 0)
					{
						// PlayerPrefs is not in the model's compilation: its key is the
						// argument named `key`, or the first.
						var prefsKey = invocation.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == "key") ??
									   invocation.ArgumentList.Arguments[0];
						Site(invocation, "PlayerPrefs." + method, prefsKey.Expression);
					}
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
						var argument = Bound(invocation).Select(bound => bound.Key).FirstOrDefault() ?? invocation.ArgumentList.Arguments[0].Expression;
						Site(invocation, method, argument);
						var keyLine = argument.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
						var keyPatterns = keys.Patterns(argument).ToList();
						foreach (var key in keyPatterns)
						{
							Add(categories[keyCategory], key, relative, keyLine);
						}
						if (invocation.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } wrapper)
						{
							if (!wrappers.TryGetValue(wrapper, out var wrapped))
							{
								wrappers[wrapper] = wrapped = new List<(string, ExpressionSyntax)>();
							}
							wrapped.Add((keyCategory, argument));
						}
						// The read side of a value with parts: the separators it is
						// split on (LootCrateSlot_{} is split on ',').
						foreach (var separators in keys.SplitSeparators(invocation))
						{
							Add(categories[keyCategory], keyPatterns.DefaultIfEmpty("{}").First() + " split " + separators, relative, keyLine);
						}
						// A value that holds an enum's ToString() (LootCrateSlot_{}
						// stores "{State},{LootCrateType}") is read back by name, so
						// its shape is recorded under the key and the enum's member
						// names are snapshotted with the others below.
						if (SetValueMethods.Contains(method) && invocation.ArgumentList.Arguments.Count > 1)
						{
							var value = invocation.ArgumentList.Arguments[1].Expression;
							foreach (var valuePattern in keys.EnumValuePatterns(value))
							{
								foreach (var key in keyPatterns.DefaultIfEmpty("{}"))
								{
									Add(categories[keyCategory], $"{key} = {valuePattern}", relative,
										value.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
								}
							}
						}
					}
					continue;
				}
				if (keys.TimerId(invocation) is { } timerId)
				{
					Site(invocation, "TimeManager." + method, Bound(invocation).Select(bound => bound.Key).FirstOrDefault() ?? timerId);
					var timerLine = timerId.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
					foreach (var id in keys.Patterns(timerId))
					{
						Add(categories["gameprogress"], "timer " + id, relative, timerLine);
					}
					continue;
				}
				// Any other call into a [SaveKey] parameter: a SettingsData that is
				// not GameProgress's or UserSettings' m_data, a game method that
				// takes a key.
				if (keySites != null && Bound(invocation) is [var (other, _, _), ..])
				{
					BoundSites(invocation, $"{other.ContainingType.Name}.{other.Name}");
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
				else if (fileName == "SettingsData.cs" &&
						 XmlMethodNames.Contains(method) && WritesXml(invocation))
				{
					Add(categories["xml-names"], name, relative, line);
				}
			}

			if (fileName == "SettingsData.cs")
			{
				// The write side: the tag Save gives an entry. It must be spelled
				// out, directly or by a SettingsData method that returns a switch
				// of literals (ElementTag): a tag taken from a C# type name
				// would change with it.
				var written = new List<(string Tag, int Line)>();
				foreach (var write in unit.DescendantNodes().OfType<InvocationExpressionSyntax>())
				{
					if (InvokedName(write) == "WriteStartElement" && write.ArgumentList.Arguments.Count > 0 &&
						write.ArgumentList.Arguments[0].Expression is not LiteralExpressionSyntax)
					{
						written.AddRange(ElementTags(unit, write.ArgumentList.Arguments[0].Expression, relative, problems));
					}
				}
				foreach (var (tag, line) in written)
				{
					Add(categories["xml-names"], tag, relative, line);
				}
				// LoadXml keeps only the tags it compares `element.Name` with,
				// so those are the format too.
				var read = new List<(string Tag, int Line)>();
				foreach (var comparison in unit.DescendantNodes().OfType<BinaryExpressionSyntax>())
				{
					if (comparison.IsKind(SyntaxKind.EqualsExpression) &&
						(comparison.Left, comparison.Right) is
						(MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Name" }, LiteralExpressionSyntax tag) &&
						tag.IsKind(SyntaxKind.StringLiteralExpression))
					{
						read.Add((tag.Token.ValueText, tag.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
						Add(categories["xml-names"], tag.Token.ValueText, relative,
							tag.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
					}
				}
				// A value Save writes under a tag LoadXml skips is lost on the
				// next load; a tag LoadXml reads that Save never writes means a
				// value type Save throws on.
				if (written.Count > 0)
				{
					foreach (var (tag, line) in written.Where(w => !read.Any(r => r.Tag == w.Tag)))
					{
						problems.Add($"{relative}:{line}: SettingsData writes the element tag \"{tag}\", which LoadXml does not read");
					}
					foreach (var (tag, line) in read.Where(r => !written.Any(w => w.Tag == r.Tag)))
					{
						problems.Add($"{relative}:{line}: LoadXml reads the element tag \"{tag}\", which SettingsData.Save never writes");
					}
				}
			}

			// Constructors that take a key (GraphicsOptions' options).
			foreach (var creation in unit.DescendantNodes().Where(node => node is BaseObjectCreationExpressionSyntax or ConstructorInitializerSyntax))
			{
				if (keySites != null && Bound(creation) is [var (constructed, _, _), ..])
				{
					BoundSites(creation, $"new {constructed.ContainingType.Name}");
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
		}

		// Calls that pass a key's parts into a wrapper
		// (`GameProgress.SetTimerData(id, "date", value)`).
		var wrapperNames = wrappers.Keys.Select(w => w.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);
		var wrapperSiteCounts = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach (var (file, unit) in units)
		{
			var relative = CodeModel.Relative(root, file);
			var fileName = Path.GetFileName(file);
			foreach (var invocation in unit.DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				if (InvokedName(invocation) is not { } method || !wrapperNames.Contains(method) ||
					SaveKeyCategory(method, invocation, fileName) != null ||
					keys.Callee(invocation) is not { } callee || !wrappers.TryGetValue(callee, out var wrapped))
				{
					continue;
				}
				var line = invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
				var through = new List<string>();
				foreach (var (category, key) in wrapped)
				{
					foreach (var pattern in keys.PatternsThrough(invocation, callee, key))
					{
						Add(categories[category], pattern, relative, line);
						through.Add(pattern);
					}
				}
				if (keySites != null && through.Count > 0)
				{
					// The keys a call gives a wrapper's save calls, listed after
					// the save calls themselves.
					var scope = SiteScope(invocation);
					wrapperSiteCounts.TryGetValue(scope, out var n);
					wrapperSiteCounts[scope] = n + 1;
					keySites.Add($"{relative}|{scope}#{n}|via {callee.Identifier.ValueText}|{string.Join(" ; ", through.Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal))}");
				}
			}
		}

		// The key catalogues (SaveKeySources) are the keys' own list: each
		// constant, and each key family with its parameters as `{}` (a
		// SaveName as `{SaveName}`), is in the snapshot even before a call site
		// uses it, so editing a catalogue's text is a snapshot change. The
		// value catalogue's shapes are listed the same way, as `slot value …`.
		foreach (var (file, unit) in units)
		{
			var semantics = model.Semantics(unit.SyntaxTree);
			foreach (var type in unit.DescendantNodes().OfType<ClassDeclarationSyntax>())
			{
				if (semantics?.GetDeclaredSymbol(type) is not { } catalogue || !SaveKeySources.IsAnyCatalogue(catalogue))
				{
					continue;
				}
				var (category, prefix) = CatalogueSnapshots[catalogue.Name];
				var relative = CodeModel.Relative(root, file);
				foreach (var member in type.Members)
				{
					var line = member.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
					var patterns = member switch
					{
						FieldDeclarationSyntax field => field.Declaration.Variables
							.Select(v => v.Initializer?.Value is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression) ? literal.Token.ValueText : null)
							.OfType<string>(),
						MethodDeclarationSyntax { ExpressionBody: { } body } => keys.Patterns(body.Expression),
						_ => Enumerable.Empty<string>(),
					};
					foreach (var pattern in patterns)
					{
						Add(categories[category], prefix + pattern, relative, line);
					}
				}
			}
		}

		// The XML that XmlSerializer reads and writes for contraptions and ghosts,
		// as element/attribute paths (see XmlSchemaNames).
		foreach (var (path, file, line) in XmlSchemaNames.Collect(root, units.Select(u => u.Unit), problems))
		{
			Add(categories["wpf-names"], path, file, line);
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

	// The snapshot each key catalogue's text belongs to; a timer id is listed
	// like the timer ids TimeManager calls pass (`timer <id>`).
	private static readonly Dictionary<string, (string Category, string Prefix)> CatalogueSnapshots = new(StringComparer.Ordinal)
	{
		["ProgressKeys"] = ("gameprogress", ""),
		["SettingsKeys"] = ("usersettings", ""),
		["PrefsKeys"] = ("playerprefs", ""),
		["ProgressTimerIds"] = ("gameprogress", "timer "),
		["LootCrateSlotValues"] = ("gameprogress", "slot value "),
	};

	private static readonly (string Label, string TypeName)[] BakedLevelEnums =
	{
		("engine-member", "BakedLevel.EngineMember"),
		("data-source", "LevelLoader.DataSource"),
		("data-type", "LevelLoader.DataType"),
	};

	private static readonly (string Label, string TypeName)[] FrozenEnums =
	{
		("experience-type", "PlayerProgress.ExperienceType"),
		// InGameFlightMenu.prefab still stores two states as event parameters
		// (22 and 6), so 11, 15, 16 and 17 stay unused: a removed state's
		// number must never name another one.
		("game-state", "LevelManager.GameState"),
		("loot-crate-type", "LootCrateType"),
		("part-tier", "BasePart.PartTier"),
	};

	// `Type.Member` of a save key site (KeySites).
	private static string SiteScope(SyntaxNode invocation)
	{
		var owner = invocation.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? "";
		var member = invocation.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() switch
		{
			MethodDeclarationSyntax m => m.Identifier.ValueText,
			PropertyDeclarationSyntax p => p.Identifier.ValueText,
			ConstructorDeclarationSyntax => ".ctor",
			_ => "",
		};
		return owner + "." + member;
	}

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

	// The tags an element tag expression can give: a call to a method of the
	// same file whose body is a switch expression with a string literal (or a
	// throw) in every arm. Anything else is reported, so a tag is always data.
	private static IEnumerable<(string Tag, int Line)> ElementTags(CompilationUnitSyntax unit, ExpressionSyntax tag, string relative, List<string> problems)
	{
		var tagLine = tag.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
		var method = tag is InvocationExpressionSyntax { Expression: IdentifierNameSyntax callee }
			? unit.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == callee.Identifier.ValueText)
			: null;
		var body = method?.ExpressionBody?.Expression
			?? (method?.Body?.Statements is [ReturnStatementSyntax { Expression: { } returned }] ? returned : null);
		if (body is not SwitchExpressionSyntax switchExpression)
		{
			problems.Add($"{relative}:{tagLine}: SettingsData writes an element tag that is not spelled out (\"{tag}\"); "
				+ "return a string literal for each value type from a switch in a SettingsData method");
			yield break;
		}
		foreach (var arm in switchExpression.Arms)
		{
			var armLine = arm.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
			if (arm.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
			{
				yield return (literal.Token.ValueText, armLine);
			}
			else if (arm.Expression is not ThrowExpressionSyntax)
			{
				problems.Add($"{relative}:{armLine}: SettingsData writes an element tag that is not a string literal (\"{arm.Expression}\")");
			}
		}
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
