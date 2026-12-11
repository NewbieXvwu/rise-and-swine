using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SourceProof;

// Whether running an instruction may write an instance field, for the reads
// of appended owner state IlMoves checks: a moved method is given the
// field's value when it is called, where it used to read it later, so
// nothing it runs before the read may write the field.
//
// Built from the base before IlMoves changes it: for every method of the
// compared assemblies (the owner's and every other assembly of the same
// build), what each instruction may run or write. An instruction may run
// - the method it calls; on a `callvirt` of a virtual method, every override
//   in the compared assemblies (by name, parameter count and subtype, an
//   over-approximation); of an interface method, in every class that
//   implements the interface, the method its nearest declaring base has
//   (one inherited from outside them is unknown); a `constrained.` call on
//   a value type runs that type's own implementation; with the receiver's
//   static type known, only the overrides a class of that type may run
//   (Narrow);
// - the static constructor of the type of a method it calls, an object it
//   creates or a static field it touches;
// - for a delegate's Invoke, every method a compiler-made delegate of a
//   compatible type (`ldftn M; newobj D::.ctor`, the type arguments related
//   either way) targets, and every method a reflection-made delegate of the
//   same arity may target. A reflection site is bounded by its type
//   (`typeof(D)`, or a method type parameter's instantiations; delegates of
//   that type are then unknown) or by its target (`typeof(C).GetMethod("N")`,
//   perhaps through MakeGenericMethod and a local stored once); an unbounded
//   one (or expression trees that may call methods, emitted types, function
//   pointers made into delegates) makes every delegate unknown;
// - code outside the compared assemblies only through the callback
//   channels of the methods `External` lists: collections and LINQ run the
//   Equals, GetHashCode and CompareTo of types related to their type
//   arguments and the comparers of those types; an enumerator or enumerable
//   of unknown type may be a LINQ iterator (every equality method, the
//   enumerators of its element type, every Func<,> and Func<,,> target);
//   logging runs the log handlers (LogCallback delegates, ILogHandler); an
//   object argument runs the ToString of types related to its static type;
//   delegate and interface arguments run their targets and implementations
//   (a delegate made right there or kept in a lambda cache runs its own
//   target only; an array argument runs nothing as that object).
//   Any other method outside them (most of Unity's engine, reflection, I/O)
//   is unknown: it may call back into scripts (Awake, OnEnable,
//   SendMessage, serialization ...).
// `calli` and native methods are unknown, and so is anything that cannot be
// resolved. A method may write the field if it stores to it or takes its
// address, if it runs something unknown, or if it stores through an address
// while some method takes the field's address (a reference can only alias
// the field through such an `ldflda`). The answer is transitive over what
// each method may run. Not modelled: other threads and finalizers writing
// the field (Unity objects are used from the main thread only), and code
// outside the compared assemblies calling back through channels other than
// the ones above (the External list is the claim that it does not).
internal sealed class WriterReach
{
	// What one instruction may do: run Target, write the field Store, store
	// through an address, or something the analysis cannot follow.
	private sealed record Effect(object? Target, string? Unknown, string? Store, bool Indirect, string Text);

	// A set of methods many instructions may run (every delegate target,
	// every Equals ...), one node in the graph instead of an edge to each.
	private sealed record Group(string Name);

	private enum Kind { Pure, Equality, Collection, Iterator, Log }

	// The methods delegates of one type may run (by the type's definition
	// name; `*` for the targets of delegates made by reflection, whose type
	// is not known): each with the delegate type it was made as (null for
	// `*`), or why it may run code outside the compared assemblies.
	private sealed class Bucket
	{
		public List<(TypeReference? Type, object? Target, string? Unknown)> Entries { get; } = new();
	}

	// Methods outside the compared assemblies that run no game code except
	// through the callback channels of their kind (and their delegate and
	// interface parameters), by `Type::Name` or `Type::*` with the declaring
	// type's full name. Anything else is unknown.
	private static readonly Dictionary<string, Kind> External = BuildExternal();

	private static Dictionary<string, Kind> BuildExternal()
	{
		var table = new Dictionary<string, Kind>(StringComparer.Ordinal);
		void Add(Kind kind, string names, params string[] types)
		{
			foreach (var type in types)
			{
				foreach (var name in names.Split(' '))
					table[type + "::" + name] = kind;
			}
		}
		// Value types and math with no callbacks.
		Add(Kind.Pure, "*", "System.Math", "System.MathF", "UnityEngine.Mathf", "UnityEngine.Vector2", "UnityEngine.Vector3", "UnityEngine.Vector4",
			"UnityEngine.Vector2Int", "UnityEngine.Vector3Int", "UnityEngine.Quaternion", "UnityEngine.Color", "UnityEngine.Color32", "UnityEngine.Rect",
			"UnityEngine.Bounds", "UnityEngine.Matrix4x4", "System.Int16", "System.Int32", "System.Int64", "System.UInt16", "System.UInt32", "System.UInt64",
			"System.Byte", "System.SByte", "System.Single", "System.Double", "System.Boolean", "System.Char", "System.Enum");
		Add(Kind.Pure, "Combine Remove op_Equality op_Inequality", "System.Delegate", "System.MulticastDelegate");
		// Strings: an object argument (Format, Concat(object)) runs its
		// ToString, which the object rule below covers.
		Add(Kind.Pure, "*", "System.String", "System.StringComparer", "System.Globalization.CultureInfo", "System.Text.StringBuilder");
		Add(Kind.Pure, "*", "UnityEngine.LayerMask");
		Add(Kind.Pure, "get_CurrentManagedThreadId get_NewLine get_TickCount", "System.Environment");
		Add(Kind.Pure, "*", "System.Threading.Interlocked", "System.Threading.Volatile");
		// Exceptions of corlib: constructing, throwing and reading them.
		Add(Kind.Pure, "*", "System.Exception", "System.SystemException", "System.ArgumentException", "System.ArgumentNullException",
			"System.ArgumentOutOfRangeException", "System.InvalidOperationException", "System.NotSupportedException", "System.NotImplementedException",
			"System.IndexOutOfRangeException", "System.FormatException", "System.NullReferenceException", "System.ObjectDisposedException",
			"System.MissingMethodException", "System.Collections.Generic.KeyNotFoundException");
		Add(Kind.Log, "Log LogWarning LogError LogFormat LogWarningFormat LogErrorFormat LogException LogAssertion LogAssertionFormat", "UnityEngine.Debug");
		Add(Kind.Pure, "get_time get_deltaTime get_fixedDeltaTime get_unscaledTime get_unscaledDeltaTime get_timeScale get_frameCount "
			+ "get_realtimeSinceStartup get_fixedTime get_timeSinceLevelLoad", "UnityEngine.Time");
		Add(Kind.Pure, "get_position get_localPosition get_rotation get_localRotation get_localScale get_lossyScale get_eulerAngles "
			+ "get_localEulerAngles get_right get_up get_forward get_parent get_root get_childCount GetChild TransformPoint InverseTransformPoint "
			+ "TransformDirection InverseTransformDirection TransformVector InverseTransformVector", "UnityEngine.Transform");
		Add(Kind.Pure, "GetTypeFromHandle op_Equality op_Inequality get_FullName get_Name get_Namespace", "System.Type");
		Add(Kind.Pure, "InitializeArray", "System.Runtime.CompilerServices.RuntimeHelpers");
		// The base implementations; overrides are found by the virtual call.
		// Object.Equals(a, b) and ValueType's field-wise Equals and
		// GetHashCode call Equals and GetHashCode.
		Add(Kind.Pure, ".ctor GetType ToString GetHashCode ReferenceEquals MemberwiseClone", "System.Object");
		Add(Kind.Equality, "Equals", "System.Object");
		Add(Kind.Pure, ".ctor ToString", "System.ValueType");
		Add(Kind.Equality, "Equals GetHashCode", "System.ValueType");
		// Unity's liveness checks and getters that only read engine state.
		Add(Kind.Pure, "op_Implicit op_Equality op_Inequality GetInstanceID Equals GetHashCode get_name", "UnityEngine.Object");
		Add(Kind.Pure, "get_transform get_gameObject", "UnityEngine.Component");
		Add(Kind.Pure, "get_transform get_activeSelf get_activeInHierarchy", "UnityEngine.GameObject");
		// Collections and LINQ: the comparer channel of their type arguments.
		Add(Kind.Collection, "*", "System.Collections.Generic.List`1", "System.Collections.Generic.List`1/Enumerator",
			"System.Collections.Generic.Dictionary`2", "System.Collections.Generic.Dictionary`2/Enumerator",
			"System.Collections.Generic.Dictionary`2/KeyCollection", "System.Collections.Generic.Dictionary`2/KeyCollection/Enumerator",
			"System.Collections.Generic.Dictionary`2/ValueCollection", "System.Collections.Generic.Dictionary`2/ValueCollection/Enumerator",
			"System.Collections.Generic.HashSet`1", "System.Collections.Generic.HashSet`1/Enumerator", "System.Collections.Generic.Queue`1",
			"System.Collections.Generic.Queue`1/Enumerator", "System.Collections.Generic.Stack`1", "System.Collections.Generic.Stack`1/Enumerator",
			"System.Collections.Generic.KeyValuePair`2", "System.Collections.Generic.EqualityComparer`1", "System.Collections.Generic.Comparer`1",
			"System.Nullable`1", "System.Array", "System.Linq.Enumerable", "System.Collections.ObjectModel.ReadOnlyCollection`1",
			"System.ValueTuple`1", "System.ValueTuple`2", "System.ValueTuple`3", "System.ValueTuple`4", "System.ValueTuple`5", "System.ValueTuple`6",
			"System.ValueTuple`7", "System.Tuple`2", "System.Tuple`3",
			// Their interfaces: an implementation outside the compared
			// assemblies is one of these collections (the compared
			// assemblies' own implementations are found as overrides).
			"System.Collections.Generic.ICollection`1", "System.Collections.Generic.IList`1", "System.Collections.Generic.IReadOnlyCollection`1",
			"System.Collections.Generic.IReadOnlyList`1", "System.Collections.Generic.IDictionary`2", "System.Collections.Generic.IReadOnlyDictionary`2",
			"System.Collections.Generic.ISet`1");
		// An enumerator or enumerable of unknown type may be a LINQ iterator.
		Add(Kind.Iterator, "*", "System.Collections.Generic.IEnumerable`1", "System.Collections.Generic.IEnumerator`1",
			"System.Collections.IEnumerable", "System.Collections.IEnumerator");
		return table;
	}

