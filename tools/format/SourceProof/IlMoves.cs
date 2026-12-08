using System.Text.Json;
using Mono.Cecil;

namespace SourceProof;

// --member-moves: members moved to another type of the same assembly, and
// possibly renamed, with bodies that must stay identical (H3g, the G2 and X
// slices). The mapping is a JSON array of moves, each a member's
// documentation comment ID in the base and in the head:
//
//   [ { "assembly": "Assembly-CSharp",
//       "old": "P:WPFMonoBehaviour.levelManager",
//       "new": "P:RiseAndSwine.Core.SceneObjects.LevelManager" },
//     { "assembly": "Assembly-CSharp",
//       "old": "F:WPFMonoBehaviour.s_levelManager",
//       "new": "F:RiseAndSwine.Core.SceneObjects.s_levelManager" } ]
//
// The base is changed in memory before it is dumped (IlLayout): in the
// assembly that declares them, each member's definition moves to the new
// type under its new name, a property or event with its accessors (get_Old
// becomes get_New) and its backing field; every reference to a moved member
// from another assembly is pointed at the new type and name. A type the base
// does not have is made for the moved members, and its declaration (flags,
// base type, attributes) is printed for the reviewer, not compared. The
// moved fields take their places in the head's field order, as long as the
// other fields keep theirs. Then IlLayout compares both builds: a body that
// changed, a use the move missed, a member outside the mapping that moved or
// changed, is a difference.
//
// Refused: a static member moved from or to a type with a static
// constructor (explicit, or static field initializers: using the member could
// run that type's initializer before and another one, or none, after), a
// member of a generic type, an indexer, a method with
// compiler-generated code (lambdas, local functions, iterators: their
// generated types and names would move too), a move between assemblies, a
// new member the base already has or an old one the head still has.
internal static class IlMoves
{
	// Access, when given, is the moved member's accessibility in the head
	// (H3g-2: a protected static cache becomes private, or internal where
	// other types read it); the base's member takes it in memory, and the
	// change is printed for the reviewer.
	public sealed record Move(string Assembly, string Old, string New, string? Access = null)
	{
		public char Kind => Old[0];

		public string OldType => TypeOf(Old);

		public string NewType => TypeOf(New);

		public string OldName => NameOf(Old);

		public string NewName => NameOf(New);

		private static string Head(string id)
		{
			var body = id[2..];
			var parameters = body.IndexOf('(');
			return parameters >= 0 ? body[..parameters] : body;
		}

		private static string TypeOf(string id) => Head(id)[..Math.Max(0, Head(id).LastIndexOf('.'))];

		private static string NameOf(string id)
		{
			var name = Head(id)[(Head(id).LastIndexOf('.') + 1)..];
			var arity = name.IndexOf("``", StringComparison.Ordinal);
			return arity >= 0 ? name[..arity] : name;
		}

		public string Parameters(string id) => id.Contains('(') ? id[id.IndexOf('(')..] : "";
	}

	// The declaring type of a move's new member as the head names it.
	internal sealed record Shape(string Namespace, string[] Names, bool IsValueType, TypeAttributes Attributes, string Declaration)
	{
		public string FullName => (Namespace.Length == 0 ? "" : Namespace + ".") + string.Join("/", Names);
	}

	internal sealed class Plan
	{
		public required List<Move> Moves { get; init; }

		public Dictionary<string, Shape> Targets { get; } = new(StringComparer.Ordinal);

		public Dictionary<string, List<string>> HeadFields { get; } = new(StringComparer.Ordinal);

		// The head's types with a static constructor (an explicit one, or
		// static field initializers), by full name.
		public HashSet<string> HeadInitializers { get; } = new(StringComparer.Ordinal);

		public HashSet<string> HeadIds { get; } = new(StringComparer.Ordinal);

		public HashSet<string> NewTypes { get; } = new(StringComparer.Ordinal);

		public List<string> NewTypeDeclarations { get; } = new();

		public List<string> AccessChanges { get; } = new();

