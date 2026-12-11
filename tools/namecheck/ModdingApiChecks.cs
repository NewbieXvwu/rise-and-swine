using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// The stable modding API (the modding public API note, step A1): the public
/// and protected members of the RiseAndSwine.Modding assembly, the serialized
/// fields of its Unity-serializable types and its enum values, one line each
/// in expected/modding-api.txt, under a first line with ModdingApi.Version.
///
/// The assembly is found by its structure, not its path: the files under the
/// folder of the .asmdef named RiseAndSwine.Modding (and of any .asmref that
/// references it), without folders that belong to another assembly. Roslyn
/// binds them against the BCL and a stub of the Unity types the API's
/// signatures use; a signature type the stub does not declare fails the
/// check instead of being recorded as an unknown name.
///
/// Three rules: the surface must match the snapshot; the snapshot's version
/// must be ModdingApi.Version's literal; and, against the merge base's
/// snapshot, the version must not go back and must be bumped as SemVer
/// says (0.x: a breaking change bumps the minor version, any other change
/// at least the patch; from 1.0: major for breaking, at least minor for any
/// other change). A breaking change is a removed line that no added line
/// relaxes; a constraint added to a declaration that already existed, or
/// one that allows less than before; an added member, base interface or
/// anything else on an interface that already existed; an added abstract
/// member of a class that already existed; or a new Obsolete(error).
/// A relaxation keeps the declaration and its other modifiers and only
/// widens the access of a member that cannot be overridden, drops `sealed`,
/// or drops constraints; removing an [Obsolete] is one too.
/// </summary>
internal static class ModdingApiChecks
{
	public const string AssemblyName = "RiseAndSwine.Modding";

	public const string SnapshotPath = "tools/namecheck/expected/modding-api.txt";

	private const string VersionType = "RiseAndSwine.Modding.ModdingApi";

	private const string VersionProperty = "Version";

	// The check's own source: a base that has it has a snapshot too.
	private const string CheckSource = "tools/namecheck/ModdingApiChecks.cs";

	private const string UpdateAdvice = "run `dotnet run --project tools/namecheck -- --update-snapshots` and bump ModdingApi.Version (tools/namecheck/README.md, \"Modding API\")";

	// Line roles. A line is "<owner kind> <owner> | <role> | <text>".
	private const string RoleType = "type";
	private const string RoleBase = "base";
	private const string RoleImplements = "implements";
	private const string RoleMember = "member";
	private const string RoleAbstract = "abstract";
	private const string RoleSerialized = "serialized";
	private const string RoleObsolete = "obsolete";
	private const string RoleObsoleteError = "obsolete-error";
	private const string RoleConstraint = "constraint";

	// The leading words of a type or member line, in the order Text and
	// Declare write them; the rest of the line is its declaration.
	private static readonly (string Word, int Rank)[] AccessWords = { ("public", 3), ("protected internal", 2), ("protected", 1) };
	private static readonly HashSet<string> ModifierWords = new(StringComparer.Ordinal)
	{
		"static", "abstract", "virtual", "override", "sealed", "readonly", "const", "volatile", "ref",
	};
	private static readonly string[] Overridable = { "virtual", "abstract", "override" };

	/// <summary>
	/// The Unity types the API's signatures and serialized fields use, and the
	/// attributes that decide what Unity serializes. Method bodies may use
	/// anything; only signatures must bind. Check new entries against the
	/// Unity scripting reference: a wrong namespace here is recorded as the
	/// type's name in the snapshot.
	/// </summary>
	private const string Stub = """
		namespace UnityEngine
		{
			public class Object { }
			public class Component : Object { }
			public sealed class GameObject : Object { }
			public class Behaviour : Component { }
			public class MonoBehaviour : Behaviour { }
			public class ScriptableObject : Object { }
			public class Motion : Object { }
			public sealed class AnimationClip : Motion { }
			public sealed class AnimationEvent { }
			public class AnimationCurve { }
			public struct Color { }
			public struct Vector2 { }
			public struct Vector3 { }
			public struct Quaternion { }
			public sealed class SerializeField : System.Attribute { }
			public sealed class SerializeReference : System.Attribute { }
			public sealed class DisallowMultipleComponent : System.Attribute { }
			public interface ISerializationCallbackReceiver { void OnBeforeSerialize(); void OnAfterDeserialize(); }
		}
		namespace UnityEngine.Serialization
		{
			public class FormerlySerializedAsAttribute : System.Attribute { public FormerlySerializedAsAttribute(string oldName) { } }
		}
		""";

