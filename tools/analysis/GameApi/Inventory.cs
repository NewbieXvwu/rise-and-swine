using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using RenameMembers;

namespace GameApi;

// How far a public or protected member's uses reach, from the narrowest:
// only its own (top-level) type, other types in its subsystem folder, other
// game folders, or code that is not in Game once H4d S and H5 step 2a are
// done (Desktop, the Editor assembly, tests, and the infrastructure 2a moves
// out). Unused: no use at all, from code or by name.
internal enum Reach { Unused, Type, Folder, Game, Outside }

// One public or protected type or member of the game's code.
internal sealed class Entry
{
	public required string Id { get; init; }
	public required string Display { get; init; }
	public required string Kind { get; init; }
	public required string Access { get; init; }
	public required string Folder { get; init; }
	// Where its file lives once 2a is done: the 2a group that moves it out,
	// or its folder. Uses from the same unit are not consumers.
	public required string Unit { get; init; }
	public required string Where { get; init; }
	public required string TopType { get; init; }
	public bool IsType { get; init; }
	// Where it is used from: the consumer groups outside its unit ("Game"
	// for another game folder), with the first use of each.
	public SortedDictionary<string, string> Consumers { get; } = new(StringComparer.Ordinal);
	public Reach Reach { get; set; }
	// What binds it by name or fixes its shape (see Bindings below).
	public SortedSet<string> Bindings { get; } = new(StringComparer.Ordinal);
	// The game member it overrides or implements: it keeps that member's
	// access and name, and is used wherever that member is.
	public string? Follows { get; set; }
	// Declared in the Editor's compilation but not in the macOS player's.
	public bool EditorOnly { get; set; }
	// A candidate for a property: a parameterless query, or a setter that
	// pairs with one (Candidates).
	public string? Candidate { get; set; }
	// A public field of a MonoBehaviour or ScriptableObject (CLAUDE.md: none).
	public bool UnityObjectField { get; set; }
}

// The bindings an entry can have. Each one is a reason the member cannot
// simply be renamed, or narrowed without care; the report explains them.
internal static class Bindings
{
	public const string External = "external-contract";
	public const string UnityMessage = "unity-message";
	public const string Serialized = "serialized";
	public const string Serializer = "serializer";
	public const string LevelData = "level-data";
	public const string AssetYaml = "asset-yaml";
	public const string Animation = "animation";
	public const string StringNames = "string-names";
	public const string NameCheck = "namecheck";
	public const string Reflection = "reflection";
	public const string TestString = "test-string";
	public const string UnityScript = "unity-script";
	public const string LevelComponent = "level-component";
	public const string EnumNames = "enum-names";

	// namecheck's check names (Program.CheckAll) as binding names.
	public static string OfCheck(string check) => check switch
	{
		NameGuards.Yaml => AssetYaml,
		NameGuards.Animation => Animation,
		"string names and save keys" => StringNames,
		_ => NameCheck,
	};
}

// What the data and the other assemblies know about the code, gathered once
// by Program (or by the self-test's fixture).
internal sealed class Facts
{
	public required NameGuards Guards { get; init; }
	public required ReflectionUses Uses { get; init; }
	// The game's component types level data names (namecheck's naming).
	public required IReadOnlySet<string> LevelComponents { get; init; }
	// The level values Rovio's data set, by declaring type and field, from
	// namecheck's frozen list (level-set-members.txt): a baked level stores
	// each one as a prefab override of the serialized field, so the binding
	// still holds after I3 step (d) deleted the binary reader.
	public required IReadOnlySet<(string Type, string Name)> LevelDataMembers { get; init; }
	// The repository root, for paths in reasons.
	public required string Root { get; init; }
}

internal static class Inventory
{
	public const string GameFolder = "Assets/Scripts/Game/";
	public const string TestsFolder = "Assets/Tests/";

	// The infrastructure H5 step 2a moves out of Game (docs/plans/phase-h5.md):
	// a use from here becomes a use from another assembly.
	public static readonly (string Prefix, string Group)[] MovesOut =
	{
		("Assets/Scripts/Game/Replay/", "Replay (2a)"),
		("Assets/Scripts/Game/Core/PhysicsReplay.cs", "Replay (2a)"),
		("Assets/Scripts/Game/TestSupport/", "TestSupport (2a)"),
		("Assets/Scripts/Game/SpineBake/", "SpineBake (2a)"),
	};