	// Interfaces whose implementations a collection, LINQ or an iterator
	// may call, with their methods' names.
	private static readonly (string Interface, string[] Names)[] EnumerableFamily =
	{
		("System.Collections.Generic.IEnumerable`1", new[] { "GetEnumerator" }),
		("System.Collections.IEnumerable", new[] { "GetEnumerator" }),
		("System.Collections.Generic.IEnumerator`1", new[] { "get_Current" }),
		("System.Collections.IEnumerator", new[] { "MoveNext", "get_Current", "Reset" }),
		("System.IDisposable", new[] { "Dispose" }),
	};

	private static readonly (string Interface, string[] Names)[] ComparerInterfaces =
	{
		("System.Collections.Generic.IComparer`1", new[] { "Compare" }),
		("System.Collections.IComparer", new[] { "Compare" }),
		("System.Collections.Generic.IEqualityComparer`1", new[] { "Equals", "GetHashCode" }),
		("System.Collections.IEqualityComparer", new[] { "Equals", "GetHashCode" }),
	};

	private readonly HashSet<ModuleDefinition> m_modules;
	private readonly Dictionary<MethodDefinition, List<(Instruction At, Effect Effect)>> m_effects = new();
	private readonly Dictionary<Instruction, List<Effect>> m_byInstruction = new();
	private readonly HashSet<Instruction> m_known = new();
	private readonly Dictionary<Group, List<MethodDefinition>> m_groups = new();
	private readonly Dictionary<object, List<object>> m_callers = new();
	private readonly Dictionary<string, List<MethodDefinition>> m_virtuals = new(StringComparer.Ordinal);
	private readonly Dictionary<string, string> m_addressTaken = new(StringComparer.Ordinal);
	private readonly Dictionary<MethodReference, MethodDefinition?> m_resolved = new();
	private readonly Dictionary<TypeReference, TypeDefinition?> m_types = new();
	private readonly Dictionary<TypeDefinition, HashSet<string>?> m_ancestors = new();
	private readonly Dictionary<MethodDefinition, (List<MethodDefinition>, string?)> m_overrides = new();
	private readonly Dictionary<(TypeDefinition, TypeDefinition), bool> m_runsOn = new();
	private readonly Dictionary<string, List<(MethodDefinition Method, Instruction Store)>> m_lambdaCaches = new(StringComparer.Ordinal);
	private readonly Dictionary<string, Group> m_interfaceGroups = new(StringComparer.Ordinal);
	private readonly Dictionary<string, HashSet<object>> m_tainted = new(StringComparer.Ordinal);
	private readonly List<TypeDefinition> m_typeList;
	private readonly HashSet<string> m_gameTypes;
	private readonly Dictionary<string, Bucket> m_buckets = new(StringComparer.Ordinal);
	private readonly List<(Bucket Bucket, TypeReference? Made, MethodDefinition Target, MethodReference Reference, string Where)> m_externalTargets = new();
	private readonly Dictionary<Group, List<object>> m_children = new();
	private bool m_externalDelegates;
	// The method and instruction whose effects are being read.
	private MethodDefinition? m_current;
	private Instruction? m_at;
	private IlMoves.Flow? m_currentFlow;
	private readonly Dictionary<string, (Group Group, string? Unknown)> m_delegateGroups = new(StringComparer.Ordinal);
	private readonly Dictionary<string, string> m_reflectionTypes = new(StringComparer.Ordinal);
	private Dictionary<MethodDefinition, List<GenericInstanceMethod>>? m_instantiations;
	private readonly Group m_equality = new("every Equals, GetHashCode, CompareTo and comparer of the compared assemblies");
	private readonly Group m_comparers = new("every comparer of the compared assemblies");
	private readonly Group m_enumerables = new("every enumerable and enumerator of the compared assemblies");
	private readonly Group m_objects = new("every ToString and formatter of the compared assemblies");
	private string? m_reflectionDelegates;
	private List<(TypeDefinition? Argument, MethodDefinition Method)>? m_typedComparers;

	public WriterReach(ModuleDefinition owner, IEnumerable<ModuleDefinition> others)
	{
		m_modules = new HashSet<ModuleDefinition>(others.Prepend(owner));
		m_typeList = m_modules.SelectMany(m => m.GetTypes()).ToList();
		m_gameTypes = m_typeList.Select(t => t.FullName).ToHashSet(StringComparer.Ordinal);
		var methods = m_typeList.SelectMany(t => t.Methods).ToList();
		foreach (var method in methods.Where(m => m.IsVirtual))
		{
			foreach (var name in method.Overrides.Select(o => o.Name).Append(method.Name).Distinct())
			{
				if (!m_virtuals.TryGetValue(name, out var list))
					m_virtuals[name] = list = new List<MethodDefinition>();
				list.Add(method);
			}
		}
		var reflection = new List<(MethodDefinition Method, Instruction At, MethodReference Called)>();
		foreach (var method in methods.Where(m => m.HasBody))
		{
			foreach (var instruction in method.Body.Instructions)
			{
				if (instruction.OpCode.Code is Code.Ldftn or Code.Ldvirtftn)
					Address(method, instruction);
				if (instruction.OpCode.Code is Code.Call or Code.Callvirt or Code.Newobj && instruction.Operand is MethodReference called && MakesDelegates(called))
					reflection.Add((method, instruction, called));
				if (instruction.OpCode.Code == Code.Ldflda && instruction.Operand is FieldReference taken)
					m_addressTaken.TryAdd(FieldKey(taken), $"{method.DeclaringType.FullName}::{method.Name}");
			}
		}
		// The expression-tree factories the compared assemblies use: when they
		// only build parameters, constants and defaults, a compiled lambda
		// runs no method at all.
		var factories = methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>()
			.Where(m => m.DeclaringType.Namespace == "System.Linq.Expressions").Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
		var inert = factories.All(n => n is "Parameter" or "Empty" or "Default" or "Constant" or "Lambda" or "Compile" or "get_Type");
		foreach (var (method, at, called) in reflection)
		{
			if (inert && called.Name == "Compile" && called.DeclaringType.Namespace == "System.Linq.Expressions")
				continue;
			if (!BoundReflection(method, at, called))
				m_reflectionDelegates ??= $"{method.DeclaringType.FullName}::{method.Name} makes delegates by reflection ({called.DeclaringType.FullName}::{called.Name}), "
					+ "whose type and target the analysis cannot read";
		}
		Define(m_comparers, ComparerInterfaces.SelectMany(c => InterfaceMethods(c.Interface, c.Names)));
		Define(m_equality, EqualityMethods(null).Concat(m_groups[m_comparers]));
		Define(m_enumerables, EnumerableFamily.SelectMany(c => InterfaceMethods(c.Interface, c.Names)));
		Define(m_objects, (m_virtuals.TryGetValue("ToString", out var strings) ? strings.Where(m => m.HasBody && m.Parameters.Count == 0) : Enumerable.Empty<MethodDefinition>())
			.Concat(InterfaceMethods("System.IFormattable", new[] { "ToString" })).Concat(InterfaceMethods("System.ICustomFormatter", new[] { "Format" })));
		// A delegate to a method outside them runs what that method may
		// (one that runs delegates itself is unknown: the buckets are not
		// complete yet).
		m_externalDelegates = true;
		foreach (var (bucket, made, target, reference, where) in m_externalTargets)
		{
			var effects = new List<Effect>();
			Outside(target, reference, null, $"a delegate in {where} to {target.DeclaringType.FullName}::{target.Name}", effects);
			foreach (var effect in effects)
				bucket.Entries.Add((made, effect.Target, effect.Unknown));
		}
		m_externalDelegates = false;
		foreach (var method in methods.Where(m => m.HasBody))
		{
			var effects = new List<(Instruction, Effect)>();
			m_current = method;
			m_currentFlow = null;
			foreach (var instruction in method.Body.Instructions)
			{
				m_at = instruction;
				m_known.Add(instruction);
				var list = new List<Effect>();
				Effects(instruction, list);
				if (list.Count == 0)
					continue;
				m_byInstruction[instruction] = list;
				foreach (var effect in list)
				{
					effects.Add((instruction, effect));
					if (effect.Target != null)
						Edge(method, effect.Target);
				}
			}
			m_effects[method] = effects;
		}
		m_current = null;
		m_at = null;
		m_currentFlow = null;
	}