	private static readonly SymbolDisplayFormat TypeName = new(
		globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
		typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
		genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
		miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

	// A declaration without its access, modifiers and constraints, which
	// Text, Declare and Constraint write themselves so that the comparison
	// can tell a relaxation from a change.
	private static readonly SymbolDisplayFormat Core = new(
		globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
		typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
		genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeVariance,
		memberOptions: SymbolDisplayMemberOptions.IncludeType | SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeConstantValue |
			SymbolDisplayMemberOptions.IncludeRef | SymbolDisplayMemberOptions.IncludeExplicitInterface,
		delegateStyle: SymbolDisplayDelegateStyle.NameAndSignature,
		extensionMethodStyle: SymbolDisplayExtensionMethodStyle.StaticMethod,
		parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName |
			SymbolDisplayParameterOptions.IncludeDefaultValue | SymbolDisplayParameterOptions.IncludeParamsRefOut |
			SymbolDisplayParameterOptions.IncludeExtensionThis | SymbolDisplayParameterOptions.IncludeModifiers,
		propertyStyle: SymbolDisplayPropertyStyle.NameOnly,
		kindOptions: SymbolDisplayKindOptions.IncludeMemberKeyword,
		miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

	public static void Run(string root, string? baseRef, bool update, List<string> problems)
	{
		var files = AssemblyFiles(root, problems);
		if (files == null)
		{
			return;
		}
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var texts = files.Select(file => (Path: file, Text: Sources.Read(file))).ToList();
		var trees = texts.Select(t => Sources.Parse(t.Text, options, t.Path)).ToList();
		var compilation = CSharpCompilation.Create("ModdingApiChecks",
			trees.Append(CSharpSyntaxTree.ParseText(Stub, options, path: "<ModdingApiStub>")),
			BclReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		var surface = Surface(root, compilation, trees.ToHashSet(), problems);

		// Every #if branch must give the same API: the snapshot describes
		// every build, and a player is built with other symbols than this.
		for (var i = 0; i < trees.Count; i++)
		{
			foreach (var symbols in PhysicsQueryChecks.SymbolSets(texts[i].Text).Where(s => s.Length > 0))
			{
				var variant = Sources.Parse(texts[i].Text, options.WithPreprocessorSymbols(symbols), texts[i].Path);
				var variantTrees = trees.Select(t => t == trees[i] ? variant : t).ToHashSet();
				var other = Surface(root, compilation.ReplaceSyntaxTree(trees[i], variant), variantTrees, new List<string>());
				if (!other.SetEquals(surface))
				{
					problems.Add($"{CodeModel.Relative(root, texts[i].Path)}: the {AssemblyName} API changes with #if ({string.Join(", ", symbols)}); keep public and protected members, serialized fields and enum values out of #if branches");
				}
			}
		}

		var version = SourceVersion(root, compilation, problems);
		var path = Path.Combine(root, SnapshotPath);
		if (update)
		{
			if (version != null)
			{
				File.WriteAllText(path, $"version {version}\n" + string.Concat(surface.Select(line => line + "\n")), new UTF8Encoding(false));
			}
			return;
		}
		if (!File.Exists(path))
		{
			problems.Add($"{SnapshotPath}: missing; {UpdateAdvice}");
			return;
		}
		if (Parse(File.ReadAllLines(path), SnapshotPath, problems) is not { } snapshot)
		{
			return;
		}
		foreach (var line in snapshot.Lines.Except(surface))
		{
			problems.Add($"{SnapshotPath}: the {AssemblyName} API no longer has \"{line}\"; {UpdateAdvice}");
		}
		foreach (var line in surface.Except(snapshot.Lines))
		{
			problems.Add($"{SnapshotPath}: the {AssemblyName} API has \"{line}\", which the snapshot does not; {UpdateAdvice}");
		}
		if (version != null && version.Value != snapshot.Version)
		{
			problems.Add($"{SnapshotPath}:1: records version {snapshot.Version} but ModdingApi.Version is {version}; {UpdateAdvice}");
		}

		// Without a snapshot in the base (the check's first commit) there is
		// no released API to compare with.
		if (version == null || baseRef == null || BaseSnapshot(root, baseRef, problems) is not { } baseFile ||
			Parse(baseFile.Lines, $"{baseRef}:{baseFile.Path}", problems) is not { } previous)
		{
			return;
		}
		CompareWithBase(previous, surface, version.Value, problems);
	}

	// The base's snapshot, under its old path when Git sees it moved here.
	// Without one the check is new and there is nothing to compare with,
	// unless the base already ran the check: then the snapshot was lost.
	private static (string Path, string[] Lines)? BaseSnapshot(string root, string baseRef, List<string> problems)
	{
		if (StyleChecks.ReadGitBaseline(root, baseRef, SnapshotPath) is { } lines)
		{
			return (SnapshotPath, lines);
		}
		var columns = StyleChecks.Git(root, "diff", "-M", "--name-status", "-z", baseRef, "--", "tools/namecheck")
			.Split('\0', StringSplitOptions.RemoveEmptyEntries);
		for (var index = 0; index < columns.Length;)
		{
			var status = columns[index++];
			var path = columns[index++];
			if (status.StartsWith('R') || status.StartsWith('C'))
			{
				if (columns[index++] == SnapshotPath && StyleChecks.ReadGitBaseline(root, baseRef, path) is { } moved)
				{
					return (path, moved);
				}
			}
		}
		if (StyleChecks.ReadGitBaseline(root, baseRef, CheckSource) != null)
		{
			problems.Add($"{SnapshotPath}: the merge base runs the modding API check but has no snapshot here, and Git sees none moved here; restore the base's snapshot (move it with `git mv`) so the version rules can compare with it");
		}
		return null;
	}

	private static void CompareWithBase(Snapshot previous, SortedSet<string> surface, ApiVersion version, List<string> problems)
	{
		if (version.CompareTo(previous.Version) < 0)
		{
			problems.Add($"{SnapshotPath}: ModdingApi.Version went back from {previous.Version} (the merge base) to {version}; a version is never reused");
			return;
		}
		var existing = previous.Lines.Select(Split).Where(line => line.Role == RoleType).Select(line => line.Owner).ToHashSet(StringComparer.Ordinal);
		var removed = previous.Lines.Except(surface).OrderBy(line => line, StringComparer.Ordinal).ToList();
		var added = surface.Except(previous.Lines).ToList();
		// Removing a deprecation or a constraint breaks nothing; a constraint
		// that changed is judged by its added line.
		var relaxations = new HashSet<string>(StringComparer.Ordinal);
		var breaking = new List<string>();
		foreach (var line in removed)
		{
			var old = Split(line);
			if (old.Role is RoleObsolete or RoleObsoleteError or RoleConstraint)
			{
				continue;
			}
			if (added.FirstOrDefault(a => !relaxations.Contains(a) && Relaxes(old, Split(a))) is { } relaxed)
			{
				relaxations.Add(relaxed);
				continue;
			}
			breaking.Add(line);
		}
		var baseDeclarations = previous.Lines.Select(Split).Where(line => line.Role is RoleMember or RoleAbstract)
			.Select(line => (line.Owner, Declared(line.Text)?.Core ?? line.Text)).ToHashSet();
		var oldConstraints = removed.Select(Split).Where(line => line.Role == RoleConstraint).Select(line => Constraint(line)).ToList();
		foreach (var line in added.Where(a => !relaxations.Contains(a)))
		{
			var item = Split(line);
			if (item.Role == RoleConstraint ? ConstraintBreaks(Constraint(item), oldConstraints, existing, baseDeclarations) : IsBreakingAddition(item, existing))
			{
				breaking.Add(line);
			}
		}
		var changed = removed.Concat(added).ToList();
		var stable = previous.Version.Major > 0;
		ApiVersion? required = null;
		string? what = null;
		if (breaking.Count > 0)
		{
			required = stable ? new ApiVersion(previous.Version.Major + 1, 0, 0) : new ApiVersion(0, previous.Version.Minor + 1, 0);
			what = "a breaking change";
		}
		else if (changed.Count > 0)
		{
			required = stable ? new ApiVersion(previous.Version.Major, previous.Version.Minor + 1, 0) : new ApiVersion(0, previous.Version.Minor, previous.Version.Patch + 1);
			what = "a change that breaks nothing";
		}
		if (required is { } needed && version.CompareTo(needed) < 0)
		{
			var lines = (breaking.Count > 0 ? breaking : changed).Take(3).Select(line => $"\"{line}\"");
			problems.Add($"{SnapshotPath}: the {AssemblyName} API has {what} since the merge base ({previous.Version}), so ModdingApi.Version must be {needed} or later, not {version}: {string.Join(", ", lines)}");
		}
	}

	// The same declaration with nothing taken away: wider access where no
	// override can depend on it, or `sealed` dropped.
	private static bool Relaxes((string Kind, string Owner, string Role, string Text) old, (string Kind, string Owner, string Role, string Text) now)
	{
		if (old.Kind != now.Kind || old.Owner != now.Owner || old.Role != now.Role || old.Role is not (RoleType or RoleMember or RoleAbstract) ||
			Declared(old.Text) is not { } before || Declared(now.Text) is not { } after || before.Core != after.Core || after.Access < before.Access)
		{
			return false;
		}
		if (after.Access > before.Access && before.Modifiers.Overlaps(Overridable))
		{
			// An override in a mod keeps the old access and stops compiling.
			return false;
		}
		return after.Modifiers.SetEquals(before.Modifiers) || after.Modifiers.SetEquals(before.Modifiers.Where(m => m != "sealed"));
	}

	/// <summary>A type or member line's access rank, modifiers and the rest of the declaration.</summary>
	private static (int Access, HashSet<string> Modifiers, string Core)? Declared(string text)
	{
		var (word, rank) = AccessWords.FirstOrDefault(a => text.StartsWith(a.Word + " ", StringComparison.Ordinal));
		if (word == null)
		{
			return null;
		}
		var modifiers = new HashSet<string>(StringComparer.Ordinal);
		var rest = text[(word.Length + 1)..];
		for (var space = rest.IndexOf(' '); space > 0 && ModifierWords.Contains(rest[..space]); space = rest.IndexOf(' '))
		{
			modifiers.Add(rest[..space]);
			rest = rest[(space + 1)..];
		}
		return (rank, modifiers, rest);
	}

	/// <summary>"[declaration ]where T : a, b": whose parameter, and its constraints.</summary>
	private static (string Owner, string Declaration, string Parameter, string[] Items) Constraint((string Kind, string Owner, string Role, string Text) line)
	{
		var at = line.Text.StartsWith("where ", StringComparison.Ordinal) ? 0 : line.Text.LastIndexOf(" where ", StringComparison.Ordinal) + 1;
		var clause = line.Text[(at + "where ".Length)..];
		var colon = clause.IndexOf(" : ", StringComparison.Ordinal);
		return (line.Owner, line.Text[..Math.Max(at - 1, 0)], clause[..colon], SplitTopLevel(clause[(colon + 3)..]));
	}

	// A constraint that allows less than the base's breaks callers; a new
	// one on a declaration the base had breaks them too.
	private static bool ConstraintBreaks((string Owner, string Declaration, string Parameter, string[] Items) constraint,
		List<(string Owner, string Declaration, string Parameter, string[] Items)> old, HashSet<string> existing, HashSet<(string, string)> baseDeclarations)
	{
		var before = old.FirstOrDefault(o => o.Owner == constraint.Owner && o.Declaration == constraint.Declaration && o.Parameter == constraint.Parameter);
		if (before.Items != null)
		{
			return !constraint.Items.All(before.Items.Contains);
		}
		return constraint.Declaration.Length == 0 ? existing.Contains(constraint.Owner) : baseDeclarations.Contains((constraint.Owner, constraint.Declaration));
	}

	// "a, B<C, D>, new()" → a | B<C, D> | new()
	private static string[] SplitTopLevel(string text)
	{
		var items = new List<string>();
		var depth = 0;
		var start = 0;
		for (var i = 0; i < text.Length; i++)
		{
			depth += text[i] is '<' or '(' or '[' ? 1 : text[i] is '>' or ')' or ']' ? -1 : 0;
			if (depth == 0 && text[i] == ',' && i + 1 < text.Length && text[i + 1] == ' ')
			{
				items.Add(text[start..i]);
				start = i + 2;
			}
		}
		items.Add(text[start..]);
		return items.ToArray();
	}

	private static bool IsBreakingAddition((string Kind, string Owner, string Role, string Text) line, HashSet<string> existing) =>
		line.Role == RoleObsoleteError ||
		(existing.Contains(line.Owner) && line.Role != RoleSerialized && line.Role != RoleObsolete &&
			(line.Kind == "interface" || line.Role == RoleAbstract));

	private static (string Kind, string Owner, string Role, string Text) Split(string line)
	{
		var parts = line.Split(" | ", 3);
		var head = parts[0].Split(' ', 2);
		return (head[0], head.Length > 1 ? head[1] : "", parts.Length > 1 ? parts[1] : "", parts.Length > 2 ? parts[2] : "");
	}

	private sealed record Snapshot(ApiVersion Version, HashSet<string> Lines);

	private static Snapshot? Parse(IEnumerable<string> raw, string file, List<string> problems)
	{
		var lines = raw.Select(line => line.TrimEnd()).Where(line => line.Length > 0).ToList();
		if (lines.Count == 0 || !lines[0].StartsWith("version ", StringComparison.Ordinal) ||
			ApiVersion.Parse(lines[0]["version ".Length..]) is not { } version)
		{
			problems.Add($"{file}:1: the first line must be \"version <major>.<minor>.<patch>\"; {UpdateAdvice}");
			return null;
		}
		var set = new HashSet<string>(StringComparer.Ordinal);
		foreach (var line in lines.Skip(1))
		{
			if (Split(line) is not { Kind.Length: > 0, Owner.Length: > 0, Role.Length: > 0 } || !set.Add(line))
			{
				problems.Add($"{file}: invalid or duplicate line: {line}");
			}
		}
		return new Snapshot(version, set);
	}

	/// <summary>The literal ModdingApi.Version returns, read from its syntax.</summary>
	private static ApiVersion? SourceVersion(string root, Compilation compilation, List<string> problems)
	{
		var property = compilation.GetTypeByMetadataName(VersionType)?.GetMembers(VersionProperty).OfType<IPropertySymbol>().SingleOrDefault();
		if (property is not { IsStatic: true, DeclaredAccessibility: Accessibility.Public, Type.SpecialType: SpecialType.System_String } ||
			property.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax() is not PropertyDeclarationSyntax declaration)
		{
			problems.Add($"{AssemblyName}: no public static string property {VersionType}.{VersionProperty}; the API snapshot reads the version from it");
			return null;
		}
		var getter = declaration.AccessorList?.Accessors.SingleOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
		var expression = declaration.ExpressionBody?.Expression ?? getter?.ExpressionBody?.Expression ??
			(getter?.Body?.Statements is [ReturnStatementSyntax ret] ? ret.Expression : null);
		var location = $"{CodeModel.Relative(root, declaration.SyntaxTree.FilePath)}:{declaration.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
		if (expression is not LiteralExpressionSyntax literal || !literal.IsKind(SyntaxKind.StringLiteralExpression))
		{
			problems.Add($"{location}: {VersionType}.{VersionProperty} must return a string literal \"<major>.<minor>.<patch>\"; the API snapshot reads it from the syntax");
			return null;
		}
		if (ApiVersion.Parse(literal.Token.ValueText) is not { } version)
		{
			problems.Add($"{location}: {VersionType}.{VersionProperty} is \"{literal.Token.ValueText}\", not \"<major>.<minor>.<patch>\"");
			return null;
		}
		return version;
	}

	/// <summary>The .cs files of the RiseAndSwine.Modding assembly, or null.</summary>
	internal static List<string>? AssemblyFiles(string root, List<string> problems)
	{
		var assets = Path.Combine(root, "Assets");
		var definitions = Directory.Exists(assets)
			? Directory.EnumerateFiles(assets, "*.*", SearchOption.AllDirectories)
				.Where(path => path.EndsWith(".asmdef", StringComparison.Ordinal) || path.EndsWith(".asmref", StringComparison.Ordinal))
				.ToList()
			: new List<string>();
		var ours = definitions.Where(path => path.EndsWith(".asmdef", StringComparison.Ordinal) && JsonString(path, "name", problems) == AssemblyName).ToList();
		if (ours.Count != 1)
		{
			problems.Add($"Assets: {ours.Count} assembly definitions are named {AssemblyName}; the modding API snapshot needs exactly one");
			return null;
		}
		var guid = File.Exists(ours[0] + ".meta")
			? File.ReadLines(ours[0] + ".meta").FirstOrDefault(line => line.StartsWith("guid: ", StringComparison.Ordinal))?[6..].Trim()
			: null;
		var roots = definitions
			.Where(path => path == ours[0] || (path.EndsWith(".asmref", StringComparison.Ordinal) &&
				JsonString(path, "reference", problems) is { } reference &&
				(reference == AssemblyName || (guid != null && string.Equals(reference, "GUID:" + guid, StringComparison.OrdinalIgnoreCase)))))
			.Select(path => Path.GetDirectoryName(path)!)
			.ToHashSet(StringComparer.Ordinal);
		var owners = definitions.Select(path => Path.GetDirectoryName(path)!).ToHashSet(StringComparer.Ordinal);
		return roots
			.SelectMany(directory => Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
			.Where(file => roots.Contains(Owner(Path.GetDirectoryName(file)!, owners)))
			.Distinct(StringComparer.Ordinal)
			.OrderBy(file => file, StringComparer.Ordinal)
			.ToList();
	}

	// The nearest folder at or above this one with an assembly definition or reference.
	private static string Owner(string directory, HashSet<string> owners)
	{
		for (var current = directory; current != null; current = Path.GetDirectoryName(current))
		{
			if (owners.Contains(current))
			{
				return current;
			}
		}
		return "";
	}

	private static string? JsonString(string path, string property, List<string> problems)
	{
		try
		{
			using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
			return document.RootElement.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
		}
		catch (JsonException e)
		{
			problems.Add($"{path}: not valid JSON ({e.Message})");
			return null;
		}
	}

	private static IEnumerable<MetadataReference> BclReferences()
	{
		var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
		return new[] { "System.Private.CoreLib.dll", "System.Runtime.dll", "System.Collections.dll", "System.Linq.dll" }
			.Select(file => MetadataReference.CreateFromFile(Path.Combine(runtime, file)));
	}

	/// <summary>Every line of the API, sorted ordinally.</summary>
	private static SortedSet<string> Surface(string root, Compilation compilation, HashSet<SyntaxTree> trees, List<string> problems)
	{
		var lines = new SortedSet<string>(StringComparer.Ordinal);
		var unresolved = new SortedSet<string>(StringComparer.Ordinal);
		var types = AllTypes(compilation.Assembly.GlobalNamespace)
			.Where(type => type.DeclaringSyntaxReferences.Any(reference => trees.Contains(reference.SyntaxTree)))
			.ToList();
		void Need(ITypeSymbol? type, ISymbol where)
		{
			if (type != null && Unresolved(type) is { } name)
			{
				var location = where.Locations.FirstOrDefault(l => l.IsInSource);
				var at = location == null ? AssemblyName : $"{CodeModel.Relative(root, location.SourceTree!.FilePath)}:{location.GetLineSpan().StartLinePosition.Line + 1}";
				unresolved.Add($"{at}: {name} in the {AssemblyName} API does not resolve; fix the name, or declare the Unity type in the stub in tools/namecheck/{nameof(ModdingApiChecks)}.cs (with its namespace from the Unity scripting reference)");
			}
		}

		foreach (var type in types.Where(IsVisible))
		{
			var kind = Kind(type);
			var owner = type.ToDisplayString(TypeName);
			void Add(string role, string text) => lines.Add($"{kind} {owner} | {role} | {text}");

			var declaration = Declare(type);
			Add(RoleType, declaration);
			AddObsolete(type, declaration, Add);
			foreach (var parameter in type.TypeParameters)
			{
				parameter.ConstraintTypes.ToList().ForEach(constraint => Need(constraint, type));
				if (Constraint(parameter) is { } constraint)
				{
					Add(RoleConstraint, constraint);
				}
			}
			if (type.TypeKind == TypeKind.Enum)
			{
				Add(RoleBase, type.EnumUnderlyingType!.ToDisplayString(TypeName));
				foreach (var field in type.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue))
				{
					Add(RoleMember, EnumValue(field));
					AddObsolete(field, EnumValue(field), Add);
				}
				continue;
			}
			if (type.TypeKind == TypeKind.Delegate)
			{
				Need(type.DelegateInvokeMethod!.ReturnType, type);
				type.DelegateInvokeMethod.Parameters.ToList().ForEach(p => Need(p.Type, type));
				continue;
			}
			if (type.TypeKind == TypeKind.Class && type.BaseType is { SpecialType: not SpecialType.System_Object } baseType)
			{
				Need(baseType, type);
				Add(RoleBase, baseType.ToDisplayString(TypeName));
			}
			foreach (var implemented in type.Interfaces)
			{
				Need(implemented, type);
				Add(RoleImplements, implemented.ToDisplayString(TypeName));
			}
			// <Clone>$ and other compiler names cannot be called from C#.
			foreach (var member in type.GetMembers().Where(m => m is not INamedTypeSymbol && IsVisibleAccess(m.DeclaredAccessibility) && !m.Name.StartsWith('<')))
			{
				if (Text(member, Need) is not { } text)
				{
					continue;
				}
				Add(member.IsAbstract && type.TypeKind == TypeKind.Class ? RoleAbstract : RoleMember, text);
				AddObsolete(member, text, Add);
				if (member is IMethodSymbol { IsGenericMethod: true } generic)
				{
					foreach (var parameter in generic.TypeParameters)
					{
						if (Constraint(parameter) is { } constraint)
						{
							Add(RoleConstraint, generic.ToDisplayString(Core) + " " + constraint);
						}
					}
				}
			}
		}

		// Serialized fields: from every visible Unity-serializable type through
		// the types its serialized fields store inline, private ones included.
		var sources = types.ToHashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
		var queue = new Queue<INamedTypeSymbol>(types.Where(type => IsVisible(type) && IsSerializable(type)));
		var seen = new HashSet<INamedTypeSymbol>(queue, SymbolEqualityComparer.Default);
		while (queue.Count > 0)
		{
			var type = queue.Dequeue();
			var kind = Kind(type);
			var owner = type.ToDisplayString(TypeName);
			void Visit(ITypeSymbol stored)
			{
				if (Element(stored) is INamedTypeSymbol named && sources.Contains(named.OriginalDefinition) &&
					(IsSerializable(named) || named.TypeKind == TypeKind.Enum) && seen.Add(named))
				{
					queue.Enqueue(named);
				}
			}
			if (type.TypeKind == TypeKind.Enum)
			{
				// An enum only a serialized field uses: assets store its values.
				if (!IsVisible(type))
				{
					foreach (var field in type.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue))
					{
						lines.Add($"{kind} {owner} | {RoleSerialized} | {EnumValue(field)}");
					}
				}
				continue;
			}
			if (type.BaseType != null)
			{
				Visit(type.BaseType);
			}
			foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
			{
				var attributes = field.GetAttributes();
				if (field.IsStatic || field.IsConst)
				{
					continue;
				}
				foreach (var attribute in attributes.Where(a => a.AttributeClass is null or IErrorTypeSymbol))
				{
					unresolved.Add($"{Where(root, field)}: the attribute {attribute.AttributeClass?.Name ?? "?"} on a field of {owner} does not resolve, so the API snapshot cannot tell whether Unity serializes the field; declare it in the Unity stub in tools/namecheck/{nameof(ModdingApiChecks)}.cs");
				}
				var reference = attributes.Any(a => a.AttributeClass?.ToDisplayString() == "UnityEngine.SerializeReference");
				var serializeField = reference || attributes.Any(a => a.AttributeClass?.ToDisplayString() == "UnityEngine.SerializeField");
				var nonSerialized = attributes.Any(a => a.AttributeClass?.ToDisplayString() == "System.NonSerializedAttribute");
				if (!ModelField.IsSerialized(field.IsStatic, field.IsConst, field.IsReadOnly, nonSerialized,
						field.DeclaredAccessibility == Accessibility.Public, serializeField))
				{
					continue;
				}
				Need(field.Type, field);
				// [SerializeReference] stores the field another way than by value.
				lines.Add($"{kind} {owner} | {RoleSerialized} | {field.Name}: {field.Type.ToDisplayString(TypeName)}{(reference ? " [SerializeReference]" : "")}");
				Visit(field.Type);
			}
		}
		problems.AddRange(unresolved);
		return lines;
	}

	private static string Where(string root, ISymbol symbol)
	{
		var location = symbol.Locations.FirstOrDefault(l => l.IsInSource);
		return location == null ? AssemblyName : $"{CodeModel.Relative(root, location.SourceTree!.FilePath)}:{location.GetLineSpan().StartLinePosition.Line + 1}";
	}

	private static void AddObsolete(ISymbol symbol, string text, Action<string, string> add)
	{
		var obsolete = symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute");
		if (obsolete != null)
		{
			var error = obsolete.ConstructorArguments.Length > 1 && obsolete.ConstructorArguments[1].Value is true;
			add(error ? RoleObsoleteError : RoleObsolete, text);
		}
	}

	/// <summary>A member's line text, or null for members that are part of another line.</summary>
	private static string? Text(ISymbol member, Action<ITypeSymbol?, ISymbol> need)
	{
		string Line(string core) => string.Join(" ", Modifiers(member).Prepend(Access(member.DeclaredAccessibility)).Append(core));
		switch (member)
		{
			case IMethodSymbol method:
				if (method.MethodKind is MethodKind.PropertyGet or MethodKind.PropertySet or MethodKind.EventAdd or MethodKind.EventRemove
					or MethodKind.EventRaise or MethodKind.StaticConstructor or MethodKind.Destructor)
				{
					return null;
				}
				need(method.ReturnType, method);
				method.Parameters.ToList().ForEach(p => need(p.Type, method));
				method.TypeParameters.SelectMany(p => p.ConstraintTypes).ToList().ForEach(t => need(t, method));
				return Line(method.ToDisplayString(Core));
			case IPropertySymbol property:
				need(property.Type, property);
				property.Parameters.ToList().ForEach(p => need(p.Type, property));
				return Line(property.ToDisplayString(Core) + " " + Accessors(property));
			case IFieldSymbol field:
				need(field.Type, field);
				return Line(field.ToDisplayString(Core));
			case IEventSymbol @event:
				need(@event.Type, @event);
				return Line(@event.ToDisplayString(Core));
			default:
				return Line(member.ToDisplayString(Core));
		}
	}

	// In this order, which Declared reads back. An interface member is
	// abstract without saying so; a const is static without saying so.
	private static IEnumerable<string> Modifiers(ISymbol member)
	{
		if (member is IFieldSymbol { IsConst: true })
		{
			yield return "const";
			yield break;
		}
		if (member.IsStatic)
		{
			yield return "static";
		}
		if (member.IsAbstract && (member.ContainingType.TypeKind != TypeKind.Interface || member.IsStatic))
		{
			yield return "abstract";
		}
		if (member.IsVirtual)
		{
			yield return "virtual";
		}
		if (member.IsOverride)
		{
			yield return "override";
		}
		if (member.IsSealed)
		{
			yield return "sealed";
		}
		// Roslyn writes a readonly method or property itself, after these.
		if (member is IFieldSymbol { IsReadOnly: true })
		{
			yield return "readonly";
		}
		if (member is IFieldSymbol { IsVolatile: true })
		{
			yield return "volatile";
		}
	}

	/// <summary>"where T : class, I, new()", or null for an unconstrained parameter.</summary>
	private static string? Constraint(ITypeParameterSymbol parameter)
	{
		var items = new List<string>();
		if (parameter.HasReferenceTypeConstraint)
		{
			items.Add("class");
		}
		if (parameter.HasUnmanagedTypeConstraint)
		{
			items.Add("unmanaged");
		}
		else if (parameter.HasValueTypeConstraint)
		{
			items.Add("struct");
		}
		if (parameter.HasNotNullConstraint)
		{
			items.Add("notnull");
		}
		items.AddRange(parameter.ConstraintTypes.Select(type => type.ToDisplayString(TypeName)));
		if (parameter.HasConstructorConstraint)
		{
			items.Add("new()");
		}
		return items.Count == 0 ? null : $"where {parameter.Name} : {string.Join(", ", items)}";
	}

	// "{ get; protected set; }": only the accessors a mod can call, with
	// their own access when it differs from the property's.
	private static string Accessors(IPropertySymbol property)
	{
		var parts = new List<string>();
		void Add(IMethodSymbol? accessor, string keyword)
		{
			if (accessor == null || !IsVisibleAccess(accessor.DeclaredAccessibility))
			{
				return;
			}
			var access = accessor.DeclaredAccessibility == property.DeclaredAccessibility ? "" : Access(accessor.DeclaredAccessibility) + " ";
			parts.Add($"{access}{keyword};");
		}
		Add(property.GetMethod, "get");
		Add(property.SetMethod, property.SetMethod?.IsInitOnly == true ? "init" : "set");
		return "{ " + string.Join(" ", parts) + " }";
	}

	// "public sealed class N<T>": Roslyn leaves out a type's access and
	// modifiers; its constraints have lines of their own.
	private static string Declare(INamedTypeSymbol type)
	{
		var modifiers = new List<string> { Access(type.DeclaredAccessibility) };
		if (type.TypeKind == TypeKind.Class)
		{
			modifiers.Add(type.IsStatic ? "static" : type.IsAbstract ? "abstract" : type.IsSealed ? "sealed" : "");
		}
		else if (type.TypeKind == TypeKind.Struct)
		{
			modifiers.Add(type.IsReadOnly ? "readonly" : "");
			modifiers.Add(type.IsRefLikeType ? "ref" : "");
		}
		var keyword = type.TypeKind switch
		{
			TypeKind.Delegate => "",
			_ when type.IsRecord => type.TypeKind == TypeKind.Struct ? "record struct" : "record",
			_ => Kind(type),
		};
		return string.Join(" ", modifiers.Append(keyword).Append(type.ToDisplayString(Core.WithKindOptions(type.TypeKind == TypeKind.Delegate ? SymbolDisplayKindOptions.IncludeTypeKeyword : SymbolDisplayKindOptions.None)))
			.Where(part => part.Length > 0));
	}

	private static string Access(Accessibility accessibility) => accessibility switch
	{
		Accessibility.Public => "public",
		Accessibility.Protected => "protected",
		Accessibility.ProtectedOrInternal => "protected internal",
		_ => accessibility.ToString().ToLowerInvariant(),
	};

	private static string EnumValue(IFieldSymbol field) =>
		$"{field.Name} = {Convert.ToString(field.ConstantValue, CultureInfo.InvariantCulture)}";

	private static string Kind(INamedTypeSymbol type) => type.TypeKind switch
	{
		TypeKind.Interface => "interface",
		TypeKind.Struct => "struct",
		TypeKind.Enum => "enum",
		TypeKind.Delegate => "delegate",
		_ => "class",
	};

	private static bool IsVisibleAccess(Accessibility accessibility) =>
		accessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal;

	/// <summary>A type a mod can name: public, or protected inside a visible type.</summary>
	private static bool IsVisible(INamedTypeSymbol type) =>
		IsVisibleAccess(type.DeclaredAccessibility) && (type.ContainingType == null || IsVisible(type.ContainingType));

	/// <summary>A MonoBehaviour or ScriptableObject script, or a [Serializable] class or struct.</summary>
	private static bool IsSerializable(INamedTypeSymbol type)
	{
		if (type.IsSerializable && type.TypeKind is TypeKind.Class or TypeKind.Struct)
		{
			return true;
		}
		for (var current = type.BaseType; current != null; current = current.BaseType)
		{
			if (current.ToDisplayString() is "UnityEngine.MonoBehaviour" or "UnityEngine.ScriptableObject")
			{
				return true;
			}
		}
		return false;
	}

	// The type a field stores per element: T for T[] and List<T>.
	private static ITypeSymbol Element(ITypeSymbol type) => type switch
	{
		IArrayTypeSymbol array => Element(array.ElementType),
		INamedTypeSymbol { IsGenericType: true } named when named.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.List<T>" => Element(named.TypeArguments[0]),
		_ => type,
	};

	private static string? Unresolved(ITypeSymbol type) => type switch
	{
		IErrorTypeSymbol error => error.ToDisplayString(),
		IArrayTypeSymbol array => Unresolved(array.ElementType),
		IPointerTypeSymbol pointer => Unresolved(pointer.PointedAtType),
		INamedTypeSymbol named => named.TypeArguments.Select(Unresolved).FirstOrDefault(name => name != null) ??
			(named.ContainingType is { } containing ? Unresolved(containing) : null),
		_ => null,
	};

	private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns) =>
		ns.GetTypeMembers().SelectMany(Nested).Concat(ns.GetNamespaceMembers().SelectMany(AllTypes));

	private static IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol type) =>
		type.GetTypeMembers().SelectMany(Nested).Prepend(type);

	internal readonly record struct ApiVersion(int Major, int Minor, int Patch) : IComparable<ApiVersion>
	{
		public static ApiVersion? Parse(string text)
		{
			var parts = text.Split('.');
			if (parts.Length != 3 || parts.Any(p => p.Length == 0 || (p.Length > 1 && p[0] == '0') || !p.All(char.IsAsciiDigit)) ||
				!parts.All(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
			{
				return null;
			}
			var numbers = parts.Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
			return new ApiVersion(numbers[0], numbers[1], numbers[2]);
		}

		public int CompareTo(ApiVersion other) =>
			Major != other.Major ? Major.CompareTo(other.Major) : Minor != other.Minor ? Minor.CompareTo(other.Minor) : Patch.CompareTo(other.Patch);

		public override string ToString() => $"{Major}.{Minor}.{Patch}";
	}
}
