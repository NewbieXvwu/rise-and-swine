using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SourceProof;

// The IL comparison for the namespace pass (tools/format/NamespacePass): the
// base is compared under the new full name of every type the pass moved, and
// both builds' MonoScript tables are compared as decoded tables.
//
// The map is the pass's --map file: the old and new full name of each moved
// top-level type with its assembly, and the old and new path of each moved
// file. In the base, every reference to a mapped type (in a signature, an
// operand, an attribute, a typeof argument), from its own assembly or from
// another one, is written with the new name; a nested type follows its
// declaring type. The head is dumped as it is, so a type the pass missed, a
// call that binds to another type, or any other change is a difference.
//
// Unity's MonoScript source generator compiles into every assembly a table of
// its source files (absolute paths) and of the types declared in each
// (`namespace|Name`, `Outer|Nested`), as two byte arrays in
// UnitySourceGeneratedAssemblyMonoScriptTypes_v1.Get. A file move changes the
// paths, a namespace changes the type names, and both change the arrays'
// lengths and their <PrivateImplementationDetails> fields. Both builds' tables
// are decoded, the base's paths and names mapped, and each table is dumped as
// one line per file sorted by path, relative to the build folder; the arrays'
// fields, their length operands and their size structs, if nothing else uses
// them, leave the dump.
//
// Unity sorts the sources it compiles by path, so moved files reorder the type
// definitions. Top-level types (each with its nested types) are dumped sorted
// by name in both builds; how many moved types changed places is reported.
//
// A map entry may also move a nested type to the top level under a new name
// (the resource IDs note, I2-6: `RiseAndSwine.Parts.BasePart/PartType`, in
// Cecil's notation with '/' before a nested name, becomes
// `RiseAndSwine.Parts.LegacyPartType`). The base is then changed in memory
// before it is dumped (Unnest): the type definition leaves its declaring type
// for the module's top level, with its new namespace and name and the top-level
// form of its visibility, and every reference to it from another assembly is
// rewritten the same way; its MonoScript, factory key and type name strings
// are mapped as a moved top-level type's are, under its dotted old name. The
// head is dumped as it is.
internal static class IlNamespaces
{
	public sealed record Map(Dictionary<(string Assembly, string Name), string> Types, Dictionary<string, string> Files,
		List<(string Assembly, string Old, string New)> Nested);

