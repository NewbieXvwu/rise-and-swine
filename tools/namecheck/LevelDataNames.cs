namespace NameCheck;

/// <summary>
/// [LevelDataName("old")] keeps the level-data name of a renamed member.
/// ObjectDeserializer tries an alias only after no field or property has the
/// name (direct field, direct property, alias field, alias property; Generic,
/// Array and AnimationCurve blocks only fields), so an alias that a current
/// name would shadow is dead, and two members with one alias are ambiguous.
/// These rules are checked here, on every type a member is visible from,
/// with the visibility GetField/GetProperty(Instance|Public|NonPublic) has:
/// the type's own members and the non-private ones of its base classes.
///
/// The aliases feed only the level-data check (ObjectDataCheck). Unity's YAML
/// serializer does not read them, so the YAML check uses
/// [FormerlySerializedAs] alone.
///
/// Members Unity declares (Component.name, Behaviour.enabled, ...) are not
/// in the syntax model; the EditMode test in Assets/Tests/LevelData checks
/// aliases against them with real reflection.
/// </summary>
internal static class LevelDataNames
{
	public static void Check(CodeModel model, Config config, List<string> problems)
	{
		var reported = new HashSet<string>(StringComparer.Ordinal);
		void Add(string problem)
		{
			if (reported.Add(problem))
			{
				problems.Add(problem);
			}
		}

		foreach (var problem in model.LevelDataNameProblems)
		{
			Add(problem);
		}

		foreach (var type in model.Types)
		{
			foreach (var field in type.Fields)
			{
				var member = $"{field.FilePath}: {type.FullName}.{field.Name}";
				if (field.LevelDataNames.Count > 0 && (field.IsStatic || field.IsConst))
				{
					Add($"{member} has [LevelDataName] but is {(field.IsConst ? "const" : "static")}; ObjectDeserializer only sets instance members (line {field.Line})");
				}
				CheckNames(member, field.Name, field.LevelDataNames, field.Line, Add);
			}
			foreach (var property in type.Properties)
			{
				var member = $"{property.FilePath}: {type.FullName}.{property.Name}";
				if (property.LevelDataNames.Count == 0)
				{
					continue;
				}
				if (property.IsStatic)
				{
					Add($"{member} has [LevelDataName] but is static; ObjectDeserializer only sets instance members (line {property.Line})");
				}
				else if (property.IsIndexer)
				{
					Add($"{member} has [LevelDataName] but is an indexer, which ObjectDeserializer cannot set (line {property.Line})");
				}
				else if (!property.HasSetter)
				{
					Add($"{member} has [LevelDataName] but no set accessor, so ObjectDeserializer cannot write it (line {property.Line})");
				}
				CheckNames(member, property.Name, property.LevelDataNames, property.Line, Add);
			}
		}

		foreach (var type in model.Types.Where(t => t.Kind is ModelTypeKind.Class or ModelTypeKind.Struct or ModelTypeKind.Record))
		{
			CheckType(model, config, type, Add);
		}
	}

	private static void CheckNames(string member, string name, List<string> aliases, int line, Action<string> add)
	{
		var seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (var alias in aliases)
		{
			if (string.IsNullOrWhiteSpace(alias))
			{
				add($"{member} has an empty [LevelDataName] (line {line})");
				continue;
			}
			if (!seen.Add(alias))
			{
				add($"{member} has [LevelDataName(\"{alias}\")] twice (line {line})");
			}
			if (alias == name)
			{
				add($"{member} has [LevelDataName(\"{alias}\")], its own name; the attribute is for a member's old name (line {line})");
			}
			if (ObjectDataCheck.IgnoredByDeserializer.Contains(alias) || alias == "m_Enabled")
			{
				// The level data sets these on many components. ObjectDeserializer
				// ignores them, or sets Behaviour.enabled, after trying the
				// aliases, so an alias would take values the game never used.
				add($"{member} has [LevelDataName(\"{alias}\")], a name ObjectDeserializer handles itself (line {line})");
			}
		}
	}

	private static void CheckType(CodeModel model, Config config, ModelType type, Action<string> add)
	{
		var visible = VisibleMembers(model, type);
		if (!visible.Any(m => m.Aliases.Count > 0))
		{
			return;
		}
		var byName = new Dictionary<string, Member>(StringComparer.Ordinal);
		foreach (var member in visible)
		{
			byName.TryAdd(member.Name, member);
		}
		var byAlias = new Dictionary<string, Member>(StringComparer.Ordinal);
		foreach (var member in visible)
		{
			foreach (var alias in member.Aliases.Distinct(StringComparer.Ordinal))
			{
				if (alias.Length == 0)
				{
					continue;
				}
				if (byName.TryGetValue(alias, out var shadow) && !ReferenceEquals(shadow.Declaration, member.Declaration))
				{
					add($"{member.FilePath}: [LevelDataName(\"{alias}\")] on {member.Display} is shadowed on {type.FullName} by {shadow.Display}, which ObjectDeserializer finds first (line {member.Line})");
				}
				if (byAlias.TryGetValue(alias, out var other))
				{
					add($"{member.FilePath}: [LevelDataName(\"{alias}\")] on {member.Display} is also on {other.Display}; on {type.FullName} the name is ambiguous (line {member.Line})");
				}
				else
				{
					byAlias[alias] = member;
				}
				if (config.KnownUnresolved.ContainsKey((type.FullName, alias)))
				{
					// known-unresolved.txt: the game has always dropped these values.
					add($"{member.FilePath}: [LevelDataName(\"{alias}\")] on {member.Display} would set {type.FullName}.{alias}, a level-data name the game has always ignored (line {member.Line})");
				}
			}
		}
	}

	private sealed record Member(string Name, string Display, IReadOnlyList<string> Aliases, object Declaration, string FilePath, int Line);

	/// <summary>Fields first, then properties, as GetFields/GetProperties see them.</summary>
	private static List<Member> VisibleMembers(CodeModel model, ModelType type)
	{
		var result = new List<Member>();
		var chain = model.BaseChain(type).Prepend(type).ToList();
		foreach (var current in chain)
		{
			foreach (var field in current.Fields)
			{
				if (!field.IsStatic && !field.IsConst && (current == type || field.Access != "private"))
				{
					result.Add(new Member(field.Name, $"{current.FullName}.{field.Name}", field.LevelDataNames, field, field.FilePath, field.Line));
				}
			}
		}
		foreach (var current in chain)
		{
			foreach (var property in current.Properties)
			{
				if (!property.IsStatic && !property.IsIndexer && (current == type || property.Access != "private"))
				{
					result.Add(new Member(property.Name, $"{current.FullName}.{property.Name}", property.LevelDataNames, property, property.FilePath, property.Line));
				}
			}
		}
		return result;
	}
}
