namespace NameCheck;

/// <summary>
/// [LevelDataName("old")] keeps the level-data name of a renamed member.
/// ObjectDeserializer tries an alias only after no field or property has the
/// name (direct field, direct property, alias field, alias property; Generic,
/// Array and AnimationCurve blocks only fields), so an alias that a current
/// name would shadow is dead, and two members with one alias are ambiguous.
/// These rules are checked here, on every type a member is visible from,
/// with the members GetFields/GetProperties(Instance|Public|NonPublic)
/// return there (CodeModel.VisibleFields/VisibleProperties): an override
/// hides the base property and its aliases.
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
				var member = $"{field.FilePath}: {type.NameWithoutNamespace}.{field.Name}";
				if (field.LevelDataNames.Count > 0 && (field.IsStatic || field.IsConst))
				{
					Add($"{member} has [LevelDataName] but is {(field.IsConst ? "const" : "static")}; ObjectDeserializer only sets instance members (line {field.Line})");
				}
				CheckNames(member, field.Name, field.LevelDataNames, field.Line, Add);
			}
			foreach (var property in type.Properties)
			{
				var member = $"{property.FilePath}: {type.NameWithoutNamespace}.{property.Name}";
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
		if (!model.BaseChain(type).Prepend(type).Any(t =>
				t.Fields.Any(f => f.LevelDataNames.Count > 0) || t.Properties.Any(p => p.LevelDataNames.Count > 0)))
		{
			return;
		}
		var visible = VisibleMembers(model, type);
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
					add($"{member.FilePath}: [LevelDataName(\"{alias}\")] on {member.Display} is shadowed on {type.NameWithoutNamespace} by {shadow.Display}, which ObjectDeserializer finds first (line {member.Line})");
				}
				if (byAlias.TryGetValue(alias, out var other))
				{
					add($"{member.FilePath}: [LevelDataName(\"{alias}\")] on {member.Display} is also on {other.Display}; on {type.NameWithoutNamespace} the name is ambiguous (line {member.Line})");
				}
				else
				{
					byAlias[alias] = member;
				}
				// known-unresolved.txt: the game has always dropped these values.
				// ObjectDeserializer.KnownUnresolved matches them by the
				// component's short name (Type.Name), which a namespace move
				// keeps, so this does too.
				if (config.KnownUnresolved.Keys.Any(known => known.Member == alias && ShortName(known.Component) == type.SimpleName))
				{
					add($"{member.FilePath}: [LevelDataName(\"{alias}\")] on {member.Display} would set {type.SimpleName}.{alias}, a level-data name the game has always ignored (line {member.Line})");
				}
			}
		}

		// Whether a redeclared property hides the base one decides which alias
		// GetProperties returns. When a type does not bind without Unity's
		// assemblies the checker cannot tell, so the pair is an error.
		var chain = model.BaseChain(type).Prepend(type).ToList();
		for (var i = 0; i < chain.Count; i++)
		{
			foreach (var derived in chain[i].Properties.Where(p => !p.IsStatic && !p.IsIndexer && (i == 0 || p.Access != "private")))
			{
				for (var j = i + 1; j < chain.Count; j++)
				{
					foreach (var hidden in chain[j].Properties.Where(p => p.Name == derived.Name && !p.IsStatic && !p.IsIndexer && p.Access != "private"))
					{
						if ((derived.LevelDataNames.Count > 0 || hidden.LevelDataNames.Count > 0) && model.Hides(derived, hidden) == null)
						{
							add($"{derived.FilePath}: cannot tell whether {chain[i].NameWithoutNamespace}.{derived.Name} hides {chain[j].NameWithoutNamespace}.{hidden.Name}, which decides the [LevelDataName] reflection finds: their types ({derived.TypeName}, {hidden.TypeName}) do not bind without Unity's assemblies and are not written the same way in the same scope; write them the same way, or rename one property (line {derived.Line})");
						}
					}
				}
			}
		}

		// A base class property with a private set accessor is read-only when
		// reflected from a derived type, so ObjectDeserializer skips it there.
		foreach (var property in model.VisibleProperties(type))
		{
			if (property.LevelDataNames.Count > 0 && property.HasSetter && !CodeModel.HasSetterOn(property, type))
			{
				add($"{property.FilePath}: [LevelDataName] on {property.DeclaringType?.NameWithoutNamespace}.{property.Name} cannot be set on {type.NameWithoutNamespace}: its set accessor is private to {property.DeclaringType?.NameWithoutNamespace} (line {property.Line})");
			}
		}

		// A property that overrides or redeclares a base class property hides
		// it from GetProperties, and with it the base declaration's aliases
		// (Inherited = false; PropertyInfo attributes are per declaration).
		var visibleProperties = model.VisibleProperties(type).ToList();
		foreach (var current in model.BaseChain(type))
		{
			foreach (var hidden in current.Properties)
			{
				if (hidden.LevelDataNames.Count == 0 || hidden.IsStatic || hidden.IsIndexer || hidden.Access == "private" ||
					visibleProperties.Contains(hidden))
				{
					continue;
				}
				var hiding = visibleProperties.FirstOrDefault(p => p.Name == hidden.Name);
				foreach (var alias in hidden.LevelDataNames.Distinct(StringComparer.Ordinal))
				{
					if (hiding == null || !hiding.LevelDataNames.Contains(alias, StringComparer.Ordinal))
					{
						add($"{hidden.FilePath}: [LevelDataName(\"{alias}\")] on {current.NameWithoutNamespace}.{hidden.Name} is lost on {type.NameWithoutNamespace}, whose {hiding?.DeclaringType?.NameWithoutNamespace}.{hidden.Name} hides it; repeat the attribute there (line {hidden.Line})");
					}
				}
			}
		}
	}

	private static string ShortName(string typeName) => typeName.Split('.', '+').Last();

	private sealed record Member(string Name, string Display, IReadOnlyList<string> Aliases, object Declaration, string FilePath, int Line);

	/// <summary>Fields first, then properties, as GetFields/GetProperties see them.</summary>
	private static List<Member> VisibleMembers(CodeModel model, ModelType type)
	{
		var result = new List<Member>();
		foreach (var field in model.VisibleFields(type))
		{
			result.Add(new Member(field.Name, $"{field.DeclaringType?.NameWithoutNamespace}.{field.Name}", field.LevelDataNames, field, field.FilePath, field.Line));
		}
		foreach (var property in model.VisibleProperties(type))
		{
			result.Add(new Member(property.Name, $"{property.DeclaringType?.NameWithoutNamespace}.{property.Name}", property.LevelDataNames, property, property.FilePath, property.Line));
		}
		return result;
	}
}