	private void Define(Group group, IEnumerable<MethodDefinition> members)
	{
		var list = members.Distinct().ToList();
		m_groups[group] = list;
		foreach (var member in list)
			Edge(group, member);
	}

	// Code that makes delegates (or types) the analysis cannot see the
	// targets of: reflection (`CreateDelegate`, also DynamicMethod's),
	// expression trees, emitted types, native function pointers.
	private static bool MakesDelegates(MethodReference method)
	{
		var type = method.DeclaringType.GetElementType().FullName;
		return method.Name is "CreateDelegate" or "GetDelegateForFunctionPointer"
			|| type.StartsWith("System.Linq.Expressions.", StringComparison.Ordinal) && method.Name is "Compile" or "CompileToMethod"
			|| type is "System.Reflection.Emit.AssemblyBuilder" or "System.Reflection.Emit.ModuleBuilder" or "System.Reflection.Emit.TypeBuilder";
	}

	private void Edge(object from, object to)
	{
		if (from is Group group)
		{
			if (!m_children.TryGetValue(group, out var children))
				m_children[group] = children = new List<object>();
			children.Add(to);
		}
		if (!m_callers.TryGetValue(to, out var callers))
			m_callers[to] = callers = new List<object>();
		callers.Add(from);
	}

	// Why the instruction (of the base, unchanged) may write the field, with
	// the path to the write, or null when it cannot.
	public string? MayWrite(Instruction instruction, FieldDefinition field)
	{
		if (!m_known.Contains(instruction))
			return $"{instruction}: not in the base the analysis read";
		if (!m_byInstruction.TryGetValue(instruction, out var effects))
			return null;
		var key = FieldKey(field);
		var tainted = Tainted(key);
		var reasons = new List<string>();
		foreach (var effect in effects)
		{
			if (Seed(effect, key) is { } seed)
				reasons.Add(seed);
			else if (effect.Target != null && tainted.Contains(effect.Target))
				reasons.Add(effect.Text + ": " + Path(effect.Target, key, tainted));
		}
		return reasons.Count == 0 ? null : string.Join("; ", reasons.Distinct());
	}

	private string? Seed(Effect effect, string key) =>
		effect.Unknown ?? (effect.Store == key ? effect.Text
			: effect.Indirect && m_addressTaken.TryGetValue(key, out var where) ? $"{effect.Text}, and {where} takes the address of {key}" : null);

	// The nodes that may write the field, directly or through what they run.
	private HashSet<object> Tainted(string key)
	{
		if (m_tainted.TryGetValue(key, out var known))
			return known;
		var tainted = new HashSet<object>();
		var queue = new Queue<object>();
		foreach (var (method, effects) in m_effects)
		{
			if (effects.Any(e => Seed(e.Effect, key) != null) && tainted.Add(method))
				queue.Enqueue(method);
		}
		while (queue.Count > 0)
		{
			var node = queue.Dequeue();
			if (!m_callers.TryGetValue(node, out var callers))
				continue;
			foreach (var caller in callers)
			{
				if (tainted.Add(caller))
					queue.Enqueue(caller);
			}
		}
		m_tainted[key] = tainted;
		return tainted;
	}

	// The shortest chain from a node to an instruction that may write.
	private string Path(object start, string key, HashSet<object> tainted)
	{
		var parent = new Dictionary<object, object?> { [start] = null };
		var queue = new Queue<object>();
		queue.Enqueue(start);
		while (queue.Count > 0)
		{
			var node = queue.Dequeue();
			string? seed = null;
			IEnumerable<object> next;
			if (node is MethodDefinition method)
			{
				foreach (var (at, effect) in m_effects[method])
				{
					seed = Seed(effect, key) is { } s ? $"{s} at IL_{at.Offset:x4}" : null;
					if (seed != null)
						break;
				}
				next = m_effects[method].Select(e => e.Effect.Target).OfType<object>();
			}
			else
				next = m_children.TryGetValue((Group)node, out var children) ? children : new List<object>();
			if (seed != null)
			{
				var chain = new List<string>();
				for (var n = node; n != null; n = parent[n])
					chain.Add(Name(n));
				chain.Reverse();
				return string.Join(" → ", chain) + $" ({seed})";
			}
			foreach (var target in next)
			{
				if (tainted.Contains(target) && parent.TryAdd(target, node))
					queue.Enqueue(target);
			}
		}
		return Name(start);
	}

	private static string Name(object node) => node switch
	{
		MethodDefinition m => $"{m.DeclaringType.FullName}::{m.Name}",
		Group g => $"[{g.Name}]",
		_ => node.ToString()!,
	};

	private void Effects(Instruction instruction, List<Effect> effects)
	{
		var text = Describe(instruction);
		switch (instruction.OpCode.Code)
		{
			case Code.Call or Code.Callvirt or Code.Newobj or Code.Jmp:
				Call(instruction, (MethodReference)instruction.Operand, text, effects);
				break;
			case Code.Calli:
				effects.Add(Unknown(text, "calls through a function pointer"));
				break;
			case Code.Stfld:
				effects.Add(new Effect(null, null, FieldKey((FieldReference)instruction.Operand), false, text));
				break;
			case Code.Ldflda:
				effects.Add(new Effect(null, null, FieldKey((FieldReference)instruction.Operand), false, text + " (takes its address)"));
				break;
			case Code.Ldsfld or Code.Ldsflda or Code.Stsfld:
				StaticConstructor(((FieldReference)instruction.Operand).DeclaringType, text, effects);
				break;
			case Code.Stind_Ref or Code.Stind_I or Code.Stind_I1 or Code.Stind_I2 or Code.Stind_I4 or Code.Stind_I8 or Code.Stind_R4 or Code.Stind_R8
				or Code.Stobj or Code.Initobj or Code.Cpobj or Code.Cpblk or Code.Initblk:
				effects.Add(new Effect(null, null, null, true, text));
				break;
		}
	}