	public static Map Load(string path)
	{
		using var document = JsonDocument.Parse(File.ReadAllText(path));
		var types = new Dictionary<(string, string), string>();
		var nested = new List<(string, string, string)>();
		foreach (var type in document.RootElement.GetProperty("types").EnumerateArray())
		{
			var assembly = type.GetProperty("assembly").GetString()!;
			var old = type.GetProperty("old").GetString()!;
			var renamed = type.GetProperty("new").GetString()!;
			if (renamed.Contains('/'))
				throw new InvalidDataException($"{path}: {renamed}: a type can only move to the top level");
			if (old.Contains('/'))
			{
				nested.Add((assembly, old, renamed));
				old = old.Replace('/', '.');
			}
			types[(assembly, old)] = renamed;
		}
		var files = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var file in document.RootElement.GetProperty("files").EnumerateArray())
			files[file.GetProperty("old").GetString()!] = file.GetProperty("new").GetString()!;
		return new Map(types, files, nested);
	}

	// Moves each nested type the map moves to the top level of the base
	// module, with its new name, and rewrites the references other modules
	// make to it. A moved type that the module should declare but does not,
	// or whose visibility has no top-level form (protected), is a problem.
	// Returns how many type definitions it moved.
	public static int Unnest(ModuleDefinition module, Map map, List<string> problems)
	{
		var assembly = module.Assembly.Name.Name;
		var moved = 0;
		foreach (var (owner, old, renamed) in map.Nested)
		{
			var dot = renamed.LastIndexOf('.');
			var newNamespace = dot < 0 ? "" : renamed[..dot];
			var newName = renamed[(dot + 1)..];
			if (owner == assembly)
			{
				var definition = module.GetTypes().FirstOrDefault(t => t.FullName == old);
				if (definition?.DeclaringType == null)
				{
					problems.Add($"{assembly} has no nested type {old} to move");
					continue;
				}
				var visibility = definition.Attributes & TypeAttributes.VisibilityMask;
				TypeAttributes? topLevel = visibility switch
				{
					TypeAttributes.NestedPublic => TypeAttributes.Public,
					TypeAttributes.NestedAssembly or TypeAttributes.NestedPrivate => TypeAttributes.NotPublic,
					_ => null,
				};
				if (topLevel == null)
				{
					problems.Add($"{old} is {visibility}, which a top-level type cannot be");
					continue;
				}
				definition.DeclaringType.NestedTypes.Remove(definition);
				definition.Attributes = (definition.Attributes & ~TypeAttributes.VisibilityMask) | topLevel.Value;
				definition.Namespace = newNamespace;
				definition.Name = newName;
				module.Types.Add(definition);
				moved++;
				continue;
			}
			foreach (var reference in module.GetTypeReferences())
			{
				if (reference.Scope.Name == owner && reference.FullName == old)
				{
					reference.DeclaringType = null;
					reference.Namespace = newNamespace;
					reference.Name = newName;
				}
			}
		}
		return moved;
	}

	private const string MonoScriptType = "UnitySourceGeneratedAssemblyMonoScriptTypes_v1";

	// Methods whose instructions this class rewrote and whose offsets it
	// recomputed: their dumped size is the sum of their instructions, not the
	// size the compiler wrote.
	[ThreadStatic]
	private static HashSet<MethodDefinition>? s_rewritten;

	public static HashSet<MethodDefinition> Rewritten => s_rewritten ??= new HashSet<MethodDefinition>();

	// Replaces the MonoScript table's arrays in the module by placeholders and
	// returns the decoded table, mapped if a map is given.
	public static List<string> MonoScript(ModuleDefinition module, Map? map, List<string> problems)
	{
		var assembly = module.Assembly.Name.Name;
		var table = new List<string>();
		foreach (var (path, types) in DecodeMonoScript(module, problems))
		{
			var relative = map != null && map.Files.TryGetValue(path, out var moved) ? moved : path;
			var names = types.Select(t => t.Flags + " " + (map == null ? t.Name : MapTypeName(t.Name, assembly, map)));
			table.Add($"monoscript {relative} [{string.Join("; ", names)}]");
		}
		table.Sort(StringComparer.Ordinal);
		return table;
	}

	// The MonoScript table as the generator wrote it: each source file
	// (relative to the build folder, from Assets/) with its types' flags and
	// names in order. The arrays leave the module (see MonoScript).
	public static List<(string File, List<(string Flags, string Name)> Types)> DecodeMonoScript(ModuleDefinition module, List<string> problems)
	{
		var type = module.Types.FirstOrDefault(t => t.Name == MonoScriptType && t.Namespace.Length == 0);
		var get = type?.Methods.FirstOrDefault(m => m.Name == "Get" && m.HasBody);
		var table = new List<(string, List<(string, string)>)>();
		if (get == null)
			return table;
		var arrays = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		var instructions = get.Body.Instructions;
		var removed = new List<FieldDefinition>();
		for (var i = 0; i < instructions.Count; i++)
		{
			if (instructions[i].OpCode != OpCodes.Ldtoken || instructions[i].Operand is not FieldDefinition data)
				continue;
			// ldc.i4 length; newarr byte; dup; ldtoken data; call InitializeArray; stfld
			var store = instructions.Skip(i).FirstOrDefault(x => x.OpCode == OpCodes.Stfld);
			var newarr = instructions.Take(i).LastOrDefault(x => x.OpCode == OpCodes.Newarr);
			var length = newarr?.Previous;
			if (store?.Operand is not FieldReference target || length == null || length.OpCode.Name is not ("ldc.i4" or "ldc.i4.s"))
				continue;
			// The allocation decides how much of the data the array gets: a
			// length that is not the data's is not a table this proof reads.
			var allocated = length.Operand switch { int n => n, sbyte n => n, _ => -1 };
			if (allocated != data.InitialValue.Length)
			{
				problems.Add($"{MonoScriptType}.Get allocates {allocated} bytes for {target.Name}, whose data has {data.InitialValue.Length}");
				continue;
			}
			arrays[target.Name] = data.InitialValue;
			instructions[i].Operand = $"<monoscript {target.Name}>";
			length.OpCode = OpCodes.Ldc_I4;
			length.Operand = 0;
			removed.Add(data);
		}
		// The lengths are written as ldc.i4 0, so a table that grew past 127
		// bytes (ldc.i4.s before) does not move the offsets after it; the
		// method's size is then the sum of its instructions (Rewritten).
		var offset = 0;
		foreach (var instruction in instructions)
		{
			instruction.Offset = offset;
			offset += instruction.GetSize();
		}
		Rewritten.Add(get);
		if (!arrays.TryGetValue("FilePathsData", out var paths) || !arrays.TryGetValue("TypesData", out var types))
		{
			problems.Add($"{MonoScriptType}.Get has no FilePathsData and TypesData arrays");
			return table;
		}
		foreach (var field in removed)
		{
			var holder = field.DeclaringType;
			holder.Fields.Remove(field);
			if (field.FieldType is TypeDefinition size && size.DeclaringType == holder
				&& !holder.Fields.Any(f => f.FieldType == size))
				holder.NestedTypes.Remove(size);
		}

		var typeOffset = 0;
		var pathOffset = 0;
		while (pathOffset < paths.Length)
		{
			var count = BinaryPrimitives.ReadInt32BigEndian(paths.AsSpan(pathOffset));
			var length = BinaryPrimitives.ReadInt32BigEndian(paths.AsSpan(pathOffset + 4));
			var path = Encoding.UTF8.GetString(paths, pathOffset + 8, length);
			pathOffset += 8 + length;
			var assets = path.IndexOf("\\Assets\\", StringComparison.Ordinal);
			var relative = (assets >= 0 ? path[(assets + 1)..] : path).Replace('\\', '/');
			var names = new List<(string, string)>();
			for (var n = 0; n < count; n++)
			{
				var flags = Convert.ToHexString(types, typeOffset, 4);
				typeOffset += 4;
				var size = 0;
				var shift = 0;
				byte b;
				do
				{
					b = types[typeOffset++];
					size |= (b & 0x7f) << shift;
					shift += 7;
				} while ((b & 0x80) != 0);
				names.Add((flags, Encoding.UTF8.GetString(types, typeOffset, size)));
				typeOffset += size;
			}
			table.Add((relative, names));
		}
		if (typeOffset != types.Length)
			problems.Add($"{MonoScriptType}: the type table has {types.Length - typeOffset} bytes after its last file's types");
		// The counts the generator stores beside the arrays follow from the
		// table, which is compared instead: they are checked against it and
		// left out of the dump, so a new file changes only the table.
		var counts = new Dictionary<string, int> { ["TotalFiles"] = table.Count, ["TotalTypes"] = table.Sum(f => f.Item2.Count) };
		for (var i = 1; i < instructions.Count; i++)
		{
			if (instructions[i].OpCode != OpCodes.Stfld || instructions[i].Operand is not FieldReference { Name: "TotalFiles" or "TotalTypes" } count)
				continue;
			var load = instructions[i - 1];
			var value = load.Operand switch { int n => n, sbyte n => n, _ => load.OpCode.Name.StartsWith("ldc.i4.", StringComparison.Ordinal)
				&& int.TryParse(load.OpCode.Name["ldc.i4.".Length..], out var n) ? n : -1 };
			if (value != counts[count.Name])
				problems.Add($"{MonoScriptType}.Get stores {count.Name} = {value}, but its table has {counts[count.Name]}");
			load.OpCode = OpCodes.Ldc_I4;
			load.Operand = 0;
		}
		// Every length and count is now a 5-byte ldc.i4 on both sides, so
		// the offsets follow the normalized code, not the short forms a
		// small table was compiled with (the dump writes the size from them).
		offset = 0;
		foreach (var instruction in instructions)
		{
			instruction.Offset = offset;
			offset += instruction.GetSize();
		}
		return table;
	}

	// Unity 6.7's TypeManagerV2 source generator compiles a factory
	// registration class (`Assembly_CSharp__SFR`) into each assembly. Per
	// serializable type it has a registration (`TypeManagerV2.RegisterFactory`
	// or `RegisterType` with the type's handle and a key such as
	// "Assembly_CSharp____CakeRace__Cake") and usually a factory (`newobj`
	// of the type, or `Activator.CreateInstance`), each named by a hash of the
	// type's full name. A type the class cannot name (a private nested type)
	// is found with `Type.GetType("Ns.Outer+Inner, Assembly-CSharp", true)`.
	// `Register_0` ... `Register_N` call the registrations in type definition
	// order, in chunks. Moves and namespaces change the hashes, the keys, the
	// names and the order. Here every factory and registration is named by
	// what it does and for which type, the methods are sorted by that name,
	// the base's keys and type name strings are written for the new full
	// names, and the chunks' calls are compared as one sorted list: each call
	// registers one type under its own handle, so their order is not
	// observable. Returns that list.
	public static List<string> FactoryRegistrations(ModuleDefinition module, Map? map, Func<TypeReference, string> name, List<string> problems)
	{
		var type = module.Types.FirstOrDefault(t => t.Namespace.Length == 0 && t.Name.EndsWith("__SFR", StringComparison.Ordinal));
		if (type == null)
			return new List<string>();
		var assembly = module.Assembly.Name.Name;
		if (map != null)
		{
			foreach (var method in type.Methods.Where(m => m.HasBody))
			{
				// A key is written for the new name only when it is the key of
				// the type this method registers: a key is a flat string, so
				// "Probe__Child" is not Probe's nested type just because it
				// starts like Probe's key.
				var registered = method.Body.Instructions.Select(i => i.OpCode == OpCodes.Ldtoken && i.Operand is TypeReference t ? TypeKeyName(t)
					: i.OpCode == OpCodes.Ldstr && i.Operand is string s && s.Contains(", ", StringComparison.Ordinal) ? QualifiedKeyName(s) : null)
					.FirstOrDefault(n => n != null);
				var keys = registered != null ? KeyArguments(method) : new HashSet<Instruction>();
				foreach (var instruction in method.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr && i.Operand is string))
				{
					var text = (string)instruction.Operand;
					if (text.Contains(", ", StringComparison.Ordinal))
						instruction.Operand = MapTypeString(text, map);
					else if (keys.Contains(instruction))
						instruction.Operand = MapKey(text, assembly, registered!.Value.Outer, registered.Value.Nested, map);
				}
			}
		}
		string? Subject(MethodDefinition method)
		{
			foreach (var instruction in method.Body.Instructions)
			{
				switch (instruction.Operand)
				{
					case TypeReference token when instruction.OpCode == OpCodes.Ldtoken:
						return name(token);
					case MethodReference { Name: ".ctor" } constructor when instruction.OpCode == OpCodes.Newobj:
						return name(constructor.DeclaringType);
					case string text when instruction.OpCode == OpCodes.Ldstr && text.Contains(", ", StringComparison.Ordinal):
						return "type " + text;
				}
			}
			return null;
		}
		var renamed = new List<(MethodDefinition Method, string Name)>();
		foreach (var method in type.Methods.Where(m => m.HasBody && !m.Name.StartsWith("Register", StringComparison.Ordinal)))
		{
			var subject = Subject(method);
			var registers = method.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "RegisterFactory" or "RegisterType" } r
				&& r.DeclaringType.Name == "TypeManagerV2");
			if (subject == null)
				problems.Add($"{type.Name}::{method.Name} registers or makes no type this proof can name");
			else
				renamed.Add((method, (registers ? "register " : "factory ") + subject));
		}
		foreach (var duplicate in renamed.GroupBy(r => r.Name).Where(g => g.Count() > 1))
			problems.Add($"{type.Name}: two methods are {duplicate.Key}");
		foreach (var (method, canonical) in renamed)
			method.Name = canonical;
		var chunks = new List<string>();
		foreach (var method in type.Methods.Where(m => m.HasBody && m.Name.StartsWith("Register_", StringComparison.Ordinal)))
		{
			var code = method.Body.Instructions;
			if (!code.All(i => i.OpCode == OpCodes.Ret || i.OpCode == OpCodes.Nop
				|| i.OpCode == OpCodes.Call && i.Operand is MethodDefinition { Name: var callee } && callee.StartsWith("register ", StringComparison.Ordinal)))
			{
				problems.Add($"{type.Name}::{method.Name} does more than call registrations");
				continue;
			}
			chunks.AddRange(code.Where(i => i.OpCode == OpCodes.Call).Select(i => ((MethodReference)i.Operand).Name));
			code.Clear();
			code.Add(Instruction.Create(OpCodes.Ret));
		}
		// An assembly with few types gets no chunks: Register calls each
		// registration itself, between opening and disposing its scope. Those
		// calls are put in name order in place; each is a call with no
		// arguments and no result, so the order is all that changes.
		foreach (var method in type.Methods.Where(m => m.HasBody && m.Name == "Register"))
		{
			var code = method.Body.Instructions;
			var calls = code.Select((instruction, index) => (instruction, index))
				.Where(c => c.instruction.OpCode == OpCodes.Call && c.instruction.Operand is MethodDefinition { Name: var callee }
					&& callee.StartsWith("register ", StringComparison.Ordinal)).ToList();
			if (calls.Count == 0)
				continue;
			// Only a straight run: nothing but the calls (and nops) in it, and
			// no branch or exception boundary into it after its start. A
			// branch to the second call would make the order decide which
			// type registers on that path; then the calls stay in order.
			var first = calls[0].index;
			var last = calls[^1].index;
			var run = code.Skip(first).Take(last - first + 1).ToHashSet();
			var inside = run.Where(i => i != code[first]).ToHashSet();
			var targets = code.SelectMany(i => i.Operand switch { Instruction t => new[] { t }, Instruction[] ts => ts, _ => Array.Empty<Instruction>() });
			var boundaries = method.Body.ExceptionHandlers.SelectMany(h => new[] { h.TryStart, h.TryEnd, h.HandlerStart, h.HandlerEnd, h.FilterStart });
			if (!run.All(i => i.OpCode == OpCodes.Nop || calls.Any(c => c.instruction == i))
				|| targets.Concat(boundaries).Any(t => t != null && inside.Contains(t)))
				continue;
			var sorted = calls.Select(c => c.instruction.Operand).Cast<MethodDefinition>().OrderBy(m => m.Name, StringComparer.Ordinal).ToList();
			for (var i = 0; i < calls.Count; i++)
				calls[i].instruction.Operand = sorted[i];
		}
		chunks.Sort(StringComparer.Ordinal);
		var methods = type.Methods.OrderBy(m => m.Name, StringComparer.Ordinal).ToList();
		type.Methods.Clear();
		foreach (var method in methods)
			type.Methods.Add(method);
		return new List<string> { $"factory registrations ({chunks.Count}): {string.Join("; ", chunks)}" };
	}

	// The ldstr instructions whose string is the key argument of a
	// TypeManagerV2.RegisterFactory or RegisterType call in the method (its
	// first string parameter), found by following the evaluation stack
	// through straight-line code. Any other string, such as one stored in a
	// field, is not a key. A method with a branch, or an instruction this does
	// not model, has none: its keys are then compared as written.
	// The two registration methods Unity 6.7's generator calls, and where
	// their key is: RegisterFactory(RuntimeTypeHandle, string key, IntPtr,
	// int) and RegisterType(RuntimeTypeHandle, string key, int). Any other
	// overload's strings are compared as written.
	private static readonly Dictionary<string, string[]> s_registrations = new(StringComparer.Ordinal)
	{
		["RegisterFactory"] = new[] { "System.RuntimeTypeHandle", "System.String", "System.IntPtr", "System.Int32" },
		["RegisterType"] = new[] { "System.RuntimeTypeHandle", "System.String", "System.Int32" },
	};

	private const int KeyParameter = 1;

	private static HashSet<Instruction> KeyArguments(MethodDefinition method)
	{
		var keys = new HashSet<Instruction>();
		// A string that anything other than one registration's key parameter
		// takes (a dup, a field store, another argument) is compared as
		// written, even where it is also a key.
		var elsewhere = new HashSet<Instruction>();
		var stack = new List<Instruction?>();
		foreach (var instruction in method.Body.Instructions)
		{
			if (instruction.Operand is Instruction or Instruction[] || instruction.OpCode == OpCodes.Calli
				|| method.Body.ExceptionHandlers.Count > 0)
				return new HashSet<Instruction>();
			int pops, pushes;
			if (instruction.Operand is MethodReference called && instruction.OpCode.StackBehaviourPop == StackBehaviour.Varpop)
			{
				var isNew = instruction.OpCode == OpCodes.Newobj;
				pops = called.Parameters.Count + (called.HasThis && !isNew ? 1 : 0);
				pushes = isNew || called.ReturnType.MetadataType != MetadataType.Void ? 1 : 0;
				if (pops > stack.Count)
					return new HashSet<Instruction>();
				var arguments = stack.Skip(stack.Count - pops).ToList();
				Instruction? key = null;
				if (called.DeclaringType.FullName == "UnityEngine.TypeManagerV2" && !called.HasThis
					&& s_registrations.TryGetValue(called.Name, out var signature)
					&& called.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(signature)
					&& arguments[KeyParameter] is { OpCode.Code: Code.Ldstr } ldstr)
				{
					key = ldstr;
					keys.Add(key);
				}
				foreach (var argument in arguments.Where(a => a != null && a != key))
					elsewhere.Add(argument!);
				stack.RemoveRange(stack.Count - pops, pops);
				if (pushes > 0)
					stack.Add(instruction);
				continue;
			}
			else if (instruction.OpCode == OpCodes.Ret)
			{
				pops = stack.Count;
				pushes = 0;
			}
			else if (Count(instruction.OpCode.StackBehaviourPop) is int p && Count(instruction.OpCode.StackBehaviourPush) is int q)
			{
				pops = p;
				pushes = q;
			}
			else
				return new HashSet<Instruction>();
			if (pops > stack.Count)
				return new HashSet<Instruction>();
			foreach (var popped in stack.Skip(stack.Count - pops))
			{
				if (popped != null)
					elsewhere.Add(popped);
			}
			stack.RemoveRange(stack.Count - pops, pops);
			for (var i = 0; i < pushes; i++)
				stack.Add(instruction);
		}
		keys.ExceptWith(elsewhere);
		return keys;
	}

	private static int? Count(StackBehaviour behaviour) => behaviour switch
	{
		StackBehaviour.Pop0 or StackBehaviour.Push0 => 0,
		StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref or StackBehaviour.Push1 or StackBehaviour.Pushi
			or StackBehaviour.Pushi8 or StackBehaviour.Pushr4 or StackBehaviour.Pushr8 or StackBehaviour.Pushref => 1,
		StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi or StackBehaviour.Popi_popi8
			or StackBehaviour.Popi_popr4 or StackBehaviour.Popi_popr8 or StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi
			or StackBehaviour.Push1_push1 => 2,
		StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8
			or StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref => 3,
		_ => null,
	};

	// The top-level type's full name and the nested rest ("/Inner") of a type
	// a registration names by token or by "Outer+Inner, Assembly".
	private static (string Outer, string Nested)? TypeKeyName(TypeReference type)
	{
		var rest = "";
		while (type.DeclaringType != null)
		{
			rest = "/" + type.Name + rest;
			type = type.DeclaringType;
		}
		return (type.FullName, rest);
	}

	private static (string Outer, string Nested)? QualifiedKeyName(string text)
	{
		var typeName = text[..text.IndexOf(", ", StringComparison.Ordinal)];
		var plus = typeName.IndexOf('+');
		return plus < 0 ? (typeName, "") : (typeName[..plus], "/" + typeName[(plus + 1)..].Replace('+', '/'));
	}

	// A TypeManagerV2 key ("Assembly_CSharp____CakeRaceHUD__TimerModePair":
	// the assembly with '_' for '-' and "__" for '.', four underscores, then the
	// full name with "__" for each '.' and each nesting), written for the new
	// name when it is exactly the key of the registered type and that type
	// moved.
	private static string MapKey(string text, string assembly, string outer, string rest, Map map)
	{
		static string Key(string assembly, string fullName) =>
			assembly.Replace("-", "_").Replace(".", "__") + "____" + fullName.Replace(".", "__").Replace("/", "__");
		if (text != Key(assembly, outer + rest) || !map.Types.TryGetValue((assembly, outer), out var renamed))
			return text;
		return Key(assembly, renamed + rest);
	}

	// A string that names a moved type as Type.GetType reads it, written for
	// its new name ("CakeRaceHUD+TimerModePair, Assembly-CSharp").
	private static string MapTypeString(string text, Map map)
	{
		var comma = text.IndexOf(", ", StringComparison.Ordinal);
		if (comma > 0)
		{
			var typeName = text[..comma];
			var assembly = text[(comma + 2)..].Split(',')[0];
			// The longest leading part that is a moved type as Type.GetType names
			// it: a top-level type ("Outer+Inner" of a moved Outer), or a nested
			// one moved to the top level ("Ns.Outer+Kind"). The dotted
			// "Ns.Outer.Kind" names no type, so it is not the nested one's.
			var names = s_reflectionNames.TryGetValue(map, out var cached) ? cached : s_reflectionNames[map] = map.Types
				.Where(t => !map.Nested.Any(n => n.Assembly == t.Key.Assembly && n.Old.Replace('/', '.') == t.Key.Name))
				.Concat(map.Nested.Select(n => KeyValuePair.Create((n.Assembly, n.Old.Replace('/', '+')), n.New)))
				.ToDictionary(t => t.Key, t => t.Value);
			for (var end = typeName.Length; end > 0; end = typeName.LastIndexOf('+', end - 1))
			{
				if (names.TryGetValue((assembly, typeName[..end]), out var renamed))
					return renamed + typeName[end..] + text[comma..];
			}
			return text;
		}
		return text;
	}

	// Each run of dotted names in a name whose longest leading part is a moved
	// type's old full name, with that part written as its new name. In a
	// member name (member: true) only an explicit interface implementation's
	// type names change (`IEnumerator<AudioOutput.Playback>.Current`,
	// `IFoo.Bar`): a run inside type arguments, or the part of a run before
	// its last dot; a plain member name (`Empty`) stays as it is.
	public static string MapDisplayNames(string name, Dictionary<(string Assembly, string Name), string> types, bool member = false)
	{
		if (member && !name.Contains('.'))
			return name;
		var olds = s_olds.TryGetValue(types, out var cached) ? cached : s_olds[types] = types.GroupBy(t => t.Key.Name)
			.ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal);
		var builder = new StringBuilder();
		var i = 0;
		var depth = 0;
		while (i < name.Length)
		{
			if (!char.IsLetter(name[i]) && name[i] != '_')
			{
				depth += name[i] == '<' ? 1 : name[i] == '>' ? -1 : 0;
				builder.Append(name[i++]);
				continue;
			}
			var start = i;
			while (i < name.Length && (char.IsLetterOrDigit(name[i]) || name[i] is '_' or '.' or '`'))
				i++;
			var run = name[start..i].TrimEnd('.');
			i = start + run.Length;
			var segments = run.Split('.');
			var done = false;
			for (var k = segments.Length - (member && depth == 0 ? 1 : 0); k > 0 && !done; k--)
			{
				var prefix = string.Join(".", segments.Take(k));
				if (olds.TryGetValue(prefix, out var renamed))
				{
					builder.Append(renamed).Append(run[prefix.Length..]);
					done = true;
				}
			}
			if (!done)
				builder.Append(run);
		}
		return builder.ToString();
	}

	private static readonly Dictionary<object, Dictionary<string, string>> s_olds = new(ReferenceEqualityComparer.Instance);

	private static readonly Dictionary<Map, Dictionary<(string, string), string>> s_reflectionNames = new(ReferenceEqualityComparer.Instance);

	// A string that names a moved type as Type.GetType reads it
	// ("PhysicsReplay, Assembly-CSharp"), which the pass rewrites (test
	// assemblies cannot reference Assembly-CSharp and find its types by name).
	public static void MapQualifiedNameStrings(ModuleDefinition module, Map map)
	{
		foreach (var instruction in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions))
		{
			if (instruction.OpCode == OpCodes.Ldstr && instruction.Operand is string text && text.Contains(", ", StringComparison.Ordinal))
				instruction.Operand = MapTypeString(text, map);
		}
		foreach (var field in module.GetTypes().SelectMany(t => t.Fields).Where(f => f.HasConstant && f.Constant is string))
			field.Constant = MapTypeString((string)field.Constant, map);
	}

	// Unity's StubBodyIfTypeNotInstantiatedAttribute names a type by its C#
	// display name ("PhysicsReplay.BatchPlan"); the base's are written for the
	// new names.
	public static void MapStubAttributes(ModuleDefinition module, Map map)
	{
		foreach (var type in module.GetTypes())
		{
			foreach (var method in type.Methods)
			{
				foreach (var attribute in method.CustomAttributes.Concat(type.CustomAttributes))
				{
					if (attribute.AttributeType.Name != "StubBodyIfTypeNotInstantiatedAttribute")
						continue;
					for (var a = 0; a < attribute.ConstructorArguments.Count; a++)
					{
						if (attribute.ConstructorArguments[a].Value is string text)
							attribute.ConstructorArguments[a] = new CustomAttributeArgument(attribute.ConstructorArguments[a].Type, MapDisplayNames(text, map.Types));
					}
				}
			}
		}
	}

	// A file path or a line number that the compiler passes to a
	// [CallerFilePath] or [CallerLineNumber] parameter (the URP render graph
	// takes them for its debug names) is where the call is written, which the
	// pass moves. Such constants are dumped as placeholders, and counted.
	//
	// The IL cannot tell an omitted argument the compiler filled in from one
	// written out, so a call's arguments are replaced only when it passes a
	// file path that is an absolute path to a C# file under Assets (what the
	// compiler writes; a written-out argument such as Read("before") is
	// compared as it is) and, with unityOnly (the layout proofs, which also
	// see first-party callers that take these parameters), only when the
	// method is Unity's: in an assembly whose name starts with "Unity".
	public static string CallerInfo(ModuleDefinition module, bool unityOnly = false)
	{
		var count = 0;
		var kept = 0;
		var unresolved = 0;
		foreach (var method in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
		{
			foreach (var call in method.Body.Instructions.Where(i => i.OpCode.FlowControl == FlowControl.Call && i.Operand is MethodReference).ToList())
			{
				MethodDefinition? target;
				try
				{
					target = ((MethodReference)call.Operand).Resolve();
				}
				catch (AssemblyResolutionException)
				{
					unresolved++;
					continue;
				}
				if (target == null)
					continue;
				var arguments = new List<(Instruction Argument, bool File)>();
				var argument = call.Previous;
				for (var p = target.Parameters.Count - 1; p >= 0 && argument != null; p--, argument = argument.Previous)
				{
					var kind = target.Parameters[p].CustomAttributes.Select(a => a.AttributeType.FullName).FirstOrDefault(n =>
						n is "System.Runtime.CompilerServices.CallerFilePathAttribute" or "System.Runtime.CompilerServices.CallerLineNumberAttribute");
					if (kind == null || !(argument.OpCode == OpCodes.Ldstr || argument.OpCode.Name.StartsWith("ldc.i4", StringComparison.Ordinal)))
						break;
					arguments.Add((argument, kind.EndsWith("FilePathAttribute", StringComparison.Ordinal)));
				}
				if (arguments.Count == 0)
					continue;
				var compilerWritten = arguments.Any(a => a.File) && arguments.Where(a => a.File).All(a => a.Argument.Operand is string path && IsSourcePath(path));
				var unity = !unityOnly || target.Module.Assembly.Name.Name.StartsWith("Unity", StringComparison.Ordinal);
				if (!compilerWritten || !unity)
				{
					kept += arguments.Count;
					continue;
				}
				foreach (var (constant, file) in arguments)
				{
					constant.OpCode = OpCodes.Ldstr;
					constant.Operand = file ? "<caller file path>" : "<caller line number>";
					count++;
				}
			}
		}
		return $"caller file paths and line numbers not compared: {count}; compared as written: {kept} (and {unresolved} calls whose target this proof cannot read)";
	}

	// An absolute path to a C# file under an Assets folder, as the compiler
	// passes to a [CallerFilePath] parameter.
	private static bool IsSourcePath(string path) =>
		(path.StartsWith('/') || path.Length > 2 && path[1] == ':') && path.EndsWith(".cs", StringComparison.Ordinal)
		&& (path.Contains("/Assets/", StringComparison.Ordinal) || path.Contains("\\Assets\\", StringComparison.Ordinal));

	// Unity compiles against reference assemblies named X.ref.dll; the caller
	// information check resolves the methods called, so it looks for those too.
	public sealed class ReferenceResolver : DefaultAssemblyResolver
	{
		private readonly List<string> m_search;

		public ReferenceResolver(List<string> search) => m_search = search;

		public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
		{
			try
			{
				return base.Resolve(name, parameters);
			}
			catch (AssemblyResolutionException)
			{
				var file = m_search.Select(d => Path.Combine(d, name.Name + ".ref.dll")).FirstOrDefault(File.Exists);
				if (file == null)
					throw;
				parameters.AssemblyResolver ??= this;
				var assembly = AssemblyDefinition.ReadAssembly(file, parameters);
				RegisterAssembly(assembly);
				return assembly;
			}
		}
	}

	// `Prefix|Name`: the prefix is the namespace of a top-level type, or the
	// full name of a nested type's declaring type (`Ns.Outer`, deeper nesting
	// with '+': `Ns.Outer+Inner`). Generic types are written without their
	// arity (`|Singleton` for Singleton`1).
	private static string MapTypeName(string entry, string assembly, Map map)
	{
		var bar = entry.IndexOf('|');
		if (bar < 0)
			return entry;
		var names = s_withoutArity.TryGetValue(map, out var cached) ? cached : s_withoutArity[map] = map.Types
			.GroupBy(t => (t.Key.Assembly, WithoutArity(t.Key.Name)))
			.ToDictionary(g => g.Key, g => WithoutArity(g.First().Value));
		var prefix = entry[..bar];
		var name = entry[(bar + 1)..];
		var full = prefix.Length == 0 ? name : prefix + "." + name;
		if (prefix.IndexOf('+') < 0 && names.TryGetValue((assembly, full), out var renamed))
		{
			var dot = renamed.LastIndexOf('.');
			return dot < 0 ? "|" + renamed : renamed[..dot] + "|" + renamed[(dot + 1)..];
		}
		// A nested type: the longest dotted start of the prefix that is a moved type.
		var plus = prefix.IndexOf('+');
		var dotted = plus < 0 ? prefix : prefix[..plus];
		for (var end = dotted.Length; end > 0; end = dotted.LastIndexOf('.', end - 1))
		{
			if (names.TryGetValue((assembly, dotted[..end]), out var outer))
				return outer + prefix[end..] + "|" + name;
		}
		return entry;
	}

	private static readonly Dictionary<Map, Dictionary<(string, string), string>> s_withoutArity = new(ReferenceEqualityComparer.Instance);

	private static string WithoutArity(string name) =>
		string.Join(".", name.Split('.').Select(part => part.IndexOf('`') is var tick and >= 0 ? part[..tick] : part));
}
