using System.Globalization;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SourceProof;

// Compares what one method does on every path in two builds, for control-flow
// rewrites whose IL is not identical (H4: `goto` replaced with structured
// statements). Only loop-free code can be proved: a path that reaches an
// instruction twice makes the proof fail as unproven.
//
// Each method body is executed symbolically from its first instruction.
// Locals, arguments and the evaluation stack hold symbolic values (text such
// as `r3`), so storing a value a location already has, or reaching the same
// instruction by another jump, changes nothing.
//
// Observable effects are events, in order:
// - every call, with its symbolic arguments; an argument passed by address
//   (ref/out/in, or the receiver of a struct method) is written with the
//   value of the location before the call, and the location holds a fresh
//   value after it, since the callee may have changed it;
// - every store to a field, static field, array element or through an
//   address, `return` and `throw`;
// - everything that may throw: array element access, array length, integer
//   division and remainder, overflow-checked arithmetic and conversions,
//   field access through an object other than `this`, casts and unboxing;
// - the first access on a path to a static member of a type with a static
//   constructor (or whose type cannot be resolved), which may run it.
// A call's result and every value read where it may change (fields, array
// elements, statics) are named after the event or the number of events
// before them. Fields are named with their declaring type, type and assembly,
// so a hidden base field is another field. The fields of a compiler-generated
// state machine, read through `this`, are tracked like locals (only its
// MoveNext writes them), until their address is passed to a call.
//
// Every conditional branch and `switch` adds an assumption: a comparison in a
// canonical form and whether it held. An assumption that is already known, or
// implied by known integer constants, takes only the branch it allows, so a
// condition evaluated twice is one condition. A path is its sorted set of
// assumptions and its event sequence; the two builds must have the same
// paths. An iterator or async method is compared through its state machine's
// MoveNext: each call is one path from the entry to a return.
internal static class PathProof
{
	private const int PathLimit = 100_000;

	public static int Run(string basePath, string headPath, string baseMethod, string? headMethod, List<string> search, bool print)
	{
		var a = Paths(basePath, baseMethod, search);
		var b = Paths(headPath, headMethod ?? baseMethod, search);
		if (print)
		{
			Print("base", a);
			Print("head", b);
		}
		var difference = Compare(a, b);
		if (difference != null)
		{
			Console.WriteLine($"{baseMethod}: {difference}");
			return 1;
		}
		Console.WriteLine($"{baseMethod}: same paths ({a.Count} paths, {a.Sum(p => p.Events.Count)} events)");
		return 0;
	}

	private static void Print(string side, List<PathTrace> paths)
	{
		var index = 0;
		foreach (var path in paths)
		{
			Console.WriteLine($"{side} path {index++}: assume {string.Join(", ", path.Assumptions)}{(path.Loop == null ? "" : " (loops: " + path.Loop + ")")}");
			foreach (var e in path.Events)
				Console.WriteLine("    " + e);
		}
	}

	public sealed record PathTrace(List<string> Assumptions, List<string> Events, string? Loop = null)
	{
		public string Key => string.Join(" & ", Assumptions) + " => " + string.Join(" ; ", Events);
	}

	public static string? Compare(List<PathTrace> a, List<PathTrace> b)
	{
		foreach (var (side, paths) in new[] { ("base", a), ("head", b) })
		{
			var loop = paths.FirstOrDefault(p => p.Loop != null);
			if (loop != null)
				return $"unproven: a {side} path loops ({loop.Loop}); the path proof covers loop-free code only";
		}
		var left = a.Select(p => p.Key).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
		var right = b.Select(p => p.Key).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
		foreach (var (key, count) in left)
		{
			if (!right.TryGetValue(key, out var other) || other != count)
				return $"a base path has no match in head:\n  {key}";
		}
		foreach (var (key, count) in right)
		{
			if (!left.TryGetValue(key, out var other) || other != count)
				return $"a head path has no match in base:\n  {key}";
		}
		return null;
	}