	private void Call(Instruction instruction, MethodReference reference, string text, List<Effect> effects)
	{
		var declaring = ResolveType(reference.DeclaringType);
		if (declaring != null && IsDelegate(declaring))
		{
			if (reference.Name == ".ctor")
				return;
			if (reference.Name == "Invoke")
			{
				Delegates(declaring.FullName, reference.DeclaringType, text, effects);
				return;
			}
			effects.Add(Unknown(text, "a delegate's asynchronous invocation"));
			return;
		}
		var method = Resolve(reference);
		if (method == null)
		{
			effects.Add(Unknown(text, "cannot be resolved"));
			return;
		}
		var dispatch = instruction.OpCode.Code == Code.Callvirt && method.IsVirtual && !method.IsFinal && !method.DeclaringType.IsSealed;
		var constrained = instruction.Previous?.OpCode.Code == Code.Constrained ? (TypeReference)instruction.Previous.Operand : null;
		if (dispatch && constrained is not null and not GenericParameter)
		{
			var type = ResolveType(constrained);
			if (type == null)
			{
				effects.Add(Unknown(text, $"cannot resolve {constrained.FullName}"));
				return;
			}
			if (type.IsValueType)
			{
				// The value type's own implementation, or the boxed base one.
				dispatch = false;
				var implementation = type.Methods.FirstOrDefault(m => m.Parameters.Count == method.Parameters.Count
					&& (m.Name == method.Name || m.Overrides.Any(o => o.Name == method.Name && o.DeclaringType.GetElementType().FullName == method.DeclaringType.FullName)));
				if (implementation != null)
					method = implementation;
			}
		}
		if (dispatch)
		{
			var (overrides, unknown) = Overrides(method);
			overrides = Narrow(method, overrides, constrained is not null and not GenericParameter ? constrained : ValueType(0));
			foreach (var target in overrides)
				Run(target, text + " (an override)", effects);
			if (unknown != null)
				effects.Add(Unknown(text, unknown));
		}
		if (!IsGame(method))
		{
			Outside(method, reference, constrained, text, effects);
			return;
		}
		if (method.HasBody)
			Run(method, text, effects);
		else if (!method.IsAbstract)
			effects.Add(Unknown(text, "has no IL body (native or runtime code)"));
		StaticConstructor(method.DeclaringType, text, effects);
	}

	// What invoking a delegate may run: of a type (its definition's full
	// name, and the instantiation when known; a null name for any type), the
	// targets made as a compatible delegate type and the targets of
	// reflection, or unknown.
	private void Delegates(string? type, TypeReference? instantiation, string text, List<Effect> effects)
	{
		if (m_reflectionDelegates != null || m_externalDelegates)
		{
			effects.Add(Unknown(text, m_reflectionDelegates ?? "a delegate to a method outside the compared assemblies that runs delegates"));
			return;
		}
		var names = type == null ? m_buckets.Keys.Where(k => k != "function pointer").ToList() : new List<string> { type, "*" };
		if (type == null)
		{
			foreach (var made in m_reflectionTypes.Values.Distinct())
				effects.Add(Unknown(text, made));
		}
		else if (m_reflectionTypes.TryGetValue(type, out var made))
			effects.Add(Unknown(text, made));
		var key = $"{type ?? "any delegate"} {instantiation?.FullName}";
		if (!m_delegateGroups.TryGetValue(key, out var cached))
		{
			// A target bound by reflection to a delegate of unknown type has
			// the invoked type's arity (open, or closed over its first
			// argument), or CreateDelegate would have thrown.
			var arity = type == null ? null : Arity(type, instantiation);
			bool Fits(object? target) => arity == null || target is not MethodDefinition method
				|| method.Parameters.Count + (method.HasThis ? 1 : 0) is var count && (count == arity || count == arity + 1);
			var entries = names.Where(m_buckets.ContainsKey).SelectMany(n => m_buckets[n].Entries)
				.Where(e => e.Type == null ? Fits(e.Target) : instantiation == null || Compatible(e.Type, instantiation)).ToList();
			var group = new Group($"every method a delegate of type {(type == null ? "any" : instantiation?.FullName ?? type)} may run");
			m_groups[group] = new List<MethodDefinition>();
			foreach (var target in entries.Select(e => e.Target).OfType<object>().Distinct())
			{
				if (target is MethodDefinition { HasBody: true } method)
					m_groups[group].Add(method);
				if (target is MethodDefinition { HasBody: true } or Group)
					Edge(group, target);
			}
			cached = (group, entries.Select(e => e.Unknown).FirstOrDefault(u => u != null));
			m_delegateGroups[key] = cached;
		}
		if (cached.Unknown != null)
			effects.Add(Unknown(text, cached.Unknown));
		Run(cached.Group, text, effects);
	}

	// The parameter count of a delegate type's Invoke, or null when the type
	// cannot be read.
	private int? Arity(string type, TypeReference? instantiation)
	{
		var reference = instantiation ?? m_modules.SelectMany(m => m.GetTypeReferences()).FirstOrDefault(r => r.FullName == type);
		return reference == null ? null : ResolveType(reference.GetElementType())?.Methods.FirstOrDefault(m => m.Name == "Invoke")?.Parameters.Count;
	}

	// Whether a delegate made as one instantiation of a generic delegate
	// type may be invoked as another: each type argument the same, related
	// (variance), or not known.
	private bool Compatible(TypeReference made, TypeReference invoked)
	{
		if (made is not GenericInstanceType a || invoked is not GenericInstanceType b || a.GenericArguments.Count != b.GenericArguments.Count)
			return true;
		return a.GenericArguments.Zip(b.GenericArguments).All(p => Argument(p.First, p.Second));
	}

	private bool Argument(TypeReference x, TypeReference y)
	{
		if (x.ContainsGenericParameter || y.ContainsGenericParameter || x.FullName == y.FullName)
			return true;
		if (x is ArrayType ax && y is ArrayType ay)
			return Argument(ax.ElementType, ay.ElementType);
		if (x is TypeSpecification and not GenericInstanceType || y is TypeSpecification and not GenericInstanceType)
			return true;
		var rx = ResolveType(x.GetElementType());
		var ry = ResolveType(y.GetElementType());
		if (rx == null || ry == null)
			return true;
		if (rx.FullName == ry.FullName)
			return Compatible(x, y);
		return IsSubtype(rx, ry.FullName) || IsSubtype(ry, rx.FullName);
	}

	// A parameter's type with the type arguments of the reference that
	// calls the method.
	private static TypeReference Substitute(TypeReference type, MethodReference reference)
	{
		switch (type)
		{
			case GenericParameter { Type: GenericParameterType.Method } parameter when reference is GenericInstanceMethod method
				&& parameter.Position < method.GenericArguments.Count:
				return method.GenericArguments[parameter.Position];
			case GenericParameter { Type: GenericParameterType.Type } parameter when reference.DeclaringType is GenericInstanceType declaring
				&& parameter.Position < declaring.GenericArguments.Count:
				return declaring.GenericArguments[parameter.Position];
			case GenericInstanceType generic:
				var copy = new GenericInstanceType(generic.ElementType);
				foreach (var argument in generic.GenericArguments)
					copy.GenericArguments.Add(Substitute(argument, reference));
				return copy;
			default:
				return type;
		}
	}

	private Bucket BucketOf(string type)
	{
		if (!m_buckets.TryGetValue(type, out var bucket))
			m_buckets[type] = bucket = new Bucket();
		return bucket;
	}

	// An `ldftn`/`ldvirtftn`: its target joins the bucket of the delegate
	// type the next `newobj` makes (or `*`).
	private void Address(MethodDefinition method, Instruction instruction)
	{
		var where = $"{method.DeclaringType.FullName}::{method.Name}";
		// The compiler makes a delegate with `ldftn M; newobj D::.ctor`. An
		// address used otherwise is a function pointer, which only `calli`
		// (unknown) or native code runs, or one that GetDelegateForFunctionPointer
		// (unknown) wraps: it joins no delegate type.
		TypeReference? made = instruction.Next is { OpCode.Code: Code.Newobj, Operand: MethodReference constructor }
			&& ResolveType(constructor.DeclaringType) is { } definition && IsDelegate(definition) ? constructor.DeclaringType : null;
		var bucket = BucketOf(made?.GetElementType().FullName ?? "function pointer");
		var target = Resolve((MethodReference)instruction.Operand);
		if (target == null)
		{
			bucket.Entries.Add((made, null, $"cannot resolve the target of a delegate in {where}"));
			return;
		}
		if (IsDelegate(target.DeclaringType))
		{
			bucket.Entries.Add((made, null, $"a delegate in {where} wraps {target.DeclaringType.FullName}::{target.Name}"));
			return;
		}
		if (!IsGame(target))
		{
			// What the method outside them may run when the delegate calls
			// it, once the groups exist.
			m_externalTargets.Add((bucket, made, target, (MethodReference)instruction.Operand, where));
			if (instruction.OpCode.Code == Code.Ldvirtftn)
			{
				var (implementations, missing) = Overrides(target);
				foreach (var implementation in implementations)
					bucket.Entries.Add((made, implementation, null));
				if (missing != null)
					bucket.Entries.Add((made, null, $"a delegate in {where}: {missing}"));
			}
			return;
		}
		bucket.Entries.Add((made, target, null));
		if (instruction.OpCode.Code != Code.Ldvirtftn)
			return;
		var (overrides, unknown) = Overrides(target);
		foreach (var o in overrides)
			bucket.Entries.Add((made, o, null));
		if (unknown != null)
			bucket.Entries.Add((made, null, $"a delegate in {where}: {unknown}"));
	}