		public int Applied { get; set; }
	}

	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
	};

	public static List<Move> Load(string path)
	{
		var moves = JsonSerializer.Deserialize<List<Move>>(File.ReadAllText(path), Options)
			?? throw new InvalidDataException($"{path} is not a JSON array of member moves");
		foreach (var move in moves)
		{
			if (Check(move) is { } problem)
				throw new InvalidDataException($"{path}: {problem}");
		}
		if (moves.GroupBy(m => (m.Assembly, m.Old)).FirstOrDefault(g => g.Count() > 1) is { } twice)
			throw new InvalidDataException($"{path}: {twice.Key.Old} is moved twice");
		if (moves.GroupBy(m => (m.Assembly, m.New)).FirstOrDefault(g => g.Count() > 1) is { } same)
			throw new InvalidDataException($"{path}: two members move to {same.Key.New}");
		return moves;
	}

	public static string? Check(Move move)
	{
		if (string.IsNullOrEmpty(move.Assembly) || string.IsNullOrEmpty(move.Old) || string.IsNullOrEmpty(move.New))
			return $"every move needs assembly, old and new: {move}";
		foreach (var id in new[] { move.Old, move.New })
		{
			if (id.Length < 3 || id[1] != ':' || "FMPE".IndexOf(id[0]) < 0)
				return $"old and new must be documentation IDs of a field, method, property or event (F:, M:, P:, E:): {move}";
		}
		if (move.Old[0] != move.New[0])
			return $"a member keeps its kind: {move}";
		if (move.OldType.Length == 0 || move.NewType.Length == 0)
			return $"old and new must name their types: {move}";
		if (move.OldType.Contains('`') || move.NewType.Contains('`') || move.Old.Contains('{') || move.New.Contains('{'))
			return $"a member of a generic type cannot be moved by this proof: {move}";
		if (move.Kind == 'P' && (move.Old.Contains('(') || move.New.Contains('(')))
			return $"an indexer cannot be moved by this proof: {move}";
		if (move.Parameters(move.Old) != move.Parameters(move.New))
			return $"a moved method keeps its parameters: {move}";
		if (move.Old == move.New)
			return $"the member does not move: {move}";
		if (move.Access != null && !s_access.ContainsKey(move.Access))
			return $"access must be one of {string.Join(", ", s_access.Keys)}: {move}";
		return null;
	}

	// What the head and the base say about the moves, read once.
	public static Plan Prepare(string basePath, string headPath, List<string> search, List<Move> moves, List<string> problems)
	{
		var plan = new Plan { Moves = moves };
		using var resolver = new DefaultAssemblyResolver();
		foreach (var directory in search)
			resolver.AddSearchDirectory(directory);
		var parameters = new ReaderParameters { ReadSymbols = false, AssemblyResolver = resolver };
		using var head = AssemblyDefinition.ReadAssembly(headPath, parameters);
		using var @base = AssemblyDefinition.ReadAssembly(basePath, parameters);
		var assembly = head.Name.Name;
		var baseTypes = @base.MainModule.GetTypes().Select(t => t.FullName).ToHashSet(StringComparer.Ordinal);
		var headTypes = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
		foreach (var type in head.MainModule.GetTypes())
		{
			headTypes.TryAdd(IlRenames.TypeId(type), type);
			foreach (var member in Members(type))
				plan.HeadIds.Add(IlRenames.Id((MemberReference)member));
		}
		var references = head.MainModule.GetTypeReferences().GroupBy(IlRenames.TypeId, StringComparer.Ordinal)
			.ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
		foreach (var move in moves)
		{
			if (move.Assembly == assembly)
			{
				if (!headTypes.TryGetValue(move.NewType, out var type))
					continue;
				var shape = ShapeOf(type, type.Attributes, $"{type.Attributes} base={(type.BaseType == null ? "-" : IlProof.Name(type.BaseType))}"
					+ string.Concat(type.CustomAttributes.Select(a => $" [{a.AttributeType.FullName}]")));
				plan.Targets[move.New] = shape;
				plan.HeadFields[type.FullName] = type.Fields.Select(f => f.Name).ToList();
				if (HasInitializer(type))
					plan.HeadInitializers.Add(type.FullName);
				if (!baseTypes.Contains(type.FullName) && plan.NewTypes.Add(type.FullName))
					plan.NewTypeDeclarations.Add($"{type.FullName} ({shape.Declaration}; from the head, check it)");
			}
			else if (references.TryGetValue(move.NewType, out var reference))
			{
				plan.Targets[move.New] = ShapeOf(reference, 0, "");
			}
		}
		return plan;
	}

	private static Shape ShapeOf(TypeReference type, TypeAttributes attributes, string declaration)
	{
		var names = new List<string>();
		var outer = type;
		for (; outer.DeclaringType != null; outer = outer.DeclaringType)
			names.Insert(0, outer.Name);
		names.Insert(0, outer.Name);
		return new Shape(outer.Namespace, names.ToArray(), type.IsValueType, attributes, declaration);
	}

	private static IEnumerable<IMemberDefinition> Members(TypeDefinition type) =>
		type.Fields.Cast<IMemberDefinition>().Concat(type.Methods).Concat(type.Properties).Concat(type.Events);

	private static readonly string[] PropertyAccessors = { "get_", "set_" };
	private static readonly string[] EventAccessors = { "add_", "remove_", "raise_" };

	// Moves the base module in memory (see the class comment).
	public static void Apply(ModuleDefinition module, Plan plan, List<string> problems)
	{
		// The proof applies the moves to more than one copy of the base; the
		// list describes the last one.
		plan.AccessChanges.Clear();
		plan.Applied = 0;
		var assembly = module.Assembly.Name.Name;
		Retarget(module, plan, problems);

		var byId = new Dictionary<string, IMemberDefinition>(StringComparer.Ordinal);
		foreach (var type in module.GetTypes())
		{
			foreach (var member in Members(type))
				byId.TryAdd(IlRenames.Id((MemberReference)member), member);
		}
		var targets = new HashSet<TypeDefinition>();
		var moved = new HashSet<string>(StringComparer.Ordinal);
		foreach (var move in plan.Moves.Where(m => m.Assembly == assembly))
		{
			if (!byId.TryGetValue(move.Old, out var member))
			{
				// A member compiled only for the Editor is absent from a player build.
				if (plan.HeadIds.Contains(move.New))
					problems.Add($"{move.Old}: no such member in the base, but the head has {move.New}");
				continue;
			}
			if (byId.ContainsKey(move.New))
			{
				problems.Add($"{move.New}: the base already has it");
				continue;
			}
			if (plan.HeadIds.Contains(move.Old))
			{
				problems.Add($"{move.Old}: the head still has it");
				continue;
			}
			if (!plan.Targets.TryGetValue(move.New, out var shape) || !plan.HeadIds.Contains(move.New))
			{
				problems.Add($"{move.New}: no such member in the head");
				continue;
			}
			var from = member.DeclaringType;
			if (from.HasGenericParameters || from.DeclaringType?.HasGenericParameters == true)
			{
				problems.Add($"{move.Old}: a member of a generic type cannot be moved by this proof");
				continue;
			}
			var accessors = Accessors(member).ToList();
			if (accessors.Select(m => m.Name).Prepend(member.Name).FirstOrDefault(n => HasGeneratedCode(from, n)) is { } owner)
			{
				problems.Add($"{move.Old}: {owner} has compiler-generated code (a lambda, local function or iterator), which this proof cannot move");
				continue;
			}
			// Using a static member can run its type's static constructor (any
			// use of a type without beforefieldinit, a static field's of one
			// with it), so the member would run another type's, or none.
			if (IsStatic(member) && (HasInitializer(from) || plan.HeadInitializers.Contains(shape.FullName)))
			{
				problems.Add($"{move.Old}: a static member moved from or to a type with a static constructor ("
					+ string.Join(", ", new[] { from.FullName, shape.FullName }.Where(t => t == from.FullName ? HasInitializer(from) : plan.HeadInitializers.Contains(t)))
					+ ") runs another type initializer, or none; this proof cannot move it");
				continue;
			}
			var target = Target(module, shape, plan, problems);
			if (target == null)
				continue;
			targets.Add(target);
			switch (member)
			{
				case FieldDefinition field:
					MoveField(from, target, field, move.NewName);
					moved.Add(target.FullName + "::" + field.Name);
					break;
				case MethodDefinition method:
					MoveMethod(from, target, method, move.NewName);
					break;
				case PropertyDefinition property:
					from.Properties.Remove(property);
					property.Name = move.NewName;
					target.Properties.Add(property);
					MoveAccessors(from, target, accessors, PropertyAccessors, move);
					if (from.Fields.FirstOrDefault(f => f.Name == $"<{move.OldName}>k__BackingField") is { } backing)
					{
						MoveField(from, target, backing, $"<{move.NewName}>k__BackingField");
						moved.Add(target.FullName + "::" + backing.Name);
					}
					break;
				case EventDefinition e:
					from.Events.Remove(e);
					e.Name = move.NewName;
					target.Events.Add(e);
					MoveAccessors(from, target, accessors, EventAccessors, move);
					if (from.Fields.FirstOrDefault(f => f.Name == move.OldName) is { } handlers)
					{
						MoveField(from, target, handlers, move.NewName);
						moved.Add(target.FullName + "::" + handlers.Name);
					}
					break;
			}
			if (move.Access != null)
			{
				var before = SetAccess(member, accessors, move.Access);
				plan.AccessChanges.Add($"{move.New} {before} → {move.Access}");
			}
			plan.Applied++;
		}
		foreach (var target in targets)
			OrderFields(target, plan, moved);
	}

	private static readonly Dictionary<string, (FieldAttributes Field, MethodAttributes Method)> s_access = new(StringComparer.Ordinal)
	{
		["private"] = (FieldAttributes.Private, MethodAttributes.Private),
		["private protected"] = (FieldAttributes.FamANDAssem, MethodAttributes.FamANDAssem),
		["internal"] = (FieldAttributes.Assembly, MethodAttributes.Assembly),
		["protected"] = (FieldAttributes.Family, MethodAttributes.Family),
		["protected internal"] = (FieldAttributes.FamORAssem, MethodAttributes.FamORAssem),
		["public"] = (FieldAttributes.Public, MethodAttributes.Public),
	};

	// The head's accessibility on the moved member (a property's or event's
	// accessors, not its backing field).
	private static string? SetAccess(IMemberDefinition member, List<MethodDefinition> accessors, string access)
	{
		var (field, method) = s_access[access];
		string? before = null;
		switch (member)
		{
			case FieldDefinition f:
				before = (f.Attributes & FieldAttributes.FieldAccessMask).ToString();
				f.Attributes = (f.Attributes & ~FieldAttributes.FieldAccessMask) | field;
				break;
			case MethodDefinition m:
				before = (m.Attributes & MethodAttributes.MemberAccessMask).ToString();
				m.Attributes = (m.Attributes & ~MethodAttributes.MemberAccessMask) | method;
				break;
			default:
				foreach (var accessor in accessors)
				{
					before ??= (accessor.Attributes & MethodAttributes.MemberAccessMask).ToString();
					accessor.Attributes = (accessor.Attributes & ~MethodAttributes.MemberAccessMask) | method;
				}
				break;
		}
		return before;
	}

	private static bool HasInitializer(TypeDefinition type) => type.Methods.Any(m => m.IsConstructor && m.IsStatic);

	private static bool IsStatic(IMemberDefinition member) => member switch
	{
		FieldDefinition f => f.IsStatic,
		MethodDefinition m => m.IsStatic,
		_ => Accessors(member).Any(a => a.IsStatic),
	};

	private static IEnumerable<MethodDefinition> Accessors(IMemberDefinition member) => member switch
	{
		PropertyDefinition p => new[] { p.GetMethod, p.SetMethod }.Concat(p.OtherMethods).OfType<MethodDefinition>(),
		EventDefinition e => new[] { e.AddMethod, e.RemoveMethod, e.InvokeMethod }.Concat(e.OtherMethods).OfType<MethodDefinition>(),
		_ => Array.Empty<MethodDefinition>(),
	};

	// Whether the type or its generated nested types have a type or method
	// the compiler generated for the named method (`<M>b__3_0`, `<M>d__3`).
	private static bool HasGeneratedCode(TypeDefinition type, string method)
	{
		var prefix = $"<{method}>";
		return type.Methods.Any(m => m.Name.StartsWith(prefix, StringComparison.Ordinal))
			|| type.NestedTypes.Any(n => n.Name.StartsWith(prefix, StringComparison.Ordinal)
				|| n.Name.StartsWith('<') && HasGeneratedCode(n, method));
	}

	private static void MoveField(TypeDefinition from, TypeDefinition to, FieldDefinition field, string name)
	{
		from.Fields.Remove(field);
		field.Name = name;
		to.Fields.Add(field);
	}

	private static void MoveMethod(TypeDefinition from, TypeDefinition to, MethodDefinition method, string name)
	{
		from.Methods.Remove(method);
		method.Name = name;
		to.Methods.Add(method);
	}

	private static void MoveAccessors(TypeDefinition from, TypeDefinition to, List<MethodDefinition> accessors, string[] prefixes, Move move)
	{
		foreach (var accessor in accessors)
		{
			var prefix = prefixes.FirstOrDefault(p => accessor.Name == p + move.OldName);
			MoveMethod(from, to, accessor, prefix == null ? accessor.Name : prefix + move.NewName);
		}
	}

	// The base's type for a move's new member: the one it has, or one made
	// for a type only the head has.
	private static TypeDefinition? Target(ModuleDefinition module, Shape shape, Plan plan, List<string> problems)
	{
		var existing = module.GetTypes().FirstOrDefault(t => t.FullName == shape.FullName);
		if (existing != null)
			return existing;
		if (!plan.NewTypes.Contains(shape.FullName))
		{
			problems.Add($"{shape.FullName}: the base has no such type and the head does not add it");
			return null;
		}
		var made = new TypeDefinition(shape.Names.Length == 1 ? shape.Namespace : "", shape.Names[^1], shape.Attributes, module.TypeSystem.Object);
		if (shape.Names.Length == 1)
		{
			module.Types.Add(made);
			return made;
		}
		var outerName = (shape.Namespace.Length == 0 ? "" : shape.Namespace + ".") + string.Join("/", shape.Names[..^1]);
		var outer = module.GetTypes().FirstOrDefault(t => t.FullName == outerName);
		if (outer == null)
		{
			problems.Add($"{shape.FullName}: the base has no {outerName} to declare it in");
			return null;
		}
		outer.NestedTypes.Add(made);
		return made;
	}

	// Moved fields take their places in the head's order, if the fields that
	// were already there are in the same order in the head; otherwise the
	// order is left as it is and the comparison reports it.
	private static void OrderFields(TypeDefinition type, Plan plan, HashSet<string> moved)
	{
		if (!plan.HeadFields.TryGetValue(type.FullName, out var head))
			return;
		var stayed = type.Fields.Where(f => !moved.Contains(type.FullName + "::" + f.Name)).Select(f => f.Name).ToList();
		if (!head.Where(stayed.Contains).SequenceEqual(stayed.Where(head.Contains)))
			return;
		var ordered = type.Fields.OrderBy(f => head.IndexOf(f.Name) is var i and >= 0 ? i : int.MaxValue).ToList();
		type.Fields.Clear();
		foreach (var field in ordered)
			type.Fields.Add(field);
	}

	// Points every reference to a moved member (in an instruction, from this
	// or another assembly) at the new type and name. In the assembly that
	// declares the member, references are its definition and move with it.
	private static void Retarget(ModuleDefinition module, Plan plan, List<string> problems)
	{
		foreach (var method in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
		{
			foreach (var instruction in method.Body.Instructions)
			{
				var reference = instruction.Operand switch
				{
					GenericInstanceMethod generic => generic.ElementMethod,
					MemberReference other => other,
					_ => null,
				};
				if (reference is null or IMemberDefinition or TypeReference || reference.DeclaringType == null)
					continue;
				if (reference.DeclaringType.GetElementType() is TypeDefinition declaring && declaring.Module == module)
					continue;
				var from = IlRenames.AssemblyOf(reference.DeclaringType, module);
				var type = IlRenames.TypeId(reference.DeclaringType.GetElementType());
				var id = IlRenames.Id(reference);
				foreach (var move in plan.Moves.Where(m => m.Assembly == from && m.OldType == type))
				{
					string? name = null;
					if (move.Kind is 'F' or 'M' && id == move.Old)
						name = move.NewName;
					else if (reference is MethodReference && (move.Kind == 'P' ? PropertyAccessors : move.Kind == 'E' ? EventAccessors : Array.Empty<string>())
						.FirstOrDefault(p => reference.Name == p + move.OldName) is { } prefix)
						name = prefix + move.NewName;
					if (name == null)
						continue;
					if (reference.DeclaringType is GenericInstanceType)
					{
						problems.Add($"{method.FullName}: uses {move.Old} through a generic type, which this proof cannot move");
						break;
					}
					if (!plan.Targets.TryGetValue(move.New, out var shape))
					{
						problems.Add($"{method.FullName}: uses {move.Old}, but the head never names {move.NewType}");
						break;
					}
					reference.DeclaringType = Reference(module, shape, reference.DeclaringType.GetElementType());
					reference.Name = name;
					break;
				}
			}
		}
	}

	// A reference to the shape's type from the same assembly as old.
	private static TypeReference Reference(ModuleDefinition module, Shape shape, TypeReference old)
	{
		var outer = old;
		while (outer.DeclaringType != null)
			outer = outer.DeclaringType;
		TypeReference? current = null;
		for (var i = 0; i < shape.Names.Length; i++)
		{
			var next = new TypeReference(i == 0 ? shape.Namespace : "", shape.Names[i], module, outer.Scope);
			if (current != null)
				next.DeclaringType = current;
			current = next;
		}
		current!.IsValueType = shape.IsValueType;
		return current;
	}
}
