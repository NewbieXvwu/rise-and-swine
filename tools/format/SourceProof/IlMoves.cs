using System.Text.Json;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using BindingFlags = System.Reflection.BindingFlags;

namespace SourceProof;

// The IL comparison for a slice that moves members of one type (the owner)
// into plain helper types the owner holds in a field (H5 3c, the Contraption
// composition note): the base is changed in memory into what the head must
// be if the slice moved code and nothing else, then both builds are dumped
// and must be identical. The head is dumped as it is.
//
// The plan (Load) names the owner, and for each helper its type, the owner
// field that holds it, its source file, the fields, methods and nested types
// that move into it, which moved methods keep a forwarder on the owner, and
// the owner state each moved method is now given as extra parameters
// ("append": "this" for the owner itself, or the name of an owner field that
// stays). In the base:
//
// - moved fields, methods and nested types become the helper's, with the
//   access the plan gives; the helper gets a constructor made of the moved
//   fields' initializers (each must only allocate: constants, arrays, an
//   empty corlib List, Dictionary, HashSet, Queue or Stack, or `new` of a
//   class of the assembly with no static constructor whose constructor only
//   allocates too), in the head's field order, and the owner's constructor
//   creates the helper where the head declares its field, instead of running
//   those initializers;
// - a moved field the plan gives a property is read and written through it
//   (`get_P` is `ldarg.0; ldfld F; ret`) from outside the helper;
// - a moved method keeps its body; inside it, `this` is the helper when it
//   is the receiver of a moved member (or stored in a moved closure), an
//   appended field's read `ldarg.0; ldfld G` becomes that parameter, and any
//   other use of `this` becomes the appended owner (a `call` on it becomes
//   `callvirt`); anything else is refused;
// - a forwarder is `ldarg.0; ldfld helper; ldarg.1..n; appended; callvirt;
//   ret` with the moved method's old declaration;
// - in the owner and the helpers, a use of a moved member through the owner
//   `x` becomes a use through `x.helper` (`ldfld helper` right after the
//   instruction that loads `x`; `this.F op= v` becomes the compiler's
//   `dup` form), and a call passes the appended state after its arguments;
//   elsewhere a call keeps going to the forwarder where there is one;
// - compiler-generated closures, iterators, lambdas and the lambda caches of
//   `<>c` that only moved methods use move with them, their `<>4__this`
//   typed as the helper; one also used by code that stays is refused;
// - Unity's MonoScript table loses the moved nested types from the owner's
//   file and gains a row for each helper file.
//
// Methods of the owner and the helpers, and every other method the rewrite
// changed, are dumped in the normalized form (IlProof.NormalizedBody);
// everything else is dumped as in a plain comparison. Generated names are
// compared without their method ordinals (GeneratedNames), since moving
// methods renumbers them. Other assemblies are changed the same way through
// their references to the owner.
//
// A moved method is given an appended field's value when it is called, where
// it used to read the field at the point of use. A read is accepted only in a
// method with no exception handler, and only when no path from the method's
// entry to it passes an instruction that may run other code (a call, `new`, a
// static field, `box` or a function pointer of a type or module with a static
// constructor) or store to the field or through an address. Nothing outside
// the method is modelled: another thread or a finalizer may write the field
// between the caller's read and the method's, which the proof assumes away,
// and a readonly field is no exception (reflection writes those too). The
// summary lists each read. A moved method that must read an owner field later
// takes the owner ("this") instead and reads the field live, where and as
// often as the original did; the plan's ownerFields may give that field
// another non-public access so the helper can reach it. A string that names a
// moved member (a lookup by name) is refused unless the plan lists it. A
// listed lookup is checked only in a build that has its declaring type: an
// Editor-only test support is in neither a player's base nor its head, so its
// entries say nothing about that build. compare_il.py refuses one that no
// compared build has the type of (see --lookups-report).
internal static class IlMoves
{
	public sealed record Plan(string Assembly, string Owner, List<Helper> Helpers, List<Lookup> Lookups, List<OwnerField> OwnerFields)
	{
		// Statics moved by the H3g-2 tool plan: a reset method split into one
		// reset per target, and dead members the head deleted.
		public List<Reset> Resets { get; init; } = new();

		public List<Deleted> Delete { get; init; } = new();
	}

	public sealed record Helper(string Type, string Field, string File, List<FieldMove> Fields, List<MethodMove> Methods, List<NestedMove> NestedTypes,
		List<StaticMove>? Statics = null);

	public sealed record StaticMove(string Kind, string Old, string New, string? Access, bool EditorOnly = false);

	public sealed record Reset(string Old, List<string> Targets);

	// A static member the head deleted, named by the documentation ID the plan
	// and MoveStatics share: `M:`, `F:`, `P:` or `E:`, with the owner's
	// namespace, an optional method generic arity and optional parameters.
	// `Id` is normalized so a parameterless method's `()` and its absence match.
	public sealed record Deleted(string Id, char Kind, string Name, int Arity);

	public sealed record FieldMove(string Name, string? Access, bool Readonly, string? Property, bool Setter, string? PropertyAccess);

	public sealed record MethodMove(string Member, bool Forwarder, List<string> Append, string? Access);

	public sealed record NestedMove(string Name, string? Access);

	// Only owned helpers can keep a reviewed string.
	public sealed record Lookup(string Method, string Text);

	// An owner field that stays, with the access the head gives it so that a
	// moved method can read it through the appended owner.
	public sealed record OwnerField(string Name, string Access);

	// A plan that does not parse or names something malformed (Program
	// reports it as a plan error, not an internal one).
	public sealed class PlanException : ArgumentException
	{
		public PlanException(string message) : base(message) { }
	}

	private static readonly HashSet<string> Accesses = new(StringComparer.Ordinal)
		{ "private", "internal", "protected", "public", "protected internal", "private protected" };

	// `Name(Type,Type)`, with the calling convention after a space when it
	// is not the default (IlMoves.Key).
	private static readonly Regex MemberShape = new(@"^[^\s(),]+\([^()]*\)( [A-Za-z]+)?$");

	public static Plan Load(string path)
	{
		try
		{
			return LoadPlan(path);
		}
		catch (Exception e) when (e is ArgumentException or JsonException or KeyNotFoundException or InvalidOperationException or IOException && e is not PlanException)
		{
			throw new PlanException($"{path}: {e.Message}");
		}
	}