	private static readonly SymbolDisplayFormat Format = new(
		globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
		typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
		genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
		memberOptions: SymbolDisplayMemberOptions.IncludeContainingType | SymbolDisplayMemberOptions.IncludeParameters,
		parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeParamsRefOut,
		miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

	public static string Relative(string root, string path) => NameGuards.Relative(root, path);

	// The subsystem folder of a game file ("Core" for Assets/Scripts/Game/Core/X.cs).
	public static string FolderOf(string path)
	{
		var rest = path[GameFolder.Length..];
		var slash = rest.IndexOf('/');
		return slash < 0 ? "(root)" : rest[..slash];
	}

	// The group a use belongs to: "Game" for game code that stays in Game,
	// otherwise the code it comes from once H4d S and 2a are done.
	public static string Consumer(string path, string project)
	{
		foreach (var (prefix, group) in MovesOut)
		{
			if (path.StartsWith(prefix, StringComparison.Ordinal))
				return group;
		}
		if (path.StartsWith(GameFolder, StringComparison.Ordinal))
			return "Game";
		if (path.StartsWith("Assets/Scripts/Desktop/", StringComparison.Ordinal))
			return "Desktop";
		if (path.StartsWith(TestsFolder, StringComparison.Ordinal))
			return "Tests";
		if (project == "Assembly-CSharp-Editor")
			return "Editor";
		return project;
	}

	// The 2a group a game file belongs to, or null.
	private static string? MovingGroup(string path) =>
		MovesOut.Where(m => path.StartsWith(m.Prefix, StringComparison.Ordinal)).Select(m => m.Group).FirstOrDefault();

	// What a game file moves with: its 2a group, or else its folder. A file
	// 2a moves out alone (PhysicsReplay.cs in Core) is not in its folder's
	// unit, so its uses of Core count as uses from outside; null outside Game.
	public static string? UnitOf(string path) =>
		MovingGroup(path) ?? (path.StartsWith(GameFolder, StringComparison.Ordinal) ? FolderOf(path) : null);

	public static List<Entry> Collect(IReadOnlyDictionary<string, CSharpCompilation> compilations, Facts facts,
		IReadOnlySet<string>? playerSurface = null)
	{
		var root = facts.Root;
		var game = compilations.Values.Where(c => c.SyntaxTrees.Any(t => IsGame(root, t.FilePath))).ToList();
		if (game.Count != 1)
			throw new InvalidDataException($"expected one assembly to compile {GameFolder}, found {game.Count}");
		var compilation = game[0];
		var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
		var symbols = new Dictionary<string, ISymbol>(StringComparer.Ordinal);
		foreach (var type in NameGuards.AllTypes(compilation.Assembly.GlobalNamespace))
		{
			if (!IsVisible(type) || !InGame(root, type, out var typePath, out var typeLine))
				continue;
			Add(type, typePath, typeLine);
			if (type.TypeKind is TypeKind.Enum or TypeKind.Delegate)
				continue;
			foreach (var member in type.GetMembers())
			{
				if (member is INamedTypeSymbol || member.IsImplicitlyDeclared || !IsVisibleMember(member, type)
					|| member is IMethodSymbol { MethodKind: MethodKind.PropertyGet or MethodKind.PropertySet or MethodKind.EventAdd or MethodKind.EventRemove or MethodKind.StaticConstructor or MethodKind.Destructor })
					continue;
				var location = member.Locations.FirstOrDefault(l => l.IsInSource);
				if (location == null)
					continue;
				Add(member, Relative(root, location.SourceTree!.FilePath), location.GetLineSpan().StartLinePosition.Line + 1);
			}
		}

		void Add(ISymbol symbol, string path, int line)
		{
			var id = symbol.GetDocumentationCommentId();
			if (id == null || entries.ContainsKey(id))
				return;
			var top = symbol as INamedTypeSymbol ?? symbol.ContainingType;
			while (top.ContainingType != null)
				top = top.ContainingType;
			entries[id] = new Entry
			{
				Id = id,
				Display = symbol.ToDisplayString(Format),
				Kind = KindOf(symbol),
				Access = AccessOf(symbol.DeclaredAccessibility),
				Folder = FolderOf(path),
				Unit = UnitOf(path)!,
				Where = $"{path}:{line}",
				TopType = top.GetDocumentationCommentId()!,
				IsType = symbol is INamedTypeSymbol,
				EditorOnly = playerSurface != null && !playerSurface.Contains(id),
			};
			symbols[id] = symbol;
		}

		CollectUses(compilations, entries, root);
		var testStrings = Strings(compilations, root, (path, _) => path.StartsWith(TestsFolder, StringComparison.Ordinal));
		var outsideStrings = Strings(compilations, root, (path, project) => !path.StartsWith(GameFolder, StringComparison.Ordinal) || MovingGroup(path) != null);
		var families = new Dictionary<INamedTypeSymbol, HashSet<string>>(SymbolEqualityComparer.Default);
		foreach (var (id, symbol) in symbols)
		{
			var entry = entries[id];
			if (symbol is INamedTypeSymbol type)
				TypeBindings(type, entry, facts, testStrings, outsideStrings);
			else
				MemberBindings(symbol, entry, compilations, facts, testStrings, families, entries);
			if (entry.Bindings.Contains(Bindings.TestString) && !entry.Consumers.ContainsKey("Tests"))
				entry.Consumers["Tests"] = "by name: " + testStrings.GetValueOrDefault(symbol is INamedTypeSymbol t ? MetadataName(t) : symbol.Name, "");
			if (symbol is IFieldSymbol { DeclaredAccessibility: Accessibility.Public } field && DerivesFrom(field.ContainingType, "UnityEngine.Object"))
				entry.UnityObjectField = true;
		}
		Candidates(symbols, entries);
		// An override or implementation is used wherever the member it
		// follows is, and keeps its access: reach is the wider of the two.
		foreach (var entry in entries.Values)
			entry.Reach = ReachOf(entry);
		foreach (var entry in entries.Values.Where(e => e.Follows != null))
		{
			if (entries.TryGetValue(entry.Follows!, out var followed) && followed.Reach > entry.Reach)
				entry.Reach = followed.Reach;
		}
		return entries.Values.OrderBy(e => e.Folder, StringComparer.Ordinal).ThenBy(e => e.Where, StringComparer.Ordinal).ToList();
	}

	private static bool IsGame(string root, string path) => Relative(root, path).StartsWith(GameFolder, StringComparison.Ordinal);

	private static bool InGame(string root, INamedTypeSymbol type, out string path, out int line)
	{
		var location = type.Locations.Where(l => l.IsInSource).OrderBy(l => l.SourceTree!.FilePath, StringComparer.Ordinal).FirstOrDefault();
		path = location == null ? "" : Relative(root, location.SourceTree!.FilePath);
		line = location == null ? 0 : location.GetLineSpan().StartLinePosition.Line + 1;
		return location != null && path.StartsWith(GameFolder, StringComparison.Ordinal);
	}

	// Visible outside the assembly: public, or protected in a type that can
	// be derived from, all the way out.
	private static bool IsVisible(INamedTypeSymbol type)
	{
		for (var current = type; current != null; current = current.ContainingType)
		{
			switch (current.DeclaredAccessibility)
			{
				case Accessibility.Public:
					break;
				case Accessibility.Protected or Accessibility.ProtectedOrInternal
					when current.ContainingType is { IsSealed: false, IsStatic: false, TypeKind: TypeKind.Class }:
					break;
				default:
					return false;
			}
		}
		return true;
	}

	private static bool IsVisibleMember(ISymbol member, INamedTypeSymbol type) => member.DeclaredAccessibility switch
	{
		Accessibility.Public => true,
		Accessibility.Protected or Accessibility.ProtectedOrInternal => type is { IsSealed: false, IsStatic: false, TypeKind: TypeKind.Class },
		_ => false,
	};

	private static string AccessOf(Accessibility access) => access switch
	{
		Accessibility.Public => "public",
		Accessibility.Protected => "protected",
		Accessibility.ProtectedOrInternal => "protected internal",
		_ => access.ToString().ToLowerInvariant(),
	};

	private static string KindOf(ISymbol symbol) => symbol switch
	{
		INamedTypeSymbol type => type.TypeKind switch
		{
			TypeKind.Class => type.IsStatic ? "static class" : "class",
			TypeKind.Struct => "struct",
			TypeKind.Interface => "interface",
			TypeKind.Enum => "enum",
			TypeKind.Delegate => "delegate",
			_ => type.TypeKind.ToString().ToLowerInvariant(),
		},
		IFieldSymbol field => field.IsConst ? "const" : field.IsStatic ? "static field" : "field",
		IPropertySymbol property => property.IsIndexer ? "indexer" : property.IsStatic ? "static property" : "property",
		IEventSymbol => "event",
		IMethodSymbol method => method.MethodKind switch
		{
			MethodKind.Constructor => "constructor",
			MethodKind.UserDefinedOperator or MethodKind.Conversion => "operator",
			_ => method.IsStatic ? "static method" : "method",
		},
		_ => symbol.Kind.ToString().ToLowerInvariant(),
	};

	// Every name in every assembly, bound: the uses of each entry by the
	// group they come from. A use inside the entry's own top-level type, or
	// from a file that moves with it (UnitOf), is recorded as such and not as
	// a consumer.
	private static void CollectUses(IReadOnlyDictionary<string, CSharpCompilation> compilations, Dictionary<string, Entry> entries, string root)
	{
		foreach (var (project, compilation) in compilations)
		{
			foreach (var tree in compilation.SyntaxTrees)
			{
				var path = Relative(root, tree.FilePath);
				var consumer = Consumer(path, project);
				var unit = UnitOf(path);
				var model = compilation.GetSemanticModel(tree);
				var tops = new Dictionary<SyntaxNode, string?>();
				foreach (var node in tree.GetRoot().DescendantNodes())
				{
					if (node is not (SimpleNameSyntax or BaseObjectCreationExpressionSyntax or ConstructorInitializerSyntax or ElementAccessExpressionSyntax
						or BinaryExpressionSyntax or PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax or AttributeSyntax or CastExpressionSyntax))
						continue;
					var info = model.GetSymbolInfo(node);
					var found = info.Symbol != null ? new[] { info.Symbol } : info.CandidateSymbols.ToArray();
					foreach (var raw in found)
					{
						var id = Normalize(raw).GetDocumentationCommentId();
						if (id == null || !entries.TryGetValue(id, out var entry))
							continue;
						var top = TopTypeOf(node, model, tops);
						if (top == entry.TopType)
						{
							entry.Bindings.Add("~type");
							continue;
						}
						// Game code that stays in Game, and code that moves out
						// with the entry, use from inside its unit.
						if (unit == entry.Unit)
						{
							entry.Bindings.Add("~folder");
							continue;
						}
						entry.Consumers.TryAdd(consumer, $"{path}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
					}
				}
			}
		}
	}

	private static ISymbol Normalize(ISymbol symbol)
	{
		if (symbol is IAliasSymbol alias)
			symbol = alias.Target;
		if (symbol is IMethodSymbol method)
		{
			method = method.ReducedFrom ?? method;
			if (method.AssociatedSymbol is IPropertySymbol or IEventSymbol)
				return method.AssociatedSymbol.OriginalDefinition;
			return method.OriginalDefinition;
		}
		return symbol.OriginalDefinition;
	}

	// The outermost type declaration around a use, as a documentation ID.
	private static string? TopTypeOf(SyntaxNode node, SemanticModel model, Dictionary<SyntaxNode, string?> cache)
	{
		var declaration = node.Ancestors().OfType<BaseTypeDeclarationSyntax>().LastOrDefault();
		if (declaration == null)
			return null;
		if (!cache.TryGetValue(declaration, out var id))
			cache[declaration] = id = model.GetDeclaredSymbol(declaration)?.GetDocumentationCommentId();
		return id;
	}

	private static Reach ReachOf(Entry entry)
	{
		// The markers CollectUses left are not bindings.
		var folder = entry.Bindings.Remove("~folder");
		var type = entry.Bindings.Remove("~type");
		if (entry.Consumers.Keys.Any(c => c != "Game"))
			return Reach.Outside;
		if (entry.Consumers.ContainsKey("Game"))
			return Reach.Game;
		return folder ? Reach.Folder : type ? Reach.Type : Reach.Unused;
	}

	// Every constant string in the files keep selects, with its first place.
	private static Dictionary<string, string> Strings(IReadOnlyDictionary<string, CSharpCompilation> compilations, string root, Func<string, string, bool> keep)
	{
		var found = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var (project, compilation) in compilations)
		{
			foreach (var tree in compilation.SyntaxTrees)
			{
				var path = Relative(root, tree.FilePath);
				if (!keep(path, project))
					continue;
				var model = compilation.GetSemanticModel(tree);
				foreach (var node in tree.GetRoot().DescendantNodes())
				{
					if (node is not (LiteralExpressionSyntax or BinaryExpressionSyntax or InterpolatedStringExpressionSyntax) || node.Parent is BinaryExpressionSyntax)
						continue;
					if (model.GetConstantValue(node) is { HasValue: true, Value: string value })
						found.TryAdd(value, $"{path}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
				}
			}
		}
		return found;
	}

	// The name reflection uses for a type: Ns.Outer+Inner.
	public static string MetadataName(INamedTypeSymbol type) => NameGuards.ModelName(type);

	// Whether a string names the type: its full name, its short name, or
	// either with an assembly (`"Ns.Type, Assembly-CSharp"`).
	private static string? NamedBy(INamedTypeSymbol type, Dictionary<string, string> strings)
	{
		var full = MetadataName(type);
		foreach (var (value, where) in strings)
		{
			var name = value.Split(',')[0].Trim();
			if (name == full || (name == type.Name && type.ContainingType == null && value.Contains(',')))
				return where;
		}
		return null;
	}

	private static void TypeBindings(INamedTypeSymbol type, Entry entry, Facts facts, Dictionary<string, string> testStrings, Dictionary<string, string> outsideStrings)
	{
		if (type.TypeKind == TypeKind.Enum)
			entry.Bindings.Add(Bindings.EnumNames);
		// Prefabs, scenes and assets find the class by its script file's GUID,
		// so the class keeps its file; its assembly and namespace are
		// written in every asset that uses it (m_EditorClassIdentifier).
		if (type.ContainingType == null && DerivesFrom(type, "UnityEngine.Object")
			&& type.Locations.Any(l => l.IsInSource && Path.GetFileNameWithoutExtension(l.SourceTree!.FilePath) == type.Name))
			entry.Bindings.Add(Bindings.UnityScript);
		if (facts.LevelComponents.Contains(MetadataName(type)))
			entry.Bindings.Add(Bindings.LevelComponent);
		if (NamedBy(type, testStrings) != null)
			entry.Bindings.Add(Bindings.TestString);
		else if (NamedBy(type, outsideStrings) != null)
			entry.Bindings.Add(Bindings.Reflection);
	}

	private static void MemberBindings(ISymbol symbol, Entry entry, IReadOnlyDictionary<string, CSharpCompilation> compilations, Facts facts,
		Dictionary<string, string> testStrings, Dictionary<INamedTypeSymbol, HashSet<string>> families, Dictionary<string, Entry> entries)
	{
		// An override or implementation keeps the declaration it follows.
		var followed = Followed(symbol);
		foreach (var other in followed)
		{
			var location = other.Locations.FirstOrDefault(l => l.IsInSource);
			if (location != null && Relative(facts.Root, location.SourceTree!.FilePath).StartsWith(GameFolder, StringComparison.Ordinal))
				entry.Follows ??= other.OriginalDefinition.GetDocumentationCommentId();
			else
				entry.Bindings.Add(Bindings.External);
		}
		if (symbol is IMethodSymbol { MethodKind: not MethodKind.Ordinary })
			return;
		var rename = new MemberRename(entry.Folder, entry.Id, symbol.Name + "\u0001");
		var unity = NameGuards.Unity(rename, symbol, probe: true);
		if (unity != null)
			entry.Bindings.Add(unity.StartsWith("Unity calls", StringComparison.Ordinal) ? Bindings.UnityMessage : Bindings.Serialized);
		if (facts.Guards.Serialization(symbol, compilations, facts.Root) != null)
			entry.Bindings.Add(Bindings.Serializer);
		if (!families.TryGetValue(symbol.ContainingType, out var family))
			families[symbol.ContainingType] = family = facts.Guards.Family(symbol.ContainingType, compilations);
		foreach (var check in facts.Guards.DataChecks(symbol.Name, family))
		{
			// A field Unity serializes is found in the YAML by its name: that
			// is what Serialized already says.
			var binding = Bindings.OfCheck(check);
			if (binding != Bindings.AssetYaml || !entry.Bindings.Contains(Bindings.Serialized))
				entry.Bindings.Add(binding);
		}
		// A baked level stores the level value as a prefab override of the
		// serialized field, so a member Rovio's data set keeps the level-data
		// binding even though the reader is gone: namecheck's frozen list is
		// the same set LevelInitReads checks initializers against.
		if (symbol.ContainingType is { } containing && facts.LevelDataMembers.Contains((MetadataName(containing), symbol.Name)))
			entry.Bindings.Add(Bindings.LevelData);
		if (facts.Uses.CallLookups.ContainsKey(symbol.Name))
			entry.Bindings.Add(Bindings.Reflection);
		// The calls whose names are not constants are not counted: each is
		// listed in reflection-sites.txt with where its names come from, and
		// those that reach game members by data (AnimationPlayback) are what
		// the animation binding says; level values are prefab overrides now,
		// so level-set-members.txt supplies the level-data binding. A test
		// reaches a member by a string only with its type's name too.
		if (testStrings.ContainsKey(symbol.Name) && NamedBy(symbol.ContainingType, testStrings) != null)
			entry.Bindings.Add(Bindings.TestString);
	}

	// The members symbol overrides or implements.
	private static IEnumerable<ISymbol> Followed(ISymbol symbol)
	{
		ISymbol? overridden = symbol switch
		{
			IMethodSymbol method => method.OverriddenMethod,
			IPropertySymbol property => property.OverriddenProperty,
			IEventSymbol @event => @event.OverriddenEvent,
			_ => null,
		};
		if (overridden != null)
		{
			// The declaration the chain starts from.
			var first = overridden;
			while (first is IMethodSymbol { OverriddenMethod: { } m } ) first = m;
			while (first is IPropertySymbol { OverriddenProperty: { } p }) first = p;
			while (first is IEventSymbol { OverriddenEvent: { } e }) first = e;
			yield return first;
		}
		var type = symbol.ContainingType;
		foreach (var @interface in type.AllInterfaces)
		{
			foreach (var member in @interface.GetMembers())
			{
				if (SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(member), symbol))
					yield return member;
			}
		}
	}

	private static bool DerivesFrom(INamedTypeSymbol? type, string name)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			if (current.ToDisplayString() == name)
				return true;
		}
		return false;
	}

	// The prefixes of the side-effect-free queries H5 step 4 turns into
	// properties, by name only: the step reads each body before it converts.
	private static readonly string[] QueryPrefixes = { "Is", "Has", "Get", "Can", "NumOf", "Should", "Was" };

	// Parameterless queries (`bool IsBroken()`) and the one-argument setters
	// that pair with one (`void SetX(T)` next to `T GetX()` or `T IsX()`).
	private static void Candidates(Dictionary<string, ISymbol> symbols, Dictionary<string, Entry> entries)
	{
		foreach (var (id, symbol) in symbols)
		{
			if (symbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary, IsGenericMethod: false } method || method.IsExtensionMethod)
				continue;
			var prefix = QueryPrefixes.FirstOrDefault(p => method.Name.StartsWith(p, StringComparison.Ordinal) && method.Name.Length > p.Length && char.IsUpper(method.Name[p.Length]));
			if (prefix != null && method.Parameters.Length == 0 && !method.ReturnsVoid && method.ReturnType.SpecialType != SpecialType.System_Collections_IEnumerator)
				entries[id].Candidate = "query";
			else if (method.Name.StartsWith("Set", StringComparison.Ordinal) && method.Name.Length > 3 && method.ReturnsVoid && method.Parameters.Length == 1)
			{
				var stem = method.Name[3..];
				var getter = method.ContainingType.GetMembers().OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Length == 0
					&& m.Name is var n && (n == "Get" + stem || n == "Is" + stem || n == "Has" + stem)
					&& SymbolEqualityComparer.Default.Equals(m.ReturnType, method.Parameters[0].Type));
				if (getter != null)
					entries[id].Candidate = "setter";
			}
		}
	}
}