	// A delegate made by reflection, bounded by its type
	// (`Delegate.CreateDelegate(typeof(D), ...)` or `info.CreateDelegate(typeof(D), ...)`, or `typeof(T)` for a type
	// parameter of the method, with every instantiation of the method): a
	// delegate of that type may then run anything (unknown); or by its target
	// (a MethodInfo from `typeof(C).GetMethod("Name", ...)`, perhaps through
	// MakeGenericMethod): those methods join the `*` bucket. Otherwise false.
	private bool BoundReflection(MethodDefinition method, Instruction at, MethodReference called)
	{
		// Delegate.CreateDelegate(Type, ..., MethodInfo, ...) or
		// methodInfo.CreateDelegate(Type, ...).
		var instance = called.HasThis && called.DeclaringType.FullName == "System.Reflection.MethodInfo";
		if (called.Name != "CreateDelegate" || !instance && (called.HasThis || called.DeclaringType.FullName != "System.Delegate")
			|| called.Parameters.Count == 0 || called.Parameters[0].ParameterType.FullName != "System.Type")
			return false;
		var flow = IlMoves.Flow.Analyze(method);
		if (flow.Error != null)
			return false;
		var index = flow.Index[at];
		var where = $"{method.DeclaringType.FullName}::{method.Name}";
		if (TypeOf(flow, Stored(flow, flow.Producer(index, instance ? 1 : 0))) is { } token)
		{
			var types = new List<TypeReference>();
			if (token is GenericParameter { Type: GenericParameterType.Method } parameter && parameter.Owner == method)
			{
				m_instantiations ??= Instantiations();
				foreach (var instantiation in m_instantiations.GetValueOrDefault(method) ?? new List<GenericInstanceMethod>())
					types.Add(instantiation.GenericArguments[parameter.Position]);
			}
			else
				types.Add(token);
			if (types.All(t => !t.ContainsGenericParameter))
			{
				foreach (var type in types)
					m_reflectionTypes.TryAdd(type.GetElementType().FullName, $"{where} makes delegates of type {type.GetElementType().FullName} by reflection");
				return true;
			}
		}
		var slot = instance ? 0 : called.Parameters.ToList().FindIndex(p => p.ParameterType.FullName == "System.Reflection.MethodInfo");
		if (slot < 0 || Stored(flow, flow.Producer(index, slot)) is not { } producer)
			return false;
		if (flow.Code[producer].Operand is MethodReference { Name: "MakeGenericMethod" } && Stored(flow, flow.Producer(producer, 0)) is { } generic)
			producer = generic;
		if (flow.Code[producer].OpCode.Code is not (Code.Call or Code.Callvirt) || flow.Code[producer].Operand is not MethodReference { Name: "GetMethod" } getMethod
			|| getMethod.DeclaringType.FullName != "System.Type" || getMethod.Parameters.Count == 0 || getMethod.Parameters[0].ParameterType.FullName != "System.String"
			|| TypeOf(flow, Stored(flow, flow.Producer(producer, 0))) is not { } owner || owner.ContainsGenericParameter
			|| Stored(flow, flow.Producer(producer, 1)) is not { } name || flow.Code[name].OpCode.Code != Code.Ldstr
			|| ResolveType(owner) is not { } definition)
			return false;
		var bucket = BucketOf("*");
		if (!IsGame(definition))
		{
			bucket.Entries.Add((null, null, $"{where} makes a delegate to {definition.FullName}::{flow.Code[name].Operand} by reflection, outside the compared assemblies"));
			return true;
		}
		foreach (var target in definition.Methods.Where(m => m.Name == (string)flow.Code[name].Operand))
			bucket.Entries.Add((null, target, null));
		return true;
	}

	// The instruction that computed a value, through a local the method
	// stores once and never takes the address of.
	private static int? Stored(IlMoves.Flow flow, int? producer)
	{
		static int? Local(Instruction i, MethodBody body) => i.OpCode.Code switch
		{
			>= Code.Ldloc_0 and <= Code.Ldloc_3 => i.OpCode.Code - Code.Ldloc_0,
			>= Code.Stloc_0 and <= Code.Stloc_3 => i.OpCode.Code - Code.Stloc_0,
			Code.Ldloc or Code.Ldloc_S or Code.Stloc or Code.Stloc_S or Code.Ldloca or Code.Ldloca_S => ((VariableDefinition)i.Operand).Index,
			_ => null,
		};
		for (var guard = 0; producer is { } p && guard < 8; guard++)
		{
			var load = flow.Code[p];
			if (!(load.OpCode.Code is >= Code.Ldloc_0 and <= Code.Ldloc_3 or Code.Ldloc or Code.Ldloc_S))
				return p;
			var local = Local(load, flow.Method.Body);
			var uses = Enumerable.Range(0, flow.Code.Count).Where(i => Local(flow.Code[i], flow.Method.Body) == local
				&& flow.Code[i].OpCode.Code is not (>= Code.Ldloc_0 and <= Code.Ldloc_3 or Code.Ldloc or Code.Ldloc_S)).ToList();
			if (uses.Count != 1 || flow.Code[uses[0]].OpCode.Code is Code.Ldloca or Code.Ldloca_S)
				return null;
			producer = flow.Producer(uses[0], 0);
		}
		return null;
	}

	// The type of `ldtoken T; call Type.GetTypeFromHandle`.
	private static TypeReference? TypeOf(IlMoves.Flow flow, int? producer) =>
		producer is { } p && flow.Code[p].Operand is MethodReference { Name: "GetTypeFromHandle" } && flow.Producer(p, 0) is { } token
			&& flow.Code[token].OpCode.Code == Code.Ldtoken && flow.Code[token].Operand is TypeReference type ? type : null;