	private static string? AccessText(JsonElement element, string key, string where) =>
		OptionalText(element, key) is not { } access ? null
		: Accesses.Contains(access) ? access
		: throw new ArgumentException($"{where}: \"{key}\" is \"{access}\", not one of {string.Join(", ", Accesses.Select(a => "\"" + a + "\""))}");

	private static Plan LoadPlan(string path)
	{
		using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
		{
			CommentHandling = JsonCommentHandling.Skip,
			AllowTrailingCommas = true,
		});
		var root = document.RootElement;
		// newTypes and moves belong to tools/format/MoveStatics, which reads the
		// same plan; the proof reads owner, helpers, resets and delete.
		Keys(root, "plan", "assembly", "owner", "helpers", "lookups", "ownerFields", "newTypes", "moves", "resets", "delete");
		var helpers = new List<Helper>();
		foreach (var h in Array(root, "helpers", "plan"))
		{
			var where = "helper " + (h.TryGetProperty("type", out var t) ? t.ToString() : "?");
			if (h.TryGetProperty("statics", out _))
			{
				Keys(h, where, "type", "file", "statics");
				var moves = Array(h, "statics", where).Select(m =>
				{
					Keys(m, where, "kind", "old", "new", "access", "editorOnly");
					var kind = Text(m, "kind", where);
					var access = AccessText(m, "access", where);
					if (kind is not ("field" or "property" or "method") || access is not (null or "private" or "internal" or "public"))
						throw new ArgumentException($"{where}: unsupported static member kind or access");
					return new StaticMove(kind, Text(m, "old", where), Text(m, "new", where), access, Flag(m, "editorOnly"));
				}).ToList();
				if (moves.Count == 0)
					throw new ArgumentException($"{where}: no static members");
				helpers.Add(new Helper(Text(h, "type", where), "", OptionalText(h, "file") ?? "", new(), new(), new(), moves));
				continue;
			}
			Keys(h, where, "type", "field", "file", "fields", "methods", "nestedTypes");
			var fields = Array(h, "fields", where, optional: true).Select(f =>
			{
				Keys(f, where + " field", "name", "access", "readonly", "property", "setter", "propertyAccess");
				return new FieldMove(Text(f, "name", where), AccessText(f, "access", where), Flag(f, "readonly"), OptionalText(f, "property"),
					Flag(f, "setter"), AccessText(f, "propertyAccess", where));
			}).ToList();
			var methods = Array(h, "methods", where, optional: true).Select(m =>
			{
				Keys(m, where + " method", "member", "forwarder", "append", "access");
				var append = Array(m, "append", where, optional: true).Select(a => a.ValueKind == JsonValueKind.String && a.GetString() is { Length: > 0 } s
					? s : throw new ArgumentException($"{where}: an append entry is not a name")).ToList();
				var member = Text(m, "member", where);
				if (!MemberShape.IsMatch(member))
					throw new ArgumentException($"{where}: method \"{member}\" is not Name(Type,...), with the calling convention after a space when it is not the default");
				return new MethodMove(member, Flag(m, "forwarder"), append, AccessText(m, "access", where));
			}).ToList();
			var nested = Array(h, "nestedTypes", where, optional: true).Select(n =>
			{
				Keys(n, where + " nested type", "name", "access");
				return new NestedMove(Text(n, "name", where), AccessText(n, "access", where));
			}).ToList();
			helpers.Add(new Helper(Text(h, "type", where), Text(h, "field", where), Text(h, "file", where), fields, methods, nested));
		}
		if (helpers.Count == 0)
			throw new ArgumentException($"{path}: the plan moves nothing");
		foreach (var duplicate in helpers.SelectMany(h => h.Fields.Select(f => "field " + f.Name).Concat(h.Methods.Select(m => "method " + m.Member))
			.Concat(h.NestedTypes.Select(n => "nested type " + n.Name)).Append(h.Statics == null ? "helper field " + h.Field : "target " + h.Type)).GroupBy(n => n).Where(g => g.Count() > 1))
			throw new ArgumentException($"{path}: {duplicate.Key} is planned twice");
		if (helpers.Any(h => h.Statics != null) && root.TryGetProperty("lookups", out _))
			throw new ArgumentException("static moves do not allow lookups");
		var lookups = Array(root, "lookups", "plan", optional: true).Select(l =>
		{
			Keys(l, "plan lookup", "method", "string");
			return new Lookup(Text(l, "method", "plan lookup"), Text(l, "string", "plan lookup"));
		}).ToList();
		var ownerFields = Array(root, "ownerFields", "plan", optional: true).Select(f =>
		{
			Keys(f, "plan owner field", "name", "access");
			return new OwnerField(Text(f, "name", "plan owner field"), AccessText(f, "access", "plan owner field") ?? throw new ArgumentException("plan owner field: no \"access\""));
		}).ToList();
		if (helpers.Any(h => h.Statics != null) && (helpers.Any(h => h.Statics == null) || ownerFields.Count != 0))
			throw new ArgumentException("static moves require a separate plan without ownerFields");
		var owner = Text(root, "owner", "plan");
		var resets = Array(root, "resets", "plan", optional: true).Select(r =>
		{
			Keys(r, "plan reset", "old", "targets");
			var targets = Array(r, "targets", "plan reset").Select(t => t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 } name
				? name : throw new ArgumentException("plan reset: a target is not a name")).ToList();
			if (targets.Count == 0)
				throw new ArgumentException("plan reset: no targets");
			return new Reset(Text(r, "old", "plan reset"), targets);
		}).ToList();
		if (resets.Count > 0 && helpers[0].Statics == null)
			throw new ArgumentException("plan reset: only a static move plan splits a reset");
		foreach (var reset in resets)
			foreach (var target in reset.Targets.Where(t => helpers.All(h => h.Type != t)))
				throw new ArgumentException($"plan reset: {target} is not a target of the plan");
		var delete = Array(root, "delete", "plan", optional: true).Select(d => DeletedMember(d, owner)).ToList();
		if (delete.Count > 0 && helpers[0].Statics == null)
			throw new ArgumentException("plan delete: only a static move plan deletes members");
		return new Plan(Text(root, "assembly", "plan"), owner, helpers, lookups, ownerFields)
		{
			Resets = resets,
			Delete = delete,
		};
	}

	// The forms MoveStatics passes to DocumentationCommentId: a method with an
	// optional parameter list and generic arity, a field, a property with an
	// optional indexer parameter list, or an event. Roslyn accepts a
	// parameterless method with or without `()`, so the proof does too.
	private static Deleted DeletedMember(JsonElement element, string owner)
	{
		if (element.ValueKind != JsonValueKind.String || element.GetString() is not { Length: > 0 } id)
			throw new ArgumentException("plan delete: an entry is not a documentation ID");
		var kind = id[0];
		if (kind is not ('M' or 'F' or 'P' or 'E') || id.Length < 3 || id[1] != ':')
			throw new ArgumentException($"plan delete: {id} is not a member documentation ID (M:, F:, P: or E:)");
		var prefix = $"{kind}:{owner.Replace('/', '.')}.";
		if (!id.StartsWith(prefix, StringComparison.Ordinal))
			throw new ArgumentException($"plan delete: {id} is not a member of {owner}");
		var rest = id[prefix.Length..];
		var open = rest.IndexOf('(');
		if (open >= 0 && (!rest.EndsWith(')') || open == rest.Length - 1 || rest.IndexOf('(', open + 1) >= 0))
			throw new ArgumentException($"plan delete: {id} does not end with its parameter list");
		var plain = open < 0 ? rest : rest[..open];
		var tick = plain.LastIndexOf("``", StringComparison.Ordinal);
		var arity = 0;
		var name = plain;
		if (tick >= 0)
		{
			var digits = plain[(tick + 2)..];
			if (digits.Length == 0 || !digits.All(c => c is >= '0' and <= '9') || !int.TryParse(digits, out arity) || arity <= 0)
				throw new ArgumentException($"plan delete: {id} has no generic arity");
			name = plain[..tick];
		}
		if (name.Length == 0)
			throw new ArgumentException($"plan delete: {id} names no member");
		if (kind != 'M' && arity != 0)
			throw new ArgumentException($"plan delete: {id} is not a generic method");
		if (kind is 'F' or 'E' && open >= 0)
			throw new ArgumentException($"plan delete: {id} has a parameter list");
		var empty = open >= 0 && open == rest.Length - 2;
		var normalized = empty && kind is ('M' or 'P') ? id[..(prefix.Length + open)] : id;
		return new Deleted(normalized, kind, name, arity);
	}

	private static void Keys(JsonElement element, string where, params string[] allowed)
	{
		if (element.ValueKind != JsonValueKind.Object)
			throw new ArgumentException($"{where}: expected an object");
		foreach (var property in element.EnumerateObject())
		{
			if (!allowed.Contains(property.Name))
				throw new ArgumentException($"{where}: unknown key \"{property.Name}\"");
		}
	}

	private static IEnumerable<JsonElement> Array(JsonElement element, string key, string where, bool optional = false)
	{
		if (!element.TryGetProperty(key, out var value))
			return optional ? System.Array.Empty<JsonElement>() : throw new ArgumentException($"{where}: no \"{key}\"");
		return value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToList() : throw new ArgumentException($"{where}: \"{key}\" is not a list");
	}

	private static string Text(JsonElement element, string key, string where) =>
		OptionalText(element, key) ?? throw new ArgumentException($"{where}: no \"{key}\"");

	private static string? OptionalText(JsonElement element, string key) =>
		!element.TryGetProperty(key, out var value) ? null
		: value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text
		: throw new ArgumentException($"\"{key}\" is not a name");

	private static bool Flag(JsonElement element, string key) =>
		element.TryGetProperty(key, out var value) && (value.ValueKind is JsonValueKind.True or JsonValueKind.False
			? value.GetBoolean() : throw new ArgumentException($"\"{key}\" is not true or false"));

	public static int Run(string basePath, string headPath, string? dumpDir, List<string> search, Plan plan, string? lookupsReport = null)
	{
		var appliedLookups = new SortedSet<string>(StringComparer.Ordinal);
		var outcome = Compare(basePath, headPath, search, plan, dumpDir, appliedLookups);
		if (lookupsReport != null)
			File.WriteAllLines(lookupsReport, appliedLookups);
		Console.WriteLine($"{Path.GetFileName(basePath)}: {outcome.Message}");
		return outcome.Identical ? 0 : 1;
	}

	public sealed record Outcome(bool Identical, string Message);

	public static Outcome Compare(string basePath, string headPath, List<string> search, Plan plan, string? dumpDir = null,
		ICollection<string>? appliedLookups = null)
	{
		using var baseResolver = Resolver(basePath, search);
		using var headResolver = Resolver(headPath, search);
		using var baseAssembly = AssemblyDefinition.ReadAssembly(basePath, Parameters(baseResolver));
		using var headAssembly = AssemblyDefinition.ReadAssembly(headPath, Parameters(headResolver));
		var problems = new List<string>();
		// A lookup names a method through its declaring type. An Editor-only
		// type is in neither a player build's base nor its head, and the entry
		// says nothing about that build: skip it there rather than refusing a
		// plan that is right for the Editor. A type present with its method in
		// neither build is still refused, and compare_il.py refuses an entry
		// whose type is in no compared build at all (the report lists the ones
		// that applied, so a stale entry cannot hide by never applying).
		var baseTypes = baseAssembly.MainModule.GetTypes().Select(type => type.FullName).ToHashSet(StringComparer.Ordinal);
		var headTypes = headAssembly.MainModule.GetTypes().Select(type => type.FullName).ToHashSet(StringComparer.Ordinal);
		var named = Methods(baseAssembly.MainModule).Concat(Methods(headAssembly.MainModule)).ToHashSet(StringComparer.Ordinal);
		foreach (var lookup in plan.Lookups)
		{
			var separator = lookup.Method.LastIndexOf("::", StringComparison.Ordinal);
			if (separator <= 0 || separator == lookup.Method.Length - 2)
			{
				problems.Add($"lookup {lookup.Method} is not Type::Method");
				continue;
			}
			var declaringType = lookup.Method[..separator];
			if (!baseTypes.Contains(declaringType) && !headTypes.Contains(declaringType))
				continue;
			appliedLookups?.Add(lookup.Method);
			if (!named.Contains(lookup.Method))
				problems.Add($"lookup {lookup.Method} names no method in base or head");
		}
		var mover = new Mover(plan, baseAssembly.MainModule, headAssembly.MainModule, problems);
		var statics = plan.Helpers[0].Statics != null;
		if (!statics)
			mover.Apply();
		var lookups = new SortedSet<string>(StringComparer.Ordinal);
		NamesInStrings(plan, baseAssembly.MainModule, "base", problems, lookups);
		NamesInStrings(plan, headAssembly.MainModule, "head", problems, lookups);
		if (statics)
			mover.Apply();
		var baseTrailer = new List<string>();
		var headTrailer = new List<string>();
		if (mover.DeclaresOwner && problems.Count == 0)
		{
			baseTrailer = IlNamespaces.MonoScript(baseAssembly.MainModule, null, problems);
			headTrailer = IlNamespaces.MonoScript(headAssembly.MainModule, null, problems);
			mover.MapMonoScript(baseTrailer, headTrailer);
		}
		if (problems.Count > 0)
			return new Outcome(false, "refused:\n  " + string.Join("\n  ", problems.Distinct()));
		var pairing = GeneratedNames.Pair(GeneratedNames.Build(baseAssembly.MainModule), GeneratedNames.Build(headAssembly.MainModule));
		if (pairing.Problems.Count > 0)
			return new Outcome(false, "generated names:\n  " + string.Join("\n  ", pairing.Problems));
		var a = IlProof.DumpLoaded(baseAssembly, pairing.Base, mover.Normalized, baseTrailer);
		var b = IlProof.DumpLoaded(headAssembly, pairing.Head, mover.Normalized, headTrailer);
		if (dumpDir != null)
		{
			Directory.CreateDirectory(dumpDir);
			var name = Path.GetFileNameWithoutExtension(basePath);
			File.WriteAllLines(Path.Combine(dumpDir, name + ".base.il.txt"), a);
			File.WriteAllLines(Path.Combine(dumpDir, name + ".head.il.txt"), b);
		}
		var difference = IlProof.FirstDifference(a, b);
		if (difference != null)
			return new Outcome(false, difference);
		var methods = a.Count(l => l.StartsWith("  method ", StringComparison.Ordinal));
		var listed = lookups.Count == 0 ? "" : "; lookups by name the plan lists: " + string.Join(", ", lookups);
		return new Outcome(true, $"identical ({methods} methods, {a.Count} dump lines; {mover.Summary()}{listed})");
	}

	// The members a delete plan removes, keyed the way IL operands name them:
	// method documentation IDs, accessor names (an accessor's ID carries an
	// indexer's parameters only on the getter, and a setter's added value
	// parameter is not in the property's ID) and field IDs.
	private sealed record DeletionTargets(HashSet<string> Methods, HashSet<string> Accessors, HashSet<string> Fields);

	private static DeletionTargets CollectDeletions(Plan plan)
	{
		var owner = plan.Owner.Replace('/', '.');
		var methods = new HashSet<string>(StringComparer.Ordinal);
		var accessors = new HashSet<string>(StringComparer.Ordinal);
		var fields = new HashSet<string>(StringComparer.Ordinal);
		foreach (var deleted in plan.Delete)
		{
			switch (deleted.Kind)
			{
				case 'M':
					methods.Add(deleted.Id);
					break;
				case 'F':
					fields.Add(deleted.Id);
					break;
				case 'P':
					accessors.Add("get_" + deleted.Name);
					accessors.Add("set_" + deleted.Name);
					fields.Add($"F:{owner}.<{deleted.Name}>k__BackingField");
					break;
				case 'E':
					accessors.Add("add_" + deleted.Name);
					accessors.Add("remove_" + deleted.Name);
					accessors.Add("raise_" + deleted.Name);
					fields.Add($"F:{owner}.{deleted.Name}");
					break;
			}
		}
		return new(methods, accessors, fields);
	}

	private static void CheckStaticReflection(Plan plan, DeletionTargets deleted, MethodDefinition method, string side, List<string> problems)
	{
		var owner = plan.Owner.Replace('/', '.');
		Flow? flow = null;
		foreach (var instruction in method.Body.Instructions)
		{
			// An accessor of a deleted property or event goes with it, so its
			// reads of the deleted backing field disappear too. A deleted
			// method's call to another deleted method is still refused below.
			if (plan.Delete.Count != 0 && instruction.Operand is FieldReference field
				&& !deleted.Accessors.Contains(method.Name)
				&& (field.DeclaringType.FullName == plan.Owner || Mover.TryResolveType(field.DeclaringType)?.FullName == plan.Owner)
				&& deleted.Fields.Contains(DocId(owner, field)))
				problems.Add($"{field}: still used by {method} ({side})");
			if (instruction.Operand is not MethodReference call)
				continue;
			var element = call.GetElementMethod();
			var owned = call.DeclaringType.FullName == plan.Owner || Mover.TryResolve(call)?.DeclaringType.FullName == plan.Owner;
			// Inspect the original IL before removing any bodies, including callers
			// which the same plan also deletes. Client assemblies run this scan too.
			if (plan.Delete.Count != 0 && element != method && owned
				&& (deleted.Methods.Contains(DocId(owner, element)) || deleted.Accessors.Contains(element.Name)))
				problems.Add($"{call}: still used by {method} ({side})");
			if (instruction.OpCode == OpCodes.Ldftn && side == "base" && call.DeclaringType.FullName == plan.Owner
				&& (plan.Resets.Any(r => r.Old == call.Name) || plan.Helpers.Any(h => h.Statics!.Any(m => m.Kind == "method" && m.Old == call.Name))))
				problems.Add($"{method} ({side}): delegate to moved static method {call} changes declaring type");
			if (instruction.OpCode.Code is not (Code.Call or Code.Callvirt)
				|| call.DeclaringType.FullName is not ("System.Type" or "System.Reflection.TypeInfo" or "System.Reflection.RuntimeReflectionExtensions"
					or "System.Reflection.IReflect" or "System.Reflection.TypeDelegator"))
				continue;
			var enumeration = call.Name is "GetFields" or "GetProperties" or "GetMethods" or "GetEvents" or "GetNestedTypes"
				or "GetConstructors" or "GetMember" or "GetMembers" or "FindMembers" or "GetDefaultMembers"
				or "GetRuntimeFields" or "GetRuntimeProperties" or "GetRuntimeMethods" or "GetRuntimeEvents" or "GetDeclaredMethods"
				|| call.Name.StartsWith("get_Declared", StringComparison.Ordinal);
			var parameter = call.Parameters.FirstOrDefault(p => p.ParameterType.FullName == "System.Reflection.BindingFlags");
			if (!enumeration && parameter == null)
				continue;
			flow ??= Flow.Analyze(method);
			var index = flow.Index[instruction];
			var flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
			if (parameter != null)
			{
				if (flow.Producer(index, parameter.Index + (call.HasThis ? 1 : 0)) is not { } arg
					|| flow.Code[arg].OpCode.Code is not (>= Code.Ldc_I4_M1 and <= Code.Ldc_I4))
				{
					problems.Add($"{method} ({side}): non-constant BindingFlags via {call}");
					continue;
				}
				flags = (BindingFlags)PathProof.IntConstant(flow.Code[arg]);
				if (flags.HasFlag(BindingFlags.IgnoreCase))
				{
					problems.Add($"{method} ({side}): BindingFlags.IgnoreCase via {call}");
					continue;
				}
			}
			if (enumeration && ReflectsMovedType(plan, method, flow, index, flags))
				problems.Add($"{method} ({side}): reflection on the declaring type via {call}");
		}
	}

	private static bool ReflectsMovedType(Plan plan, MethodDefinition method, Flow flow, int call, BindingFlags flags)
	{
		var seen = new HashSet<int>();
		List<int>[]? predecessors = null;
		bool Receiver(int index)
		{
			if (!seen.Add(index))
				return false;
			var load = flow.Code[index];
			if (load.OpCode == OpCodes.Ldtoken && load.Operand is TypeReference token)
			{
				// typeof(T) names whatever T is at the call, where it can be
				// the owner: treat it as unknown rather than unrelated.
				if (token is GenericParameter)
					return flags.HasFlag(BindingFlags.Static);
				for (TypeReference? type = token; type != null; type = Mover.TryResolveType(type)?.BaseType)
					if (type.FullName == plan.Owner || plan.Helpers.Any(h => h.Type == type.FullName))
						return true;
				return false;
			}
			// A cast to TypeInfo or IReflect, and GetTypeInfo through
			// IReflectableType, keep the token or Type value underneath.
			if (load.Operand is MethodReference { DeclaringType.FullName: "System.Type", Name: "GetTypeFromHandle" }
				or MethodReference { DeclaringType.FullName: "System.Reflection.IntrospectionExtensions", Name: "GetTypeInfo" }
				or MethodReference { DeclaringType.FullName: "System.Reflection.IReflectableType", Name: "GetTypeInfo" }
				|| load.OpCode.Code is Code.Castclass or Code.Isinst or Code.Dup)
				return Inputs(index);
			if (Mover.Slot(load) is ('l', var local))
			{
				// Stop each path at its last assignment. Release builds reuse local slots.
				predecessors ??= Mover.Predecessors(flow);
				var pending = new Stack<int>(predecessors[index]);
				var visited = new HashSet<int>();
				while (pending.TryPop(out var previous))
				{
					if (!visited.Add(previous))
						continue;
					if (Mover.Slot(flow.Code[previous]) == ('L', local))
					{
						if (Inputs(previous))
							return true;
					}
					else
						foreach (var next in predecessors[previous])
							pending.Push(next);
				}
				return false;
			}
			if (!flags.HasFlag(BindingFlags.Static))
				return false;
			if (flags.HasFlag(BindingFlags.FlattenHierarchy))
				return true;
			if (load.Operand is MethodReference { DeclaringType.FullName: "System.Object", Name: "GetType" })
				return flow.Producers(index, 0)?.Any(i => CanBeOwner(flow.Code[i].OpCode == OpCodes.Newobj
					? ((MethodReference)flow.Code[i].Operand).DeclaringType : Mover.ResultType(flow, method, i))) ?? true;
			// An array access such as assembly.GetTypes()[i] supplies a Type,
			// not an object on which the client called GetType().
			return Mover.ResultType(flow, method, index) is { } receiver && CanBeOwner(receiver);
		}
		bool Inputs(int index) => flow.Producers(index, 0)?.Any(Receiver) ?? true;
		bool CanBeOwner(TypeReference? type)
		{
			if (type == null || type.FullName == "System.Object" || type.FullName == plan.Owner)
				return true;
			var module = method.Module;
			var dot = plan.Owner.LastIndexOf('.');
			var owner = module.GetType(plan.Owner) ?? (module.AssemblyReferences.FirstOrDefault(a => a.Name == plan.Assembly) is { } assembly
				? Mover.TryResolveType(new TypeReference(dot < 0 ? "" : plan.Owner[..dot], plan.Owner[(dot + 1)..], module, assembly)) : null);
			bool Matches(TypeReference candidate) => candidate.FullName == type.FullName
				|| Mover.TryResolveType(candidate) is { } definition && (definition.Interfaces.Any(i => Matches(i.InterfaceType))
					|| definition.BaseType != null && Matches(definition.BaseType));
			return owner != null && Matches(owner);
		}
		return Inputs(call);
	}

	// Code that finds a member by its name (GetField, GetMethod, Invoke,
	// SendMessage, Type.GetType of a nested type ...) would no longer find
	// one that moved; the IL shows only the name as a string. Any string
	// that names a moved member is refused, wherever it is used, unless the
	// instance plan lists it under `lookups` (and each listed one must still be there).
	private static void NamesInStrings(Plan plan, ModuleDefinition module, string side, List<string> problems, SortedSet<string> found)
	{
		var deletions = CollectDeletions(plan);
		var names = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var deleted in plan.Delete)
		{
			names.TryAdd(deleted.Name, deleted.Kind switch { 'M' => "method", 'F' => "field", 'P' => "property", 'E' => "event", _ => "member" });
			if (deleted.Kind == 'P')
			{
				names.TryAdd("get_" + deleted.Name, "getter");
				names.TryAdd("set_" + deleted.Name, "setter");
			}
			if (deleted.Kind == 'E')
			{
				names.TryAdd("add_" + deleted.Name, "adder");
				names.TryAdd("remove_" + deleted.Name, "remover");
			}
		}
		foreach (var reset in plan.Resets)
			names.TryAdd(reset.Old, "method");
		if (plan.Resets.Count != 0)
			names.TryAdd(plan.Owner, "reset owner");
		foreach (var helper in plan.Helpers)
		{
			if (helper.Statics != null)
				foreach (var move in helper.Statics)
				{
					names.TryAdd(move.Old, move.Kind);
					if (move.Kind == "property")
					{
						names.TryAdd("get_" + move.Old, "getter");
						names.TryAdd("set_" + move.Old, "setter");
					}
				}
			foreach (var field in helper.Fields)
				names.TryAdd(field.Name, "field");
			foreach (var method in helper.Methods)
				names.TryAdd(method.Member[..method.Member.IndexOf('(')], "method");
			foreach (var nested in helper.NestedTypes)
				names.TryAdd(nested.Name, "nested type");
		}
		var statics = plan.Helpers[0].Statics != null;
		static string Simple(string text) => Regex.Replace(text[(text.LastIndexOfAny(['.', '+', '/']) + 1)..], @"`+[0-9]+\z", "");
		var simple = names.ToLookup(p => Simple(p.Key), StringComparer.Ordinal);
		void Refuse(string where, string text)
		{
			foreach (var (name, kind) in simple[Simple(text)])
				problems.Add($"{where} ({side}): the string \"{text}\" names the moved {kind} {name}; a lookup by that name would no longer find it on {plan.Owner} "
					+ (statics ? "(static move)" : "(list it under \"lookups\" once checked)"));
		}
		void Metadata(ICustomAttributeProvider provider, string where)
		{
			foreach (var attribute in provider.CustomAttributes)
				foreach (var text in attribute.ConstructorArguments.Concat(attribute.Fields.Select(f => f.Argument))
					.Concat(attribute.Properties.Select(p => p.Argument)).SelectMany(IlSplit.Strings))
					Refuse(where + " [" + attribute.AttributeType.Name + "]", text);
			if (provider is IConstantProvider { HasConstant: true, Constant: string value })
				Refuse(where, value);
			if (provider is IGenericParameterProvider generic)
				foreach (var parameter in generic.GenericParameters)
				{
					Metadata(parameter, where);
					foreach (var constraint in parameter.Constraints)
						Metadata(constraint, where);
				}
		}
		Metadata(module.Assembly, "assembly");
		Metadata(module, "module");
		foreach (var type in module.GetTypes())
		{
			Metadata(type, type.FullName);
			foreach (var member in type.Fields.Cast<IMemberDefinition>().Concat(type.Properties).Concat(type.Events))
				Metadata(member, member.FullName);
			foreach (var implementation in type.Interfaces)
				Metadata(implementation, type.FullName);
			foreach (var method in type.Methods)
			{
				var where = statics ? method.FullName : $"{type.FullName}::{method.Name}";
				Metadata(method, where);
				Metadata(method.MethodReturnType, where);
				foreach (var parameter in method.Parameters)
					Metadata(parameter, where);
				if (!method.HasBody)
					continue;
				if (statics)
					CheckStaticReflection(plan, deletions, method, side, problems);
				foreach (var instruction in method.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr))
				{
					var text = (string)instruction.Operand!;
					if (!statics && simple.Contains(Simple(text)) && plan.Lookups.Contains(new Lookup(where, text)))
						found.Add($"{where} \"{text}\"");
					else
						Refuse(where, text);
				}
			}
		}
		if (statics)
			return;
		// A listed lookup in this assembly that is gone or names nothing
		// that moved is stale.
		if (side == "head")
		{
			var methods = Methods(module).ToHashSet(StringComparer.Ordinal);
			foreach (var lookup in plan.Lookups.Where(l => methods.Contains(l.Method) && !found.Contains($"{l.Method} \"{l.Text}\"")))
				problems.Add($"the plan lists the lookup {lookup.Method} \"{lookup.Text}\", which names no moved member there");
		}
	}

	private static IEnumerable<string> Methods(ModuleDefinition module) =>
		module.GetTypes().SelectMany(type => type.Methods).Select(method => $"{method.DeclaringType.FullName}::{method.Name}");

	// A resolver that finds the reference assemblies Bee compiles against
	// (`Name.ref.dll`, such as URP's), which the default resolver does not
	// look for.
	private sealed class RegisteringResolver : DefaultAssemblyResolver
	{
		public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
		{
			try
			{
				return base.Resolve(name, parameters);
			}
			catch (AssemblyResolutionException)
			{
				foreach (var directory in GetSearchDirectories())
				{
					var path = Path.Combine(directory, name.Name + ".ref.dll");
					if (!File.Exists(path))
						continue;
					parameters.AssemblyResolver ??= this;
					var assembly = AssemblyDefinition.ReadAssembly(path, parameters);
					RegisterAssembly(assembly);
					return assembly;
				}
				throw;
			}
		}
	}

	private static RegisteringResolver Resolver(string path, List<string> search)
	{
		var resolver = new RegisteringResolver();
		// A client can inherit from the owner in another assembly of this build.
		resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
		foreach (var directory in search)
			resolver.AddSearchDirectory(directory);
		return resolver;
	}

	private static ReaderParameters Parameters(IAssemblyResolver resolver) =>
		new() { ReadSymbols = false, ReadingMode = ReadingMode.Immediate, AssemblyResolver = resolver };

	// `Name(Type1,Type2)` with Cecil's full names of the parameter types, the
	// form a plan names a method by.
	// A method with another calling convention (`__arglist`) gets it as a
	// suffix, so a plan's `Name()` never matches a vararg overload.
	internal static string Key(MethodReference method) =>
		method.Name + "(" + string.Join(",", method.Parameters.Select(p => p.ParameterType.FullName)) + ")"
		+ (method.CallingConvention == MethodCallingConvention.Default ? "" : " " + method.CallingConvention);

	// The documentation ID of a member, the form the plan's `delete` uses and
	// MoveStatics resolves. Roslyn writes generic arity as ``N, a method's
	// parameter list without the arity, a by-reference type with @, an array as
	// [] or [0:,0:], and a constructed generic type's arguments in braces.
	private static string DocId(string owner, MethodReference method)
	{
		var definition = method.GetElementMethod();
		var name = definition.Name + (definition.HasGenericParameters ? "``" + definition.GenericParameters.Count : "");
		return "M:" + owner + "." + name
			+ (definition.Parameters.Count == 0 ? "" : "(" + string.Join(",", definition.Parameters.Select(p => DocType(p.ParameterType))) + ")");
	}

	private static string DocId(string owner, FieldReference field) => "F:" + owner + "." + field.Name;

	private static string DocId(string owner, PropertyDefinition property) =>
		"P:" + owner + "." + property.Name
		+ (property.HasParameters ? "(" + string.Join(",", property.Parameters.Select(p => DocType(p.ParameterType))) + ")" : "");

	private static string DocId(string owner, EventDefinition @event) => "E:" + owner + "." + @event.Name;

	private static string DocType(TypeReference type)
	{
		switch (type)
		{
			case ByReferenceType byReference:
				return DocType(byReference.ElementType) + "@";
			case PointerType pointer:
				return DocType(pointer.ElementType) + "*";
			case ArrayType array when array.Rank == 1:
				return DocType(array.ElementType) + "[]";
			case ArrayType array:
				return DocType(array.ElementType) + "[" + string.Join(",", Enumerable.Repeat("0:", array.Rank)) + "]";
			case GenericInstanceType instance:
				var name = Regex.Replace(instance.ElementType.FullName.Replace('/', '.'), @"`[0-9]+", "");
				return name + "{" + string.Join(",", instance.GenericArguments.Select(DocType)) + "}";
			case GenericParameter parameter:
				return (parameter.Type == GenericParameterType.Method ? "``" : "`") + parameter.Position;
			case RequiredModifierType modifier:
				return DocType(modifier.ElementType);
			case OptionalModifierType modifier:
				return DocType(modifier.ElementType);
			default:
				return type.FullName.Replace('/', '.');
		}
	}

	private static readonly string[] StateMachineAttributes =
	{
		"System.Runtime.CompilerServices.IteratorStateMachineAttribute",
		"System.Runtime.CompilerServices.AsyncStateMachineAttribute",
		"System.Runtime.CompilerServices.AsyncIteratorStateMachineAttribute",
	};

	// A generated name without the compiler's method ordinal, for ordering
	// members like the head's.
	private static readonly Regex Ordinal = new(@"(<>|<[^<>/]+>)(d__|b__|c__DisplayClass|g__[^|<>/]*\|)\d+", RegexOptions.Compiled);

	private sealed class HelperState
	{
		public required Helper Plan { get; init; }
		public required string Namespace { get; init; }
		public required string Name { get; init; }
		public TypeDefinition? Definition { get; set; }
		public TypeDefinition? Head { get; set; }
		public FieldDefinition? HolderDefinition { get; set; }
		public TypeDefinition? Closures { get; set; }
		public FieldDefinition? ClosuresInstance { get; set; }
		public Dictionary<string, PropertyDefinition> Properties { get; } = new(StringComparer.Ordinal);
		public List<(FieldDefinition Field, List<Instruction> Code)> Initializers { get; } = new();
	}

	private sealed class MovedField
	{
		public required HelperState Helper { get; init; }
		public required FieldMove Plan { get; init; }
		public FieldDefinition? Definition { get; set; }
	}

	private sealed class MovedMethod
	{
		public required HelperState Helper { get; init; }
		public MethodMove? Plan { get; init; }
		public MethodDefinition? Definition { get; set; }
		public MethodDefinition? Forwarder { get; set; }
		public List<string> Append => Plan?.Append ?? new List<string>();
		public required string Key { get; init; }
		public ParameterDefinition? ThisParameter { get; set; }
		public Dictionary<string, ParameterDefinition> StateParameters { get; } = new(StringComparer.Ordinal);
	}

	private enum Receiver { Unknown, Helper, Owner }

	private sealed class Mover
	{
		private readonly Plan m_plan;
		private readonly ModuleDefinition m_module;
		private readonly ModuleDefinition m_head;
		private readonly List<string> m_problems;
		private readonly List<HelperState> m_helpers = new();
		private readonly Dictionary<string, MovedField> m_fieldsByName = new(StringComparer.Ordinal);
		private readonly Dictionary<FieldDefinition, MovedField> m_fields = new();
		private readonly Dictionary<string, MovedMethod> m_methodsByKey = new(StringComparer.Ordinal);
		private readonly Dictionary<MethodDefinition, MovedMethod> m_methods = new();
		private readonly HashSet<string> m_nestedNames = new(StringComparer.Ordinal);
		private readonly Dictionary<FieldDefinition, string> m_movedFieldTargets = new();
		private readonly HashSet<TypeDefinition> m_movedGenerated = new();
		private readonly Dictionary<object, object> m_operands = new();
		private readonly HashSet<string> m_touched = new(StringComparer.Ordinal);
		private readonly SortedSet<string> m_stateReads = new(StringComparer.Ordinal);
		private readonly List<(int Index, string Field)> m_reads = new();
		private readonly Dictionary<string, FieldDefinition> m_appendedFields = new(StringComparer.Ordinal);
		private readonly SortedSet<string> m_openedFields = new(StringComparer.Ordinal);
		private TypeDefinition? m_owner;
		private TypeDefinition? m_headOwner;
		private int m_rewritten;
		private int m_generated;

		public Mover(Plan plan, ModuleDefinition module, ModuleDefinition head, List<string> problems)
		{
			m_plan = plan;
			m_module = module;
			m_head = head;
			m_problems = problems;
			foreach (var helper in plan.Helpers)
			{
				var dot = helper.Type.LastIndexOf('.');
				var state = new HelperState { Plan = helper, Namespace = dot < 0 ? "" : helper.Type[..dot], Name = helper.Type[(dot + 1)..] };
				m_helpers.Add(state);
				foreach (var field in helper.Fields)
					m_fieldsByName[field.Name] = new MovedField { Helper = state, Plan = field };
				foreach (var method in helper.Methods)
					m_methodsByKey[method.Member] = new MovedMethod { Helper = state, Plan = method, Key = method.Member };
				foreach (var nested in helper.NestedTypes)
					m_nestedNames.Add(nested.Name);
			}
		}

		public bool DeclaresOwner => m_module.Assembly.Name.Name == m_plan.Assembly;

		private void Problem(string text) => m_problems.Add(text);

		public void Apply()
		{
			if (m_plan.Helpers[0].Statics != null)
				MoveStatics();
			else if (DeclaresOwner)
				ApplyDefinitions();
			else
				ApplyReferences();
		}

		public string Summary()
		{
			if (!DeclaresOwner)
				return $"{m_rewritten} uses of moved members rewritten";
			if (m_plan.Helpers[0].Statics != null)
				return $"{m_helpers.Sum(h => h.Plan.Statics!.Count)} static members moved into {string.Join(", ", m_helpers.Select(h => h.Plan.Type))}";
			var fields = m_fields.Count;
			var methods = m_methods.Values.Count(m => m.Plan != null);
			var forwarders = m_methods.Values.Count(m => m.Forwarder != null);
			var reads = m_stateReads.Count == 0 ? "" : "; appended state read where the owner now reads it first: " + string.Join(", ", m_stateReads);
			if (m_openedFields.Count > 0)
				reads += "; owner fields with a new access: " + string.Join(", ", m_openedFields);
			return $"{fields} fields, {methods} methods ({forwarders} with forwarders), {m_nestedNames.Count} nested types and {m_generated} generated members "
				+ $"moved into {string.Join(", ", m_helpers.Select(h => h.Plan.Type))}, {m_rewritten} uses rewritten{reads}";
		}

		// The bodies dumped in the normalized form: every method of the owner
		// and the helpers, and the ones the rewrite changed elsewhere.
		public bool Normalized(MethodDefinition method)
		{
			if (m_plan.Helpers[0].Statics != null)
				return m_plan.Resets.Any(r => method.Name == r.Old
					&& (method.DeclaringType.FullName == m_plan.Owner || r.Targets.Contains(method.DeclaringType.FullName)));
			var top = method.DeclaringType;
			while (top.DeclaringType != null)
				top = top.DeclaringType;
			if (top.FullName == m_plan.Owner || m_helpers.Any(h => h.Plan.Type == top.FullName))
				return true;
			return m_touched.Contains(method.DeclaringType.FullName + "::" + Key(method));
		}

		// Local IL operands point at the definitions themselves. In a client
		// assembly change the MemberRefs instead, including the element method
		// of a generic call. The owner check rejects ambiguous names.
		private void MoveStatics()
		{
			if (!DeclaresOwner)
			{
				var references = m_module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody)
					.SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MemberReference>()
					.Select(r => r is MethodReference method ? method.GetElementMethod() : r)
					.Where(r => IsOwner(r.DeclaringType)).Distinct().ToList();
				foreach (var helper in m_helpers)
				foreach (var move in helper.Plan.Statics!)
				{
					foreach (var member in references.Where(r => IsOwner(r.DeclaringType)))
					{
						var prefix = move.Kind == "property" && member.Name.StartsWith("get_", StringComparison.Ordinal) ? "get_"
							: move.Kind == "property" ? "set_" : "";
						if ((member is FieldReference) != (move.Kind == "field") || member.Name != prefix + move.Old)
							continue;
						if (move.Access is "private" or "internal")
							Problem($"{member}: another assembly needs public access");
						member.DeclaringType = new TypeReference(helper.Namespace, helper.Name, m_module, member.DeclaringType.Scope);
						member.Name = prefix + move.New;
						m_rewritten++;
					}
				}
				return;
			}

			m_owner = m_module.GetType(m_plan.Owner);
			m_headOwner = m_head.GetType(m_plan.Owner);
			if (m_owner == null || m_headOwner == null)
			{
				Problem($"{m_plan.Owner}: not in the {(m_owner == null ? "base" : "head")}");
				return;
			}
			if (new[] { m_owner, m_headOwner }.Any(t => t.HasGenericParameters || t.IsNested || t.IsInterface || t.IsValueType))
			{
				Problem($"{m_plan.Owner}: expected a non-generic top-level class, not an interface or value type");
				return;
			}
			var initializer = m_owner.Methods.FirstOrDefault(m => m.Name == ".cctor");
			var privateMembers = new HashSet<MemberReference>();
			foreach (var helper in m_helpers.OrderBy(h => m_head.Types.IndexOf(m_head.GetType(h.Plan.Type))))
			{
				var name = helper.Plan.Type;
				var head = helper.Head = m_head.GetType(name);
				var target = m_module.GetType(name);
				if (head == null || head.IsNested || head.HasGenericParameters || head.IsInterface || head.IsValueType || name == m_plan.Owner)
				{
					Problem($"{name}: expected a different non-generic top-level target class");
					return;
				}
				if (!m_owner.IsBeforeFieldInit || !m_headOwner.IsBeforeFieldInit || !head.IsBeforeFieldInit
					|| target?.IsBeforeFieldInit == false || target?.Methods.Any(m => m.Name == ".cctor") == true
					|| m_headOwner.Methods.Any(m => m.Name == ".cctor") || (initializer == null && head.Methods.Any(m => m.Name == ".cctor")))
				{
					Problem($"{name}: static constructor timing changes (beforefieldinit required, no other .cctor work)");
					return;
				}
				if (target == null)
				{
					if (!head.IsAbstract || !head.IsSealed || helper.Plan.File.Length == 0)
					{
						Problem($"{name}: a new target must be a static class with a planned file");
						return;
					}
					target = new TypeDefinition(helper.Namespace, helper.Name, TypeAttributes.Abstract | TypeAttributes.Sealed |
						TypeAttributes.BeforeFieldInit | (head.Attributes & TypeAttributes.VisibilityMask), CoreType("Object", false));
					m_module.Types.Insert(Math.Min(m_module.Types.Count, m_head.Types.IndexOf(head)), target);
				}
				else if (helper.Plan.File.Length > 0)
				{
					Problem($"{name}: an existing target has no new file");
					return;
				}
				if (initializer != null && (m_helpers.Count != 1 || target.Fields.Any(f => f.IsStatic && !f.IsLiteral)))
				{
					Problem($"{name}: .cctor would have different triggering fields");
					return;
				}
				var existingFields = target.Fields.ToList();
				var existingMethods = target.Methods.ToList();
				var existingProperties = target.Properties.ToList();
				foreach (var move in helper.Plan.Statics!)
				{
					MoveStaticMember(m_owner, target, move, privateMembers);
					if (m_problems.Count > 0)
						return;
				}
				if (initializer != null)
				{
					if (m_owner.Fields.Any(f => f.IsStatic && !f.IsLiteral) || !OnlyStaticInitializers(initializer, target))
					{
						Problem($"{m_owner}: .cctor has other work or a static field stays behind");
						return;
					}
					m_owner.Methods.Remove(initializer);
					target.Methods.Add(initializer);
				}
				// Insert the moved members at the head's positions without
				// allowing unrelated members to change relative order.
				Reorder(target.Fields, head.Fields.Select(f => f.Name).ToList(), f => f.Name);
				Reorder(target.Methods, head.Methods.Select(Key).ToList(), Key);
				Reorder(target.Properties, head.Properties.Select(p => p.Name).ToList(), p => p.Name);
				if (!existingFields.SequenceEqual(target.Fields.Where(existingFields.Contains))
					|| !existingMethods.SequenceEqual(target.Methods.Where(existingMethods.Contains))
					|| !existingProperties.SequenceEqual(target.Properties.Where(existingProperties.Contains)))
					Problem($"{name}: existing target members changed order");
			}
			DeleteMembers();
			SplitResets();
			// Check callers after all moves: a private cache and its reader
			// can move together, but a reader left on the owner loses access.
			if (privateMembers.Count == 0 || m_problems.Count > 0)
				return;
			foreach (var caller in m_module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
			foreach (var instruction in caller.Body.Instructions)
			{
				if (instruction.Operand is not MemberReference reference)
					continue;
				var member = reference is MethodReference method ? method.GetElementMethod() : reference;
				if (privateMembers.Contains(member) && TopOf(caller.DeclaringType) != member.DeclaringType)
					Problem($"{caller} loses access to private {member}");
			}
		}

		// Keep the entire instruction stream, including store order. Each
		// initializer must be a literal followed by a store to a moved field.
		private static bool OnlyStaticInitializers(MethodDefinition method, TypeDefinition target)
		{
			var code = method.Body.Instructions;
			if (method.Body.HasExceptionHandlers || code.Count < 3 || code[^1].OpCode != OpCodes.Ret)
				return false;
			for (var i = 0; i < code.Count - 1; i++)
			{
				var load = code[i].OpCode.Code;
				if (load is not (>= Code.Ldc_I4_M1 and <= Code.Ldc_R8 or Code.Ldstr or Code.Ldnull))
					return false;
				if (load is >= Code.Ldc_I4_M1 and <= Code.Ldc_I4 && code[i + 1].OpCode.Code is Code.Conv_I8 or Code.Conv_U8)
					i++;
				if (code[++i].OpCode != OpCodes.Stsfld || code[i].Operand is not FieldDefinition field || field.DeclaringType != target)
					return false;
			}
			return true;
		}

		private void MoveStaticMember(TypeDefinition owner, TypeDefinition target, StaticMove move, HashSet<MemberReference> privateMembers)
		{
			var old = move.Old;
			var name = move.New;
			if (move.EditorOnly)
			{
				// A manager member is compiled only for the Editor. It is missing
				// from both builds of a player configuration, and from one only
				// when the two revisions disagree on where it is compiled.
				bool InBase(TypeDefinition type) => move.Kind switch
				{
					"field" => type.Fields.Any(f => f.Name == old),
					"property" => type.Properties.Any(p => p.Name == old),
					_ => type.Methods.Any(m => m.Name == old),
				};
				bool InHead(TypeDefinition type) => move.Kind switch
				{
					"field" => type.Fields.Any(f => f.Name == name),
					"property" => type.Properties.Any(p => p.Name == name || p.Name == "get_" + name || p.Name == "set_" + name),
					_ => type.Methods.Any(m => m.Name == name),
				};
				var inBase = InBase(owner);
				var headTarget = m_head.GetType(target.FullName);
				var inHead = headTarget != null && InHead(headTarget);
				if (!inBase && !inHead)
					return;
				if (inBase != inHead)
				{
					Problem($"{owner}::{old}: an Editor-only member is in only one revision");
					return;
				}
			}
			void Transfer(MethodDefinition method, string newName)
			{
				if (!method.IsStatic || method.IsVirtual || method.IsAbstract || method.HasOverrides || method.IsConstructor || !method.HasBody || method.IsSynchronized
					|| target.Methods.Any(m => m.Name == newName))
				{
					Problem($"{method}: expected a unique static method with a body, no synchronized, virtual, abstract or interface implementation");
					return;
				}
				var code = method.Body.Instructions;
				foreach (var reference in code.Select(i => i.Operand).OfType<MemberReference>())
				{
					if (reference is MethodReference { DeclaringType.FullName: "System.Reflection.MethodBase", Name: "GetCurrentMethod" } call)
					{
						Problem($"{method}: reflection on the declaring type via {call}");
						return;
					}
					var type = Local(reference.DeclaringType);
					if (type != null && type.DeclaringType == owner && IsGenerated(type))
					{
						Problem($"{method}: cannot move compiler-generated {type}");
						return;
					}
					if (type == owner && reference.Name.StartsWith($"<{method.Name}>", StringComparison.Ordinal))
					{
						Problem($"{method}: cannot move compiler-generated {owner}::{reference.Name}");
						return;
					}
				}
				_ = method.SemanticsAttributes;
				owner.Methods.Remove(method);
				method.Name = newName;
				if (move.Access != null)
					method.Attributes = (method.Attributes & ~MethodAttributes.MemberAccessMask) | MethodAccess(move.Access);
				target.Methods.Add(method);
				if (method.IsPrivate)
					privateMembers.Add(method);
			}

			if (move.Kind == "field" && owner.Fields.FirstOrDefault(f => f.Name == old) is { IsStatic: true, IsLiteral: false } field
				&& !target.Fields.Any(f => f.Name == name))
			{
				owner.Fields.Remove(field);
				field.Name = name;
				if (move.Access != null)
					field.Attributes = (field.Attributes & ~FieldAttributes.FieldAccessMask) | FieldAccess(move.Access);
				target.Fields.Add(field);
				m_movedFieldTargets[field] = target.FullName;
				if (field.IsPrivate)
					privateMembers.Add(field);
			}
			else if (move.Kind == "property" && owner.Properties.FirstOrDefault(p => p.Name == old) is { HasParameters: false } property
				&& !target.Properties.Any(p => p.Name == name))
			{
				if (property.GetMethod != null)
					Transfer(property.GetMethod, "get_" + name);
				if (property.SetMethod != null)
					Transfer(property.SetMethod, "set_" + name);
				owner.Properties.Remove(property);
				property.Name = name;
				target.Properties.Add(property);
			}
			else if (move.Kind == "method" && owner.Methods.Where(m => m.Name == old).ToArray() is [var method] && !method.IsSpecialName)
				Transfer(method, name);
			else
				Problem($"{owner}::{old}: expected a unique static {move.Kind} and an unused target name {target}::{name}");
		}

		// A member the head deleted with no use left: removed from the base, so
		// the dumps do not report it as a difference. The plan names it with the
		// documentation ID MoveStatics deletes it by.
		private void DeleteMembers()
		{
			var owner = m_plan.Owner.Replace('/', '.');
			foreach (var deleted in m_plan.Delete)
			{
				switch (deleted.Kind)
				{
					case 'M':
						DeleteMethod(owner, deleted);
						break;
					case 'F':
						DeleteField(owner, deleted);
						break;
					case 'P':
						DeleteProperty(owner, deleted);
						break;
					case 'E':
						DeleteEvent(owner, deleted);
						break;
				}
			}
		}

		private void DeleteMethod(string owner, Deleted deleted)
		{
			var method = m_owner!.Methods.FirstOrDefault(m => DocId(owner, m) == deleted.Id);
			if (method == null)
			{
				Problem($"{deleted.Id}: not in the base");
				return;
			}
			if (m_headOwner!.Methods.Any(m => DocId(owner, m) == deleted.Id))
			{
				Problem($"{deleted.Id}: the head still has it");
				return;
			}
			if (NameCheck.UnityMessages.Names.Contains(method.Name) && IsUnityObject(m_owner))
			{
				Problem($"{deleted.Id}: Unity message");
				return;
			}
			if (!method.IsStatic || method.IsVirtual || method.IsAbstract || method.HasOverrides || method.IsSpecialName
				|| !method.HasBody || method.HasCustomAttributes || method == m_module.EntryPoint
				|| method.CallingConvention is not (MethodCallingConvention.Default or MethodCallingConvention.Generic))
			{
				Problem($"{deleted.Id}: only ordinary static methods without attributes can be deleted");
				return;
			}
			m_owner.Methods.Remove(method);
		}

		private void DeleteField(string owner, Deleted deleted)
		{
			var field = m_owner!.Fields.FirstOrDefault(f => DocId(owner, f) == deleted.Id);
			if (field == null)
			{
				Problem($"{deleted.Id}: not in the base");
				return;
			}
			if (m_headOwner!.Fields.Any(f => DocId(owner, f) == deleted.Id))
			{
				Problem($"{deleted.Id}: the head still has it");
				return;
			}
			if (!field.IsStatic)
			{
				Problem($"{deleted.Id}: only a static field can be deleted");
				return;
			}
			if (StaticConstructorStores(field))
			{
				Problem($"{deleted.Id}: the field has an initializer; only a field with no initializer can be deleted");
				return;
			}
			m_owner.Fields.Remove(field);
		}

		private void DeleteProperty(string owner, Deleted deleted)
		{
			var property = m_owner!.Properties.FirstOrDefault(p => DocId(owner, p) == deleted.Id);
			if (property == null)
			{
				Problem($"{deleted.Id}: not in the base");
				return;
			}
			if (m_headOwner!.Properties.Any(p => DocId(owner, p) == deleted.Id))
			{
				Problem($"{deleted.Id}: the head still has it");
				return;
			}
			var accessors = new List<MethodDefinition>();
			if (property.GetMethod != null)
				accessors.Add(property.GetMethod);
			if (property.SetMethod != null)
				accessors.Add(property.SetMethod);
			accessors.AddRange(property.OtherMethods);
			if (accessors.Count == 0 || accessors.Any(m => !m.IsStatic))
			{
				Problem($"{deleted.Id}: only a static property can be deleted");
				return;
			}
			if (accessors.Any(accessor => m_headOwner.Methods.Any(m => DocId(owner, m) == DocId(owner, accessor))))
			{
				Problem($"{deleted.Id}: the head still has an accessor");
				return;
			}
			var backing = m_owner.Fields.FirstOrDefault(f => f.Name == "<" + property.Name + ">k__BackingField");
			if (backing != null && m_headOwner.Fields.Any(f => f.Name == backing.Name))
			{
				Problem($"{deleted.Id}: the head still has its backing field");
				return;
			}
			if (backing != null && StaticConstructorStores(backing))
			{
				Problem($"{deleted.Id}: the property has an initializer; only a property with no initializer can be deleted");
				return;
			}
			m_owner.Properties.Remove(property);
			foreach (var accessor in accessors)
				m_owner.Methods.Remove(accessor);
			if (backing != null)
				m_owner.Fields.Remove(backing);
		}

		private void DeleteEvent(string owner, Deleted deleted)
		{
			var @event = m_owner!.Events.FirstOrDefault(e => DocId(owner, e) == deleted.Id);
			if (@event == null)
			{
				Problem($"{deleted.Id}: not in the base");
				return;
			}
			if (m_headOwner!.Events.Any(e => DocId(owner, e) == deleted.Id))
			{
				Problem($"{deleted.Id}: the head still has it");
				return;
			}
			var accessors = new List<MethodDefinition>();
			if (@event.AddMethod != null)
				accessors.Add(@event.AddMethod);
			if (@event.RemoveMethod != null)
				accessors.Add(@event.RemoveMethod);
			if (@event.InvokeMethod != null)
				accessors.Add(@event.InvokeMethod);
			accessors.AddRange(@event.OtherMethods);
			if (accessors.Count == 0 || accessors.Any(m => !m.IsStatic))
			{
				Problem($"{deleted.Id}: only a static event can be deleted");
				return;
			}
			if (accessors.Any(accessor => m_headOwner.Methods.Any(m => DocId(owner, m) == DocId(owner, accessor))))
			{
				Problem($"{deleted.Id}: the head still has an accessor");
				return;
			}
			var backing = m_owner.Fields.FirstOrDefault(f => f.Name == @event.Name && f.IsStatic && f.FieldType.FullName == @event.EventType.FullName
				&& f.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute"));
			if (backing != null && m_headOwner.Fields.Any(f => f.Name == backing.Name))
			{
				Problem($"{deleted.Id}: the head still has its backing field");
				return;
			}
			if (backing != null && StaticConstructorStores(backing))
			{
				Problem($"{deleted.Id}: the event's backing field has an initializer");
				return;
			}
			m_owner.Events.Remove(@event);
			foreach (var accessor in accessors)
				m_owner.Methods.Remove(accessor);
			if (backing != null)
				m_owner.Fields.Remove(backing);
		}

		private bool StaticConstructorStores(FieldReference field)
		{
			var constructor = m_owner!.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic && m.HasBody);
			return constructor != null && constructor.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Stsfld
				&& instruction.Operand is FieldReference stored
				&& (stored == field || stored.DeclaringType.FullName == field.DeclaringType.FullName && stored.Name == field.Name));
		}

		// MoveStatics splits one [RuntimeInitializeOnLoadMethod] reset into one
		// reset per target: each gets the null assignments to the fields that
		// moved there, in their old order, with the old attribute.
		private void SplitResets()
		{
			foreach (var reset in m_plan.Resets)
			{
				var ownerMethod = m_owner!.Methods.FirstOrDefault(m => m.Name == reset.Old && m.IsStatic && !m.IsConstructor && !m.IsSpecialName);
				if (ownerMethod == null)
				{
					Problem($"{m_plan.Owner}::{reset.Old}: no such static method");
					continue;
				}
				if (!ownerMethod.HasBody || ownerMethod.Body.HasExceptionHandlers || ownerMethod.Body.HasVariables
					|| ownerMethod.Parameters.Count != 0 || ownerMethod.GenericParameters.Count != 0
					|| ownerMethod.ReturnType.FullName != "System.Void"
					|| !ownerMethod.CustomAttributes.Any(a => a.AttributeType.Name == "RuntimeInitializeOnLoadMethodAttribute"))
				{
					Problem($"{ownerMethod}: a split reset is a parameterless void [RuntimeInitializeOnLoadMethod] method with no locals or handlers");
					continue;
				}
				var loadType = InitializeLoadType(ownerMethod);
				if (loadType == null)
				{
					Problem($"{ownerMethod}: the [RuntimeInitializeOnLoadMethod] load type is not the default or one constant argument");
					continue;
				}
				var groups = reset.Targets.ToDictionary(t => t, _ => new List<Instruction>(), StringComparer.Ordinal);
				var value = new List<Instruction>();
				var code = ownerMethod.Body.Instructions;
				var ok = true;
				for (var i = 0; i < code.Count && ok; i++)
				{
					var instruction = code[i];
					if (instruction.OpCode == OpCodes.Ret && i == code.Count - 1 && value.Count == 0)
						break;
					if (instruction.OpCode == OpCodes.Ldnull)
					{
						value.Add(instruction);
						continue;
					}
					if (instruction.OpCode == OpCodes.Stsfld && instruction.Operand is FieldDefinition field
						&& m_movedFieldTargets.TryGetValue(field, out var target) && groups.ContainsKey(target))
					{
						value.Add(instruction);
						groups[target].AddRange(value);
						value.Clear();
						continue;
					}
					Problem($"{ownerMethod}: `{instruction}` is not a null assignment to a moved field; split the reset by hand");
					ok = false;
				}
				if (!ok || value.Count > 0)
				{
					if (ok)
						Problem($"{ownerMethod}: statements do not end before the return");
					continue;
				}
				foreach (var targetName in reset.Targets)
				{
					var target = m_module.GetType(targetName);
					var head = m_head.GetType(targetName);
					var headMethod = head?.Methods.FirstOrDefault(m => m.Name == reset.Old && m.IsStatic && !m.IsConstructor);
					if (target == null || headMethod == null)
					{
						Problem($"{targetName}::{reset.Old}: the target or its reset is missing");
						ok = false;
					}
					else if (target.Methods.Any(m => m.Name == reset.Old))
					{
						Problem($"{targetName}::{reset.Old}: the target already has that method");
						ok = false;
					}
					else if (InitializeLoadType(headMethod) != loadType)
					{
						Problem($"{targetName}::{reset.Old}: the [RuntimeInitializeOnLoadMethod] load type differs from the original's");
						ok = false;
					}
				}
				if (!ok)
					continue;
				foreach (var targetName in reset.Targets)
				{
					var target = m_module.GetType(targetName)!;
					var head = m_head.GetType(targetName)!;
					var headIndex = head.Methods.IndexOf(head.Methods.First(m => m.Name == reset.Old && m.IsStatic && !m.IsConstructor));
					var created = new MethodDefinition(reset.Old, ownerMethod.Attributes, ownerMethod.ReturnType) { ImplAttributes = ownerMethod.ImplAttributes };
					foreach (var attribute in ownerMethod.CustomAttributes)
						created.CustomAttributes.Add(attribute);
					created.Body.InitLocals = ownerMethod.Body.InitLocals;
					created.Body.MaxStackSize = ownerMethod.Body.MaxStackSize;
					foreach (var instruction in groups[targetName])
						created.Body.Instructions.Add(instruction.OpCode == OpCodes.Ldnull
							? Instruction.Create(OpCodes.Ldnull)
							: Instruction.Create(OpCodes.Stsfld, (FieldReference)instruction.Operand!));
					created.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
					target.Methods.Insert(Math.Min(Math.Max(headIndex, 0), target.Methods.Count), created);
				}
				m_owner.Methods.Remove(ownerMethod);
			}
		}

		// The load type the runtime sees: the parameterless attribute's default
		// (AfterSceneLoad) or its one constant RuntimeInitializeLoadType argument.
		private static int? InitializeLoadType(MethodDefinition method)
		{
			var attributes = method.CustomAttributes.Where(a => a.AttributeType.Name == "RuntimeInitializeOnLoadMethodAttribute").ToList();
			if (attributes.Count != 1)
				return null;
			var attribute = attributes[0];
			if (attribute.Constructor.Parameters.Count == 0)
				return 0;
			return attribute.Constructor.Parameters.Count == 1 && attribute.ConstructorArguments.Count == 1
				&& attribute.ConstructorArguments[0].Value is int value ? value : null;
		}

		// ---- The owner's assembly ----

		private void ApplyDefinitions()
		{
			m_owner = m_module.GetType(m_plan.Owner);
			m_headOwner = m_head.GetType(m_plan.Owner);
			if (m_owner == null || m_headOwner == null)
			{
				Problem($"{m_plan.Owner}: not in the {(m_owner == null ? "base" : "head")}");
				return;
			}
			if (m_owner.HasGenericParameters || m_owner.DeclaringType != null || m_owner.IsValueType || m_owner.IsInterface)
			{
				Problem($"{m_plan.Owner}: the owner must be a top-level, non-generic class");
				return;
			}
			foreach (var helper in m_helpers)
				CreateHelper(helper);
			if (m_problems.Count > 0)
				return;
			var unity = IsUnityObject(m_owner);
			foreach (var moved in m_fieldsByName.Values)
				MoveField(moved, unity);
			foreach (var stays in m_plan.OwnerFields)
				OpenOwnerField(stays);
			// Methods first: the plan names them with the parameter types'
			// names from before the nested types move.
			foreach (var moved in m_methodsByKey.Values.ToList())
				MoveMethod(moved);
			foreach (var helper in m_helpers)
			{
				foreach (var nested in helper.Plan.NestedTypes)
					MoveNested(helper, nested);
			}
			if (m_problems.Count > 0)
				return;
			MoveGenerated();
			if (m_problems.Count > 0)
				return;
			foreach (var helper in m_helpers)
				AddProperties(helper);
			ExtractInitializers();
			if (m_problems.Count > 0)
				return;
			foreach (var method in m_module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).ToList())
			{
				if (Rewrite(method) && !Normalized(method))
					m_touched.Add(method.DeclaringType.FullName + "::" + Key(method));
			}
			foreach (var moved in m_methods.Values.Where(m => m.Forwarder != null))
				WriteForwarder(moved);
			foreach (var helper in m_helpers)
			{
				WriteConstructor(helper);
				Order(helper);
			}
			OrderOwnerFields();
		}

		private static bool IsUnityObject(TypeDefinition type)
		{
			for (var current = type.BaseType; current != null;)
			{
				if (current.FullName is "UnityEngine.Object" or "UnityEngine.MonoBehaviour" or "UnityEngine.ScriptableObject")
					return true;
				TypeDefinition? resolved;
				try
				{
					resolved = current.Resolve();
				}
				catch (AssemblyResolutionException)
				{
					return true;
				}
				// A base type nobody can read may be Unity's: assume it serializes.
				if (resolved == null)
					return true;
				current = resolved.BaseType;
			}
			return false;
		}

		// Whether Unity serializes an instance field of a Unity object.
		private static bool UnitySerializes(FieldDefinition field) =>
			!field.IsStatic && !field.IsInitOnly && !field.IsNotSerialized
			&& (field.IsPublic || field.CustomAttributes.Any(a => a.AttributeType.FullName is "UnityEngine.SerializeField" or "UnityEngine.SerializeReference"));

		private TypeReference CoreType(string name, bool valueType)
		{
			// The head's helper derives from System.Object in the head's
			// corlib; the base names the same assembly.
			var scopeName = m_headOwner!.Module.TypeSystem.Object.Scope.Name;
			var helperBase = m_helpers.Select(h => h.Head?.BaseType).FirstOrDefault(b => b != null);
			if (helperBase != null)
				scopeName = helperBase.Scope.Name;
			var scope = m_module.AssemblyReferences.FirstOrDefault(r => r.Name == scopeName);
			if (scope == null)
			{
				Problem($"the base does not reference {scopeName}, where the head's helpers find System.Object");
				return m_module.TypeSystem.Object;
			}
			return new TypeReference("System", name, m_module, scope, valueType);
		}

		private void CreateHelper(HelperState helper)
		{
			var head = m_head.GetType(helper.Plan.Type);
			if (head == null)
			{
				Problem($"{helper.Plan.Type}: the head has no such type");
				return;
			}
			if (m_module.GetType(helper.Plan.Type) != null)
			{
				Problem($"{helper.Plan.Type}: the base already has it; a helper must be new");
				return;
			}
			if (head.BaseType?.FullName != "System.Object" || head.HasGenericParameters || head.HasInterfaces || head.IsValueType)
			{
				Problem($"{helper.Plan.Type}: a helper is a plain class deriving from System.Object, with no interfaces or type parameters");
				return;
			}
			helper.Head = head;
			var definition = new TypeDefinition(helper.Namespace, helper.Name, head.Attributes, CoreType("Object", false));
			// Where the head has the new type among the module's top-level types.
			var index = head.Module.Types.IndexOf(head);
			var previous = head.Module.Types.Take(index).Reverse().Select(t => m_module.Types.FirstOrDefault(b => b.FullName == t.FullName))
				.FirstOrDefault(t => t != null);
			m_module.Types.Insert(previous == null ? Math.Min(index, m_module.Types.Count) : m_module.Types.IndexOf(previous) + 1, definition);
			helper.Definition = definition;
			var headHolder = m_headOwner!.Fields.FirstOrDefault(f => f.Name == helper.Plan.Field);
			if (headHolder == null || headHolder.IsStatic || headHolder.FieldType.FullName != helper.Plan.Type)
			{
				Problem($"{m_plan.Owner}::{helper.Plan.Field}: the head has no instance field of type {helper.Plan.Type}");
				return;
			}
			if (m_owner!.Fields.Any(f => f.Name == helper.Plan.Field))
			{
				Problem($"{m_plan.Owner}::{helper.Plan.Field}: the base already has a field of that name");
				return;
			}
			// Unity would serialize the helper's fields through the holder.
			if (IsUnityObject(m_owner) && UnitySerializes(headHolder)
				&& ((head.Attributes & TypeAttributes.Serializable) != 0 || headHolder.CustomAttributes.Any(a => a.AttributeType.FullName == "UnityEngine.SerializeReference")))
			{
				Problem($"{m_plan.Owner}::{helper.Plan.Field}: Unity serializes the helper through it; make the field private, readonly or [NonSerialized], or the helper not [Serializable]");
				return;
			}
			helper.HolderDefinition = new FieldDefinition(helper.Plan.Field, headHolder.Attributes, definition);
		}

		private void MoveField(MovedField moved, bool unity)
		{
			var field = m_owner!.Fields.FirstOrDefault(f => f.Name == moved.Plan.Name);
			var helper = moved.Helper;
			if (field == null)
			{
				if (helper.Head!.Fields.Any(f => f.Name == moved.Plan.Name))
					Problem($"field {moved.Plan.Name}: not in the base's {m_plan.Owner}");
				return;
			}
			if (field.IsStatic)
			{
				Problem($"field {field.Name}: static; a helper has no static state (move the field by hand)");
				return;
			}
			if (unity && UnitySerializes(field))
			{
				Problem($"field {field.Name}: Unity serializes it on the owner; it stays");
				return;
			}
			m_owner.Fields.Remove(field);
			helper.Definition!.Fields.Add(field);
			if (moved.Plan.Access != null)
				field.Attributes = (field.Attributes & ~FieldAttributes.FieldAccessMask) | FieldAccess(moved.Plan.Access);
			if (moved.Plan.Readonly)
				field.Attributes |= FieldAttributes.InitOnly;
			moved.Definition = field;
			m_fields[field] = moved;
		}

		// An owner field that stays may change between the non-public
		// accesses: reflection still finds it with NonPublic (and not with
		// Public), and whether Unity serializes it does not change.
		private void OpenOwnerField(OwnerField stays)
		{
			var field = m_owner!.Fields.FirstOrDefault(f => f.Name == stays.Name);
			if (field == null)
			{
				Problem($"owner field {stays.Name}: not in the base's {m_plan.Owner} (a moved field takes its access from its own plan entry)");
				return;
			}
			if (field.IsStatic || field.IsLiteral)
			{
				Problem($"owner field {stays.Name}: static or const; a moved method reads only instance state of the owner");
				return;
			}
			var access = FieldAccess(stays.Access);
			if (field.IsPublic || access == FieldAttributes.Public)
			{
				Problem($"owner field {stays.Name}: a public field cannot change its access here; reflection and Unity's serialization tell public from non-public");
				return;
			}
			if ((field.Attributes & FieldAttributes.FieldAccessMask) == access)
			{
				Problem($"owner field {stays.Name}: already {stays.Access}");
				return;
			}
			field.Attributes = (field.Attributes & ~FieldAttributes.FieldAccessMask) | access;
			m_openedFields.Add($"{stays.Name} ({stays.Access})");
		}

		private void MoveNested(HelperState helper, NestedMove nested)
		{
			var type = m_owner!.NestedTypes.FirstOrDefault(t => t.Name == nested.Name);
			if (type == null)
			{
				if (helper.Head!.NestedTypes.Any(t => t.Name == nested.Name))
					Problem($"nested type {nested.Name}: not in the base's {m_plan.Owner}");
				return;
			}
			m_owner.NestedTypes.Remove(type);
			helper.Definition!.NestedTypes.Add(type);
			if (nested.Access != null)
				type.Attributes = (type.Attributes & ~TypeAttributes.VisibilityMask) | NestedAccess(nested.Access);
		}

		private void MoveMethod(MovedMethod moved)
		{
			var helper = moved.Helper;
			var plan = moved.Plan!;
			var method = m_owner!.Methods.FirstOrDefault(m => Key(m) == plan.Member);
			if (method == null)
			{
				if (helper.Head!.Methods.Any(m => m.Name == plan.Member[..plan.Member.IndexOf('(')]))
					Problem($"method {plan.Member}: not in the base's {m_plan.Owner}");
				return;
			}
			var where = $"method {plan.Member}";
			if (method.IsVirtual || method.IsAbstract || method.HasOverrides)
			{
				Problem($"{where}: virtual, abstract or an override; moving it changes dispatch");
				return;
			}
			if (method.IsConstructor || method.IsGetter || method.IsSetter || method.IsAddOn || method.IsRemoveOn || method.IsSpecialName)
			{
				Problem($"{where}: a constructor or accessor; only ordinary methods move");
				return;
			}
			if (method.HasGenericParameters || method.CallingConvention != MethodCallingConvention.Default)
			{
				Problem($"{where}: generic or {method.CallingConvention}; move it by hand");
				return;
			}
			// [MethodImpl(Synchronized)] locks the receiver (or the type):
			// in the helper it would lock another object.
			if ((method.ImplAttributes & MethodImplAttributes.Synchronized) != 0)
			{
				Problem($"{where}: synchronized; in the helper it would lock the helper instead of the owner");
				return;
			}
			if (method.Name.StartsWith('<'))
			{
				Problem($"{where}: compiler-generated; it moves with the method that uses it");
				return;
			}
			if (NameCheck.UnityMessages.Names.Contains(method.Name) && !plan.Forwarder)
			{
				Problem($"{where}: Unity calls it by name on the owner; it needs a forwarder");
				return;
			}
			if (method.IsStatic && plan.Append.Count > 0)
			{
				Problem($"{where}: static, so it has no owner state to append");
				return;
			}
			var appendTypes = new List<TypeReference>();
			foreach (var append in plan.Append)
			{
				if (append == "this")
				{
					appendTypes.Add(m_owner);
					continue;
				}
				var state = m_owner.Fields.FirstOrDefault(f => f.Name == append && !f.IsStatic);
				if (state == null)
				{
					Problem($"{where}: appends {append}, which is not an instance field that stays on the owner");
					return;
				}
				m_appendedFields[append] = state;
				appendTypes.Add(state.FieldType);
			}
			if (plan.Append.Distinct().Count() != plan.Append.Count)
			{
				Problem($"{where}: appends the same state twice");
				return;
			}
			var headMethod = helper.Head!.Methods.FirstOrDefault(m => m.Name == method.Name && m.Parameters.Count == method.Parameters.Count + appendTypes.Count
				&& m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(method.Parameters.Select(p => p.ParameterType.FullName)
					.Concat(appendTypes.Select(t => t.FullName)).Select(MapNested)));
			var index = m_owner.Methods.IndexOf(method);
			var attributes = method.Attributes;
			m_owner.Methods.Remove(method);
			helper.Definition!.Methods.Add(method);
			for (var i = 0; i < appendTypes.Count; i++)
			{
				var name = headMethod?.Parameters[method.Parameters.Count].Name ?? plan.Append[i];
				var parameter = new ParameterDefinition(name, ParameterAttributes.None, appendTypes[i]);
				method.Parameters.Add(parameter);
				if (plan.Append[i] == "this")
					moved.ThisParameter = parameter;
				else
					moved.StateParameters[plan.Append[i]] = parameter;
			}
			if (plan.Access != null)
				method.Attributes = (method.Attributes & ~MethodAttributes.MemberAccessMask) | MethodAccess(plan.Access);
			moved.Definition = method;
			m_methods[method] = moved;
			if (!plan.Forwarder)
				return;
			var forwarder = new MethodDefinition(method.Name, attributes, method.ReturnType)
			{
				ImplAttributes = method.ImplAttributes,
				HasThis = method.HasThis,
			};
			for (var i = 0; i < method.Parameters.Count - appendTypes.Count; i++)
			{
				var parameter = method.Parameters[i];
				var copy = new ParameterDefinition(parameter.Name, parameter.Attributes, parameter.ParameterType);
				if (parameter.HasConstant)
					copy.Constant = parameter.Constant;
				foreach (var attribute in parameter.CustomAttributes)
					copy.CustomAttributes.Add(attribute);
				forwarder.Parameters.Add(copy);
			}
			forwarder.MethodReturnType.Attributes = method.MethodReturnType.Attributes;
			foreach (var attribute in method.MethodReturnType.CustomAttributes)
				forwarder.MethodReturnType.CustomAttributes.Add(attribute);
			// The forwarder keeps the declaration's attributes; the body's
			// state machine attribute stays with the body.
			foreach (var attribute in method.CustomAttributes.Where(a => !StateMachineAttributes.Contains(a.AttributeType.FullName)).ToList())
			{
				method.CustomAttributes.Remove(attribute);
				forwarder.CustomAttributes.Add(attribute);
			}
			m_owner.Methods.Insert(index, forwarder);
			moved.Forwarder = forwarder;
		}

		// A type name with the moved nested types named under their helper.
		private string MapNested(string name)
		{
			foreach (var helper in m_helpers)
			{
				foreach (var nested in helper.Plan.NestedTypes)
					name = name.Replace(m_plan.Owner + "/" + nested.Name, helper.Plan.Type + "/" + nested.Name, StringComparison.Ordinal);
			}
			return name;
		}

		// A type or method of this module, without resolving anything in
		// another assembly.
		private static TypeDefinition? Local(TypeReference? type) => type?.GetElementType() as TypeDefinition;

		private static MethodDefinition? Local(MethodReference? method) => method?.GetElementMethod() as MethodDefinition;

		private static bool IsGenerated(TypeDefinition type) =>
			type.Name.StartsWith('<') && type.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute");

		// Closures, state machines, lambdas and lambda caches move with the
		// methods that use them. A unit is a generated nested type of the
		// owner (with its nested types), a generated method of the owner, or
		// one lambda of the owner's `<>c` with its cache field; it moves when
		// only moved code reaches it.
		private void MoveGenerated()
		{
			var owner = m_owner!;
			var lambdas = owner.NestedTypes.FirstOrDefault(t => t.Name == "<>c" && IsGenerated(t));
			var units = new List<object>();
			units.AddRange(owner.NestedTypes.Where(t => IsGenerated(t) && t != lambdas));
			units.AddRange(owner.Methods.Where(m => m.Name.StartsWith('<')));
			if (lambdas != null)
				units.AddRange(lambdas.Methods.Where(m => m.Name.StartsWith('<')));
			if (units.Count == 0)
				return;
			IEnumerable<MethodDefinition> Code(object unit) => unit switch
			{
				TypeDefinition type => IlProof.WithNested(type).SelectMany(t => t.Methods),
				MethodDefinition method => new[] { method },
				_ => System.Array.Empty<MethodDefinition>(),
			};
			object? UnitOf(object operand)
			{
				TypeReference? type = operand switch
				{
					MethodReference m => m.DeclaringType,
					FieldReference f => f.DeclaringType,
					TypeReference t => t,
					_ => null,
				};
				if (operand is MethodReference method && Local(method) is { } definition && units.Contains(definition))
					return definition;
				for (var t = Local(type); t != null; t = t.DeclaringType)
				{
					if (units.Contains(t))
						return t;
				}
				return null;
			}
			List<object> Reached(IEnumerable<MethodDefinition> roots)
			{
				var reached = new List<object>();
				var queue = new Queue<MethodDefinition>(roots);
				while (queue.Count > 0)
				{
					var method = queue.Dequeue();
					if (!method.HasBody)
						continue;
					foreach (var instruction in method.Body.Instructions)
					{
						if (instruction.Operand == null || UnitOf(instruction.Operand) is not { } unit || reached.Contains(unit))
							continue;
						reached.Add(unit);
						foreach (var inner in Code(unit))
							queue.Enqueue(inner);
					}
					// A state machine is named by its kickoff method's attribute.
					foreach (var attribute in method.CustomAttributes.Where(a => StateMachineAttributes.Contains(a.AttributeType.FullName)))
					{
						if (attribute.ConstructorArguments.FirstOrDefault().Value is TypeReference machine && UnitOf(machine) is { } unit && !reached.Contains(unit))
						{
							reached.Add(unit);
							foreach (var inner in Code(unit))
								queue.Enqueue(inner);
						}
					}
				}
				return reached;
			}
			var moving = Reached(m_methods.Keys);
			var staying = Reached(m_module.GetTypes().Where(t => !units.Contains(t) && t != lambdas && !IsInsideUnit(t, units)
				&& !m_helpers.Any(h => h.Definition == t || IsInside(t, h.Definition!)))
				.SelectMany(t => t.Methods).Where(m => !units.Contains(m) && !m_methods.ContainsKey(m)));
			foreach (var shared in moving.Intersect(staying))
				Problem($"generated {Describe(shared)}: used by moved code and by code that stays; split it by hand");
			if (m_problems.Count > 0)
				return;
			foreach (var unit in moving)
			{
				var helper = HelperOfUnit(unit, moving);
				switch (unit)
				{
					case TypeDefinition type:
						owner.NestedTypes.Remove(type);
						helper.Definition!.NestedTypes.Add(type);
						// `<>4__this`, and the local a state machine keeps it in.
						foreach (var field in IlProof.WithNested(type).SelectMany(t => t.Fields).Where(f => f.FieldType == owner))
							field.FieldType = helper.Definition;
						foreach (var local in IlProof.WithNested(type).SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Variables)
							.Where(v => v.VariableType == owner))
							local.VariableType = helper.Definition;
						m_movedGenerated.UnionWith(IlProof.WithNested(type));
						break;
					case MethodDefinition method when method.DeclaringType == owner:
						owner.Methods.Remove(method);
						helper.Definition!.Methods.Add(method);
						m_methods[method] = new MovedMethod { Helper = helper, Key = Key(method), Definition = method };
						break;
					case MethodDefinition lambda:
						MoveLambda(helper, lambdas!, lambda);
						break;
				}
				m_generated++;
			}
			if (lambdas != null && !lambdas.Methods.Any(m => m.Name.StartsWith('<')))
				owner.NestedTypes.Remove(lambdas);
		}

		private static bool IsInside(TypeDefinition type, TypeDefinition outer)
		{
			for (var t = type; t != null; t = t.DeclaringType)
			{
				if (t == outer)
					return true;
			}
			return false;
		}

		private static bool IsInsideUnit(TypeDefinition type, List<object> units)
		{
			for (var t = type.DeclaringType; t != null; t = t.DeclaringType)
			{
				if (units.Contains(t))
					return true;
			}
			return false;
		}

		private static string Describe(object unit) => unit switch
		{
			TypeDefinition t => t.FullName,
			MethodDefinition m => m.DeclaringType.FullName + "::" + m.Name,
			_ => unit.ToString() ?? "?",
		};

		// The helper a generated unit moves to: the helper of the moved
		// methods that reach it (one helper: units used by two are refused
		// by the reachability check per helper below).
		private HelperState HelperOfUnit(object unit, List<object> moving)
		{
			var users = m_methods.Values.Where(m => m.Plan != null && m.Definition != null).Where(m => ReachesUnit(m.Definition!, unit)).Select(m => m.Helper).Distinct().ToList();
			if (users.Count != 1)
			{
				Problem($"generated {Describe(unit)}: used by methods moving to {(users.Count == 0 ? "no helper" : string.Join(" and ", users.Select(u => u.Plan.Type)))}");
				return m_helpers[0];
			}
			return users[0];
		}

		private bool ReachesUnit(MethodDefinition root, object unit)
		{
			var seen = new HashSet<MethodDefinition>();
			var queue = new Queue<MethodDefinition>();
			queue.Enqueue(root);
			while (queue.Count > 0)
			{
				var method = queue.Dequeue();
				if (!seen.Add(method) || !method.HasBody)
					continue;
				var attributes = method.CustomAttributes.Where(a => StateMachineAttributes.Contains(a.AttributeType.FullName))
					.Select(a => a.ConstructorArguments.FirstOrDefault().Value).OfType<TypeReference>();
				foreach (var operand in method.Body.Instructions.Select(i => i.Operand).Concat(attributes))
				{
					var type = operand switch { MethodReference m => m.DeclaringType, FieldReference f => f.DeclaringType, TypeReference t => t, _ => null };
					if (operand is MethodReference called && Local(called) is { } callee)
					{
						if (callee == unit)
							return true;
						if (callee.Name.StartsWith('<') && IsInside(callee.DeclaringType, m_owner!) || m_methods.ContainsKey(callee) && callee.Name.StartsWith('<'))
							queue.Enqueue(callee);
					}
					for (var t = Local(type); t != null; t = t.DeclaringType)
					{
						if (t == unit)
							return true;
						if (IsGenerated(t))
						{
							foreach (var inner in IlProof.WithNested(t).SelectMany(n => n.Methods))
								queue.Enqueue(inner);
						}
					}
				}
			}
			return false;
		}

		// One lambda of the owner's `<>c` and its cache field go to the
		// helper's `<>c`, made as the compiler makes it the first time.
		private void MoveLambda(HelperState helper, TypeDefinition lambdas, MethodDefinition lambda)
		{
			if (helper.Closures == null)
			{
				var closures = new TypeDefinition("", "<>c", lambdas.Attributes, lambdas.BaseType);
				foreach (var attribute in lambdas.CustomAttributes)
					closures.CustomAttributes.Add(attribute);
				helper.Definition!.NestedTypes.Add(closures);
				var instance = lambdas.Fields.FirstOrDefault(f => f.Name == "<>9");
				var constructor = lambdas.Methods.FirstOrDefault(m => m.IsConstructor && !m.IsStatic);
				var initializer = lambdas.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic);
				if (instance == null || constructor == null || initializer == null)
				{
					Problem($"{lambdas.FullName}: not the compiler's lambda holder (no <>9, constructor or static constructor)");
					return;
				}
				var copy = new FieldDefinition("<>9", instance.Attributes, closures);
				foreach (var attribute in instance.CustomAttributes)
					copy.CustomAttributes.Add(attribute);
				closures.Fields.Add(copy);
				var newConstructor = new MethodDefinition(".ctor", constructor.Attributes, constructor.ReturnType) { ImplAttributes = constructor.ImplAttributes };
				if (!constructor.Body.Instructions.Select(i => i.OpCode).SequenceEqual(new[] { OpCodes.Ldarg_0, OpCodes.Call, OpCodes.Ret }))
				{
					Problem($"{lambdas.FullName}: its constructor is not the compiler's");
					return;
				}
				var body = newConstructor.Body.GetILProcessor();
				body.Append(body.Create(OpCodes.Ldarg_0));
				body.Append(body.Create(OpCodes.Call, (MethodReference)constructor.Body.Instructions[1].Operand));
				body.Append(body.Create(OpCodes.Ret));
				var newInitializer = new MethodDefinition(".cctor", initializer.Attributes, initializer.ReturnType) { ImplAttributes = initializer.ImplAttributes };
				var il = newInitializer.Body.GetILProcessor();
				il.Append(il.Create(OpCodes.Newobj, newConstructor));
				il.Append(il.Create(OpCodes.Stsfld, copy));
				il.Append(il.Create(OpCodes.Ret));
				closures.Methods.Add(newInitializer);
				closures.Methods.Add(newConstructor);
				helper.Closures = closures;
				helper.ClosuresInstance = copy;
				m_operands[instance] = copy;
			}
			lambdas.Methods.Remove(lambda);
			helper.Closures.Methods.Add(lambda);
			var close = lambda.Name.IndexOf('>');
			var cache = close < 0 ? null : lambdas.Fields.FirstOrDefault(f => f.IsStatic && f.Name == "<>9__" + lambda.Name[(close + 4)..]);
			if (cache != null)
			{
				lambdas.Fields.Remove(cache);
				helper.Closures.Fields.Add(cache);
			}
		}

		private void AddProperties(HelperState helper)
		{
			foreach (var moved in helper.Plan.Fields.Where(f => f.Property != null))
			{
				var field = m_fieldsByName[moved.Name].Definition;
				if (field == null)
					continue;
				var access = MethodAccess(moved.PropertyAccess ?? "internal");
				var getter = new MethodDefinition("get_" + moved.Property, access | MethodAttributes.HideBySig | MethodAttributes.SpecialName, field.FieldType);
				var il = getter.Body.GetILProcessor();
				il.Append(il.Create(OpCodes.Ldarg_0));
				il.Append(il.Create(OpCodes.Ldfld, field));
				il.Append(il.Create(OpCodes.Ret));
				Semantics(getter, MethodSemanticsAttributes.Getter);
				helper.Definition!.Methods.Add(getter);
				var property = new PropertyDefinition(moved.Property, PropertyAttributes.None, field.FieldType) { GetMethod = getter };
				if (moved.Setter)
				{
					var setter = new MethodDefinition("set_" + moved.Property, access | MethodAttributes.HideBySig | MethodAttributes.SpecialName,
						CoreType("Void", true));
					setter.Parameters.Add(new ParameterDefinition("value", ParameterAttributes.None, field.FieldType));
					il = setter.Body.GetILProcessor();
					il.Append(il.Create(OpCodes.Ldarg_0));
					il.Append(il.Create(OpCodes.Ldarg_1));
					il.Append(il.Create(OpCodes.Stfld, field));
					il.Append(il.Create(OpCodes.Ret));
					Semantics(setter, MethodSemanticsAttributes.Setter);
					helper.Definition.Methods.Add(setter);
					property.SetMethod = setter;
				}
				helper.Definition.Properties.Add(property);
				helper.Properties[moved.Name] = property;
			}
		}

		// Cecil reads a method's semantics from the module on first use and
		// only then keeps a value set: read it before setting it.
		private static void Semantics(MethodDefinition accessor, MethodSemanticsAttributes semantics)
		{
			_ = accessor.SemanticsAttributes;
			accessor.SemanticsAttributes = semantics;
		}

		// The moved fields' initializers leave the owner's constructors; the
		// first one that calls a base constructor gives them to the helpers.
		private void ExtractInitializers()
		{
			var given = false;
			foreach (var constructor in m_owner!.Methods.Where(m => m.IsConstructor && !m.IsStatic && m.HasBody).ToList())
			{
				var flow = Flow.Analyze(constructor, OriginalParameters);
				if (flow.Error != null)
				{
					Problem($"{constructor.FullName}: {flow.Error}");
					continue;
				}
				var code = flow.Code;
				var baseCall = -1;
				var constructorCalls = 0;
				for (var i = 0; i < code.Count; i++)
				{
					if (code[i].OpCode == OpCodes.Call && code[i].Operand is MethodReference { Name: ".ctor", HasThis: true } called
						&& flow.Producer(i, 0) is { } r && IsThis(code[r], constructor))
					{
						constructorCalls++;
						if (baseCall < 0)
							baseCall = called.DeclaringType.FullName == m_owner.FullName ? int.MaxValue : i;
					}
				}
				// C# calls one constructor of the base or the same type; the
				// initializers run once, before it.
				if (constructorCalls > 1)
				{
					Problem($"{constructor.FullName}: calls a constructor on `this` more than once");
					continue;
				}
				if (baseCall == int.MaxValue)
					continue;
				if (baseCall < 0)
				{
					Problem($"{constructor.FullName}: no base constructor call found");
					continue;
				}
				var remove = new List<Instruction>();
				foreach (var (helper, field, start, end) in InitializerBlocks(flow, constructor, baseCall))
				{
					var block = code.Skip(start).Take(end - start + 1).ToList();
					if (!block.Skip(1).Take(block.Count - 2).All(i => Allocates(i, 0)))
					{
						Problem($"{m_plan.Owner}::{field.Name}: its initializer does more than allocate, so running it in the helper's constructor may change order");
						continue;
					}
					if (!given)
						helper.Initializers.Add((field, block));
					remove.AddRange(block);
				}
				var il = constructor.Body.GetILProcessor();
				foreach (var instruction in remove)
					il.Remove(instruction);
				given = true;
				// The helpers are created where the head declares their fields,
				// before the first field after them that has an initializer.
				var headOrder = m_headOwner!.Fields.Select(f => f.Name).ToList();
				flow = Flow.Analyze(constructor, OriginalParameters);
				code = flow.Code;
				var stays = InitializerStarts(flow, constructor);
				foreach (var helper in m_helpers.OrderBy(h => headOrder.IndexOf(h.Plan.Field)))
				{
					var position = headOrder.IndexOf(helper.Plan.Field);
					var next = headOrder.Skip(position + 1).Select(n => stays.TryGetValue(n, out var at) ? at : null).FirstOrDefault(a => a != null);
					var anchor = next ?? BaseCallStart(flow, constructor);
					if (anchor == null || flow.Targets.Contains(flow.Index[anchor]))
					{
						Problem($"{constructor.FullName}: no place to create {helper.Plan.Type}");
						continue;
					}
					il.InsertBefore(anchor, il.Create(OpCodes.Ldarg_0));
					il.InsertBefore(anchor, il.Create(OpCodes.Newobj, Constructor(helper)));
					il.InsertBefore(anchor, il.Create(OpCodes.Stfld, helper.HolderDefinition!));
				}
			}
		}

		// The initializer blocks of the owner's fields before the base
		// constructor call: `ldarg.0; ...; stfld F` from an empty stack, with
		// no branch into or out of it, for the moved fields.
		private IEnumerable<(HelperState Helper, FieldDefinition Field, int Start, int End)> InitializerBlocks(Flow flow, MethodDefinition constructor, int baseCall)
		{
			var code = flow.Code;
			for (var i = 0; i < baseCall; i++)
			{
				if (code[i].OpCode != OpCodes.Stfld || code[i].Operand is not FieldDefinition field || !m_fields.TryGetValue(field, out var moved))
					continue;
				var start = flow.Producer(i, 0);
				if (start == null || !IsThis(code[start.Value], constructor) || flow.Depth(start.Value) != 0
					|| Enumerable.Range(start.Value + 1, i - start.Value).Any(k => flow.Targets.Contains(k))
					|| Enumerable.Range(start.Value, i - start.Value).Any(k => code[k].OpCode.FlowControl is FlowControl.Branch or FlowControl.Cond_Branch))
				{
					Problem($"{constructor.FullName}: the initializer of {field.Name} is not a plain block");
					continue;
				}
				yield return (moved.Helper, field, start.Value, i);
			}
		}

		// The first instruction of each remaining field initializer, by field.
		private static Dictionary<string, Instruction> InitializerStarts(Flow flow, MethodDefinition constructor)
		{
			var starts = new Dictionary<string, Instruction>(StringComparer.Ordinal);
			var code = flow.Code;
			for (var i = 0; i < code.Count; i++)
			{
				if (code[i].OpCode == OpCodes.Call && code[i].Operand is MethodReference { Name: ".ctor" } && flow.Producer(i, 0) is { } r && IsThis(code[r], constructor))
					break;
				if (code[i].OpCode == OpCodes.Stfld && code[i].Operand is FieldReference field && flow.Producer(i, 0) is { } start
					&& IsThis(code[start], constructor) && flow.Depth(start) == 0)
					starts.TryAdd(field.Name, code[start]);
			}
			return starts;
		}

		private static Instruction? BaseCallStart(Flow flow, MethodDefinition constructor)
		{
			var code = flow.Code;
			for (var i = 0; i < code.Count; i++)
			{
				if (code[i].OpCode == OpCodes.Call && code[i].Operand is MethodReference { Name: ".ctor" } && flow.Producer(i, 0) is { } r && IsThis(code[r], constructor))
					return code[r];
			}
			return null;
		}

		// Whether an initializer instruction only allocates, so that running
		// it earlier or later changes nothing: a constant, a new array (which
		// runs no static constructor), a new empty corlib collection, or `new`
		// of a class of this module that has no static constructor and whose
		// constructor only allocates too. Any other `new` may run code with
		// effects: its constructor, or a static constructor it triggers.
		private bool Allocates(Instruction instruction, int depth)
		{
			switch (instruction.OpCode.Code)
			{
				case >= Code.Ldc_I4_M1 and <= Code.Ldc_R8:
				case Code.Ldnull or Code.Ldstr or Code.Newarr:
					return true;
				case Code.Newobj when instruction.Operand is MethodReference constructor:
					if (IsEmptyCollection(constructor))
						return true;
					return depth < 4 && Local(constructor) is { HasBody: true } definition && !definition.DeclaringType.HasGenericParameters
						&& constructor.DeclaringType is not GenericInstanceType && OnlyAllocates(definition, depth + 1);
				default:
					return false;
			}
		}

		// The corlib collections whose constructor without arguments only
		// allocates and runs no code of their element types.
		private static readonly HashSet<string> EmptyCollections = new(StringComparer.Ordinal)
		{
			"System.Collections.Generic.List`1", "System.Collections.Generic.Dictionary`2", "System.Collections.Generic.HashSet`1",
			"System.Collections.Generic.Queue`1", "System.Collections.Generic.Stack`1",
		};

		private static bool IsEmptyCollection(MethodReference constructor) =>
			constructor.Parameters.Count == 0 && constructor.DeclaringType is GenericInstanceType generic
			&& EmptyCollections.Contains(generic.ElementType.FullName)
			&& generic.ElementType.Scope is AssemblyNameReference { Name: "mscorlib" or "netstandard" or "System.Private.CoreLib" or "System.Runtime" or "System.Collections" };

		private bool OnlyAllocates(MethodDefinition constructor, int depth)
		{
			var type = constructor.DeclaringType;
			if (type.IsValueType || type.BaseType?.FullName != "System.Object" || type.Methods.Any(m => m.IsConstructor && m.IsStatic))
				return false;
			foreach (var instruction in constructor.Body.Instructions)
			{
				var ok = instruction.OpCode.Code switch
				{
					Code.Ldarg_0 or Code.Ret or Code.Nop => true,
					Code.Stfld => instruction.Operand is FieldReference f && Local(f.DeclaringType) == constructor.DeclaringType,
					Code.Call => instruction.Operand is MethodReference { Name: ".ctor", DeclaringType.FullName: "System.Object" },
					_ => Allocates(instruction, depth),
				};
				if (!ok)
					return false;
			}
			return true;
		}

		private MethodReference Constructor(HelperState helper)
		{
			var existing = helper.Definition!.Methods.FirstOrDefault(m => m.IsConstructor && !m.IsStatic);
			if (existing != null)
				return existing;
			var constructor = new MethodDefinition(".ctor", MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName
				| MethodAttributes.RTSpecialName, CoreType("Void", true));
			helper.Definition.Methods.Add(constructor);
			return constructor;
		}

		// The helper's constructor: the moved initializers in the head's
		// field order, then the object constructor.
		private void WriteConstructor(HelperState helper)
		{
			var constructor = (MethodDefinition)Constructor(helper);
			var il = constructor.Body.GetILProcessor();
			constructor.Body.Instructions.Clear();
			var order = helper.Head!.Fields.Select(f => f.Name).ToList();
			foreach (var (_, block) in helper.Initializers.OrderBy(b => order.IndexOf(b.Field.Name)))
			{
				foreach (var instruction in block)
					il.Append(instruction);
			}
			il.Append(il.Create(OpCodes.Ldarg_0));
			il.Append(il.Create(OpCodes.Call, new MethodReference(".ctor", CoreType("Void", true), CoreType("Object", false)) { HasThis = true }));
			il.Append(il.Create(OpCodes.Ret));
		}

		private void WriteForwarder(MovedMethod moved)
		{
			var forwarder = moved.Forwarder!;
			var target = moved.Definition!;
			var il = forwarder.Body.GetILProcessor();
			if (target.HasThis)
			{
				il.Append(il.Create(OpCodes.Ldarg_0));
				il.Append(il.Create(OpCodes.Ldfld, moved.Helper.HolderDefinition!));
			}
			foreach (var parameter in forwarder.Parameters)
				il.Append(il.Create(OpCodes.Ldarg, parameter));
			foreach (var append in moved.Append)
			{
				il.Append(il.Create(OpCodes.Ldarg_0));
				if (append != "this")
					il.Append(il.Create(OpCodes.Ldfld, m_appendedFields[append]));
			}
			il.Append(il.Create(target.HasThis ? OpCodes.Callvirt : OpCodes.Call, target));
			il.Append(il.Create(OpCodes.Ret));
		}

		// Members in the head's order: a field, method, property or nested
		// type the head does not have goes last, where the dump shows it.
		private void Order(HelperState helper)
		{
			OrderLike(helper.Definition!, helper.Head!);
			var closures = helper.Definition!.NestedTypes.FirstOrDefault(t => t.Name == "<>c");
			var headClosures = helper.Head!.NestedTypes.FirstOrDefault(t => t.Name == "<>c");
			if (closures != null && headClosures != null)
				OrderLike(closures, headClosures);
		}

		private static void OrderLike(TypeDefinition type, TypeDefinition head)
		{
			static string Strip(string name) => Ordinal.Replace(name, "$1$2#");
			Reorder(type.Fields, head.Fields.Select(f => Strip(f.Name)).ToList(), f => Strip(f.Name));
			Reorder(type.Methods, head.Methods.Select(m => Strip(Key(m))).ToList(), m => Strip(Key(m)));
			Reorder(type.Properties, head.Properties.Select(p => p.Name).ToList(), p => p.Name);
			Reorder(type.NestedTypes, head.NestedTypes.Select(t => Strip(t.Name)).ToList(), t => Strip(t.Name));
		}

		private static void Reorder<T>(Mono.Collections.Generic.Collection<T> items, List<string> order, Func<T, string> key)
		{
			var used = new bool[order.Count];
			var ranked = items.Select((item, index) =>
			{
				var k = key(item);
				var rank = int.MaxValue;
				for (var j = 0; j < order.Count; j++)
				{
					if (!used[j] && order[j] == k)
					{
						used[j] = true;
						rank = j;
						break;
					}
				}
				return (item, rank, index);
			}).OrderBy(r => r.rank).ThenBy(r => r.index).Select(r => r.item).ToList();
			items.Clear();
			foreach (var item in ranked)
				items.Add(item);
		}

		// The owner's fields keep the base's order; each helper field goes
		// right after the field the head declares before it.
		private void OrderOwnerFields()
		{
			var owner = m_owner!;
			var headOrder = m_headOwner!.Fields.Select(f => f.Name).ToList();
			foreach (var helper in m_helpers.OrderBy(h => headOrder.IndexOf(h.Plan.Field)))
			{
				if (helper.HolderDefinition == null)
					continue;
				var position = headOrder.IndexOf(helper.Plan.Field);
				var previous = headOrder.Take(position).Reverse().Select(n => owner.Fields.FirstOrDefault(f => f.Name == n)).FirstOrDefault(f => f != null);
				owner.Fields.Insert(previous == null ? 0 : owner.Fields.IndexOf(previous) + 1, helper.HolderDefinition);
			}
		}

		public void MapMonoScript(List<string> baseTable, List<string> headTable)
		{
			if (baseTable.Count == 0)
				return;
			var owner = m_owner!;
			var ownerEntry = $"{owner.Namespace}|{owner.Name}";
			var flags = new Dictionary<string, string>(StringComparer.Ordinal);
			for (var i = 0; i < baseTable.Count; i++)
			{
				var (path, entries) = ParseRow(baseTable[i]);
				var kept = new List<string>();
				foreach (var entry in entries)
				{
					var space = entry.IndexOf(' ');
					var name = entry[(space + 1)..];
					var bar = name.IndexOf('|');
					if (bar > 0 && (name[..bar] == owner.Name || name[..bar] == owner.FullName) && m_nestedNames.Contains(name[(bar + 1)..]))
					{
						if (!flags.TryAdd(name[(bar + 1)..], entry[..space]))
							Problem($"the base's MonoScript table lists {name} more than once");
					}
					else
						kept.Add(entry);
				}
				baseTable[i] = $"monoscript {path} [{string.Join("; ", kept)}]";
			}
			if (!baseTable.Any(row => ParseRow(row).Entries.Any(e => e.EndsWith(" " + ownerEntry, StringComparison.Ordinal))))
				Problem($"the base's MonoScript table has no row for {ownerEntry}");
			foreach (var helper in m_helpers.Where(h => baseTable.Any(row => ParseRow(row).Path == h.Plan.File)))
				Problem($"the base's MonoScript table already has a row for {helper.Plan.File}");
			foreach (var helper in m_helpers.Where(h => h.Plan.File.Length > 0))
			{
				var entries = new List<string> { $"00000000 {helper.Namespace}|{helper.Name}" };
				foreach (var nested in helper.Head!.NestedTypes.Where(t => m_nestedNames.Contains(t.Name) && helper.Plan.NestedTypes.Any(n => n.Name == t.Name)))
					entries.Add($"{(flags.TryGetValue(nested.Name, out var f) ? f : "00000000")} {helper.Plan.Type}|{nested.Name}");
				baseTable.Add($"monoscript {helper.Plan.File} [{string.Join("; ", entries)}]");
			}
			baseTable.Sort(StringComparer.Ordinal);
			// The generator writes the table's file and type counts as
			// constants beside the arrays. They are redundant, and a compile
			// without the AssetDatabase can leave them zero, so write each
			// side's own decoded table counts; the arrays themselves are
			// compared in the trailer.
			Count(m_module, "TotalFiles", baseTable.Count);
			Count(m_module, "TotalTypes", baseTable.Sum(row => ParseRow(row).Entries.Count));
			Count(m_head, "TotalFiles", headTable.Count);
			Count(m_head, "TotalTypes", headTable.Sum(row => ParseRow(row).Entries.Count));
		}

		private void Count(ModuleDefinition module, string field, int value)
		{
			var get = module.Types.FirstOrDefault(t => t.Name == "UnitySourceGeneratedAssemblyMonoScriptTypes_v1" && t.Namespace.Length == 0)
				?.Methods.FirstOrDefault(m => m.Name == "Get" && m.HasBody);
			var store = get?.Body.Instructions.FirstOrDefault(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference { Name: var name } && name == field);
			var load = store?.Previous;
			if (load == null || load.OpCode.Code is not (Code.Ldc_I4 or Code.Ldc_I4_S or >= Code.Ldc_I4_M1 and <= Code.Ldc_I4_8))
			{
				Problem($"{module.Assembly.Name.Name}'s MonoScript table sets no {field} from a constant");
				return;
			}
			// The form the compiler picks for the new value.
			var constant = value switch
			{
				>= -1 and <= 8 => Instruction.Create(new[] { OpCodes.Ldc_I4_M1, OpCodes.Ldc_I4_0, OpCodes.Ldc_I4_1, OpCodes.Ldc_I4_2, OpCodes.Ldc_I4_3,
					OpCodes.Ldc_I4_4, OpCodes.Ldc_I4_5, OpCodes.Ldc_I4_6, OpCodes.Ldc_I4_7, OpCodes.Ldc_I4_8 }[value + 1]),
				>= sbyte.MinValue and <= sbyte.MaxValue => Instruction.Create(OpCodes.Ldc_I4_S, (sbyte)value),
				_ => Instruction.Create(OpCodes.Ldc_I4, value),
			};
			load.OpCode = constant.OpCode;
			load.Operand = constant.Operand;
		}

		private static (string Path, List<string> Entries) ParseRow(string row)
		{
			var open = row.IndexOf(" [", StringComparison.Ordinal);
			var path = row["monoscript ".Length..open];
			var inner = row[(open + 2)..^1];
			return (path, inner.Length == 0 ? new List<string>() : inner.Split("; ").ToList());
		}

		// ---- Rewriting bodies ----

		private MovedField? FieldOf(FieldReference field)
		{
			if (field is FieldDefinition definition)
				return m_fields.TryGetValue(definition, out var moved) ? moved : null;
			if (!IsOwner(field.DeclaringType))
				return null;
			return m_fieldsByName.TryGetValue(field.Name, out var byName) ? byName : null;
		}

		private MovedMethod? MethodOf(MethodReference method)
		{
			if (method is MethodDefinition definition)
				return m_methods.TryGetValue(definition, out var moved) ? moved : null;
			if (method is GenericInstanceMethod || !IsOwner(method.DeclaringType))
				return null;
			return m_methodsByKey.TryGetValue(Key(method), out var byKey) ? byKey : null;
		}

		private bool IsOwner(TypeReference? type) =>
			type != null && type is not TypeSpecification && type.FullName == m_plan.Owner
			&& (type is TypeDefinition definition ? definition == m_owner : type.Scope.Name == m_plan.Assembly);

		private bool IsHelper(TypeReference? type) =>
			type != null && type is not TypeSpecification && m_helpers.Any(h => h.Plan.Type == type.FullName
				&& (type is TypeDefinition definition ? definition == h.Definition : type.Scope.Name == m_plan.Assembly));

		private bool InHelperContext(MethodDefinition method) => m_methods.ContainsKey(method);

		private int OriginalParameters(MethodReference method) =>
			method is MethodDefinition definition && m_methods.TryGetValue(definition, out var moved)
				? definition.Parameters.Count - moved.Append.Count : method.Parameters.Count;

		// Whether code in this method calls moved methods directly (the owner
		// and the helpers) or through their forwarders (everything else).
		private bool CallsDirectly(MethodDefinition method)
		{
			var top = method.DeclaringType;
			while (top.DeclaringType != null)
				top = top.DeclaringType;
			return IsOwner(top) || IsHelper(top);
		}

		private static bool IsThis(Instruction instruction, MethodDefinition method) =>
			method.HasThis && (instruction.OpCode == OpCodes.Ldarg_0
				|| instruction.OpCode.Code is Code.Ldarg or Code.Ldarg_S && instruction.Operand is ParameterDefinition { Sequence: 0 });

		private bool Rewrite(MethodDefinition method)
		{
			var code = method.Body.Instructions;
			var relevant = InHelperContext(method) || m_movedGenerated.Contains(method.DeclaringType)
				|| code.Any(i => i.Operand is FieldReference f && FieldOf(f) != null || i.Operand is MethodReference m && MethodOf(m) != null
					|| i.Operand != null && m_operands.ContainsKey(i.Operand));
			if (!relevant)
				return false;
			var flow = Flow.Analyze(method, OriginalParameters);
			if (flow.Error != null)
			{
				Problem($"{method.FullName}: {flow.Error}");
				return false;
			}
			var edits = new Edits(flow);
			m_reads.Clear();
			var where = method.DeclaringType.FullName + "::" + method.Name;
			for (var i = 0; i < flow.Code.Count; i++)
			{
				var instruction = flow.Code[i];
				if (instruction.Operand != null && m_operands.TryGetValue(instruction.Operand, out var mapped) && IsHelper(TopOf(method.DeclaringType)))
					edits.Operand(instruction, mapped);
				switch (instruction.Operand)
				{
					case FieldReference f when FieldOf(f) is { } moved:
						RewriteField(method, flow, edits, i, moved, where);
						break;
					case MethodReference m when MethodOf(m) is { } moved:
						RewriteCall(method, flow, edits, i, moved, where);
						break;
				}
				if (InHelperContext(method) && IsThis(instruction, method))
					RemapThis(method, flow, edits, i, where);
				if (IsHelper(ResultType(flow, method, i)) && !(InHelperContext(method) && IsThis(instruction, method)))
					CheckHelperValue(flow, i, where);
			}
			if (m_reads.Count > 0)
				CheckStateReads(flow, where);
			if (edits.Count == 0)
				return false;
			edits.Apply(method.Body);
			m_rewritten += edits.Count;
			return true;
		}

		public static TypeReference? ResultType(Flow flow, MethodDefinition method, int index)
		{
			var instruction = flow.Code[index];
			switch (instruction.OpCode.Code)
			{
				case >= Code.Ldarg_0 and <= Code.Ldarg_3:
				case Code.Ldarg or Code.Ldarg_S:
					var sequence = instruction.Operand is ParameterDefinition p ? p.Sequence : instruction.OpCode.Code - Code.Ldarg_0;
					if (method.HasThis && sequence == 0)
						return method.DeclaringType;
					var parameterIndex = sequence - (method.HasThis ? 1 : 0);
					return parameterIndex < method.Parameters.Count ? method.Parameters[parameterIndex].ParameterType : null;
				case >= Code.Ldloc_0 and <= Code.Ldloc_3:
					return method.Body.Variables[instruction.OpCode.Code - Code.Ldloc_0].VariableType;
				case Code.Ldloc or Code.Ldloc_S:
					return ((VariableDefinition)instruction.Operand).VariableType;
				case Code.Ldfld or Code.Ldsfld:
					return ((FieldReference)instruction.Operand).FieldType;
				case Code.Call or Code.Callvirt:
					var called = (MethodReference)instruction.Operand;
					return called.ReturnType.FullName == "System.Void" ? null : called.ReturnType;
				case Code.Castclass or Code.Isinst:
					return (TypeReference)instruction.Operand;
				case Code.Dup:
					return flow.Producer(index, 0) is { } input ? ResultType(flow, method, input) : null;
				default:
					return null;
			}
		}

		// What a moved member's receiver is: the helper (`this` in moved code,
		// or a value of the helper's type), or an owner to get the helper from
		// (the instruction that loads it is returned as the anchor).
		private (Receiver Kind, int Anchor) Classify(MethodDefinition method, Flow flow, int consumer, int slot, string where)
		{
			var producer = flow.Producer(consumer, slot);
			if (producer == null)
			{
				Problem($"{where}: the receiver of {flow.Code[consumer]} comes from more than one place");
				return (Receiver.Unknown, -1);
			}
			var p = producer.Value;
			if (IsThis(flow.Code[p], method) && InHelperContext(method))
				return (Receiver.Helper, p);
			if (flow.Code[p].OpCode == OpCodes.Dup)
			{
				var input = flow.Producer(p, 0);
				if (input == null)
				{
					Problem($"{where}: the receiver of {flow.Code[consumer]} comes from more than one place");
					return (Receiver.Unknown, -1);
				}
				var (kind, anchor) = Classify(method, flow, p, 0, where);
				if (kind == Receiver.Owner && !flow.Consumers(p).All(c => IsMovedReceiver(flow, c.Index, c.Slot)))
				{
					Problem($"{where}: an owner duplicated at {flow.Code[p]} is also used for something that does not move");
					return (Receiver.Unknown, -1);
				}
				return (kind, anchor);
			}
			var type = ResultType(flow, method, p);
			if (IsHelper(type))
				return (Receiver.Helper, p);
			if (IsOwner(type))
				return (Receiver.Owner, p);
			Problem($"{where}: cannot tell whether {flow.Code[p]} loads the owner, for {flow.Code[consumer]}");
			return (Receiver.Unknown, -1);
		}

		private bool IsMovedReceiver(Flow flow, int index, int slot)
		{
			var instruction = flow.Code[index];
			if (slot != 0)
				return false;
			return instruction.OpCode.Code switch
			{
				Code.Ldfld or Code.Ldflda or Code.Stfld => FieldOf((FieldReference)instruction.Operand) != null,
				Code.Call or Code.Callvirt => instruction.Operand is MethodReference { HasThis: true } m && MethodOf(m) != null,
				_ => false,
			};
		}

		private Instruction HolderLoad(HelperState helper, TypeReference ownerType) =>
			Instruction.Create(OpCodes.Ldfld, Holder(helper, ownerType));

		private FieldReference Holder(HelperState helper, TypeReference ownerType) =>
			helper.HolderDefinition ?? (FieldReference)new FieldReference(helper.Plan.Field, HelperRef(helper, ownerType), ownerType);

		private void RewriteField(MethodDefinition method, Flow flow, Edits edits, int index, MovedField moved, string where)
		{
			var instruction = flow.Code[index];
			var (kind, anchor) = Classify(method, flow, index, 0, where);
			var target = FieldTarget(moved, (FieldReference)instruction.Operand);
			if (kind == Receiver.Helper)
			{
				edits.Operand(instruction, target);
				return;
			}
			if (kind != Receiver.Owner)
				return;
			var ownerType = ((FieldReference)instruction.Operand).DeclaringType;
			// `this.F op= v`: the compiler loads `this` twice for the store and
			// the load, but `this.helper.F op= v` loads the helper once and
			// duplicates it.
			var compound = instruction.OpCode == OpCodes.Ldfld && anchor == index - 1 && index >= 2
				&& IsThis(flow.Code[index - 1], method) && IsThis(flow.Code[index - 2], method)
				&& flow.Consumers(index - 2).Any(c => c.Slot == 0 && flow.Code[c.Index].OpCode == OpCodes.Stfld
					&& flow.Code[c.Index].Operand is FieldReference stored && FieldOf(stored) == moved);
			if (compound)
				edits.Replace(flow.Code[index - 1], OpCodes.Dup, null);
			else
				edits.InsertAfter(flow.Code[anchor], () => HolderLoad(moved.Helper, ownerType), "holder " + moved.Helper.Plan.Field);
			if (moved.Plan.Property != null)
			{
				var property = PropertyTarget(moved, (FieldReference)instruction.Operand);
				if (instruction.OpCode == OpCodes.Ldfld)
					edits.Replace(instruction, OpCodes.Callvirt, property.Getter);
				else if (instruction.OpCode == OpCodes.Stfld && property.Setter != null)
					edits.Replace(instruction, OpCodes.Callvirt, property.Setter);
				else
					Problem($"{where}: {instruction.OpCode} of {moved.Plan.Name}, which is used through the property {moved.Plan.Property} {(instruction.OpCode == OpCodes.Stfld ? "that has no setter" : "that cannot give its address")}");
				return;
			}
			edits.Operand(instruction, target);
		}

		private void RewriteCall(MethodDefinition method, Flow flow, Edits edits, int index, MovedMethod moved, string where)
		{
			var instruction = flow.Code[index];
			var reference = (MethodReference)instruction.Operand;
			var direct = CallsDirectly(method);
			// Another assembly sees the forwarder as the owner's method it was.
			var forwarded = moved.Forwarder != null || !DeclaresOwner && moved.Plan?.Forwarder == true;
			if (instruction.OpCode == OpCodes.Ldftn)
			{
				if (InHelperContext(method) || m_movedGenerated.Contains(method.DeclaringType) || IsHelper(TopOf(method.DeclaringType)))
					edits.Operand(instruction, MethodTarget(moved, reference));
				else if (!direct && forwarded)
				{
					if (moved.Forwarder != null)
						edits.Operand(instruction, moved.Forwarder);
				}
				else
					Problem($"{where}: a delegate to the moved {moved.Key}; make it by hand");
				return;
			}
			if (instruction.OpCode != OpCodes.Call && instruction.OpCode != OpCodes.Callvirt)
			{
				Problem($"{where}: {instruction.OpCode} of the moved {moved.Key}");
				return;
			}
			if (!direct && forwarded)
			{
				// Code elsewhere keeps calling the owner's forwarder.
				if (moved.Forwarder != null)
					edits.Operand(instruction, moved.Forwarder);
				return;
			}
			if (!reference.HasThis)
			{
				edits.Operand(instruction, MethodTarget(moved, reference));
				return;
			}
			var (kind, anchor) = Classify(method, flow, index, 0, where);
			if (kind == Receiver.Unknown)
				return;
			var appended = new List<Instruction>();
			foreach (var append in moved.Append)
			{
				if (kind == Receiver.Helper)
				{
					if (!m_methods.TryGetValue(method, out var self))
					{
						Problem($"{where}: calls {moved.Key} through a closure, which has no owner to append");
						return;
					}
					if (append != "this" && self.StateParameters.TryGetValue(append, out var state))
					{
						// The callee's read of the field now happens at this
						// method's entry.
						appended.Add(Instruction.Create(OpCodes.Ldarg, state));
						m_reads.Add((index, append));
					}
					else if (self.ThisParameter != null)
					{
						appended.Add(Instruction.Create(OpCodes.Ldarg, self.ThisParameter));
						if (append != "this")
							appended.Add(Instruction.Create(OpCodes.Ldfld, StateField(append, reference.DeclaringType)));
					}
					else
					{
						Problem($"{where}: calls {moved.Key}, which takes {append}, but has neither {append} nor this appended");
						return;
					}
				}
				else
				{
					var load = flow.Code[anchor];
					if (!IsSimpleLoad(load) || StoresBetween(flow, anchor, index, load))
					{
						Problem($"{where}: calls {moved.Key} on an owner that {load} loads, which cannot be loaded again for the appended {append}");
						return;
					}
					appended.Add(CloneLoad(load));
					if (append != "this")
						appended.Add(Instruction.Create(OpCodes.Ldfld, StateField(append, reference.DeclaringType)));
				}
			}
			if (kind == Receiver.Owner)
			{
				edits.InsertAfter(flow.Code[anchor], () => HolderLoad(moved.Helper, reference.DeclaringType), "holder " + moved.Helper.Plan.Field);
				edits.Replace(instruction, OpCodes.Callvirt, MethodTarget(moved, reference));
			}
			else
				edits.Operand(instruction, MethodTarget(moved, reference));
			if (appended.Count > 0)
				edits.InsertBefore(instruction, appended);
		}

		private static TypeDefinition TopOf(TypeDefinition type)
		{
			while (type.DeclaringType != null)
				type = type.DeclaringType;
			return type;
		}

		private static bool IsSimpleLoad(Instruction load) =>
			load.OpCode.Code is >= Code.Ldarg_0 and <= Code.Ldloc_3 or Code.Ldarg or Code.Ldarg_S or Code.Ldloc or Code.Ldloc_S;

		private static Instruction CloneLoad(Instruction load) => load.Operand switch
		{
			ParameterDefinition parameter => Instruction.Create(load.OpCode, parameter),
			VariableDefinition variable => Instruction.Create(load.OpCode, variable),
			_ => Instruction.Create(load.OpCode),
		};

		// Whether the local or argument a receiver was loaded from may change
		// between the load and the call: a store to it, or any address taken.
		private static bool StoresBetween(Flow flow, int from, int to, Instruction load)
		{
			var (kind, slot) = Slot(load);
			var store = kind == 'l' ? 'L' : 'A';
			for (var i = from + 1; i < to; i++)
			{
				var (other, stored) = Slot(flow.Code[i]);
				if (other == store && stored == slot)
					return true;
				if (flow.Code[i].OpCode.Code is Code.Ldloca or Code.Ldloca_S or Code.Ldarga or Code.Ldarga_S)
					return true;
			}
			return false;
		}

		// 'l'/'a': a load of a local/argument; 'L'/'A': a store; and its number.
		public static (char Kind, int Slot) Slot(Instruction instruction) => instruction.OpCode.Code switch
		{
			>= Code.Ldarg_0 and <= Code.Ldarg_3 => ('a', instruction.OpCode.Code - Code.Ldarg_0),
			Code.Ldarg or Code.Ldarg_S => ('a', ((ParameterDefinition)instruction.Operand).Sequence),
			Code.Starg or Code.Starg_S => ('A', ((ParameterDefinition)instruction.Operand).Sequence),
			>= Code.Ldloc_0 and <= Code.Ldloc_3 => ('l', instruction.OpCode.Code - Code.Ldloc_0),
			Code.Ldloc or Code.Ldloc_S => ('l', ((VariableDefinition)instruction.Operand).Index),
			>= Code.Stloc_0 and <= Code.Stloc_3 => ('L', instruction.OpCode.Code - Code.Stloc_0),
			Code.Stloc or Code.Stloc_S => ('L', ((VariableDefinition)instruction.Operand).Index),
			_ => ('-', -1),
		};

		// `this` in a moved method: the helper where it is the receiver of a
		// moved member, stored in a moved closure or the target of a
		// delegate to a moved method; an appended field's read becomes that
		// parameter; any other use is the appended owner.
		private void RemapThis(MethodDefinition method, Flow flow, Edits edits, int index, string where)
		{
			var self = m_methods[method];
			var consumers = flow.Consumers(index);
			if (consumers.Count != 1)
			{
				Problem($"{where}: `this` at #{index} is used in more than one place");
				return;
			}
			var (consumer, slot) = consumers[0];
			var instruction = flow.Code[consumer];
			if (instruction.OpCode == OpCodes.Dup)
			{
				if (flow.Consumers(consumer).All(c => IsMovedReceiver(flow, c.Index, c.Slot)))
					return;
				Problem($"{where}: `this` at #{index} is duplicated for something that does not move");
				return;
			}
			if (IsMovedReceiver(flow, consumer, slot))
				return;
			if (instruction.OpCode == OpCodes.Stfld && slot == 1 && IsHelper(((FieldReference)instruction.Operand).FieldType))
				return;
			if (instruction.OpCode == OpCodes.Newobj && slot == 0 && IsDelegateToMoved(flow, consumer))
				return;
			// The appended field itself, not a base class's field it hides.
			if (instruction.OpCode == OpCodes.Ldfld && slot == 0 && instruction.Operand is FieldReference read && self.StateParameters.TryGetValue(read.Name, out var state)
				&& m_appendedFields.TryGetValue(read.Name, out var appended) && ReferenceEquals(read, appended))
			{
				if (consumer != index + 1 || flow.Targets.Contains(consumer))
				{
					Problem($"{where}: the read of {read.Name} at #{consumer} does not follow `this`");
					return;
				}
				edits.Replace(flow.Code[index], OpCodes.Ldarg, state);
				edits.Remove(instruction);
				m_reads.Add((consumer, read.Name));
				return;
			}
			if (instruction.Operand is FieldReference written && instruction.OpCode is { Code: Code.Stfld or Code.Ldflda } && slot == 0
				&& m_appendedFields.ContainsKey(written.Name))
			{
				Problem($"{where}: {(instruction.OpCode == OpCodes.Stfld ? "writes" : "takes the address of")} {written.Name}, which moved methods are given as a parameter");
				return;
			}
			if (self.ThisParameter == null)
			{
				Problem(self.Plan == null
					? $"{where}: a lambda or local function of a moved method uses owner state that stays ({instruction}); in the head it would be a closure over that state"
					: $"{where}: uses the owner ({instruction}) but does not append \"this\"");
				return;
			}
			edits.Replace(flow.Code[index], OpCodes.Ldarg, self.ThisParameter);
			if (instruction.OpCode == OpCodes.Call && slot == 0 && instruction.Operand is MethodReference { HasThis: true } called)
			{
				var target = Local(called) ?? TryResolve(called);
				if (target == null || target.IsVirtual)
					Problem($"{where}: {(target == null ? "cannot read whether " + called.FullName + " is virtual" : "a non-virtual call to the virtual " + called.FullName + " (base.)")}; it cannot move to the owner parameter");
				else
					edits.Replace(instruction, OpCodes.Callvirt, called);
			}
		}

		// Whether a `newobj` makes a delegate (object, IntPtr) to a moved
		// method or a method of a helper: only then may its target be the
		// helper. A delegate to anything else (`GetType`, a method that stays)
		// would run on another object.
		private bool IsDelegateToMoved(Flow flow, int newobj) =>
			flow.Code[newobj].Operand is MethodReference { Parameters.Count: 2 } constructor
			&& constructor.Parameters[1].ParameterType.FullName == "System.IntPtr"
			&& flow.Producer(newobj, 1) is { } pointer && flow.Code[pointer].OpCode == OpCodes.Ldftn
			&& flow.Code[pointer].Operand is MethodReference function
			&& (MethodOf(function) != null || Local(function) is { } resolved && IsHelper(TopOf(resolved.DeclaringType)));

		internal static MethodDefinition? TryResolve(MethodReference method)
		{
			try
			{
				return method.Resolve();
			}
			catch (AssemblyResolutionException)
			{
				return null;
			}
		}

		// A moved method is given an appended field's value when it is
		// called, where it used to read the field at the point of use (or
		// pass it on to a moved method it calls). That is the same value
		// when nothing can run or store in between, which the method's own
		// code shows: no path from the entry to the read (loops included, so
		// a call late in one iteration comes before a read early in the next)
		// may pass an instruction that runs other code or stores to the field
		// or through an address (MayChange). What a call would run is not
		// followed: a model of what corlib and Unity call back into cannot be
		// shown complete (the 2026-12-11 reviews of writer reachability kept
		// finding callbacks it missed). A method with any exception handler is
		// refused outright: its try, catch, filter and finally paths are not
		// modelled, so a read after code that may run would use the value
		// captured before it. A readonly field is no exception, since
		// reflection writes those as well. A read the rule refuses is made
		// live instead: the method appends "this" and reads owner.F where and
		// as often as the original read this.F.
		private void CheckStateReads(Flow flow, string where)
		{
			var code = flow.Code;
			var body = flow.Method.Body;
			if (body.HasExceptionHandlers)
			{
				foreach (var (read, name) in m_reads.Distinct())
					Problem($"{where}: reads {name} at {code[read]} in a method with an exception handler; exception flow is not "
						+ "modelled; append \"this\" and read it live");
				return;
			}
			var predecessors = Predecessors(flow);
			foreach (var (read, name) in m_reads.Distinct())
			{
				var field = m_appendedFields[name];
				var seen = new HashSet<int>();
				var queue = new Queue<int>(predecessors[read]);
				while (queue.Count > 0)
				{
					var i = queue.Dequeue();
					if (!seen.Add(i))
						continue;
					foreach (var p in predecessors[i])
						queue.Enqueue(p);
				}
				var between = seen.OrderBy(i => i).Select(i => MayChange(code[i], field) is { } why ? $"IL_{code[i].Offset:x4} {Spelled(code[i])}: {why}" : null)
					.OfType<string>().Distinct().ToList();
				if (between.Count == 0)
				{
					m_stateReads.Add($"{name} in {where} (nothing runs or stores before the read)");
					continue;
				}
				Problem($"{where}: reads {name} at {code[read]} after instructions that may run other code or store to it (the moved method is given "
					+ "its value when it is called; append \"this\" and read it live):\n    " + string.Join("\n    ", between));
			}
		}

		// Why an instruction on a path to a read of appended state may change
		// the field, or null when it can neither run other code nor store to
		// it. An instruction this does not know is assumed to.
		private static string? MayChange(Instruction instruction, FieldDefinition field)
		{
			switch (instruction.OpCode.Code)
			{
				case Code.Call or Code.Callvirt or Code.Calli or Code.Newobj or Code.Jmp:
					return "may run other code";
				case Code.Ldsfld or Code.Ldsflda or Code.Stsfld:
					return InitializerReason(((FieldReference)instruction.Operand).DeclaringType);
				case Code.Box:
					return InitializerReason((TypeReference)instruction.Operand);
				case Code.Ldftn or Code.Ldvirtftn:
					return InitializerReason((MethodReference)instruction.Operand);
				case Code.Stfld or Code.Ldflda:
				{
					// The field on any object (another reference may be the
					// owner), and a store into a struct, which may be the
					// field itself through an address.
					var target = (FieldReference)instruction.Operand;
					if (target.Name == field.Name)
						return instruction.OpCode.Code == Code.Stfld ? "may store to the field" : "takes the field's address";
					return instruction.OpCode.Code == Code.Stfld && TryResolveType(target.DeclaringType) is not { IsValueType: false } ? "stores through an address" : null;
				}
				case Code.Stind_Ref or Code.Stind_I or Code.Stind_I1 or Code.Stind_I2 or Code.Stind_I4 or Code.Stind_I8 or Code.Stind_R4 or Code.Stind_R8
					or Code.Stobj or Code.Initobj or Code.Cpobj or Code.Cpblk or Code.Initblk:
					return "stores through an address";
			}
			return Inert.Contains(instruction.OpCode.Code) ? null : "not an instruction the proof knows cannot run code";
		}

		// Instructions that run no code of anyone's and store only to the
		// evaluation stack, locals, arguments and array elements (an array
		// element is never a field). Prefixes are inert themselves; the
		// instruction they prefix is classified on its own.
		private static readonly HashSet<Code> Inert = new()
		{
			Code.Nop, Code.Break, Code.Dup, Code.Pop, Code.Ret, Code.Throw, Code.Rethrow, Code.Leave, Code.Leave_S, Code.Endfinally, Code.Endfilter,
			Code.Ldarg_0, Code.Ldarg_1, Code.Ldarg_2, Code.Ldarg_3, Code.Ldarg_S, Code.Ldarg, Code.Ldarga_S, Code.Ldarga, Code.Starg_S, Code.Starg,
			Code.Ldloc_0, Code.Ldloc_1, Code.Ldloc_2, Code.Ldloc_3, Code.Ldloc_S, Code.Ldloc, Code.Ldloca_S, Code.Ldloca,
			Code.Stloc_0, Code.Stloc_1, Code.Stloc_2, Code.Stloc_3, Code.Stloc_S, Code.Stloc,
			Code.Ldnull, Code.Ldc_I4_M1, Code.Ldc_I4_0, Code.Ldc_I4_1, Code.Ldc_I4_2, Code.Ldc_I4_3, Code.Ldc_I4_4, Code.Ldc_I4_5, Code.Ldc_I4_6,
			Code.Ldc_I4_7, Code.Ldc_I4_8, Code.Ldc_I4_S, Code.Ldc_I4, Code.Ldc_I8, Code.Ldc_R4, Code.Ldc_R8, Code.Ldstr, Code.Ldtoken,
			Code.Br_S, Code.Brfalse_S, Code.Brtrue_S, Code.Beq_S, Code.Bge_S, Code.Bgt_S, Code.Ble_S, Code.Blt_S, Code.Bne_Un_S, Code.Bge_Un_S, Code.Bgt_Un_S,
			Code.Ble_Un_S, Code.Blt_Un_S, Code.Br, Code.Brfalse, Code.Brtrue, Code.Beq, Code.Bge, Code.Bgt, Code.Ble, Code.Blt, Code.Bne_Un, Code.Bge_Un,
			Code.Bgt_Un, Code.Ble_Un, Code.Blt_Un, Code.Switch,
			Code.Ldind_I1, Code.Ldind_U1, Code.Ldind_I2, Code.Ldind_U2, Code.Ldind_I4, Code.Ldind_U4, Code.Ldind_I8, Code.Ldind_I, Code.Ldind_R4, Code.Ldind_R8,
			Code.Ldind_Ref, Code.Ldobj, Code.Ldfld,
			Code.Add, Code.Sub, Code.Mul, Code.Div, Code.Div_Un, Code.Rem, Code.Rem_Un, Code.And, Code.Or, Code.Xor, Code.Shl, Code.Shr, Code.Shr_Un, Code.Neg,
			Code.Not, Code.Add_Ovf, Code.Add_Ovf_Un, Code.Mul_Ovf, Code.Mul_Ovf_Un, Code.Sub_Ovf, Code.Sub_Ovf_Un, Code.Ceq, Code.Cgt, Code.Cgt_Un, Code.Clt,
			Code.Clt_Un, Code.Ckfinite,
			Code.Conv_I1, Code.Conv_I2, Code.Conv_I4, Code.Conv_I8, Code.Conv_R4, Code.Conv_R8, Code.Conv_U4, Code.Conv_U8, Code.Conv_R_Un, Code.Conv_U2,
			Code.Conv_U1, Code.Conv_I, Code.Conv_U, Code.Conv_Ovf_I1_Un, Code.Conv_Ovf_I2_Un, Code.Conv_Ovf_I4_Un, Code.Conv_Ovf_I8_Un, Code.Conv_Ovf_U1_Un,
			Code.Conv_Ovf_U2_Un, Code.Conv_Ovf_U4_Un, Code.Conv_Ovf_U8_Un, Code.Conv_Ovf_I_Un, Code.Conv_Ovf_U_Un, Code.Conv_Ovf_I1, Code.Conv_Ovf_U1,
			Code.Conv_Ovf_I2, Code.Conv_Ovf_U2, Code.Conv_Ovf_I4, Code.Conv_Ovf_U4, Code.Conv_Ovf_I8, Code.Conv_Ovf_U8, Code.Conv_Ovf_I, Code.Conv_Ovf_U,
			Code.Castclass, Code.Isinst, Code.Unbox, Code.Unbox_Any, Code.Newarr, Code.Ldlen, Code.Ldelema,
			Code.Ldelem_I1, Code.Ldelem_U1, Code.Ldelem_I2, Code.Ldelem_U2, Code.Ldelem_I4, Code.Ldelem_U4, Code.Ldelem_I8, Code.Ldelem_I, Code.Ldelem_R4,
			Code.Ldelem_R8, Code.Ldelem_Ref, Code.Ldelem_Any, Code.Stelem_I, Code.Stelem_I1, Code.Stelem_I2, Code.Stelem_I4, Code.Stelem_I8, Code.Stelem_R4,
			Code.Stelem_R8, Code.Stelem_Ref, Code.Stelem_Any, Code.Localloc, Code.Sizeof,
			Code.Unaligned, Code.Volatile, Code.Tail, Code.Constrained, Code.Readonly, Code.No,
		};

		// Why touching a static field of the type, boxing it or taking a
		// function pointer to one of its methods may run other code, or null.
		// The type's own static constructor runs on first access, and so does
		// its module's initializer (the <Module> type's static constructor,
		// which [ModuleInitializer] writes); either may run any code.
		private static string? InitializerReason(TypeReference type)
		{
			if (TryResolveType(type) is not { } definition)
				return "may run a static constructor or a module initializer";
			if (!definition.IsBeforeFieldInit || definition.Methods.Any(m => m.IsConstructor && m.IsStatic))
				return "may run a static constructor";
			return HasModuleInitializer(definition.Module) ? "may run a module initializer" : null;
		}

		// A function pointer does not invoke the method, but touching a module
		// with a module initializer runs it before anything else in that module.
		private static string? InitializerReason(MethodReference method) =>
			TryResolve(method) is not { } definition || HasModuleInitializer(definition.Module) ? "may run a module initializer" : null;

		private static bool HasModuleInitializer(ModuleDefinition module) =>
			module.Types.FirstOrDefault(t => t.Name == "<Module>") is { } global
			&& global.Methods.Any(m => m.IsConstructor && m.IsStatic);

		public static TypeDefinition? TryResolveType(TypeReference type)
		{
			try
			{
				return type.Resolve();
			}
			catch (AssemblyResolutionException)
			{
				return null;
			}
		}

		private static string Spelled(Instruction instruction) => instruction.Operand switch
		{
			MethodReference m => $"{instruction.OpCode} {m.DeclaringType.FullName}::{m.Name}",
			FieldReference f => $"{instruction.OpCode} {f.DeclaringType.FullName}::{f.Name}",
			TypeReference t => $"{instruction.OpCode} {t.FullName}",
			_ => instruction.OpCode.ToString(),
		};

		private static FieldDefinition? Local(FieldReference field) => field as FieldDefinition;

		// The instructions control can come from along the method's ordinary
		// flow: fall-through and branches. Methods with exception handlers are
		// refused before this is called, so no handler edges are needed.
		public static List<int>[] Predecessors(Flow flow)
		{
			var code = flow.Code;
			var predecessors = Enumerable.Range(0, code.Count).Select(_ => new List<int>()).ToArray();
			for (var i = 0; i < code.Count; i++)
			{
				var instruction = code[i];
				var next = new List<int>();
				switch (instruction.OpCode.FlowControl)
				{
					case FlowControl.Branch:
						next.Add(flow.Index[(Instruction)instruction.Operand]);
						break;
					case FlowControl.Cond_Branch:
						if (instruction.Operand is Instruction[] targets)
							next.AddRange(targets.Select(t => flow.Index[t]));
						else
							next.Add(flow.Index[(Instruction)instruction.Operand]);
						next.Add(i + 1);
						break;
					case FlowControl.Return or FlowControl.Throw:
						break;
					default:
						next.Add(i + 1);
						break;
				}
				foreach (var target in next.Where(t => t < code.Count).Distinct())
					predecessors[target].Add(i);
			}
			return predecessors;
		}

		// A value of the helper's type outside moved methods (a moved
		// closure's `<>4__this`) may only reach moved members.
		private void CheckHelperValue(Flow flow, int index, string where)
		{
			foreach (var (consumer, slot) in flow.Consumers(index))
			{
				var instruction = flow.Code[consumer];
				if (IsMovedReceiver(flow, consumer, slot)
					|| instruction.OpCode == OpCodes.Stfld && slot == 1 && IsHelper(((FieldReference)instruction.Operand).FieldType)
					|| instruction.OpCode == OpCodes.Newobj && slot == 0 && IsDelegateToMoved(flow, consumer)
					|| Slot(instruction).Kind == 'L' && IsHelper(StoredType(flow, consumer))
					|| instruction.OpCode == OpCodes.Dup)
					continue;
				Problem($"{where}: the closure reaches the owner through {flow.Code[index]} for {instruction}, which does not move; "
					+ "in the head it would capture that state instead");
			}
		}

		private TypeReference? StoredType(Flow flow, int index)
		{
			var (_, slot) = Slot(flow.Code[index]);
			var variables = flow.Method.Body.Variables;
			return slot >= 0 && slot < variables.Count ? variables[slot].VariableType : null;
		}

		private FieldReference FieldTarget(MovedField moved, FieldReference original) =>
			moved.Definition ?? (FieldReference)new FieldReference(original.Name, original.FieldType, HelperRef(moved.Helper, original.DeclaringType));

		private (MethodReference Getter, MethodReference? Setter) PropertyTarget(MovedField moved, FieldReference original)
		{
			if (moved.Helper.Properties.TryGetValue(moved.Plan.Name, out var property))
				return (property.GetMethod, property.SetMethod);
			var helper = HelperRef(moved.Helper, original.DeclaringType);
			var fieldType = original.FieldType;
			var getter = new MethodReference("get_" + moved.Plan.Property, fieldType, helper) { HasThis = true };
			MethodReference? setter = null;
			if (moved.Plan.Setter)
			{
				setter = new MethodReference("set_" + moved.Plan.Property, m_module.TypeSystem.Void, helper) { HasThis = true };
				setter.Parameters.Add(new ParameterDefinition(fieldType));
			}
			return (getter, setter);
		}

		private MethodReference MethodTarget(MovedMethod moved, MethodReference original)
		{
			if (moved.Definition != null)
				return moved.Definition;
			var target = new MethodReference(original.Name, original.ReturnType, HelperRef(moved.Helper, original.DeclaringType))
			{
				HasThis = original.HasThis,
				ExplicitThis = original.ExplicitThis,
				CallingConvention = original.CallingConvention,
			};
			foreach (var parameter in original.Parameters)
				target.Parameters.Add(new ParameterDefinition(parameter.ParameterType));
			foreach (var append in moved.Append)
				target.Parameters.Add(new ParameterDefinition(append == "this" ? original.DeclaringType : ImportedStateType(append, original.DeclaringType)));
			return target;
		}

		private FieldReference StateField(string name, TypeReference ownerType)
		{
			if (m_appendedFields.TryGetValue(name, out var definition) && definition.Module == m_module)
				return definition;
			return new FieldReference(name, ImportedStateType(name, ownerType), ownerType);
		}

		private TypeReference ImportedStateType(string name, TypeReference ownerType)
		{
			var field = ownerType.Resolve()?.Fields.FirstOrDefault(f => f.Name == name);
			if (field == null)
			{
				Problem($"cannot read the type of {m_plan.Owner}::{name} from the owner's assembly");
				return m_module.TypeSystem.Object;
			}
			return m_module.ImportReference(field.FieldType);
		}

		private readonly Dictionary<string, TypeReference> m_helperRefs = new(StringComparer.Ordinal);

		private TypeReference HelperRef(HelperState helper, TypeReference ownerType)
		{
			if (helper.Definition != null)
				return helper.Definition;
			if (!m_helperRefs.TryGetValue(helper.Plan.Type, out var reference))
				m_helperRefs[helper.Plan.Type] = reference = new TypeReference(helper.Namespace, helper.Name, m_module, ownerType.Scope);
			return reference;
		}

		// ---- Another assembly ----

		private void ApplyReferences()
		{
			if (!m_module.AssemblyReferences.Any(r => r.Name == m_plan.Assembly))
				return;
			var touched = m_module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).ToList().Where(Rewrite).ToList();
			// Nested types that moved are named under their helper.
			foreach (var reference in m_module.GetTypeReferences().ToList())
			{
				if (reference.DeclaringType != null && IsOwner(reference.DeclaringType) && m_nestedNames.Contains(reference.Name))
				{
					var helper = m_helpers.First(h => h.Plan.NestedTypes.Any(n => n.Name == reference.Name));
					reference.DeclaringType = HelperRef(helper, reference.DeclaringType);
				}
			}
			// Named as the head names them, with the nested types moved.
			foreach (var method in touched)
				m_touched.Add(method.DeclaringType.FullName + "::" + Key(method));
		}

		private static FieldAttributes FieldAccess(string access) => access switch
		{
			"private" => FieldAttributes.Private,
			"internal" => FieldAttributes.Assembly,
			"protected" => FieldAttributes.Family,
			"public" => FieldAttributes.Public,
			"protected internal" => FieldAttributes.FamORAssem,
			"private protected" => FieldAttributes.FamANDAssem,
			_ => throw new ArgumentException($"unknown access \"{access}\""),
		};

		private static MethodAttributes MethodAccess(string access) => access switch
		{
			"private" => MethodAttributes.Private,
			"internal" => MethodAttributes.Assembly,
			"protected" => MethodAttributes.Family,
			"public" => MethodAttributes.Public,
			"protected internal" => MethodAttributes.FamORAssem,
			"private protected" => MethodAttributes.FamANDAssem,
			_ => throw new ArgumentException($"unknown access \"{access}\""),
		};

		private static TypeAttributes NestedAccess(string access) => access switch
		{
			"private" => TypeAttributes.NestedPrivate,
			"internal" => TypeAttributes.NestedAssembly,
			"protected" => TypeAttributes.NestedFamily,
			"public" => TypeAttributes.NestedPublic,
			"protected internal" => TypeAttributes.NestedFamORAssem,
			"private protected" => TypeAttributes.NestedFamANDAssem,
			_ => throw new ArgumentException($"unknown access \"{access}\""),
		};
	}

	// The edits to one body, decided on the unchanged instructions and
	// applied together.
	private sealed class Edits
	{
		private readonly Flow m_flow;
		private readonly Dictionary<Instruction, (OpCode OpCode, object? Operand)> m_replace = new();
		private readonly Dictionary<Instruction, List<(string Key, Func<Instruction> Make)>> m_after = new();
		private readonly Dictionary<Instruction, List<Instruction>> m_before = new();
		private readonly HashSet<Instruction> m_remove = new();

		public Edits(Flow flow) => m_flow = flow;

		public int Count => m_replace.Count + m_after.Values.Sum(a => a.Count) + m_before.Values.Sum(b => b.Count) + m_remove.Count;

		public void Operand(Instruction instruction, object operand)
		{
			if (ReferenceEquals(instruction.Operand, operand))
				return;
			var opcode = m_replace.TryGetValue(instruction, out var earlier) ? earlier.OpCode : instruction.OpCode;
			m_replace[instruction] = (opcode, operand);
		}

		public void Replace(Instruction instruction, OpCode opcode, object? operand) => m_replace[instruction] = (opcode, operand);

		// After the instruction that loads an owner: one load of the helper,
		// however many moved uses share the owner (through `dup`).
		public void InsertAfter(Instruction anchor, Func<Instruction> make, string key)
		{
			if (!m_after.TryGetValue(anchor, out var list))
				m_after[anchor] = list = new List<(string, Func<Instruction>)>();
			if (!list.Any(e => e.Key == key))
				list.Add((key, make));
		}

		public void InsertBefore(Instruction anchor, List<Instruction> instructions)
		{
			if (!m_before.TryGetValue(anchor, out var list))
				m_before[anchor] = list = new List<Instruction>();
			list.AddRange(instructions);
		}

		public void Remove(Instruction instruction) => m_remove.Add(instruction);

		public void Apply(MethodBody body)
		{
			var il = body.GetILProcessor();
			foreach (var (instruction, (opcode, operand)) in m_replace)
			{
				instruction.OpCode = opcode;
				instruction.Operand = operand;
			}
			foreach (var (anchor, list) in m_after)
			{
				var at = anchor;
				foreach (var (_, make) in list)
				{
					var made = make();
					il.InsertAfter(at, made);
					at = made;
				}
			}
			foreach (var (anchor, list) in m_before)
			{
				foreach (var instruction in list)
					il.InsertBefore(anchor, instruction);
				// Code that jumped to the call now jumps to the appended
				// arguments in front of it.
				foreach (var branch in body.Instructions)
				{
					if (branch.Operand == anchor && branch.OpCode.FlowControl is FlowControl.Branch or FlowControl.Cond_Branch)
						branch.Operand = list[0];
					else if (branch.Operand is Instruction[] targets)
					{
						for (var i = 0; i < targets.Length; i++)
						{
							if (targets[i] == anchor)
								targets[i] = list[0];
						}
					}
				}
			}
			foreach (var instruction in m_remove)
				il.Remove(instruction);
		}
	}

	// The evaluation stack of a body: for each instruction, which
	// instructions pushed each value it pops (one, unless control flow merges
	// two pushes into one slot). Exception handlers start with the exception
	// object (-1).
	internal sealed class Flow
	{
		public List<Instruction> Code { get; }
		public Dictionary<Instruction, int> Index { get; }
		public HashSet<int> Targets { get; } = new();
		public string? Error { get; private set; }
		private readonly List<int[]>?[] m_before;
		private readonly List<int[]>[] m_popped;
		private readonly Dictionary<int, List<(int Index, int Slot)>> m_consumers = new();
		private readonly MethodDefinition m_method;
		private Func<MethodReference, int>? m_parameters;

		public MethodDefinition Method => m_method;

		private Flow(MethodDefinition method)
		{
			m_method = method;
			Code = method.Body.Instructions.ToList();
			Index = new Dictionary<Instruction, int>();
			for (var i = 0; i < Code.Count; i++)
				Index[Code[i]] = i;
			m_before = new List<int[]>?[Code.Count];
			m_popped = new List<int[]>[Code.Count];
		}

		// parameters: how many parameters a called method had before the
		// move appended some (the bodies are read as the base compiled them).
		public static Flow Analyze(MethodDefinition method, Func<MethodReference, int>? parameters = null)
		{
			var flow = new Flow(method) { m_parameters = parameters };
			try
			{
				flow.Run();
			}
			catch (InvalidOperationException e)
			{
				flow.Error = e.Message;
			}
			return flow;
		}

		public int Depth(int index) => m_before[index]?.Count ?? -1;

		// The single instruction that pushed the value at slot (0 = the
		// deepest value the instruction pops), or null.
		public int? Producer(int index, int slot)
		{
			var popped = m_popped[index];
			if (popped == null || slot >= popped.Count || popped[slot].Length != 1 || popped[slot][0] < 0)
				return null;
			return popped[slot][0];
		}

		// Every instruction that may have pushed the value at slot, or null when
		// one of them is unknown (an exception handler's exception object).
		public int[]? Producers(int index, int slot)
		{
			var popped = m_popped[index];
			if (popped == null || slot >= popped.Count || popped[slot].Any(p => p < 0))
				return null;
			return popped[slot];
		}

		public List<(int Index, int Slot)> Consumers(int producer) =>
			m_consumers.TryGetValue(producer, out var list) ? list : new List<(int, int)>();

		private void Run()
		{
			var body = m_method.Body;
			var work = new Stack<int>();
			void Merge(int target, List<int[]> stack)
			{
				var existing = m_before[target];
				if (existing == null)
				{
					m_before[target] = stack.Select(s => s.ToArray()).ToList();
					work.Push(target);
					return;
				}
				if (existing.Count != stack.Count)
					throw new InvalidOperationException($"stack heights differ at #{target}");
				var changed = false;
				for (var i = 0; i < stack.Count; i++)
				{
					var union = existing[i].Union(stack[i]).OrderBy(x => x).ToArray();
					if (union.Length != existing[i].Length)
					{
						existing[i] = union;
						changed = true;
					}
				}
				if (changed)
					work.Push(target);
			}
			if (Code.Count > 0)
				Merge(0, new List<int[]>());
			foreach (var handler in body.ExceptionHandlers)
			{
				Targets.Add(Index[handler.HandlerStart]);
				var exception = handler.HandlerType is ExceptionHandlerType.Catch or ExceptionHandlerType.Filter
					? new List<int[]> { new[] { -1 } } : new List<int[]>();
				Merge(Index[handler.HandlerStart], exception);
				if (handler.FilterStart != null)
				{
					Targets.Add(Index[handler.FilterStart]);
					Merge(Index[handler.FilterStart], new List<int[]> { new[] { -1 } });
				}
			}
			while (work.Count > 0)
			{
				var i = work.Pop();
				var instruction = Code[i];
				var stack = m_before[i]!.Select(s => s.ToArray()).ToList();
				var pops = Pops(instruction, stack.Count);
				if (pops > stack.Count)
					throw new InvalidOperationException($"#{i} {instruction.OpCode} pops more than the stack holds");
				stack.RemoveRange(stack.Count - pops, pops);
				for (var p = 0; p < Pushes(instruction); p++)
					stack.Add(new[] { i });
				switch (instruction.OpCode.FlowControl)
				{
					case FlowControl.Branch:
						Targets.Add(Index[(Instruction)instruction.Operand]);
						Merge(Index[(Instruction)instruction.Operand], instruction.OpCode.Code is Mono.Cecil.Cil.Code.Leave or Mono.Cecil.Cil.Code.Leave_S
							? new List<int[]>() : stack);
						break;
					case FlowControl.Cond_Branch:
						if (instruction.Operand is Instruction[] targets)
						{
							foreach (var target in targets)
							{
								Targets.Add(Index[target]);
								Merge(Index[target], stack);
							}
						}
						else
						{
							Targets.Add(Index[(Instruction)instruction.Operand]);
							Merge(Index[(Instruction)instruction.Operand], stack);
						}
						if (i + 1 < Code.Count)
							Merge(i + 1, stack);
						break;
					case FlowControl.Return or FlowControl.Throw:
						break;
					default:
						if (instruction.OpCode.Code is Mono.Cecil.Cil.Code.Endfinally or Mono.Cecil.Cil.Code.Endfilter)
							break;
						if (i + 1 < Code.Count)
							Merge(i + 1, stack);
						break;
				}
			}
			for (var i = 0; i < Code.Count; i++)
			{
				var before = m_before[i];
				if (before == null)
				{
					m_popped[i] = new List<int[]>();
					continue;
				}
				var pops = Pops(Code[i], before.Count);
				m_popped[i] = before.Skip(before.Count - pops).ToList();
				for (var slot = 0; slot < pops; slot++)
				{
					foreach (var producer in m_popped[i][slot].Where(p => p >= 0))
					{
						if (!m_consumers.TryGetValue(producer, out var list))
							m_consumers[producer] = list = new List<(int, int)>();
						list.Add((i, slot));
					}
				}
			}
		}

		private int Pops(Instruction instruction, int height)
		{
			switch (instruction.OpCode.StackBehaviourPop)
			{
				case StackBehaviour.Pop0:
					return 0;
				case StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref:
					return 1;
				case StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi or StackBehaviour.Popi_popi8
					or StackBehaviour.Popi_popr4 or StackBehaviour.Popi_popr8 or StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi:
					return 2;
				case StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8
					or StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref:
					return 3;
				case StackBehaviour.PopAll:
					return height;
				case StackBehaviour.Varpop:
					switch (instruction.OpCode.Code)
					{
						case Mono.Cecil.Cil.Code.Ret:
							return m_method.ReturnType.FullName == "System.Void" ? 0 : 1;
						case Mono.Cecil.Cil.Code.Newobj:
							return Parameters((MethodReference)instruction.Operand);
						case Mono.Cecil.Cil.Code.Calli:
							var site = (CallSite)instruction.Operand;
							return site.Parameters.Count + (site.HasThis && !site.ExplicitThis ? 1 : 0) + 1;
						default:
							var method = (MethodReference)instruction.Operand;
							return Parameters(method) + (method.HasThis && !method.ExplicitThis ? 1 : 0);
					}
				default:
					throw new InvalidOperationException($"unknown pop behaviour of {instruction.OpCode}");
			}
		}

		private int Parameters(MethodReference method) => m_parameters?.Invoke(method) ?? method.Parameters.Count;

		private static int Pushes(Instruction instruction)
		{
			switch (instruction.OpCode.StackBehaviourPush)
			{
				case StackBehaviour.Push0:
					return 0;
				case StackBehaviour.Push1_push1:
					return 2;
				case StackBehaviour.Varpush:
					if (instruction.OpCode.Code == Mono.Cecil.Cil.Code.Newobj)
						return 1;
					var returnType = instruction.Operand is CallSite site ? site.ReturnType : ((MethodReference)instruction.Operand).ReturnType;
					return returnType.FullName == "System.Void" ? 0 : 1;
				default:
					return 1;
			}
		}
	}
}