	public static List<PathTrace> Paths(string assemblyPath, string method, List<string> search)
	{
		using var resolver = new DefaultAssemblyResolver();
		foreach (var directory in search)
			resolver.AddSearchDirectory(directory);
		resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(assemblyPath))!);
		using var assembly = AssemblyDefinition.ReadAssembly(assemblyPath, new ReaderParameters { AssemblyResolver = resolver, ReadingMode = ReadingMode.Immediate });
		var matches = assembly.MainModule.GetTypes().SelectMany(t => t.Methods)
			.Where(m => m.HasBody && (m.FullName == method || $"{m.DeclaringType.FullName}::{m.Name}" == method)).ToList();
		if (matches.Count != 1)
			throw new ArgumentException($"{method}: {matches.Count} methods match in {Path.GetFileName(assemblyPath)} (give Type::Name or the full name; nested types with '/')");
		return Explore(matches[0]);
	}

	private sealed record Value(string Text, bool Float, Condition? Condition = null, Location? Address = null);

	// What an address points to.
	private abstract record Location;
	private sealed record LocalLocation(int Index) : Location;
	private sealed record ArgumentLocation(int Index) : Location;
	// A field of an object (Parent null; Object is the object's value) or of
	// a struct at another location (Parent).
	private sealed record FieldLocation(Location? Parent, string Object, string Field, bool Tracked) : Location;
	private sealed record StaticLocation(string Field) : Location;
	private sealed record ElementLocation(string Array, string Index) : Location;

	// A canonical comparison (`a < b`, `a <= b`, `a == b`, with the kind of
	// numbers compared) and whether it holds.
	private sealed record Condition(string Atom, bool Holds)
	{
		public Condition Not() => this with { Holds = !Holds };
	}

	private sealed class State
	{
		public int Index;
		public List<Value> Stack = new();
		public Value[] Locals = Array.Empty<Value>();
		public Value[] Arguments = Array.Empty<Value>();
		public List<string> Events = new();
		public SortedDictionary<string, bool> Assumptions = new(StringComparer.Ordinal);
		public HashSet<int> Visited = new();
		public Dictionary<string, Value> MachineFields = new(StringComparer.Ordinal);
		public HashSet<string> StaticTypes = new(StringComparer.Ordinal);
		public int Boxes;
		// A prefix (`readonly.`, `constrained.`) for the next instruction.
		public string? Prefix;

		public State Clone() => new()
		{
			Boxes = Boxes,
			Prefix = Prefix,
			Index = Index,
			Stack = new List<Value>(Stack),
			Locals = (Value[])Locals.Clone(),
			Arguments = (Value[])Arguments.Clone(),
			Events = new List<string>(Events),
			Assumptions = new SortedDictionary<string, bool>(Assumptions, StringComparer.Ordinal),
			Visited = new HashSet<int>(Visited),
			MachineFields = new Dictionary<string, Value>(MachineFields, StringComparer.Ordinal),
			StaticTypes = new HashSet<string>(StaticTypes, StringComparer.Ordinal),
		};
	}

	private static List<PathTrace> Explore(MethodDefinition method)
	{
		var body = method.Body;
		if (body.HasExceptionHandlers)
			throw new NotSupportedException($"{method.FullName}: exception handlers are not supported");
		var instructions = body.Instructions;
		var index = instructions.Select((instruction, i) => (instruction, i)).ToDictionary(p => p.instruction, p => p.i);
		var arguments = new List<Value>();
		if (method.HasThis)
			arguments.Add(new Value("this", false));
		arguments.AddRange(method.Parameters.Select(p => new Value("arg:" + p.Name, IsFloat(p.ParameterType))));
		var start = new State
		{
			Locals = body.Variables.Select(v => new Value($"default({IlProof.Name(v.VariableType)})", IsFloat(v.VariableType))).ToArray(),
			Arguments = arguments.ToArray(),
		};
		var results = new List<PathTrace>();
		var work = new Stack<State>();
		work.Push(start);
		while (work.Count > 0)
		{
			if (results.Count > PathLimit)
				throw new InvalidOperationException($"{method.FullName}: more than {PathLimit} paths");
			var state = work.Pop();
			while (true)
			{
				if (!state.Visited.Add(state.Index))
				{
					results.Add(Finish(state, $"instruction {state.Index} reached twice"));
					break;
				}
				var next = Step(method, instructions[state.Index], state, index, out var branches);
				if (branches != null)
				{
					foreach (var branch in branches)
						work.Push(branch);
					break;
				}
				if (next == null)
				{
					results.Add(Finish(state, null));
					break;
				}
				state.Index = next.Value;
			}
		}
		return results;
	}

	private static PathTrace Finish(State state, string? loop) =>
		new(state.Assumptions.Select(a => (a.Value ? "" : "!") + a.Key).ToList(), state.Events, loop);

	private static string Describe(Location location) => location switch
	{
		LocalLocation l => $"loc{l.Index}",
		ArgumentLocation a => $"arg{a.Index}",
		FieldLocation f => $"({(f.Parent == null ? f.Object : Describe(f.Parent))}).{f.Field}",
		StaticLocation s => s.Field,
		ElementLocation e => $"{e.Array}[{e.Index}]",
		_ => location.ToString(),
	};

	// Whether the location holds a value the path tracks (a local, an
	// argument, a tracked state machine field, or a field of a struct held in
	// one), rather than heap memory read with the event count.
	private static bool Tracked(Location location) => location switch
	{
		LocalLocation or ArgumentLocation => true,
		FieldLocation { Tracked: true } => true,
		FieldLocation { Parent: { } parent } => Tracked(parent),
		_ => false,
	};

	// The value at a location now.
	private static Value Read(State state, Location location, bool isFloat)
	{
		switch (location)
		{
			case LocalLocation l:
				return state.Locals[l.Index];
			case ArgumentLocation a:
				return state.Arguments[a.Index];
			case FieldLocation { Tracked: true } f:
				if (!state.MachineFields.TryGetValue(f.Field, out var tracked))
					state.MachineFields[f.Field] = tracked = new Value($"(this).{f.Field}", isFloat);
				return tracked;
			case FieldLocation { Parent: { } parent } f when Tracked(parent):
				return new Value($"({Read(state, parent, false).Text}).{f.Field}", isFloat);
			default:
				return new Value(Describe(location) + "@" + state.Events.Count.ToString(CultureInfo.InvariantCulture), isFloat);
		}
	}

	// Stores a value. Heap memory is an event; a tracked location changes
	// silently (a field of a tracked struct replaces the struct's value).
	private static void Write(State state, Location location, Value value)
	{
		if (Tracked(location) && location is not FieldLocation { Tracked: true })
		{
			Set(state, location, value);
			return;
		}
		state.Events.Add($"store {Describe(location)} = {value.Text}");
		if (location is FieldLocation { Tracked: true } f)
			state.MachineFields[f.Field] = value;
	}

	private static void Set(State state, Location location, Value value)
	{
		switch (location)
		{
			case LocalLocation l:
				state.Locals[l.Index] = value;
				break;
			case ArgumentLocation a:
				state.Arguments[a.Index] = value;
				break;
			case FieldLocation { Tracked: true } f:
				state.MachineFields[f.Field] = value;
				break;
			case FieldLocation { Parent: { } parent } f when Tracked(parent):
				var old = Read(state, parent, false);
				Set(state, parent, new Value($"({old.Text} with {f.Field} = {value.Text})", old.Float));
				break;
		}
	}

	// After a call that got the location's address: whatever it holds now is
	// unknown. Heap memory is read with the event count anyway.
	private static void Havoc(State state, Location location, string name) =>
		Set(state, location, new Value(name, false));

	// Executes one instruction. Returns the next instruction's index, or null
	// when the path ends; a conditional branch returns the states to continue
	// in `branches` instead.
	private static int? Step(MethodDefinition method, Instruction instruction, State state, Dictionary<Instruction, int> index, out List<State>? branches)
	{
		branches = null;
		var stack = state.Stack;
		Value Pop()
		{
			if (stack.Count == 0)
				throw new InvalidOperationException($"{method.FullName}: stack underflow at {instruction}");
			var value = stack[^1];
			stack.RemoveAt(stack.Count - 1);
			return value;
		}
		void Push(Value value) => stack.Add(value);
		int Next() => state.Index + 1;
		string Event(string text)
		{
			var name = "r" + state.Events.Count.ToString(CultureInfo.InvariantCulture);
			state.Events.Add(text);
			return name;
		}
		// Each constructed type (G<int> and G<string> apart) is initialized once.
		void Static(TypeReference type)
		{
			var name = IlProof.Name(type);
			if (HasStaticConstructor(type) && state.StaticTypes.Add(name))
				Event($"static init {name}");
		}
		// A field of an object, or of a struct behind an address. A field of
		// `this` in a compiler-generated state machine is tracked.
		FieldLocation FieldOf(Value target, FieldReference field) => target.Address != null
			? new FieldLocation(target.Address, "", IlProof.Name(field), false)
			: new FieldLocation(null, target.Text, IlProof.Name(field), target.Text == "this" && IsStateMachine(method.DeclaringType));

		var code = instruction.OpCode.Code;
		// A prefix applies to the next instruction only, and only to one that
		// takes it.
		var prefix = state.Prefix;
		state.Prefix = null;
		if (prefix != null && !(prefix.StartsWith("readonly", StringComparison.Ordinal) ? code == Code.Ldelema : code == Code.Callvirt))
			throw new NotSupportedException($"{method.FullName}: {prefix} before {instruction} is not supported");
		switch (code)
		{
			case Code.Nop:
				return Next();
			case Code.Readonly:
				state.Prefix = "readonly.";
				return Next();
			case Code.Constrained:
				state.Prefix = $"constrained.({IlProof.Name((TypeReference)instruction.Operand)})";
				return Next();
			case Code.Ldarg_0: case Code.Ldarg_1: case Code.Ldarg_2: case Code.Ldarg_3: case Code.Ldarg_S: case Code.Ldarg:
				Push(state.Arguments[ArgumentIndex(method, instruction)]);
				return Next();
			case Code.Ldarga: case Code.Ldarga_S:
			{
				var location = new ArgumentLocation(ArgumentIndex(method, instruction));
				Push(new Value("&" + Describe(location), false, Address: location));
				return Next();
			}
			case Code.Starg: case Code.Starg_S:
				state.Arguments[ArgumentIndex(method, instruction)] = Pop();
				return Next();
			case Code.Ldloc_0: case Code.Ldloc_1: case Code.Ldloc_2: case Code.Ldloc_3: case Code.Ldloc_S: case Code.Ldloc:
				Push(state.Locals[LocalIndex(instruction)]);
				return Next();
			case Code.Stloc_0: case Code.Stloc_1: case Code.Stloc_2: case Code.Stloc_3: case Code.Stloc_S: case Code.Stloc:
				state.Locals[LocalIndex(instruction)] = Pop();
				return Next();
			case Code.Ldloca: case Code.Ldloca_S:
			{
				var location = new LocalLocation(((VariableDefinition)instruction.Operand).Index);
				Push(new Value("&" + Describe(location), false, Address: location));
				return Next();
			}
			case Code.Ldnull:
				Push(new Value("null", false));
				return Next();
			case Code.Ldc_I4_M1: case Code.Ldc_I4_0: case Code.Ldc_I4_1: case Code.Ldc_I4_2: case Code.Ldc_I4_3: case Code.Ldc_I4_4:
			case Code.Ldc_I4_5: case Code.Ldc_I4_6: case Code.Ldc_I4_7: case Code.Ldc_I4_8: case Code.Ldc_I4_S: case Code.Ldc_I4:
				Push(new Value(IntConstant(instruction).ToString(CultureInfo.InvariantCulture), false));
				return Next();
			case Code.Ldc_I8:
				Push(new Value(((long)instruction.Operand).ToString(CultureInfo.InvariantCulture), false));
				return Next();
			case Code.Ldc_R4:
				Push(new Value("f" + BitConverter.SingleToInt32Bits((float)instruction.Operand).ToString("x8"), true));
				return Next();
			case Code.Ldc_R8:
				Push(new Value("d" + BitConverter.DoubleToInt64Bits((double)instruction.Operand).ToString("x16"), true));
				return Next();
			case Code.Ldstr:
				Push(new Value(Quote((string)instruction.Operand), false));
				return Next();
			case Code.Ldtoken:
				Push(new Value("token(" + instruction.Operand switch
				{
					TypeReference type => IlProof.Name(type),
					MethodReference reference => IlProof.Name(reference),
					FieldReference field => IlProof.Name(field),
					_ => throw new NotSupportedException($"{method.FullName}: {instruction} is not supported"),
				} + ")", false));
				return Next();
			case Code.Ldftn:
				Push(new Value($"ldftn({IlProof.Name((MethodReference)instruction.Operand)})", false));
				return Next();
			case Code.Ldvirtftn:
				Push(new Value($"ldvirtftn({Pop().Text}, {IlProof.Name((MethodReference)instruction.Operand)})", false));
				return Next();
			case Code.Dup:
			{
				var value = Pop();
				Push(value);
				Push(value);
				return Next();
			}
			case Code.Pop:
				Pop();
				return Next();
			case Code.Ldfld:
			{
				var field = (FieldReference)instruction.Operand;
				var target = Pop();
				if (target.Text != "this" && target.Address == null)
					Event($"deref {target.Text} for {IlProof.Name(field)}");
				Push(Read(state, FieldOf(target, field), IsFloat(Substitute(field.FieldType, field.DeclaringType, null))));
				return Next();
			}
			case Code.Ldflda:
			{
				var field = (FieldReference)instruction.Operand;
				var target = Pop();
				if (target.Text != "this" && target.Address == null)
					Event($"deref {target.Text} for {IlProof.Name(field)}");
				var location = FieldOf(target, field);
				Push(new Value("&" + Describe(location), false, Address: location));
				return Next();
			}
			case Code.Stfld:
			{
				var field = (FieldReference)instruction.Operand;
				var value = Pop();
				var target = Pop();
				if (target.Text != "this" && target.Address == null)
					Event($"deref {target.Text} for {IlProof.Name(field)}");
				Write(state, FieldOf(target, field), value);
				return Next();
			}
			case Code.Ldsfld:
			{
				var field = (FieldReference)instruction.Operand;
				Static(field.DeclaringType);
				Push(Read(state, new StaticLocation(IlProof.Name(field)), IsFloat(Substitute(field.FieldType, field.DeclaringType, null))));
				return Next();
			}
			case Code.Ldsflda:
			{
				var field = (FieldReference)instruction.Operand;
				Static(field.DeclaringType);
				var location = new StaticLocation(IlProof.Name(field));
				Push(new Value("&" + Describe(location), false, Address: location));
				return Next();
			}
			case Code.Stsfld:
			{
				var field = (FieldReference)instruction.Operand;
				Static(field.DeclaringType);
				Write(state, new StaticLocation(IlProof.Name(field)), Pop());
				return Next();
			}
			case Code.Ldobj: case Code.Ldind_I1: case Code.Ldind_U1: case Code.Ldind_I2: case Code.Ldind_U2: case Code.Ldind_I4: case Code.Ldind_U4:
			case Code.Ldind_I8: case Code.Ldind_I: case Code.Ldind_R4: case Code.Ldind_R8: case Code.Ldind_Ref:
			{
				// The opcode decides how the bytes are read (ldind.i1 sign
				// extends, ldind.u1 does not), so it is part of the value.
				var load = code == Code.Ldobj ? $"ldobj<{IlProof.Name((TypeReference)instruction.Operand)}>" : instruction.OpCode.Name;
				var isFloat = code is Code.Ldind_R4 or Code.Ldind_R8 || (code == Code.Ldobj && IsFloat((TypeReference)instruction.Operand));
				var address = Pop();
				if (address.Address == null)
				{
					Push(new Value(Event($"{load} *{address.Text}"), isFloat));
					return Next();
				}
				Push(new Value($"{load}({Read(state, address.Address, isFloat).Text})", isFloat));
				return Next();
			}
			case Code.Stobj: case Code.Stind_I1: case Code.Stind_I2: case Code.Stind_I4: case Code.Stind_I8: case Code.Stind_I:
			case Code.Stind_R4: case Code.Stind_R8: case Code.Stind_Ref:
			{
				var store = code == Code.Stobj ? $"stobj<{IlProof.Name((TypeReference)instruction.Operand)}>" : instruction.OpCode.Name;
				var value = Pop();
				var address = Pop();
				var stored = new Value($"{store}({value.Text})", value.Float);
				if (address.Address == null)
					Event($"store *{address.Text} = {stored.Text}");
				else
					Write(state, address.Address, stored);
				return Next();
			}
			case Code.Ldlen:
				Push(new Value(Event($"length {Pop().Text}"), false));
				return Next();
			case Code.Ldelem_I1: case Code.Ldelem_U1: case Code.Ldelem_I2: case Code.Ldelem_U2: case Code.Ldelem_I4: case Code.Ldelem_U4:
			case Code.Ldelem_I8: case Code.Ldelem_I: case Code.Ldelem_R4: case Code.Ldelem_R8: case Code.Ldelem_Ref: case Code.Ldelem_Any:
			{
				var load = code == Code.Ldelem_Any ? $"ldelem<{IlProof.Name((TypeReference)instruction.Operand)}>" : instruction.OpCode.Name;
				var isFloat = code is Code.Ldelem_R4 or Code.Ldelem_R8 || (code == Code.Ldelem_Any && IsFloat((TypeReference)instruction.Operand));
				var position = Pop();
				var array = Pop();
				Push(new Value(Event($"{load} {array.Text}[{position.Text}]"), isFloat));
				return Next();
			}
			case Code.Ldelema:
			{
				// `readonly.` skips the array covariance check, so it is part
				// of the event.
				var position = Pop();
				var array = Pop();
				Event($"{prefix}ldelema<{IlProof.Name((TypeReference)instruction.Operand)}> {array.Text}[{position.Text}]");
				var location = new ElementLocation(array.Text, position.Text);
				Push(new Value("&" + Describe(location), false, Address: location));
				return Next();
			}
			case Code.Stelem_I1: case Code.Stelem_I2: case Code.Stelem_I4: case Code.Stelem_I8: case Code.Stelem_I:
			case Code.Stelem_R4: case Code.Stelem_R8: case Code.Stelem_Ref: case Code.Stelem_Any:
			{
				var store = code == Code.Stelem_Any ? $"stelem<{IlProof.Name((TypeReference)instruction.Operand)}>" : instruction.OpCode.Name;
				var value = Pop();
				var position = Pop();
				var array = Pop();
				Write(state, new ElementLocation(array.Text, position.Text), new Value($"{store}({value.Text})", value.Float));
				return Next();
			}
			case Code.Newarr:
				Push(new Value(Event($"new {IlProof.Name((TypeReference)instruction.Operand)}[{Pop().Text}]"), false));
				return Next();
			case Code.Initobj:
			{
				var target = Pop();
				var empty = new Value($"default({IlProof.Name((TypeReference)instruction.Operand)})", false);
				if (target.Address != null)
					Write(state, target.Address, empty);
				else
					Event($"initobj *{target.Text}");
				return Next();
			}
			case Code.Add: case Code.Sub: case Code.Mul: case Code.And: case Code.Or: case Code.Xor:
			case Code.Shl: case Code.Shr: case Code.Shr_Un:
			{
				var right = Pop();
				var left = Pop();
				Push(new Value($"({left.Text} {code} {right.Text})", left.Float || right.Float));
				return Next();
			}
			case Code.Div: case Code.Rem: case Code.Div_Un: case Code.Rem_Un:
			case Code.Add_Ovf: case Code.Add_Ovf_Un: case Code.Sub_Ovf: case Code.Sub_Ovf_Un: case Code.Mul_Ovf: case Code.Mul_Ovf_Un:
			{
				var right = Pop();
				var left = Pop();
				var text = $"({left.Text} {code} {right.Text})";
				// Integer division and checked arithmetic may throw; floating
				// point division does not.
				if (left.Float || right.Float)
				{
					Push(new Value(text, true));
					return Next();
				}
				Push(new Value(Event(text), false));
				return Next();
			}
			case Code.Neg: case Code.Not:
			{
				var value = Pop();
				Push(new Value($"{code}({value.Text})", value.Float));
				return Next();
			}
			case Code.Conv_R4: case Code.Conv_R8: case Code.Conv_R_Un:
				Push(new Value($"{code}({Pop().Text})", true));
				return Next();
			case Code.Conv_I1: case Code.Conv_I2: case Code.Conv_I4: case Code.Conv_I8: case Code.Conv_U1: case Code.Conv_U2: case Code.Conv_U4:
			case Code.Conv_U8: case Code.Conv_I: case Code.Conv_U:
				Push(new Value($"{code}({Pop().Text})", false));
				return Next();
			case Code.Conv_Ovf_I1: case Code.Conv_Ovf_I2: case Code.Conv_Ovf_I4: case Code.Conv_Ovf_I8: case Code.Conv_Ovf_U1: case Code.Conv_Ovf_U2:
			case Code.Conv_Ovf_U4: case Code.Conv_Ovf_U8: case Code.Conv_Ovf_I: case Code.Conv_Ovf_U: case Code.Conv_Ovf_I1_Un: case Code.Conv_Ovf_I2_Un:
			case Code.Conv_Ovf_I4_Un: case Code.Conv_Ovf_I8_Un: case Code.Conv_Ovf_U1_Un: case Code.Conv_Ovf_U2_Un: case Code.Conv_Ovf_U4_Un:
			case Code.Conv_Ovf_U8_Un: case Code.Conv_Ovf_I_Un: case Code.Conv_Ovf_U_Un: case Code.Ckfinite:
			{
				var value = Pop();
				Push(new Value(Event($"{code}({value.Text})"), code == Code.Ckfinite));
				return Next();
			}
			case Code.Box:
			{
				// Every box makes a new object, so two boxes of one value are
				// two objects.
				var value = Pop();
				Push(new Value($"box#{state.Boxes++}<{IlProof.Name((TypeReference)instruction.Operand)}>({value.Text})", false));
				return Next();
			}
			case Code.Isinst:
			{
				var value = Pop();
				Push(new Value($"isinst<{IlProof.Name((TypeReference)instruction.Operand)}>({value.Text})", false));
				return Next();
			}
			case Code.Castclass: case Code.Unbox: case Code.Unbox_Any:
			{
				var type = (TypeReference)instruction.Operand;
				var value = Pop();
				Push(new Value(Event($"{code}<{IlProof.Name(type)}>({value.Text})"), code == Code.Unbox_Any && IsFloat(type)));
				return Next();
			}
			case Code.Ceq: case Code.Cgt: case Code.Cgt_Un: case Code.Clt: case Code.Clt_Un:
			{
				var right = Pop();
				var left = Pop();
				// `x == 0` on a comparison is its negation (`!c`).
				if (code == Code.Ceq && left.Condition != null && right.Text == "0")
				{
					Push(left with { Text = "not " + left.Text, Condition = left.Condition.Not() });
					return Next();
				}
				var condition = Compare(code, left, right);
				Push(new Value($"[{(condition.Holds ? "" : "!")}{condition.Atom}]", false, condition));
				return Next();
			}
			case Code.Call: case Code.Callvirt: case Code.Newobj:
			{
				var callee = (MethodReference)instruction.Operand;
				if (!callee.HasThis || code == Code.Newobj)
					Static(callee.DeclaringType);
				var count = callee.Parameters.Count + (callee.HasThis && code != Code.Newobj ? 1 : 0);
				var arguments = new Value[count];
				for (var i = count - 1; i >= 0; i--)
					arguments[i] = Pop();
				// An argument passed by address shows the value it points to;
				// the callee may change it.
				var written = arguments.Select(x => x.Address == null ? x.Text : $"&{Describe(x.Address)}={Read(state, x.Address, false).Text}").ToList();
				var result = Event($"{prefix}{code.ToString().ToLowerInvariant()} {IlProof.Name(callee)}({string.Join(", ", written)})");
				for (var i = 0; i < arguments.Length; i++)
				{
					if (arguments[i].Address != null)
						Havoc(state, arguments[i].Address!, $"{result}.{i}");
				}
				if (code == Code.Newobj || callee.ReturnType.MetadataType != MetadataType.Void)
					Push(new Value(result, code != Code.Newobj && IsFloat(Substitute(callee.ReturnType, callee.DeclaringType, callee))));
				return Next();
			}
			case Code.Ret:
				Event(method.ReturnType.MetadataType == MetadataType.Void ? "return" : $"return {Pop().Text}");
				return null;
			case Code.Throw:
				Event($"throw {Pop().Text}");
				return null;
			case Code.Br: case Code.Br_S:
				return index[(Instruction)instruction.Operand];
			case Code.Brtrue: case Code.Brtrue_S: case Code.Brfalse: case Code.Brfalse_S:
			{
				var value = Pop();
				var condition = value.Condition ?? new Condition(Equal(value.Text, "0", false), false);
				if (code is Code.Brfalse or Code.Brfalse_S)
					condition = condition.Not();
				branches = Fork(state, condition, index[(Instruction)instruction.Operand], Next());
				return null;
			}
			case Code.Beq: case Code.Beq_S: case Code.Bne_Un: case Code.Bne_Un_S: case Code.Blt: case Code.Blt_S: case Code.Blt_Un: case Code.Blt_Un_S:
			case Code.Ble: case Code.Ble_S: case Code.Ble_Un: case Code.Ble_Un_S: case Code.Bgt: case Code.Bgt_S: case Code.Bgt_Un: case Code.Bgt_Un_S:
			case Code.Bge: case Code.Bge_S: case Code.Bge_Un: case Code.Bge_Un_S:
			{
				var right = Pop();
				var left = Pop();
				branches = Fork(state, Branch(code, left, right), index[(Instruction)instruction.Operand], Next());
				return null;
			}
			case Code.Switch:
			{
				var value = Pop();
				var targets = (Instruction[])instruction.Operand;
				branches = new List<State>();
				for (var i = 0; i < targets.Length; i++)
				{
					var taken = Assume(state.Clone(), new Condition(Equal(value.Text, i.ToString(CultureInfo.InvariantCulture), false), true));
					if (taken != null)
					{
						taken.Index = index[targets[i]];
						branches.Add(taken);
					}
				}
				State? fallThrough = state.Clone();
				for (var i = 0; i < targets.Length && fallThrough != null; i++)
					fallThrough = Assume(fallThrough, new Condition(Equal(value.Text, i.ToString(CultureInfo.InvariantCulture), false), false));
				if (fallThrough != null)
				{
					fallThrough.Index = Next();
					branches.Add(fallThrough);
				}
				return null;
			}
			default:
				throw new NotSupportedException($"{method.FullName}: {instruction} is not supported");
		}
	}

	private static int ArgumentIndex(MethodDefinition method, Instruction instruction) => instruction.OpCode.Code switch
	{
		Code.Ldarg_0 => 0,
		Code.Ldarg_1 => 1,
		Code.Ldarg_2 => 2,
		Code.Ldarg_3 => 3,
		// Cecil's Sequence counts `this`, as the IL argument index does.
		_ => ((ParameterDefinition)instruction.Operand).Sequence,
	};

	private static int LocalIndex(Instruction instruction) => instruction.OpCode.Code switch
	{
		Code.Ldloc_0 or Code.Stloc_0 => 0,
		Code.Ldloc_1 or Code.Stloc_1 => 1,
		Code.Ldloc_2 or Code.Stloc_2 => 2,
		Code.Ldloc_3 or Code.Stloc_3 => 3,
		_ => ((VariableDefinition)instruction.Operand).Index,
	};

	internal static int IntConstant(Instruction instruction) => instruction.OpCode.Code switch
	{
		Code.Ldc_I4_M1 => -1,
		Code.Ldc_I4_0 => 0, Code.Ldc_I4_1 => 1, Code.Ldc_I4_2 => 2, Code.Ldc_I4_3 => 3, Code.Ldc_I4_4 => 4,
		Code.Ldc_I4_5 => 5, Code.Ldc_I4_6 => 6, Code.Ldc_I4_7 => 7, Code.Ldc_I4_8 => 8,
		Code.Ldc_I4_S => (sbyte)instruction.Operand,
		_ => (int)instruction.Operand,
	};

	// Whether accessing a static member of the type may run a static
	// constructor: it has one, or it cannot be resolved.
	private static bool HasStaticConstructor(TypeReference type)
	{
		try
		{
			var definition = type.GetElementType().Resolve();
			return definition == null || definition.Methods.Any(m => m.IsConstructor && m.IsStatic);
		}
		catch (AssemblyResolutionException)
		{
			return true;
		}
	}

	private static long? Constant(string text) =>
		text == "null" ? 0 : long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

	private static bool IsStateMachine(TypeDefinition type) =>
		type.Name.StartsWith('<') && type.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute");

	private static bool IsFloat(TypeReference type) => type.MetadataType is MetadataType.Single or MetadataType.Double;

	// A generic parameter replaced by the argument of the constructed method
	// or type that uses it (`T Id<T>(T)` called as `Id<float>` returns float).
	private static TypeReference Substitute(TypeReference type, TypeReference declaringType, MethodReference? method)
	{
		if (type is not GenericParameter parameter)
			return type;
		if (parameter.Type == GenericParameterType.Method && method is GenericInstanceMethod instance && parameter.Position < instance.GenericArguments.Count)
			return instance.GenericArguments[parameter.Position];
		if (parameter.Type == GenericParameterType.Type && declaringType is GenericInstanceType generic && parameter.Position < generic.GenericArguments.Count)
			return generic.GenericArguments[parameter.Position];
		return type;
	}

	// A string with every character outside printable ASCII, and the quote
	// and backslash, written as a UTF-16 code unit, so lone surrogates and
	// strings that look like two arguments stay apart.
	private static string Quote(string text)
	{
		var builder = new System.Text.StringBuilder("\"");
		foreach (var c in text)
		{
			if (c < 0x20 || c > 0x7e || c == '"' || c == '\\')
				builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
			else
				builder.Append(c);
		}
		return builder.Append('"').ToString();
	}

	// Comparisons in canonical form. Integers: `a < b` (signed, or unsigned
	// with `u`) and `a == b`; `a <= b` is `!(b < a)`. Floating point: ordered
	// `a < b`, `a <= b` and `a == b`, where the unordered branches are the
	// negations (`blt.un a, b` is `!(b <= a)`), which keeps NaN apart.
	private static string Less(string a, string b, string kind) => $"{a} < {b} ({kind})";
	private static string LessOrEqual(string a, string b) => $"{a} <= {b} (f)";

	private static string Equal(string a, string b, bool isFloat)
	{
		var (first, second) = string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
		return $"{first} == {second} ({(isFloat ? "f" : "i")})";
	}

	private static Condition Branch(Code code, Value left, Value right)
	{
		var isFloat = left.Float || right.Float;
		var (a, b) = (left.Text, right.Text);
		return code switch
		{
			Code.Beq or Code.Beq_S => new(Equal(a, b, isFloat), true),
			Code.Bne_Un or Code.Bne_Un_S => new(Equal(a, b, isFloat), false),
			Code.Blt or Code.Blt_S => new(Less(a, b, isFloat ? "f" : "s"), true),
			Code.Bgt or Code.Bgt_S => new(Less(b, a, isFloat ? "f" : "s"), true),
			Code.Ble or Code.Ble_S => isFloat ? new(LessOrEqual(a, b), true) : new(Less(b, a, "s"), false),
			Code.Bge or Code.Bge_S => isFloat ? new(LessOrEqual(b, a), true) : new(Less(a, b, "s"), false),
			Code.Blt_Un or Code.Blt_Un_S => isFloat ? new(LessOrEqual(b, a), false) : new(Less(a, b, "u"), true),
			Code.Bgt_Un or Code.Bgt_Un_S => isFloat ? new(LessOrEqual(a, b), false) : new(Less(b, a, "u"), true),
			Code.Ble_Un or Code.Ble_Un_S => isFloat ? new(Less(b, a, "f"), false) : new(Less(b, a, "u"), false),
			Code.Bge_Un or Code.Bge_Un_S => isFloat ? new(Less(a, b, "f"), false) : new(Less(a, b, "u"), false),
			_ => throw new ArgumentOutOfRangeException(nameof(code)),
		};
	}

	private static Condition Compare(Code code, Value left, Value right)
	{
		var isFloat = left.Float || right.Float;
		var (a, b) = (left.Text, right.Text);
		return code switch
		{
			Code.Ceq => new(Equal(a, b, isFloat), true),
			Code.Clt => new(Less(a, b, isFloat ? "f" : "s"), true),
			Code.Cgt => new(Less(b, a, isFloat ? "f" : "s"), true),
			Code.Clt_Un => isFloat ? new(LessOrEqual(b, a), false) : new(Less(a, b, "u"), true),
			Code.Cgt_Un => isFloat ? new(LessOrEqual(a, b), false) : new(Less(b, a, "u"), true),
			_ => throw new ArgumentOutOfRangeException(nameof(code)),
		};
	}

	private static List<State> Fork(State state, Condition taken, int target, int fallThrough)
	{
		var result = new List<State>();
		var yes = Assume(state.Clone(), taken);
		if (yes != null)
		{
			yes.Index = target;
			result.Add(yes);
		}
		var no = Assume(state.Clone(), taken.Not());
		if (no != null)
		{
			no.Index = fallThrough;
			result.Add(no);
		}
		return result;
	}

	// The state with the condition assumed, or null if it contradicts what
	// the path already knows. Comparisons of integer constants are decided;
	// `x == k` known true decides `x == j` for every other constant j.
	private static State? Assume(State state, Condition condition)
	{
		if (state.Assumptions.TryGetValue(condition.Atom, out var known))
			return known == condition.Holds ? state : null;
		var decided = Decide(state, condition.Atom);
		if (decided != null)
			return decided == condition.Holds ? state : null;
		state.Assumptions[condition.Atom] = condition.Holds;
		return state;
	}

	private static bool? Decide(State state, string atom)
	{
		// Integer constants (null is 0) compared with each other.
		foreach (var (suffix, unsigned) in new[] { (" (s)", false), (" (u)", true) })
		{
			if (atom.EndsWith(suffix, StringComparison.Ordinal) && atom[..^4].Split(" < ") is { Length: 2 } less
				&& Constant(less[0]) is { } x && Constant(less[1]) is { } y)
				return unsigned ? (ulong)x < (ulong)y : x < y;
		}
		if (!atom.EndsWith(" (i)", StringComparison.Ordinal) || !atom.Contains(" == ", StringComparison.Ordinal))
			return null;
		if (atom[..^4].Split(" == ") is not { Length: 2 } parts)
			return null;
		var leftConstant = Constant(parts[0]);
		var rightConstant = Constant(parts[1]);
		if (leftConstant != null && rightConstant != null)
			return leftConstant == rightConstant;
		if ((leftConstant == null) == (rightConstant == null))
			return null;
		var (symbol, constant) = leftConstant != null ? (parts[1], leftConstant.Value) : (parts[0], rightConstant!.Value);
		foreach (var (other, holds) in state.Assumptions)
		{
			if (!holds || !other.EndsWith(" (i)", StringComparison.Ordinal) || other[..^4].Split(" == ") is not { Length: 2 } otherParts)
				continue;
			foreach (var (s, c) in new[] { (otherParts[0], otherParts[1]), (otherParts[1], otherParts[0]) })
			{
				if (s == symbol && Constant(c) is { } value)
					return value == constant;
			}
		}
		return null;
	}
}
