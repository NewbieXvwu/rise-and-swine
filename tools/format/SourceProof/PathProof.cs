using System.Globalization;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SourceProof;

// Compares what one method does on every path in two builds, for control-flow
// rewrites whose IL is not identical (H4: `goto` replaced with structured
// statements).
//
// Each method body is executed symbolically from its first instruction. Locals,
// arguments and the evaluation stack hold symbolic values (text such as
// `(this).blinkTimer`, `r3`), so storing a value a local already has, or
// reaching the same instruction by another jump, changes nothing. Observable
// effects are events, in order: every call (with its symbolic arguments; a
// call's result is named after its event), field, static and array element
// stores, `return` and `throw`. Field and array reads are named with the number
// of events before them, because a call in between may change them. Every
// conditional branch and `switch` adds an assumption (a canonical comparison
// and whether it held); an assumption that is already known, or implied by a
// known constant, takes only the branch it allows, so a condition evaluated
// twice is one condition. A path is its sorted set of assumptions and its
// event sequence; the two builds must have the same paths.
//
// Loops are cut after an instruction is reached `LoopBound` times on one path
// (the path ends with a `loop bound` event, the same in both builds). An
// iterator or async method is compared through its state machine's MoveNext:
// each call is one path from the entry to a return, with the state and
// current-value stores as events.
internal static class PathProof
{
	private const int LoopBound = 3;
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
			Console.WriteLine($"{side} path {index++}: assume {string.Join(", ", path.Assumptions)}");
			foreach (var e in path.Events)
				Console.WriteLine("    " + e);
		}
	}

	public sealed record PathTrace(List<string> Assumptions, List<string> Events)
	{
		public string Key => string.Join(" & ", Assumptions) + " => " + string.Join(" ; ", Events);
	}

	public static string? Compare(List<PathTrace> a, List<PathTrace> b)
	{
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
		using var assembly = AssemblyDefinition.ReadAssembly(assemblyPath, new ReaderParameters { AssemblyResolver = resolver, ReadingMode = ReadingMode.Immediate });
		var matches = assembly.MainModule.GetTypes().SelectMany(t => t.Methods)
			.Where(m => m.HasBody && (m.FullName == method || $"{m.DeclaringType.FullName}::{m.Name}" == method)).ToList();
		if (matches.Count != 1)
			throw new ArgumentException($"{method}: {matches.Count} methods match in {Path.GetFileName(assemblyPath)} (give Type::Name or the full name; nested types with '/')");
		return Explore(matches[0]);
	}

	private sealed record Value(string Text, bool Float, Condition? Condition = null);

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
		public List<string> Events = new();
		public SortedDictionary<string, bool> Assumptions = new(StringComparer.Ordinal);
		public Dictionary<int, int> Visits = new();
		// The fields of a compiler-generated state machine, read through
		// `this`: hoisted locals, parameter copies, state and current value.
		// Only the state machine writes them, so a call cannot change them and
		// they are tracked like locals.
		public Dictionary<string, Value> MachineFields = new(StringComparer.Ordinal);

		public State Clone() => new()
		{
			MachineFields = new Dictionary<string, Value>(MachineFields, StringComparer.Ordinal),
			Index = Index,
			Stack = new List<Value>(Stack),
			Locals = (Value[])Locals.Clone(),
			Events = new List<string>(Events),
			Assumptions = new SortedDictionary<string, bool>(Assumptions, StringComparer.Ordinal),
			Visits = new Dictionary<int, int>(Visits),
		};
	}

	private static List<PathTrace> Explore(MethodDefinition method)
	{
		var body = method.Body;
		if (body.HasExceptionHandlers)
			throw new NotSupportedException($"{method.FullName}: exception handlers are not supported");
		var instructions = body.Instructions;
		var index = instructions.Select((instruction, i) => (instruction, i)).ToDictionary(p => p.instruction, p => p.i);
		var start = new State
		{
			Locals = body.Variables.Select(v => new Value($"default({Short(v.VariableType)})", IsFloat(v.VariableType))).ToArray(),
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
				var visits = state.Visits.GetValueOrDefault(state.Index) + 1;
				state.Visits[state.Index] = visits;
				if (visits > LoopBound)
				{
					state.Events.Add($"loop bound at instruction {state.Index}");
					results.Add(Finish(state));
					break;
				}
				var instruction = instructions[state.Index];
				var next = Step(method, instruction, state, index, out var branches);
				if (branches != null)
				{
					foreach (var branch in branches)
						work.Push(branch);
					break;
				}
				if (next == null)
				{
					results.Add(Finish(state));
					break;
				}
				state.Index = next.Value;
			}
		}
		return results;
	}

	private static PathTrace Finish(State state) =>
		new(state.Assumptions.Select(a => (a.Value ? "" : "!") + a.Key).ToList(), state.Events);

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
		string Epoch() => "@" + state.Events.Count.ToString(CultureInfo.InvariantCulture);

		var code = instruction.OpCode.Code;
		switch (code)
		{
			case Code.Nop:
				return Next();
			case Code.Ldarg_0: case Code.Ldarg_1: case Code.Ldarg_2: case Code.Ldarg_3: case Code.Ldarg_S: case Code.Ldarg:
			{
				var position = code switch { Code.Ldarg_0 => 0, Code.Ldarg_1 => 1, Code.Ldarg_2 => 2, Code.Ldarg_3 => 3, _ => ((ParameterDefinition)instruction.Operand).Sequence };
				Push(Argument(method, position));
				return Next();
			}
			case Code.Ldarga: case Code.Ldarga_S:
				Push(new Value("&arg" + ((ParameterDefinition)instruction.Operand).Sequence, false));
				return Next();
			case Code.Starg: case Code.Starg_S:
				state.Events.Add($"store arg{((ParameterDefinition)instruction.Operand).Sequence} = {Pop().Text}");
				return Next();
			case Code.Ldloc_0: case Code.Ldloc_1: case Code.Ldloc_2: case Code.Ldloc_3: case Code.Ldloc_S: case Code.Ldloc:
				Push(state.Locals[LocalIndex(instruction)]);
				return Next();
			case Code.Stloc_0: case Code.Stloc_1: case Code.Stloc_2: case Code.Stloc_3: case Code.Stloc_S: case Code.Stloc:
				state.Locals[LocalIndex(instruction)] = Pop();
				return Next();
			case Code.Ldloca: case Code.Ldloca_S:
				Push(new Value("&loc" + ((VariableDefinition)instruction.Operand).Index, false));
				return Next();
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
				Push(new Value("\"" + instruction.Operand + "\"", false));
				return Next();
			case Code.Ldtoken: case Code.Ldftn:
				Push(new Value($"{code}({instruction.Operand})", false));
				return Next();
			case Code.Ldvirtftn:
				Push(new Value($"ldvirtftn({Pop().Text}, {instruction.Operand})", false));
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
			case Code.Ldfld: case Code.Ldflda:
			{
				var field = (FieldReference)instruction.Operand;
				var target = Pop();
				if (code == Code.Ldfld && target.Text == "this" && IsStateMachine(method.DeclaringType))
				{
					if (!state.MachineFields.TryGetValue(field.Name, out var tracked))
						state.MachineFields[field.Name] = tracked = new Value($"(this).{field.Name}", IsFloat(field.FieldType));
					Push(tracked);
					return Next();
				}
				Push(new Value($"({target.Text}).{field.Name}{Epoch()}", IsFloat(field.FieldType)));
				return Next();
			}
			case Code.Ldsfld: case Code.Ldsflda:
			{
				var field = (FieldReference)instruction.Operand;
				Push(new Value($"{Short(field.DeclaringType)}::{field.Name}{Epoch()}", IsFloat(field.FieldType)));
				return Next();
			}
			case Code.Stfld:
			{
				var field = (FieldReference)instruction.Operand;
				var value = Pop();
				var target = Pop();
				state.Events.Add($"store ({target.Text}).{field.Name} = {value.Text}");
				if (target.Text == "this" && IsStateMachine(method.DeclaringType))
					state.MachineFields[field.Name] = value;
				return Next();
			}
			case Code.Stsfld:
			{
				var field = (FieldReference)instruction.Operand;
				state.Events.Add($"store {Short(field.DeclaringType)}::{field.Name} = {Pop().Text}");
				return Next();
			}
			case Code.Ldlen:
				Push(new Value($"len({Pop().Text}){Epoch()}", false));
				return Next();
			case Code.Ldelem_I1: case Code.Ldelem_U1: case Code.Ldelem_I2: case Code.Ldelem_U2: case Code.Ldelem_I4: case Code.Ldelem_U4:
			case Code.Ldelem_I8: case Code.Ldelem_I: case Code.Ldelem_R4: case Code.Ldelem_R8: case Code.Ldelem_Ref: case Code.Ldelem_Any: case Code.Ldelema:
			{
				var position = Pop();
				var array = Pop();
				Push(new Value($"{array.Text}[{position.Text}]{Epoch()}", code is Code.Ldelem_R4 or Code.Ldelem_R8));
				return Next();
			}
			case Code.Stelem_I1: case Code.Stelem_I2: case Code.Stelem_I4: case Code.Stelem_I8: case Code.Stelem_I:
			case Code.Stelem_R4: case Code.Stelem_R8: case Code.Stelem_Ref: case Code.Stelem_Any:
			{
				var value = Pop();
				var position = Pop();
				var array = Pop();
				state.Events.Add($"store {array.Text}[{position.Text}] = {value.Text}");
				return Next();
			}
			case Code.Initobj:
			{
				var target = Pop();
				if (target.Text.StartsWith("&loc", StringComparison.Ordinal))
					state.Locals[int.Parse(target.Text[4..], CultureInfo.InvariantCulture)] = new Value($"default({Short((TypeReference)instruction.Operand)})", false);
				else
					state.Events.Add($"initobj {target.Text}");
				return Next();
			}
			case Code.Add: case Code.Sub: case Code.Mul: case Code.Div: case Code.Rem: case Code.And: case Code.Or: case Code.Xor:
			case Code.Shl: case Code.Shr: case Code.Shr_Un: case Code.Div_Un: case Code.Rem_Un:
			case Code.Add_Ovf: case Code.Add_Ovf_Un: case Code.Sub_Ovf: case Code.Sub_Ovf_Un: case Code.Mul_Ovf: case Code.Mul_Ovf_Un:
			{
				var right = Pop();
				var left = Pop();
				Push(new Value($"({left.Text} {code} {right.Text})", left.Float || right.Float));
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
			case Code.Box: case Code.Unbox_Any: case Code.Castclass: case Code.Isinst: case Code.Unbox:
			{
				var value = Pop();
				Push(new Value($"{code}<{Short((TypeReference)instruction.Operand)}>({value.Text})", code == Code.Unbox_Any && IsFloat((TypeReference)instruction.Operand)));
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
				var count = callee.Parameters.Count + (callee.HasThis && code != Code.Newobj ? 1 : 0);
				var arguments = new Value[count];
				for (var i = count - 1; i >= 0; i--)
					arguments[i] = Pop();
				var name = $"{code.ToString().ToLowerInvariant()} {IlProof.Name(callee)}";
				var eventIndex = state.Events.Count;
				state.Events.Add($"{name}({string.Join(", ", arguments.Select(x => x.Text))})");
				// A by-reference argument may be changed by the call.
				foreach (var argument in arguments.Where(x => x.Text.StartsWith("&loc", StringComparison.Ordinal)))
				{
					var local = int.Parse(argument.Text[4..], CultureInfo.InvariantCulture);
					state.Locals[local] = new Value($"loc{local}@{eventIndex}", state.Locals[local].Float);
				}
				if (code == Code.Newobj || callee.ReturnType.MetadataType != MetadataType.Void)
					Push(new Value($"r{eventIndex}", code != Code.Newobj && IsFloat(callee.ReturnType)));
				return Next();
			}
			case Code.Ret:
				state.Events.Add(method.ReturnType.MetadataType == MetadataType.Void ? "return" : $"return {Pop().Text}");
				return null;
			case Code.Throw:
				state.Events.Add($"throw {Pop().Text}");
				return null;
			case Code.Br: case Code.Br_S: case Code.Leave: case Code.Leave_S:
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

	private static Value Argument(MethodDefinition method, int position)
	{
		if (method.HasThis)
		{
			if (position == 0)
				return new Value("this", false);
			position--;
		}
		var parameter = method.Parameters[position];
		return new Value("arg:" + parameter.Name, IsFloat(parameter.ParameterType));
	}

	private static int LocalIndex(Instruction instruction) => instruction.OpCode.Code switch
	{
		Code.Ldloc_0 or Code.Stloc_0 => 0,
		Code.Ldloc_1 or Code.Stloc_1 => 1,
		Code.Ldloc_2 or Code.Stloc_2 => 2,
		Code.Ldloc_3 or Code.Stloc_3 => 3,
		_ => ((VariableDefinition)instruction.Operand).Index,
	};

	private static int IntConstant(Instruction instruction) => instruction.OpCode.Code switch
	{
		Code.Ldc_I4_M1 => -1,
		Code.Ldc_I4_0 => 0, Code.Ldc_I4_1 => 1, Code.Ldc_I4_2 => 2, Code.Ldc_I4_3 => 3, Code.Ldc_I4_4 => 4,
		Code.Ldc_I4_5 => 5, Code.Ldc_I4_6 => 6, Code.Ldc_I4_7 => 7, Code.Ldc_I4_8 => 8,
		Code.Ldc_I4_S => (sbyte)instruction.Operand,
		_ => (int)instruction.Operand,
	};

	private static long? Constant(string text) =>
		text == "null" ? 0 : long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

	private static bool IsStateMachine(TypeDefinition type) =>
		type.Name.StartsWith('<') && type.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute");

	private static bool IsFloat(TypeReference type) => type.MetadataType is MetadataType.Single or MetadataType.Double;

	private static string Short(TypeReference type) => type.FullName;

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
		if (atom[..^4].Split(" == ") is { Length: 2 } equal && Constant(equal[0]) is { } p && Constant(equal[1]) is { } q)
			return p == q;
		var parts = atom[..^4].Split(" == ");
		if (parts.Length != 2)
			return null;
		var leftConstant = long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var l);
		var rightConstant = long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var r);
		if (leftConstant && rightConstant)
			return l == r;
		if (leftConstant == rightConstant)
			return null;
		var (symbol, constant) = leftConstant ? (parts[1], l) : (parts[0], r);
		foreach (var (other, holds) in state.Assumptions)
		{
			if (!holds || !other.EndsWith(" (i)", StringComparison.Ordinal))
				continue;
			var otherParts = other[..^4].Split(" == ");
			if (otherParts.Length != 2)
				continue;
			foreach (var (s, c) in new[] { (otherParts[0], otherParts[1]), (otherParts[1], otherParts[0]) })
			{
				if (s == symbol && long.TryParse(c, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
					return value == constant;
			}
		}
		return null;
	}
}