	private Dictionary<MethodDefinition, List<GenericInstanceMethod>> Instantiations()
	{
		var map = new Dictionary<MethodDefinition, List<GenericInstanceMethod>>();
		foreach (var instruction in m_typeList.SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions))
		{
			if (instruction.Operand is GenericInstanceMethod instance && Resolve(instance) is { } definition)
			{
				if (!map.TryGetValue(definition, out var list))
					map[definition] = list = new List<GenericInstanceMethod>();
				list.Add(instance);
			}
		}
		return map;
	}

	private static void Run(object target, string text, List<Effect> effects) => effects.Add(new Effect(target, null, null, false, text));

	private static Effect Unknown(string text, string why) => new(null, $"{text}: {why}", null, false, text);

	private void StaticConstructor(TypeReference type, string text, List<Effect> effects)
	{
		var definition = ResolveType(type);
		if (definition == null)
		{
			effects.Add(Unknown(text, $"cannot resolve {type.FullName}, whose static constructor it may run"));
			return;
		}
		if (!IsGame(definition))
			return;
		foreach (var constructor in definition.Methods.Where(m => m.IsConstructor && m.IsStatic && m.HasBody))
			Run(constructor, text + " (the static constructor)", effects);
	}

	// A method outside the compared assemblies: unknown unless External
	// lists it, and then what its kind and parameters may call back.
	private void Outside(MethodDefinition method, MethodReference reference, TypeReference? constrained, string text, List<Effect> effects)
	{
		var type = method.DeclaringType.FullName;
		if (!External.TryGetValue(type + "::" + method.Name, out var kind) && !External.TryGetValue(type + "::*", out kind))
		{
			effects.Add(Unknown(text, $"{type}::{method.Name} is outside the compared assemblies and may call back into game code"));
			return;
		}
		switch (kind)
		{
			case Kind.Equality:
				Run(m_equality, text, effects);
				break;
			case Kind.Collection:
				var involved = new List<TypeReference>();
				Involve(reference.DeclaringType, involved);
				if (reference is GenericInstanceMethod genericMethod)
				{
					foreach (var argument in genericMethod.GenericArguments)
						Involve(argument, involved);
				}
				Involve(constrained, involved);
				foreach (var target in EqualityMethods(involved))
					Run(target, $"{text} (may call {Name(target)})", effects);
				// A generic collection uses a comparer of its own type
				// arguments (or of a base of them: the interfaces are
				// contravariant).
				foreach (var (argument, target) in TypedComparers())
				{
					if (argument == null || involved.Any(t => Related(argument, t)))
						Run(target, $"{text} (may call the comparer {Name(target)})", effects);
				}
				break;
			case Kind.Log:
				// Application.logMessageReceived(Threaded) handlers and a
				// replaced Debug.unityLogger.logHandler.
				Delegates("UnityEngine.Application/LogCallback", null, text + " (a log handler)", effects);
				foreach (var target in InterfaceMethods("UnityEngine.ILogHandler", new[] { "LogFormat", "LogException" }))
					Run(target, $"{text} (may call {Name(target)})", effects);
				break;
			case Kind.Iterator:
				Run(m_equality, text, effects);
				// The element type, from the interface called or else from the
				// receiver's static type (`IEnumerator<T> e; e.MoveNext()`).
				var sequenceType = reference.DeclaringType is GenericInstanceType ? reference.DeclaringType : reference.HasThis ? ValueType(0) : null;
				Run(Enumerables(sequenceType is GenericInstanceType sequence && sequence.ElementType.FullName is "System.Collections.Generic.IEnumerable`1"
					or "System.Collections.Generic.IEnumerator`1" ? sequence.GenericArguments[0] : null), text, effects);
				// LINQ's selectors, predicates and key selectors.
				foreach (var selector in new[] { "System.Func`2", "System.Func`3" })
					Delegates(selector, null, text + " (a LINQ iterator)", effects);
				break;
		}
		// A generic method's or an object argument may be formatted: its
		// ToString, IFormattable or ICustomFormatter (comparing it is the
		// equality and collection kinds').
		var formatted = new List<TypeReference>();
		if (reference is GenericInstanceMethod generic)
			formatted.AddRange(generic.GenericArguments);
		for (var i = 0; i < method.Parameters.Count; i++)
		{
			if (method.Parameters[i].ParameterType.GetElementType().FullName == "System.Object")
				formatted.Add(ArgumentType(i) ?? method.Module.TypeSystem.Object);
		}
		if (formatted.Count > 0)
		{
			var involved = new List<TypeReference>();
			foreach (var value in formatted)
				Involve(value, involved);
			foreach (var target in m_groups[m_objects].Where(m => involved.Any(t => Related(m.DeclaringType, t))))
				Run(target, $"{text} (may call {Name(target)})", effects);
		}
		for (var i = 0; i < method.Parameters.Count; i++)
		{
			var parameter = method.Parameters[i];
			var element = parameter.ParameterType.GetElementType();
			if (element.IsGenericParameter)
				continue;
			// An array given for a parameter that is not an array itself (an
			// enumerable, an interface) is no object of the compared
			// assemblies and runs none of their code as that object; its
			// elements are the method's kind's (equality, ToString). Any other
			// type outside them may be a LINQ iterator over theirs.
			if (parameter.ParameterType is not (ByReferenceType or ArrayType) && ArgumentType(i) is ArrayType)
				continue;
			var parameterType = ResolveType(element);
			if (parameterType == null)
				effects.Add(Unknown(text, $"cannot resolve the parameter type {parameter.ParameterType.FullName}"));
			else if (IsDelegate(parameterType))
			{
				if (DelegateTargets(i) is { } targets)
				{
					foreach (var target in targets)
					{
						Run(target, $"{text} (a delegate argument to {Name(target)})", effects);
						StaticConstructor(target.DeclaringType, text, effects);
					}
				}
				else
					Delegates(parameterType.FullName, Substitute(parameter.ParameterType, reference), text + " (a delegate argument)", effects);
			}
			else if (parameterType.FullName == "System.Collections.Generic.IEnumerable`1")
				Run(Enumerables(Substitute(parameter.ParameterType, reference) is GenericInstanceType sequence ? sequence.GenericArguments[0] : null), text, effects);
			else if (parameterType.FullName == "System.Collections.IEnumerable")
				Run(m_enumerables, text, effects);
			else if (parameterType.IsInterface)
				Run(InterfaceGroup(parameterType), text, effects);
		}
	}

	// The methods the delegate given as argument i of the call being read
	// may target, when every value that reaches it is made right there
	// (`ldftn M; newobj D::.ctor`, perhaps through `dup`) or read from a
	// compiler-generated lambda cache (`<>9__…`) that only such delegates are
	// stored in; null otherwise.
	private List<MethodDefinition>? DelegateTargets(int index)
	{
		if (m_current == null || m_at?.Operand is not MethodReference called || m_at.OpCode.Code is not (Code.Call or Code.Callvirt or Code.Newobj))
			return null;
		m_currentFlow ??= IlMoves.Flow.Analyze(m_current);
		var flow = m_currentFlow;
		if (flow.Error != null)
			return null;
		var targets = new List<MethodDefinition>();
		bool Made(IlMoves.Flow f, int producer)
		{
			for (var guard = 0; f.Code[producer].OpCode.Code == Code.Dup && guard < 8; guard++)
			{
				if (f.Producer(producer, 0) is not { } source)
					return false;
				producer = source;
			}
			if (f.Code[producer] is not { OpCode.Code: Code.Newobj, Operand: MethodReference constructor } || ResolveType(constructor.DeclaringType) is not { } type
				|| !IsDelegate(type) || f.Producer(producer, 1) is not { } pointer || f.Code[pointer] is not { OpCode.Code: Code.Ldftn, Operand: MethodReference target }
				|| Resolve(target) is not { HasBody: true } definition || !IsGame(definition))
				return false;
			targets.Add(definition);
			return true;
		}
		var producers = flow.Producers(flow.Index[m_at], index + (called.HasThis && m_at.OpCode.Code != Code.Newobj ? 1 : 0));
		if (producers == null)
			return null;
		foreach (var producer in producers)
		{
			var load = producer;
			for (var guard = 0; flow.Code[load].OpCode.Code == Code.Dup && guard < 8 && flow.Producer(load, 0) is { } source; guard++)
				load = source;
			if (flow.Code[load] is { OpCode.Code: Code.Ldsfld, Operand: FieldReference cache } && LambdaCache(cache) is { } stores)
			{
				foreach (var (method, store) in stores)
				{
					var storeFlow = method == m_current ? flow : IlMoves.Flow.Analyze(method);
					if (storeFlow.Error != null || storeFlow.Producer(storeFlow.Index[store], 0) is not { } value || !Made(storeFlow, value))
						return null;
				}
			}
			else if (!Made(flow, producer))
				return null;
		}
		return targets.Distinct().ToList();
	}

	// The stores to a compiler-generated lambda cache field (a static field
	// named `<>9__…` of a compiler-generated class), or null for another field.
	private List<(MethodDefinition Method, Instruction Store)>? LambdaCache(FieldReference reference)
	{
		if (!reference.Name.StartsWith("<>9__", StringComparison.Ordinal) || reference.Resolve() is not { IsStatic: true } field || !IsGame(field.DeclaringType)
			|| !field.DeclaringType.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute"))
			return null;
		var key = FieldKey(field);
		if (!m_lambdaCaches.TryGetValue(key, out var stores))
		{
			stores = new List<(MethodDefinition, Instruction)>();
			foreach (var method in m_typeList.SelectMany(t => t.Methods).Where(m => m.HasBody))
			{
				foreach (var instruction in method.Body.Instructions)
				{
					if (instruction.OpCode.Code is Code.Stsfld or Code.Ldsflda && instruction.Operand is FieldReference stored && FieldKey(stored) == key)
						stores.Add((method, instruction));
				}
			}
			m_lambdaCaches[key] = stores;
		}
		// Its address taken: a store the analysis cannot see.
		return stores.Any(s => s.Store.OpCode.Code == Code.Ldsflda) ? null : stores;
	}

	// The static type of argument i of the call being read (m_at in
	// m_current), from the instruction that pushed it; null when unknown.
	// A constrained call's receiver is an address: its type is the
	// constraint's, not read here.
	private TypeReference? ArgumentType(int index) =>
		m_at?.Operand is MethodReference called ? ValueType(index + (called.HasThis && m_at.OpCode.Code != Code.Newobj ? 1 : 0)) : null;

	// The static type of the value the call being read pops at a slot.
	private TypeReference? ValueType(int slot)
	{
		if (m_current == null || m_at?.Operand is not MethodReference || m_at.OpCode.Code is not (Code.Call or Code.Callvirt or Code.Newobj))
			return null;
		m_currentFlow ??= IlMoves.Flow.Analyze(m_current);
		var flow = m_currentFlow;
		if (flow.Error != null)
			return null;
		for (var producer = flow.Producer(flow.Index[m_at], slot); producer is { } p;)
		{
			var instruction = flow.Code[p];
			TypeReference? type = instruction.OpCode.Code switch
			{
				Code.Ldstr or Code.Ldnull => m_current.Module.TypeSystem.String,
				Code.Box or Code.Castclass or Code.Isinst => (TypeReference)instruction.Operand,
				Code.Newobj => ((MethodReference)instruction.Operand).DeclaringType,
				Code.Call or Code.Callvirt => ((MethodReference)instruction.Operand).ReturnType,
				Code.Ldfld or Code.Ldsfld => ((FieldReference)instruction.Operand).FieldType,
				Code.Ldarg or Code.Ldarg_S or (>= Code.Ldarg_0 and <= Code.Ldarg_3) => ArgumentOf(m_current, instruction),
				Code.Ldloc or Code.Ldloc_S => ((VariableDefinition)instruction.Operand).VariableType,
				>= Code.Ldloc_0 and <= Code.Ldloc_3 => m_current.Body.Variables[instruction.OpCode.Code - Code.Ldloc_0].VariableType,
				_ => null,
			};
			if (instruction.OpCode.Code == Code.Dup)
			{
				producer = flow.Producer(p, 0);
				continue;
			}
			return type == null || type.ContainsGenericParameter ? null : type;
		}
		return null;
	}

	// The declared type of the argument an `ldarg` loads (the declaring type
	// for `this`).
	private static TypeReference? ArgumentOf(MethodDefinition method, Instruction load)
	{
		var index = load.OpCode.Code switch
		{
			>= Code.Ldarg_0 and <= Code.Ldarg_3 => load.OpCode.Code - Code.Ldarg_0,
			_ => ((ParameterDefinition)load.Operand).Sequence,
		};
		if (method.HasThis)
		{
			if (index == 0)
				return method.DeclaringType.HasGenericParameters ? null : method.DeclaringType;
			index--;
		}
		return index < method.Parameters.Count ? method.Parameters[index].ParameterType : null;
	}

	private static void Involve(TypeReference? type, List<TypeReference> involved)
	{
		switch (type)
		{
			case null:
				return;
			case GenericInstanceType generic:
				involved.Add(generic.ElementType);
				foreach (var argument in generic.GenericArguments)
					Involve(argument, involved);
				return;
			case TypeSpecification specification:
				Involve(specification.ElementType, involved);
				return;
			default:
				involved.Add(type);
				return;
		}
	}

	// The Compare, Equals and GetHashCode of every IComparer<T> and
	// IEqualityComparer<T> of the compared assemblies, with T's definition
	// (null when T is a type parameter or cannot be read).
	private List<(TypeDefinition? Argument, MethodDefinition Method)> TypedComparers()
	{
		if (m_typedComparers != null)
			return m_typedComparers;
		m_typedComparers = new List<(TypeDefinition?, MethodDefinition)>();
		foreach (var type in m_typeList.Where(t => !t.IsInterface))
		{
			foreach (var (name, methods) in new[] { ("System.Collections.Generic.IComparer`1", new[] { "Compare" }),
				("System.Collections.Generic.IEqualityComparer`1", new[] { "Equals", "GetHashCode" }) })
			{
				if (!IsSubtype(type, name))
					continue;
				var arguments = new List<TypeDefinition?>();
				var complete = true;
				for (var current = type; current != null; current = current.BaseType == null ? null : ResolveType(current.BaseType))
				{
					if (!IsGame(current))
					{
						// A base outside them that implements the interface
						// itself: any type argument.
						complete = !IsSubtype(current, name);
						break;
					}
					foreach (var implemented in current.Interfaces.Select(i => i.InterfaceType).OfType<GenericInstanceType>()
						.Where(i => i.ElementType.FullName == name))
					{
						var argument = implemented.GenericArguments[0];
						arguments.Add(argument.IsGenericParameter ? null : ResolveType(argument.GetElementType()));
					}
				}
				if (!complete || arguments.Count == 0)
					arguments.Add(null);
				foreach (var method in InterfaceMethods(name, methods).Where(m => m.DeclaringType == type || IsSubtype(type, m.DeclaringType.FullName)))
				{
					foreach (var argument in arguments.Distinct())
						m_typedComparers.Add((argument, method));
				}
			}
		}
		return m_typedComparers;
	}

	// Equals, GetHashCode and CompareTo of the compared assemblies' types
	// that may be (or derive from) one of the involved types (all, for null).
	private IEnumerable<MethodDefinition> EqualityMethods(List<TypeReference>? involved)
	{
		foreach (var (name, count) in new[] { ("Equals", 1), ("GetHashCode", 0), ("CompareTo", 1) })
		{
			if (!m_virtuals.TryGetValue(name, out var candidates))
				continue;
			foreach (var candidate in candidates.Where(c => c.HasBody && c.Parameters.Count == count && (involved == null || involved.Any(t => Related(c.DeclaringType, t)))))
				yield return candidate;
		}
	}

	// The enumerables and enumerators of the compared assemblies a sequence
	// of `element` may be (IEnumerable<X> or IEnumerator<X> with X
	// assignable to it: they are covariant), with their GetEnumerator,
	// MoveNext, Current, Reset and Dispose; all of them for an unknown or
	// object element.
	private Group Enumerables(TypeReference? element)
	{
		var definition = element == null || element.ContainsGenericParameter ? null : ResolveType(element.GetElementType());
		if (definition == null || definition.FullName == "System.Object")
			return m_enumerables;
		var key = "enumerables of " + element!.FullName;
		if (m_interfaceGroups.TryGetValue(key, out var known))
			return known;
		var names = EnumerableFamily.SelectMany(f => f.Names).ToHashSet(StringComparer.Ordinal);
		var members = new List<MethodDefinition>();
		foreach (var type in m_typeList.Where(t => !t.IsInterface && (IsSubtype(t, "System.Collections.Generic.IEnumerable`1") || IsSubtype(t, "System.Collections.Generic.IEnumerator`1"))))
		{
			var arguments = new List<TypeReference?>();
			for (var current = type; current != null; current = current.BaseType == null ? null : ResolveType(current.BaseType))
			{
				if (!IsGame(current))
				{
					if (IsSubtype(current, "System.Collections.Generic.IEnumerable`1") || IsSubtype(current, "System.Collections.Generic.IEnumerator`1"))
						arguments.Add(null);
					break;
				}
				arguments.AddRange(current.Interfaces.Select(i => i.InterfaceType).OfType<GenericInstanceType>()
					.Where(i => i.ElementType.FullName is "System.Collections.Generic.IEnumerable`1" or "System.Collections.Generic.IEnumerator`1")
					.Select(i => (TypeReference?)i.GenericArguments[0]));
			}
			if (arguments.Count == 0)
				arguments.Add(null);
			if (!arguments.Any(a => a == null || a.ContainsGenericParameter || ResolveType(a.GetElementType()) is not { } x || IsSubtype(x, definition.FullName)))
				continue;
			members.AddRange(InterfaceMethods(type.FullName, names).Where(m => m.DeclaringType == type || IsSubtype(type, m.DeclaringType.FullName)));
			for (var current = type; current != null && IsGame(current); current = current.BaseType == null ? null : ResolveType(current.BaseType))
				members.AddRange(current.Methods.Where(m => m.IsVirtual && m.HasBody && (names.Contains(m.Name) || m.Overrides.Any(o => names.Contains(o.Name)))));
		}
		var group = new Group($"every enumerable and enumerator of {element.FullName} in the compared assemblies");
		Define(group, members);
		m_interfaceGroups[key] = group;
		return group;
	}

	// The compared assemblies' implementations of an interface given as an
	// argument (its methods and its base interfaces' methods).
	private Group InterfaceGroup(TypeDefinition type)
	{
		if (m_interfaceGroups.TryGetValue(type.FullName, out var known))
			return known;
		var names = new HashSet<string>(StringComparer.Ordinal);
		var interfaces = new HashSet<string>(StringComparer.Ordinal);
		void Collect(TypeDefinition t)
		{
			if (!interfaces.Add(t.FullName))
				return;
			names.UnionWith(t.Methods.Select(m => m.Name));
			foreach (var inherited in t.Interfaces.Select(i => ResolveType(i.InterfaceType.GetElementType())).OfType<TypeDefinition>())
				Collect(inherited);
		}
		Collect(type);
		var group = new Group("every implementation of " + type.FullName + " in the compared assemblies");
		// The argument implements this interface: only its implementations,
		// with their methods of it and of its bases.
		Define(group, InterfaceMethods(type.FullName, names));
		m_interfaceGroups[type.FullName] = group;
		return group;
	}

	// The methods of the compared assemblies' types that implement an
	// interface outside them, by the interface methods' names (or explicit
	// overrides), declared by the type or its nearest base that has one; an
	// implementation inherited from outside is External's to answer for.
	private IEnumerable<MethodDefinition> InterfaceMethods(string interfaceName, IEnumerable<string> names)
	{
		var set = names as HashSet<string> ?? new HashSet<string>(names, StringComparer.Ordinal);
		foreach (var type in m_typeList.Where(t => !t.IsInterface && IsSubtype(t, interfaceName)))
		{
			foreach (var name in set)
			{
				for (var current = type; current != null && IsGame(current); current = current.BaseType == null ? null : ResolveType(current.BaseType))
				{
					var found = current.Methods.Where(m => !m.IsStatic && (m.Name == name || m.Overrides.Any(o => o.Name == name))).ToList();
					if (found.Count == 0)
						continue;
					foreach (var method in found.Where(m => m.HasBody))
						yield return method;
					break;
				}
			}
		}
	}

	// Whether a type of the compared assemblies may be a value of `type` or
	// one of its bases: whether its Equals may run on such a value.
	private bool Related(TypeDefinition candidate, TypeReference type)
	{
		if (type.IsGenericParameter)
			return true;
		var definition = ResolveType(type);
		if (definition == null || definition.IsInterface || definition.FullName is "System.Object" or "System.ValueType" or "System.Enum"
			|| candidate.IsInterface || candidate.FullName is "System.Object" or "System.ValueType" or "System.Enum")
			return true;
		return IsSubtype(candidate, definition.FullName) || IsSubtype(definition, candidate.FullName);
	}

	// Overrides and implementations of a method in the compared assemblies,
	// and why one may be outside them. A class's method: a virtual method of
	// the same name (or overriding one of that name) and parameter count in
	// a type that derives from the method's type. An interface's method: in
	// each class that implements the interface, the method of that name it
	// or its nearest base declares; one inherited from a base outside the
	// compared assemblies runs code the analysis cannot see (unknown, for an
	// interface of the compared assemblies; for one outside them, External
	// answers for that code).
	private (List<MethodDefinition> Targets, string? Unknown) Overrides(MethodDefinition method)
	{
		if (m_overrides.TryGetValue(method, out var known))
			return known;
		var list = new List<MethodDefinition>();
		string? unknown = null;
		var count = method.Parameters.Count;
		if (!method.DeclaringType.IsInterface)
		{
			if (m_virtuals.TryGetValue(method.Name, out var candidates))
				list.AddRange(candidates.Where(c => c != method && c.HasBody && c.Parameters.Count == count && IsSubtype(c.DeclaringType, method.DeclaringType.FullName)));
		}
		else
		{
			bool Implements(MethodDefinition m) => m.Parameters.Count == count && !m.IsStatic
				&& (m.Name == method.Name || m.Overrides.Any(o => o.Name == method.Name));
			foreach (var type in m_typeList.Where(t => !t.IsInterface && IsSubtype(t, method.DeclaringType.FullName)))
			{
				for (TypeDefinition? current = type; ; current = current.BaseType == null ? null : ResolveType(current.BaseType))
				{
					if (current == null)
					{
						unknown ??= $"cannot resolve a base of {type.FullName}, which implements {method.DeclaringType.FullName}";
						break;
					}
					if (!IsGame(current))
					{
						if (IsGame(method))
							unknown ??= $"{type.FullName} implements {method.DeclaringType.FullName}::{method.Name} through {current.FullName}, outside the compared assemblies";
						break;
					}
					var found = current.Methods.Where(Implements).ToList();
					if (found.Count == 0)
						continue;
					list.AddRange(found.Where(m => m.HasBody));
					break;
				}
			}
		}
		var result = (list.Distinct().ToList(), unknown);
		m_overrides[method] = result;
		return result;
	}

	// The overrides a virtual call may run on a receiver of a static type:
	// those declared in a type some class of that type may derive from. The
	// type arguments are only read for IEnumerable<T> and IEnumerator<T>,
	// whose enumeration methods run the enumerables of T (or of a type
	// assignable to it: they are covariant), as Enumerables reads them.
	private List<MethodDefinition> Narrow(MethodDefinition method, List<MethodDefinition> targets, TypeReference? receiver)
	{
		if (receiver == null || receiver.ContainsGenericParameter || receiver is TypeSpecification and not GenericInstanceType || targets.Count == 0)
			return targets;
		var type = ResolveType(receiver.GetElementType());
		if (type == null || type.FullName is "System.Object" or "System.ValueType" or "System.Enum")
			return targets;
		if (receiver is GenericInstanceType sequence && sequence.ElementType.FullName is "System.Collections.Generic.IEnumerable`1" or "System.Collections.Generic.IEnumerator`1"
			&& EnumerableFamily.Any(f => f.Interface == method.DeclaringType.FullName && f.Names.Contains(method.Name)))
		{
			var members = m_groups[Enumerables(sequence.GenericArguments[0])].ToHashSet();
			return targets.Where(members.Contains).ToList();
		}
		return targets.Where(t => MayRunOn(t.DeclaringType, type)).ToList();
	}

	// Whether a method declared in `declaring` may run on an object whose
	// static type is `type`: some class of the compared assemblies derives
	// from both (or one derives from the other).
	private bool MayRunOn(TypeDefinition declaring, TypeDefinition type)
	{
		var key = (declaring, type);
		if (m_runsOn.TryGetValue(key, out var known))
			return known;
		var result = IsSubtype(declaring, type.FullName) || IsSubtype(type, declaring.FullName)
			|| (type.IsInterface || declaring.IsInterface) && m_typeList.Any(t => !t.IsInterface && IsSubtype(t, type.FullName) && IsSubtype(t, declaring.FullName));
		m_runsOn[key] = result;
		return result;
	}

	// Whether a type derives from or implements the named type (a type
	// definition's full name); true when a base cannot be resolved.
	private bool IsSubtype(TypeDefinition type, string name)
	{
		// Code outside the compared assemblies cannot derive from theirs.
		if (!IsGame(type) && m_gameTypes.Contains(name))
			return false;
		var ancestors = Ancestors(type);
		return ancestors == null || ancestors.Contains(name);
	}

	private HashSet<string>? Ancestors(TypeDefinition type)
	{
		if (m_ancestors.TryGetValue(type, out var known))
			return known;
		m_ancestors[type] = new HashSet<string>(StringComparer.Ordinal) { type.FullName };
		HashSet<string>? set = new(StringComparer.Ordinal) { type.FullName };
		foreach (var reference in type.Interfaces.Select(i => i.InterfaceType).Prepend(type.BaseType).OfType<TypeReference>())
		{
			var definition = ResolveType(reference.GetElementType());
			var inherited = definition == null ? null : Ancestors(definition);
			if (inherited == null)
			{
				set = null;
				break;
			}
			set.UnionWith(inherited);
		}
		m_ancestors[type] = set;
		return set;
	}

	private bool IsGame(IMemberDefinition member) => member switch
	{
		TypeDefinition type => m_modules.Contains(type.Module),
		MethodDefinition method => m_modules.Contains(method.Module),
		_ => false,
	};

	private static bool IsDelegate(TypeDefinition type) => type.BaseType?.FullName == "System.MulticastDelegate";

	private MethodDefinition? Resolve(MethodReference reference)
	{
		if (m_resolved.TryGetValue(reference, out var known))
			return known;
		MethodDefinition? method;
		try
		{
			method = reference.Resolve();
		}
		catch (AssemblyResolutionException)
		{
			method = null;
		}
		m_resolved[reference] = method;
		return method;
	}

	private TypeDefinition? ResolveType(TypeReference reference)
	{
		if (m_types.TryGetValue(reference, out var known))
			return known;
		TypeDefinition? type;
		try
		{
			type = reference.Resolve();
		}
		catch (AssemblyResolutionException)
		{
			type = null;
		}
		m_types[reference] = type;
		return type;
	}

	internal static string FieldKey(FieldReference field) => field.DeclaringType.GetElementType().FullName + "::" + field.Name;

	private static string Describe(Instruction instruction) => instruction.Operand switch
	{
		MethodReference m => $"{instruction.OpCode} {m.DeclaringType.FullName}::{m.Name}",
		FieldReference f => $"{instruction.OpCode} {f.DeclaringType.FullName}::{f.Name}",
		TypeReference t => $"{instruction.OpCode} {t.FullName}",
		_ => instruction.OpCode.ToString(),
	};
}
