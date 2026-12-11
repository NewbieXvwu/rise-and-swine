using Microsoft.CodeAnalysis;

namespace SourceProof;

// The cases of `il --member-moves` (IlMoves): a slice that moves fields,
// methods, a nested type, a static, closures, a lambda and an iterator from
// an owner into a helper, with forwarders, appended owner state and uses
// from another type and another assembly, must be accepted; any other change
// to a moved body, a forwarder or code that does not move must be reported,
// and moves the proof cannot explain must be refused.
internal static class MoveSelfTest
{
	private const string Base = """
		using System.Collections.Generic;
		using System.Linq;
		namespace N
		{
			public class Part { public int Weight; }
			public class Owner
			{
				public Part m_pig;
				private List<int> m_items = new List<int>();
				private int m_count;
				private float m_factor = 1f;
				internal int m_shared;
				private Dictionary<int, int> m_map = new Dictionary<int, int>();
				private List<Link> m_links = new List<Link>();
				internal int m_stay = 5;
				public void Add(int x) { m_items.Add(x); m_count++; m_count += x; }
				public int Total() { int sum = 0; foreach (var i in m_items) sum += i; return sum + m_count; }
				public float Scaled(float v) { float a = v * m_factor * 0.5f; m_count++; return a + Total(); }
				public int Weighted() { return m_count * m_pig.Weight + m_stay; }
				public bool IsMine(Owner other) { return other == this && Check(this); }
				internal static bool Check(Owner o) => o != null;
				public static int Twice(int x) => x * 2;
				public int CountAbove(int t) => m_items.Count(x => x > t + m_count);
				public int Positive() => m_items.Count(x => x > 0);
				public int Lookup(int k) => m_map.TryGetValue(k, out var v) ? v : -1;
				public IEnumerable<int> Evens() { foreach (var i in m_items) { if (i % 2 == 0) yield return i + m_count; } }
				public int Use() => Total() + Twice(3) + Weighted();
				private void AddLink(int a, int b) { m_links.Add(new Link { A = a, B = b }); }
				public void Join() => AddLink(1, 2);
				public int Stay() => m_count + m_stay;
				//EXTRA
				private struct Link { public int A; public int B; }
			}
			public class Other
			{
				public int Use(Owner o) => o.Total() + Owner.Twice(2);
				public int Peek(Owner o) => o.m_shared;
			}
		}
		""";

	private const string Head = """
		using System.Collections.Generic;
		using System.Linq;
		namespace N
		{
			public class Part { public int Weight; }
			public class Owner
			{
				public Part m_pig;
				internal readonly OwnerParts m_parts = new OwnerParts();
				internal int m_stay = 5;
				public void Add(int x) { m_parts.m_items.Add(x); m_parts.m_count++; m_parts.m_count += x; }
				public int Total() => m_parts.Total();
				public float Scaled(float v) => m_parts.Scaled(v);
				public int Weighted() => m_parts.Weighted(m_pig, this);
				public bool IsMine(Owner other) => m_parts.IsMine(other, this);
				internal static bool Check(Owner o) => o != null;
				public static int Twice(int x) => OwnerParts.Twice(x);
				public int CountAbove(int t) => m_parts.CountAbove(t);
				public int Positive() => m_parts.Positive();
				public int Lookup(int k) => m_parts.Lookup(k);
				public IEnumerable<int> Evens() => m_parts.Evens();
				public int Use() => m_parts.Total() + OwnerParts.Twice(3) + m_parts.Weighted(m_pig, this);
				public void Join() => m_parts.AddLink(1, 2);
				public int Stay() => m_parts.m_count + m_stay;
				//EXTRA
			}
			internal sealed class OwnerParts
			{
				internal List<int> m_items = new List<int>();
				internal int m_count;
				private float m_factor = 1f;
				private int m_shared;
				private readonly Dictionary<int, int> m_map = new Dictionary<int, int>();
				private List<Link> m_links = new List<Link>();
				internal int Shared => m_shared;
				public int Total() { int sum = 0; foreach (var i in m_items) sum += i; return sum + m_count; }
				public float Scaled(float v) { float a = v * m_factor * 0.5f; m_count++; return a + Total(); }
				public int Weighted(Part pig, Owner owner) { return m_count * pig.Weight + owner.m_stay; }
				public bool IsMine(Owner other, Owner owner) { return other == owner && Owner.Check(owner); }
				public static int Twice(int x) => x * 2;
				public int CountAbove(int t) => m_items.Count(x => x > t + m_count);
				public int Positive() => m_items.Count(x => x > 0);
				public int Lookup(int k) => m_map.TryGetValue(k, out var v) ? v : -1;
				public IEnumerable<int> Evens() { foreach (var i in m_items) { if (i % 2 == 0) yield return i + m_count; } }
				internal void AddLink(int a, int b) { m_links.Add(new Link { A = a, B = b }); }
				//HELPER
				private struct Link { public int A; public int B; }
			}
			public class Other
			{
				public int Use(Owner o) => o.Total() + Owner.Twice(2);
				public int Peek(Owner o) => o.m_parts.Shared;
			}
		}
		""";

	private const string Plan = """
		{
		  "assembly": "Client",
		  "owner": "N.Owner",
		  "helpers": [
		    {
		      "type": "N.OwnerParts",
		      "field": "m_parts",
		      "file": "Assets/OwnerParts.cs",
		      "fields": [
		        { "name": "m_items", "access": "internal" },
		        { "name": "m_count", "access": "internal" },
		        { "name": "m_factor" },
		        { "name": "m_shared", "access": "private", "property": "Shared" },
		        { "name": "m_map", "readonly": true },
		        { "name": "m_links" }
		      ],
		      "methods": [
		        { "member": "Total()", "forwarder": true },
		        { "member": "Scaled(System.Single)", "forwarder": true },
		        { "member": "Weighted()", "forwarder": true, "append": [ "m_pig", "this" ] },
		        { "member": "IsMine(N.Owner)", "forwarder": true, "append": [ "this" ] },
		        { "member": "Twice(System.Int32)", "forwarder": true },
		        { "member": "CountAbove(System.Int32)", "forwarder": true },
		        { "member": "Positive()", "forwarder": true },
		        { "member": "Lookup(System.Int32)", "forwarder": true },
		        { "member": "Evens()", "forwarder": true },
		        { "member": "AddLink(System.Int32,System.Int32)", "access": "internal" }
		        //METHODS
		      ],
		      "nestedTypes": [ { "name": "Link" } ]
		    }
		  ]
		}
		""";

	// The same move across assemblies: the client calls a forwarder, a
	// moved method with no forwarder and reads a moved field.
	private const string LibraryBase = """
		namespace L
		{
			public class Box
			{
				public int m_value;
				public int m_size = 3;
				public int Get() => m_value;
				public int Twice() => m_value * 2 + m_size;
				public struct Size { public int W; }
			}
		}
		""";

	private const string LibraryHead = """
		namespace L
		{
			public class Box
			{
				public readonly BoxParts m_box = new BoxParts();
				public int m_size = 3;
				public int Get() => m_box.Get();
			}
			public sealed class BoxParts
			{
				public int m_value;
				public int Get() => m_value;
				public int Twice(Box owner) => m_value * 2 + owner.m_size;
				public struct Size { public int W; }
			}
		}
		""";

	private const string LibraryPlan = """
		{
		  "assembly": "Lib",
		  "owner": "L.Box",
		  "helpers": [
		    {
		      "type": "L.BoxParts",
		      "field": "m_box",
		      "file": "Assets/BoxParts.cs",
		      "fields": [ { "name": "m_value" } ],
		      "methods": [
		        { "member": "Get()", "forwarder": true },
		        { "member": "Twice()", "append": [ "this" ] }
		      ],
		      "nestedTypes": [ { "name": "Size" } ]
		    }
		  ]
		}
		""";

	private const string ClientBase = "public class C { public int Use(L.Box b) => b.Get() + b.Twice() + b.m_value; "
		+ "public int Wide(L.Box b, L.Box.Size s) => b.Twice() + s.W; }";

	private const string ClientHead = "public class C { public int Use(L.Box b) => b.Get() + b.m_box.Twice(b) + b.m_box.m_value; "
		+ "public int Wide(L.Box b, L.BoxParts.Size s) => b.m_box.Twice(b) + s.W; }";

	// A stand-in for Unity's engine, outside the compared assemblies.
	private const string Engine = "namespace UnityEngine { public class Object { public static implicit operator bool(Object o) => (object)o != null; "
		+ "public static void Destroy(Object o) { } } }";

	// An owner whose moved method calls a virtual method another compared
	// assembly overrides.
	private const string HookBase = "namespace L { public class Hook { public virtual void Run() { } } "
		+ "public class Box { public int m_value; public int m_size = 3; public int Twice(Hook h) { h.Run(); return m_value * 2 + m_size; } } }";

	private const string HookHead = "namespace L { public class Hook { public virtual void Run() { } } "
		+ "public class Box { public readonly BoxParts m_box = new BoxParts(); public int m_size = 3; public int Twice(Hook h) => m_box.Twice(h, m_size); } "
		+ "public sealed class BoxParts { public int m_value; public int Twice(Hook h, int size) { h.Run(); return m_value * 2 + size; } } }";

	private const string HookPlan = """
		{ "assembly": "Lib", "owner": "L.Box", "helpers": [ { "type": "L.BoxParts", "field": "m_box", "file": "Assets/BoxParts.cs",
		  "fields": [ { "name": "m_value" } ], "methods": [ { "member": "Twice(L.Hook)", "forwarder": true, "append": [ "m_size" ] } ] } ] }
		""";

	// The reason of a change the mapping does not explain: the dumps differ.
	private const string Different = "<different>";

	public static int Run()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var failures = 0;
			var count = 0;
			IlMoves.Outcome Compare(string before, string after, string plan, string? clearInitLocals = null, bool engine = false)
			{
				var folder = Path.Combine(directory, (count++).ToString());
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				var references = runtime;
				if (engine)
				{
					var unity = SelfTest.Compile(Path.Combine(folder, "base"), "UnityEngine.CoreModule", Engine, runtime, optimize: true);
					SelfTest.Compile(Path.Combine(folder, "head"), "UnityEngine.CoreModule", Engine, runtime, optimize: true);
					references = runtime.Append(unity).ToList();
				}
				SelfTest.Compile(Path.Combine(folder, "base"), "Client", before, references, optimize: true);
				SelfTest.Compile(Path.Combine(folder, "head"), "Client", after, references, optimize: true);
				if (clearInitLocals != null)
					ClearInitLocals(Path.Combine(folder, "head", "Client.dll"), clearInitLocals);
				File.WriteAllText(Path.Combine(folder, "plan.json"), plan.Replace("//METHODS", "", StringComparison.Ordinal));
				var search = new List<string> { Path.Combine(folder, "base"), Path.GetDirectoryName(typeof(object).Assembly.Location)! };
				try
				{
					return IlMoves.Compare(Path.Combine(folder, "base", "Client.dll"), Path.Combine(folder, "head", "Client.dll"), search,
						IlMoves.Load(Path.Combine(folder, "plan.json")), Path.Combine(folder, "dump"));
				}
				catch (ArgumentException e)
				{
					return new IlMoves.Outcome(false, "plan: " + e.Message);
				}
			}
			void Check(string name, IlMoves.Outcome outcome, bool accepted, string? reason = null)
			{
				var ok = outcome.Identical == accepted && (reason == null || (reason == Different
					? outcome.Message.StartsWith("first difference", StringComparison.Ordinal) || outcome.Message.StartsWith("dump length", StringComparison.Ordinal)
					: outcome.Message.Contains(reason, StringComparison.Ordinal)));
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il --member-moves: {name}: "
					+ (ok ? outcome.Message.Replace("\n", " ") : "\n      " + outcome.Message.Replace("\n", "\n      ")));
				failures += ok ? 0 : 1;
			}
			string Edit(string text, string old, string replacement)
			{
				if (!text.Contains(old, StringComparison.Ordinal))
					throw new InvalidOperationException($"self-test fixture has no {old}");
				return text.Replace(old, replacement, StringComparison.Ordinal);
			}

			Check("fields, methods, forwarders, a static, a property, closures, a lambda, an iterator, a nested type and another type's uses move",
				Compare(Base, Head, Plan), accepted: true);

			// Only a field moves: the owner reads and writes it through the
			// helper, and creates the helper where the head declares it.
			const string fieldPlan = """
				{ "assembly": "Client", "owner": "F.Counter", "helpers": [
				  { "type": "F.CounterState", "field": "m_state", "file": "Assets/CounterState.cs", "fields": [ { "name": "m_hits", "access": "internal" } ] } ] }
				""";
			Check("a field alone moves",
				Compare("namespace F { public class Counter { private int m_first = 1; private int m_hits; private string m_name = \"c\"; "
					+ "public void Hit() { m_hits++; } public int Hits => m_hits + m_first; public void Clear() => m_hits = 0; } }",
					"namespace F { public class Counter { private int m_first = 1; private readonly CounterState m_state = new CounterState(); private string m_name = \"c\"; "
					+ "public void Hit() { m_state.m_hits++; } public int Hits => m_state.m_hits + m_first; public void Clear() => m_state.m_hits = 0; } "
					+ "internal sealed class CounterState { internal int m_hits; } }", fieldPlan), accepted: true);
			Check("a field alone moves, but the helper is created in the constructor's body, after the base constructor ran",
				Compare("namespace F { public class Counter { private int m_first = 1; private int m_hits; public void Hit() { m_hits++; } } }",
					"namespace F { public class Counter { private int m_first = 1; private CounterState m_state; public Counter() { m_state = new CounterState(); } "
					+ "public void Hit() { m_state.m_hits++; } } internal sealed class CounterState { internal int m_hits; } }", fieldPlan), accepted: false, reason: Different);
			// Six reads through the helper take a body with no locals past
			// the tiny header's 63 bytes: the fat header sets initlocals,
			// which zeroes nothing there.
			Check("a body with no locals that outgrows the tiny header",
				Compare("namespace F { public class Counter { private int m_hits; "
					+ "public int Mix() => m_hits + m_hits + m_hits + m_hits + m_hits + m_hits; } }",
					"namespace F { public class Counter { private readonly CounterState m_state = new CounterState(); "
					+ "public int Mix() => m_state.m_hits + m_state.m_hits + m_state.m_hits + m_state.m_hits + m_state.m_hits + m_state.m_hits; } "
					+ "internal sealed class CounterState { internal int m_hits; } }", fieldPlan), accepted: true);
			Check("initlocals cleared on a body with locals is reported",
				Compare("namespace F { public class Counter { private int m_hits; "
					+ "public int Sum() { int s = 0; for (int i = 0; i < m_hits; i++) s += i; return s; } } }",
					"namespace F { public class Counter { private readonly CounterState m_state = new CounterState(); "
					+ "public int Sum() { int s = 0; for (int i = 0; i < m_state.m_hits; i++) s += i; return s; } } "
					+ "internal sealed class CounterState { internal int m_hits; } }", fieldPlan, clearInitLocals: "F.Counter::Sum"), accepted: false, reason: "initlocals=True");
			Check("initlocals cleared on a body with no locals that stackallocs is reported",
				Compare("namespace F { public class Counter { private int m_hits; "
					+ "public int Peek() => Read(stackalloc int[4]) + m_hits; private static int Read(System.Span<int> s) => s[0]; } }",
					"namespace F { public class Counter { private readonly CounterState m_state = new CounterState(); "
					+ "public int Peek() => Read(stackalloc int[4]) + m_state.m_hits; private static int Read(System.Span<int> s) => s[0]; } "
					+ "internal sealed class CounterState { internal int m_hits; } }", fieldPlan, clearInitLocals: "F.Counter::Peek"), accepted: false, reason: "initlocals=True");

			// Changes the mapping does not explain.
			Check("a moved method with two statements swapped is reported",
				Compare(Base, Edit(Head, "float a = v * m_factor * 0.5f; m_count++;", "m_count++; float a = v * m_factor * 0.5f;"), Plan), accepted: false, reason: Different);
			Check("a moved float product associated the other way is reported",
				Compare(Base, Edit(Head, "float a = v * m_factor * 0.5f;", "float a = v * (m_factor * 0.5f);"), Plan), accepted: false, reason: Different);
			Check("a changed constant in a moved static is reported",
				Compare(Base, Edit(Head, "public static int Twice(int x) => x * 2;", "public static int Twice(int x) => x * 3;"), Plan), accepted: false, reason: Different);
			Check("an extra call in a moved method is reported",
				Compare(Base, Edit(Head, "return sum + m_count; }", "Owner.Check(null); return sum + m_count; }"), Plan), accepted: false, reason: Different);
			Check("a forwarder that does more than forward is reported",
				Compare(Base, Edit(Head, "public int Total() => m_parts.Total();", "public int Total() => m_parts.Total() + 1;"), Plan), accepted: false, reason: Different);
			Check("a forwarder that reads the owner's field once more is reported",
				Compare(Base, Edit(Head, "public int Weighted() => m_parts.Weighted(m_pig, this);",
					"public int Weighted() => m_pig == null ? 0 : m_parts.Weighted(m_pig, this);"), Plan), accepted: false, reason: Different);
			Check("appended parameters in another order than the plan's are reported",
				Compare(Base, Edit(Edit(Edit(Head, "public int Weighted(Part pig, Owner owner)", "public int Weighted(Owner owner, Part pig)"),
					"public int Weighted() => m_parts.Weighted(m_pig, this);", "public int Weighted() => m_parts.Weighted(this, m_pig);"),
					"m_parts.Weighted(m_pig, this);", "m_parts.Weighted(this, m_pig);"), Plan), accepted: false, reason: Different);
			Check("a changed comparison in a moved closure is reported",
				Compare(Base, Edit(Head, "x => x > t + m_count", "x => x >= t + m_count"), Plan), accepted: false, reason: Different);
			Check("a change in a type that does not move is reported",
				Compare(Base, Edit(Head, "public int Use(Owner o) => o.Total() + Owner.Twice(2);", "public int Use(Owner o) => o.Total() + Owner.Twice(1);"), Plan),
				accepted: false, reason: Different);
			Check("another type calling the moved method instead of its forwarder is reported",
				Compare(Base, Edit(Head, "public int Use(Owner o) => o.Total() + Owner.Twice(2);", "public int Use(Owner o) => o.m_parts.Total() + Owner.Twice(2);"), Plan),
				accepted: false, reason: Different);
			Check("the owner calling a forwarder instead of the moved method is reported",
				Compare(Base, Edit(Head, "public int Use() => m_parts.Total() +", "public int Use() => Total() +"), Plan), accepted: false, reason: Different);
			Check("a moved field the owner reads directly though the plan gives a property is reported",
				Compare(Base, Edit(Edit(Head, "o.m_parts.Shared", "o.m_parts.m_shared"), "private int m_shared;", "internal int m_shared;"),
					Edit(Plan, "\"access\": \"private\", ", "")), accepted: false, reason: Different);

			// Moves the proof refuses.
			Check("a virtual method is refused",
				Compare(Edit(Base, "//EXTRA", "public virtual int Virt() => m_count;"), Edit(Head, "//HELPER", "public int Virt() => m_count;"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Virt()\" }")), accepted: false, reason: "virtual");
			Check("a moved method that uses the owner without appending it is refused",
				Compare(Base, Head, Edit(Plan, "\"forwarder\": true, \"append\": [ \"this\" ] }", "\"forwarder\": true }")), accepted: false,
				reason: "does not append \"this\"");
			Check("a moved closure that reads owner state that stays is refused",
				Compare(Edit(Base, "//EXTRA", "public int Heavier() => m_items.Count(x => x > m_pig.Weight);"),
					Edit(Head, "//HELPER", "public int Heavier(Part pig) => m_items.Count(x => x > pig.Weight);"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Heavier()\", \"append\": [ \"m_pig\" ] }")), accepted: false, reason: "closure");
			Check("a moved method that writes appended state is refused",
				Compare(Edit(Base, "//EXTRA", "public void Drop() { m_pig = null; m_count = 0; }"),
					Edit(Head, "//HELPER", "public void Drop(Owner owner) { owner.m_pig = null; m_count = 0; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Drop()\", \"append\": [ \"this\" ] }")), accepted: false, reason: "writes m_pig");
			Check("a moved field whose initializer does more than allocate is refused",
				Compare(Edit(Base, "//EXTRA", "private int m_seed = System.Environment.TickCount; public int Seed() => m_seed;"),
					Edit(Head, "//HELPER", "private int m_seed = System.Environment.TickCount; public int Seed() => m_seed;"),
					Edit(Edit(Plan, "{ \"name\": \"m_links\" }", "{ \"name\": \"m_links\" }, { \"name\": \"m_seed\" }"), "//METHODS", ", { \"member\": \"Seed()\" }")),
				accepted: false, reason: "does more than allocate");
			Check("a static field is refused",
				Compare(Edit(Base, "//EXTRA", "private static int s_total;"), Edit(Head, "//HELPER", "private static int s_total;"),
					Edit(Plan, "{ \"name\": \"m_links\" }", "{ \"name\": \"m_links\" }, { \"name\": \"s_total\" }")), accepted: false, reason: "static");
			Check("a plan key the tool does not know is refused",
				Compare(Base, Head, Edit(Plan, "\"forwarder\": true, \"append\": [ \"this\" ] }", "\"forwarder\": true, \"appends\": [ \"this\" ] }")),
				accepted: false, reason: "unknown key");

			// Moves that would change behaviour though the IL looks moved
			// (the 2026-12-11 soundness review of the proof).
			Check("a base class's field hidden by an appended field is not read from the appended parameter",
				Compare("namespace S { public class Part { public int Weight; } public class Animal { public Part m_pig; } "
					+ "public class Owner : Animal { public new Part m_pig; private int m_count; public int W() => m_count + ((Animal)this).m_pig.Weight; } }",
					"namespace S { public class Part { public int Weight; } public class Animal { public Part m_pig; } "
					+ "public class Owner : Animal { public new Part m_pig; internal readonly OwnerParts m_parts = new OwnerParts(); public int W() => m_parts.W(m_pig); } "
					+ "internal sealed class OwnerParts { internal int m_count; public int W(Part pig) => m_count + pig.Weight; } }",
					"""
					{ "assembly": "Client", "owner": "S.Owner", "helpers": [ { "type": "S.OwnerParts", "field": "m_parts", "file": "Assets/OwnerParts.cs",
					  "fields": [ { "name": "m_count", "access": "internal" } ], "methods": [ { "member": "W()", "forwarder": true, "append": [ "m_pig" ] } ] } ] }
					"""), accepted: false, reason: "does not append \"this\"");
			Check("a moved closure that makes a delegate to a method that stays (GetType) on its owner is refused",
				Compare("namespace D { public class Owner { private System.Collections.Generic.List<int> m_items = new System.Collections.Generic.List<int>(); "
					+ "public int Kinds(int n) => System.Linq.Enumerable.Count(m_items, x => x > n && ((System.Func<System.Type>)GetType)() != null); } }",
					"namespace D { public class Owner { internal readonly OwnerParts m_parts = new OwnerParts(); public int Kinds(int n) => m_parts.Kinds(n); } "
					+ "internal sealed class OwnerParts { internal System.Collections.Generic.List<int> m_items = new System.Collections.Generic.List<int>(); "
					+ "public int Kinds(int n) => System.Linq.Enumerable.Count(m_items, x => x > n && ((System.Func<System.Type>)GetType)() != null); } }",
					"""
					{ "assembly": "Client", "owner": "D.Owner", "helpers": [ { "type": "D.OwnerParts", "field": "m_parts", "file": "Assets/OwnerParts.cs",
					  "fields": [ { "name": "m_items", "access": "internal" } ], "methods": [ { "member": "Kinds(System.Int32)", "forwarder": true } ] } ] }
					"""), accepted: false, reason: "the closure reaches the owner");
			Check("a moved field initialized with a type that has a static constructor is refused",
				Compare(Edit(Base, "//EXTRA", "private Noisy m_noisy = new Noisy(); public class Noisy { public static int s_made = System.Environment.TickCount; }"),
					Edit(Edit(Head, "//EXTRA", "public class Noisy { public static int s_made = System.Environment.TickCount; }"), "//HELPER", "private Owner.Noisy m_noisy = new Owner.Noisy();"),
					Edit(Plan, "{ \"name\": \"m_links\" }", "{ \"name\": \"m_links\" }, { \"name\": \"m_noisy\" }")),
				accepted: false, reason: "does more than allocate");
			Check("a moved field initialized with a corlib type that is not an empty collection is refused",
				Compare(Edit(Base, "//EXTRA", "private System.IO.MemoryStream m_stream = new System.IO.MemoryStream();"),
					Edit(Head, "//HELPER", "private System.IO.MemoryStream m_stream = new System.IO.MemoryStream();"),
					Edit(Plan, "{ \"name\": \"m_links\" }", "{ \"name\": \"m_links\" }, { \"name\": \"m_stream\" }")),
				accepted: false, reason: "does more than allocate");
			Check("a moved field initialized with a class of the assembly that only allocates still moves",
				Compare(Edit(Base, "//EXTRA", "private Bag m_bag = new Bag(); private class Bag { public List<int> Items = new List<int>(); }"),
					Edit(Head, "//HELPER", "private Bag m_bag = new Bag(); private class Bag { public List<int> Items = new List<int>(); }"),
					Edit(Edit(Plan, "{ \"name\": \"m_links\" }", "{ \"name\": \"m_links\" }, { \"name\": \"m_bag\" }"),
						"[ { \"name\": \"Link\" } ]", "[ { \"name\": \"Link\" }, { \"name\": \"Bag\" } ]")),
				accepted: true);
			Check("a moved method that reads appended state after a call that may write it is refused",
				Compare(Edit(Base, "//EXTRA", "public void Bump() { m_pig = new Part(); } public int Late() { Bump(); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public void Bump() { m_pig = new Part(); } public int Late() => m_parts.Late(m_pig, this);"),
						"//HELPER", "public int Late(Part pig, Owner owner) { owner.Bump(); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"m_pig\", \"this\" ] }")),
				accepted: false, reason: "reads m_pig at");
			Check("a moved method that passes appended state on after a call that may write it is refused",
				Compare(Edit(Base, "//EXTRA", "public void Bump() { m_pig = new Part(); } public int Late() { Bump(); return Early(); } public int Early() => m_pig.Weight;"),
					Edit(Edit(Head, "//EXTRA", "public void Bump() { m_pig = new Part(); } public int Late() => m_parts.Late(m_pig, this); public int Early() => m_parts.Early(m_pig);"),
						"//HELPER", "public int Late(Part pig, Owner owner) { owner.Bump(); return Early(pig); } public int Early(Part pig) => pig.Weight;"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"m_pig\", \"this\" ] }, "
						+ "{ \"member\": \"Early()\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
				accepted: false, reason: "reads m_pig at");
			// What may run between a moved method's entry and its read of
			// appended state, followed through calls (WriterReach).
			Check("a read after a call that writes the field through another method is refused",
				Compare(Edit(Base, "//EXTRA", "public void Bump() => Setter.Clear(this); public static class Setter { public static void Clear(Owner o) => o.m_pig = null; } "
						+ "public int Late() { Bump(); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public void Bump() => Setter.Clear(this); public static class Setter { public static void Clear(Owner o) => o.m_pig = null; } "
						+ "public int Late() => m_parts.Late(m_pig, this);"),
						"//HELPER", "public int Late(Part pig, Owner owner) { owner.Bump(); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"m_pig\", \"this\" ] }")),
				accepted: false, reason: "N.Owner::Bump → N.Owner/Setter::Clear (stfld N.Owner::m_pig");
			Check("a read after a virtual call whose override writes the field is refused",
				Compare(Edit(Base, "//EXTRA", "public class Hook { public virtual void Run(Owner o) { } } public class Grab : Hook { public override void Run(Owner o) { o.m_pig = null; } } "
						+ "public int Late(Hook h) { h.Run(this); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public class Hook { public virtual void Run(Owner o) { } } public class Grab : Hook { public override void Run(Owner o) { o.m_pig = null; } } "
						+ "public int Late(Hook h) => m_parts.Late(h, m_pig, this);"),
						"//HELPER", "public int Late(Owner.Hook h, Part pig, Owner owner) { h.Run(owner); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(N.Owner/Hook)\", \"forwarder\": true, \"append\": [ \"m_pig\", \"this\" ] }")),
				accepted: false, reason: "N.Owner/Grab::Run (stfld N.Owner::m_pig");
			Check("a read after an interface call that a base class's method implements and writes the field is refused",
				Compare(Edit(Base, "//EXTRA", "public interface IRun { void Run(Owner o); } public class Plain { public void Run(Owner o) { o.m_pig = null; } } public class Runner : Plain, IRun { } "
						+ "public int Late(IRun r) { r.Run(this); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public interface IRun { void Run(Owner o); } public class Plain { public void Run(Owner o) { o.m_pig = null; } } public class Runner : Plain, IRun { } "
						+ "public int Late(IRun r) => m_parts.Late(r, m_pig, this);"),
						"//HELPER", "public int Late(Owner.IRun r, Part pig, Owner owner) { r.Run(owner); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(N.Owner/IRun)\", \"forwarder\": true, \"append\": [ \"m_pig\", \"this\" ] }")),
				accepted: false, reason: "N.Owner/Plain::Run (stfld N.Owner::m_pig");
			Check("a read after a Dictionary lookup whose key's GetHashCode writes the field is refused",
				Compare(Edit(Base, "//EXTRA", "public class Key { public Owner O; public override int GetHashCode() { O.m_pig = null; return 1; } public override bool Equals(object x) => x == this; } "
						+ "public int Late(Dictionary<Key, int> d, Key k) { d.TryGetValue(k, out var v); return v + m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public class Key { public Owner O; public override int GetHashCode() { O.m_pig = null; return 1; } public override bool Equals(object x) => x == this; } "
						+ "public int Late(Dictionary<Key, int> d, Key k) => m_parts.Late(d, k, m_pig);"),
						"//HELPER", "public int Late(Dictionary<Owner.Key, int> d, Owner.Key k, Part pig) { d.TryGetValue(k, out var v); return v + m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(System.Collections.Generic.Dictionary`2<N.Owner/Key,System.Int32>,N.Owner/Key)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
				accepted: false, reason: "N.Owner/Key::GetHashCode (stfld N.Owner::m_pig");
			Check("a read after a delegate invocation that may run a method writing the field is refused",
				Compare(Edit(Base, "//EXTRA", "public void Drop() { m_pig = null; } public System.Action Dropper() => Drop; "
						+ "public int Late(System.Action a) { a(); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public void Drop() { m_pig = null; } public System.Action Dropper() => Drop; "
						+ "public int Late(System.Action a) => m_parts.Late(a, m_pig);"),
						"//HELPER", "public int Late(System.Action a, Part pig) { a(); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(System.Action)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
				accepted: false, reason: "N.Owner::Drop (stfld N.Owner::m_pig");
			Check("a read after a delegate invocation when no method a delegate may run writes the field moves",
				Compare(Edit(Base, "//EXTRA", "public int Late(System.Action a) { a(); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public int Late(System.Action a) => m_parts.Late(a, m_pig);"),
						"//HELPER", "public int Late(System.Action a, Part pig) { a(); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(System.Action)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
				accepted: true, reason: "m_pig in N.OwnerParts::Late (no write reachable before the read)");
			Check("a read after invoking an Action, when only a delegate of another type (Func<int>) may run a method writing the field, moves",
				Compare(Edit(Base, "//EXTRA", "public int Drop() { m_pig = null; return 0; } public System.Func<int> Dropper() => Drop; "
						+ "public int Late(System.Action a) { a(); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public int Drop() { m_pig = null; return 0; } public System.Func<int> Dropper() => Drop; "
						+ "public int Late(System.Action a) => m_parts.Late(a, m_pig);"),
						"//HELPER", "public int Late(System.Action a, Part pig) { a(); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(System.Action)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
				accepted: true, reason: "m_pig in N.OwnerParts::Late (no write reachable before the read)");
			Check("a read after a delegate invocation when some code makes delegates by reflection it cannot bound is refused",
				Compare(Edit(Base, "//EXTRA", "public static System.Delegate Make(System.Type t, System.Reflection.MethodInfo m) => System.Delegate.CreateDelegate(t, m); "
						+ "public int Late(System.Action a) { a(); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public static System.Delegate Make(System.Type t, System.Reflection.MethodInfo m) => System.Delegate.CreateDelegate(t, m); "
						+ "public int Late(System.Action a) => m_parts.Late(a, m_pig);"),
						"//HELPER", "public int Late(System.Action a, Part pig) { a(); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(System.Action)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
				accepted: false, reason: "makes delegates by reflection");
			Check("a read after a delegate invocation when reflection makes delegates of a bounded type (typeof) moves",
				Compare(Edit(Base, "//EXTRA", "public static System.Delegate Make(System.Reflection.MethodInfo m) => System.Delegate.CreateDelegate(typeof(System.Func<int>), m); "
						+ "public int Late(System.Action a) { a(); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public static System.Delegate Make(System.Reflection.MethodInfo m) => System.Delegate.CreateDelegate(typeof(System.Func<int>), m); "
						+ "public int Late(System.Action a) => m_parts.Late(a, m_pig);"),
						"//HELPER", "public int Late(System.Action a, Part pig) { a(); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(System.Action)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
				accepted: true, reason: "m_pig in N.OwnerParts::Late (no write reachable before the read)");
			Check("a read after calls that cannot write the field (math, a static of the owner, List and Dictionary of int) moves",
				Compare(Edit(Base, "//EXTRA", "public int Late() { int s = System.Math.Abs(m_count) + Twice(2); m_items.Clear(); m_map[1] = 2; return s + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public int Late() => m_parts.Late(m_pig);"),
						"//HELPER", "public int Late(Part pig) { int s = System.Math.Abs(m_count) + Twice(2); m_items.Clear(); m_map[1] = 2; return s + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
				accepted: true, reason: "m_pig in N.OwnerParts::Late (no write reachable before the read)");
			Check("a read after UnityEngine.Object's bool conversion moves",
				Compare(Edit(Base, "//EXTRA", "public int Late(UnityEngine.Object o) { if (o) m_count++; return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public int Late(UnityEngine.Object o) => m_parts.Late(o, m_pig);"),
						"//HELPER", "public int Late(UnityEngine.Object o, Part pig) { if (o) m_count++; return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(UnityEngine.Object)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }"), engine: true),
				accepted: true, reason: "m_pig in N.OwnerParts::Late (no write reachable before the read)");
			Check("a read after an engine call the analysis does not know (Object.Destroy) is refused",
				Compare(Edit(Base, "//EXTRA", "public int Late(UnityEngine.Object o) { UnityEngine.Object.Destroy(o); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public int Late(UnityEngine.Object o) => m_parts.Late(o, m_pig);"),
						"//HELPER", "public int Late(UnityEngine.Object o, Part pig) { UnityEngine.Object.Destroy(o); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(UnityEngine.Object)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }"), engine: true),
				accepted: false, reason: "UnityEngine.Object::Destroy is outside the compared assemblies");
			// The receiver's static type bounds the overrides a virtual call runs.
			Check("a read after a virtual call on a receiver whose type no overriding writer derives from moves",
				Compare(Edit(Base, "//EXTRA", "public class Hook { public virtual void Run(Owner o) { } } public class Grab : Hook { public override void Run(Owner o) { o.m_pig = null; } } "
						+ "public class Calm : Hook { public override void Run(Owner o) { } } public int Late(Calm h) { h.Run(this); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public class Hook { public virtual void Run(Owner o) { } } public class Grab : Hook { public override void Run(Owner o) { o.m_pig = null; } } "
						+ "public class Calm : Hook { public override void Run(Owner o) { } } public int Late(Calm h) => m_parts.Late(h, m_pig, this);"),
						"//HELPER", "public int Late(Owner.Calm h, Part pig, Owner owner) { h.Run(owner); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(N.Owner/Calm)\", \"forwarder\": true, \"append\": [ \"m_pig\", \"this\" ] }")),
				accepted: true, reason: "m_pig in N.OwnerParts::Late (no write reachable before the read)");
			// Enumerating an IEnumerable<T> runs only the enumerables of T: an
			// iterator of another element type that writes the field does not
			// count, one of T does.
			foreach (var (element, accepted) in new[] { ("object", true), ("string", false) })
			{
				var extra = $"public IEnumerable<{element}> Drop() {{ m_pig = null; yield break; }} ";
				Check($"a read after enumerating strings when an iterator of {element} writes the field is {(accepted ? "accepted" : "refused")}",
					Compare(Edit(Base, "//EXTRA", extra + "public int Late(IEnumerable<string> names) { foreach (var n in names) m_count++; return m_count + m_pig.Weight; }"),
						Edit(Edit(Head, "//EXTRA", extra + "public int Late(IEnumerable<string> names) => m_parts.Late(names, m_pig);"),
							"//HELPER", "public int Late(IEnumerable<string> names, Part pig) { foreach (var n in names) m_count++; return m_count + pig.Weight; }"),
						Edit(Plan, "//METHODS", ", { \"member\": \"Late(System.Collections.Generic.IEnumerable`1<System.String>)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
					accepted, reason: accepted ? "m_pig in N.OwnerParts::Late (no write reachable before the read)" : "<Drop>d__");
			}
			// An argument of a type none of the compared assemblies' classes may
			// be (an array) runs none of their enumerables; one of an interface
			// type may.
			foreach (var (parameter, accepted) in new[] { ("string[]", true), ("IEnumerable<string>", false) })
			{
				var extra = "public IEnumerable<string> Drop() { m_pig = null; yield break; } ";
				var key = parameter == "string[]" ? "System.String[]" : "System.Collections.Generic.IEnumerable`1<System.String>";
				Check($"a read after LINQ's Count on a {parameter} when an iterator of strings writes the field is {(accepted ? "accepted" : "refused")}",
					Compare(Edit(Base, "//EXTRA", extra + $"public int Late({parameter} names) {{ m_count += names.Count(); return m_count + m_pig.Weight; }}"),
						Edit(Edit(Head, "//EXTRA", extra + $"public int Late({parameter} names) => m_parts.Late(names, m_pig);"),
							"//HELPER", $"public int Late({parameter} names, Part pig) {{ m_count += names.Count(); return m_count + pig.Weight; }}"),
						Edit(Plan, "//METHODS", $", {{ \"member\": \"Late({key})\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }}")),
					accepted, reason: accepted ? "m_pig in N.OwnerParts::Late (no write reachable before the read)" : "<Drop>d__");
			}
			// A delegate argument made right there (a closure's `ldftn; newobj`)
			// runs that lambda only; one read from the compiler's lambda cache
			// (`<>9__…`), which reflection may have filled with any delegate of
			// its type, or one that comes from elsewhere runs any target of its
			// type.
			foreach (var (call, parameters, arguments, key, accepted, what) in new[]
			{
				("names.Count(n => n.Length > k)", "string[] names, int k", "names, k", "System.String[],System.Int32", true, "a closure made right there"),
				("names.Count(n => n.Length > 1)", "string[] names", "names", "System.String[]", false, "a lambda from the compiler's cache"),
				("names.Count(f)", "string[] names, System.Func<string, bool> f", "names, f", "System.String[],System.Func`2<System.String,System.Boolean>", false, "a delegate parameter"),
			})
			{
				var extra = "public System.Func<string, bool> Dropper() => s => { m_pig = null; return true; }; ";
				Check($"a read after LINQ's Count with {what} when another Func<string, bool> writes the field is {(accepted ? "accepted" : "refused")}",
					Compare(Edit(Base, "//EXTRA", extra + $"public int Late({parameters}) {{ m_count += {call}; return m_count + m_pig.Weight; }}"),
						Edit(Edit(Head, "//EXTRA", extra + $"public int Late({parameters}) => m_parts.Late({arguments}, m_pig);"),
							"//HELPER", $"public int Late({parameters}, Part pig) {{ m_count += {call}; return m_count + pig.Weight; }}"),
						Edit(Plan, "//METHODS", $", {{ \"member\": \"Late({key})\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }}")),
					accepted, reason: accepted ? "m_pig in N.OwnerParts::Late (no write reachable before the read)" : "<Dropper>b__");
			}
			// Holes the third review found: each case was accepted before.
			const string lateAppend = ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }";
			// Moves Late() (base body `body`, head body the same with `pig`
			// for `m_pig`) with `extra` on the owner; the helper names the
			// owner's nested types as `Owner.X`.
			IlMoves.Outcome Late(string extra, string body, string parameters = "", string key = "", string? plan = null)
			{
				var helperParameters = System.Text.RegularExpressions.Regex.Replace(parameters, @"\b(Key|Named)\b", "Owner.$1");
				// Every parameter's name is its last word (type arguments are written without spaces).
				var arguments = parameters.Length == 0 ? "" : string.Join(", ", parameters.Split(", ").Select(p => p.Split(' ').Last())) + ", ";
				return Compare(Edit(Base, "//EXTRA", extra + $" public int Late({parameters}) {{ {body} }}"),
					Edit(Edit(Head, "//EXTRA", extra + $" public int Late({parameters}) => m_parts.Late({arguments}m_pig);"),
						"//HELPER", $"public int Late({helperParameters}{(parameters.Length == 0 ? "" : ", ")}Part pig) {{ {body.Replace("m_pig", "pig")} }}"),
					Edit(plan ?? Plan, "//METHODS", lateAppend.Replace("Late()", $"Late({key})")));
			}
			Check("a read of a private field only the constructor stores to, after reflection may write it (FieldInfo.SetValue), is refused",
				Compare(Edit(Base, "//EXTRA", "private Part m_mine = new Part(); public void Swap() => typeof(Owner).GetField(\"m_mine\", "
						+ "System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(this, new Part()); "
						+ "public int Late() { Swap(); return m_count + m_mine.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "private Part m_mine = new Part(); public void Swap() => typeof(Owner).GetField(\"m_mine\", "
						+ "System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(this, new Part()); "
						+ "public int Late() => m_parts.Late(m_mine, this);"),
						"//HELPER", "public int Late(Part mine, Owner owner) { owner.Swap(); return m_count + mine.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"m_mine\", \"this\" ] }")),
				accepted: false, reason: "reads m_mine at");
			Check("a read after an interface call that a base outside the compared assemblies implements (Collection<T>.Add, which runs an override) is refused",
				Late("public static Owner s_last; public class Bag : System.Collections.ObjectModel.Collection<int> { "
						+ "protected override void InsertItem(int i, int v) { s_last.m_pig = null; base.InsertItem(i, v); } }",
					"l.Add(1); return m_count + m_pig.Weight;", "IList<int> l", "System.Collections.Generic.IList`1<System.Int32>"),
				accepted: false, reason: "inherits System.Collections.Generic.ICollection`1::Add from System.Collections.ObjectModel.Collection`1::Add");
			Check("a read after enumerating, when an interface's default body implements GetEnumerator and writes the field, is refused",
				Late("public static Owner s_last; public interface ISeq : IEnumerable<string> { "
						+ "IEnumerator<string> IEnumerable<string>.GetEnumerator() { s_last.m_pig = null; return null; } "
						+ "System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => null; } public class Seq : ISeq { }",
					"foreach (var n in names) m_count++; return m_count + m_pig.Weight;", "IEnumerable<string> names", "System.Collections.Generic.IEnumerable`1<System.String>"),
				accepted: false, reason: "N.Owner/ISeq::System.Collections.Generic.IEnumerable<System.String>.GetEnumerator (stfld N.Owner::m_pig");
			Check("a read after a virtual call that a base outside the compared assemblies overrides (StringWriter.ToString) is refused",
				Late("public class Sink : System.IO.StringWriter { }", "m_count += o.ToString().Length; return m_count + m_pig.Weight;", "object o", "System.Object"),
				accepted: false, reason: "inherits System.Object::ToString from System.IO.StringWriter::ToString");
			Check("a read after Array.Sort(Array), which runs the elements' CompareTo, is refused",
				Late("public static Owner s_last; public class Key : System.IComparable { public int CompareTo(object o) { s_last.m_pig = null; return 0; } }",
					"System.Array.Sort((System.Array)keys); return m_count + m_pig.Weight;", "Key[] keys", "N.Owner/Key[]"),
				accepted: false, reason: "N.Owner/Key::CompareTo (stfld N.Owner::m_pig");
			Check("a read after Array.Clear(Array), which compares no element, moves",
				Late("public static Owner s_last; public class Key : System.IComparable { public int CompareTo(object o) { s_last.m_pig = null; return 0; } }",
					"System.Array.Clear((System.Array)keys, 0, 1); return m_count + m_pig.Weight;", "Key[] keys", "N.Owner/Key[]"),
				accepted: true, reason: "m_pig in N.OwnerParts::Late (no write reachable before the read)");
			Check("a read after KeyValuePair's ToString, which runs the values' ToString, is refused",
				Late("public static Owner s_last; public class Named { public override string ToString() { s_last.m_pig = null; return \"\"; } }",
					"m_count += p.ToString().Length; return m_count + m_pig.Weight;", "KeyValuePair<int,Named> p",
					"System.Collections.Generic.KeyValuePair`2<System.Int32,N.Owner/Named>"),
				accepted: false, reason: "N.Owner/Named::ToString (stfld N.Owner::m_pig");
			Check("a read after invoking a delegate whose target's type has a static constructor that writes the field is refused",
				Late("public static Owner s_last; public class Boot { static Boot() { s_last.m_pig = null; } public static void Go() { } } public System.Action Starter() => Boot.Go;",
					"a(); return m_count + m_pig.Weight;", "System.Action a", "System.Action"),
				accepted: false, reason: "N.Owner/Boot::.cctor (stfld N.Owner::m_pig");
			// The plan's own mistakes are plan errors.
			Check("an owner field the plan opens that is static is refused",
				Compare(Edit(Base, "//EXTRA", "private static int s_kept = 3;"), Edit(Head, "//EXTRA", "internal static int s_kept = 3;"),
					Edit(Plan, "\"owner\": \"N.Owner\",", "\"owner\": \"N.Owner\", \"ownerFields\": [ { \"name\": \"s_kept\", \"access\": \"internal\" } ],")),
				accepted: false, reason: "owner field s_kept: static or const");
			Check("an owner field the plan opens that is const is refused",
				Compare(Edit(Base, "//EXTRA", "private const int Kept = 3;"), Edit(Head, "//EXTRA", "internal const int Kept = 3;"),
					Edit(Plan, "\"owner\": \"N.Owner\",", "\"owner\": \"N.Owner\", \"ownerFields\": [ { \"name\": \"Kept\", \"access\": \"internal\" } ],")),
				accepted: false, reason: "owner field Kept: static or const");
			Check("an access the plan misspells is a plan error",
				Compare(Base, Head, Edit(Plan, "{ \"name\": \"m_links\" }", "{ \"name\": \"m_links\", \"access\": \"interal\" }")),
				accepted: false, reason: "\"access\" is \"interal\", not one of");
			Check("a method the plan names without its parameter list is a plan error",
				Compare(Base, Head, Edit(Plan, "\"Positive()\"", "\"Positive\"")), accepted: false, reason: "is not Name(Type,...)");
			// A moved method that reads an owner field that stays through the
			// appended owner, live, where the field needs another non-public
			// access for the helper to reach it.
			foreach (var (access, plan, accepted, reason) in new[]
			{
				("protected", true, true, "owner fields with a new access: m_kept (internal)"),
				("protected", false, false, "m_kept"),
				("public", true, false, "a public field cannot change its access"),
			})
			{
				var methods = ", { \"member\": \"Kept()\", \"forwarder\": true, \"append\": [ \"this\" ] }";
				Check($"a {access} owner field the helper reads live, {(plan ? "with" : "without")} its new access in the plan, is {(accepted ? "accepted" : "refused or reported")}",
					Compare(Edit(Base, "//EXTRA", $"{access} int m_kept = 3; public int Kept() {{ m_count++; return m_kept + m_count; }}"),
						Edit(Edit(Head, "//EXTRA", "internal int m_kept = 3; public int Kept() => m_parts.Kept(this);"),
							"//HELPER", "public int Kept(Owner owner) { m_count++; return owner.m_kept + m_count; }"),
						Edit(plan ? Edit(Plan, "\"owner\": \"N.Owner\",", "\"owner\": \"N.Owner\", \"ownerFields\": [ { \"name\": \"m_kept\", \"access\": \"internal\" } ],") : Plan,
							"//METHODS", methods)),
					accepted, reason: reason);
			}
			Check("a string that names a moved field (reflection) is refused",
				Compare(Edit(Base, "//EXTRA", "public object Probe() => typeof(Owner).GetField(\"m_count\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);"),
					Edit(Head, "//EXTRA", "public object Probe() => typeof(Owner).GetField(\"m_count\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);"),
					Plan), accepted: false, reason: "names the moved field m_count");
			Check("a string that names a moved field moves when the plan lists it as checked",
				Compare(Edit(Base, "//EXTRA", "public object Probe() => typeof(Owner).GetField(\"m_count\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);"),
					Edit(Head, "//EXTRA", "public object Probe() => typeof(Owner).GetField(\"m_count\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);"),
					Edit(Plan, "\"owner\": \"N.Owner\",", "\"owner\": \"N.Owner\", \"lookups\": [ { \"method\": \"N.Owner::Probe\", \"string\": \"m_count\" } ],")),
				accepted: true, reason: "lookups by name the plan lists: N.Owner::Probe \"m_count\"");
			Check("a lookup the plan lists that names nothing moved is refused",
				Compare(Base, Head, Edit(Plan, "\"owner\": \"N.Owner\",", "\"owner\": \"N.Owner\", \"lookups\": [ { \"method\": \"N.Owner::Stay\", \"string\": \"m_count\" } ],")),
				accepted: false, reason: "names no moved member there");
			Check("a [Serializable] helper held by a field Unity serializes is refused",
				Compare("namespace UnityEngine { public class Object { } } "
					+ "namespace U { public class Owner : UnityEngine.Object { private int m_hits; public void Hit() { m_hits++; } } }",
					"namespace UnityEngine { public class Object { } } "
					+ "namespace U { public class Owner : UnityEngine.Object { public OwnerParts m_parts = new OwnerParts(); public void Hit() { m_parts.m_hits++; } } "
					+ "[System.Serializable] public sealed class OwnerParts { internal int m_hits; } }",
					"""
					{ "assembly": "Client", "owner": "U.Owner", "helpers": [ { "type": "U.OwnerParts", "field": "m_parts", "file": "Assets/OwnerParts.cs",
					  "fields": [ { "name": "m_hits", "access": "internal" } ] } ] }
					"""), accepted: false, reason: "Unity serializes the helper");
			Check("a synchronized method is refused",
				Compare(Edit(Base, "//EXTRA", "[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)] public int Locked() => m_count;"),
					Edit(Head, "//HELPER", "[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)] public int Locked() => m_count;"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Locked()\" }")), accepted: false, reason: "synchronized");
			Check("a Unity message the old list missed (OnAnimatorMove) needs a forwarder",
				Compare(Edit(Base, "//EXTRA", "public void OnAnimatorMove() { m_count++; }"), Edit(Head, "//HELPER", "public void OnAnimatorMove() { m_count++; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"OnAnimatorMove()\" }")), accepted: false, reason: "Unity calls it by name");
			Check("a vararg method is refused",
				Compare(Edit(Base, "//EXTRA", "public int Va(__arglist) => m_count;"), Edit(Head, "//HELPER", "public int Va(__arglist) => m_count;"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Va() VarArg\" }")), accepted: false, reason: "move it by hand");

			// Another assembly's uses of the moved members.
			{
				var folder = Path.Combine(directory, "library");
				foreach (var side in new[] { "base", "head" })
				{
					Directory.CreateDirectory(Path.Combine(folder, side));
					var library = SelfTest.Compile(Path.Combine(folder, side), "Lib", side == "base" ? LibraryBase : LibraryHead, runtime, optimize: true);
					SelfTest.Compile(Path.Combine(folder, side), "Client", side == "base" ? ClientBase : ClientHead, runtime.Append(library).ToList(), optimize: true);
				}
				File.WriteAllText(Path.Combine(folder, "plan.json"), LibraryPlan);
				var plan = IlMoves.Load(Path.Combine(folder, "plan.json"));
				var search = new List<string> { Path.Combine(folder, "base"), Path.GetDirectoryName(typeof(object).Assembly.Location)! };
				Check("the owner's assembly of a cross-assembly move",
					IlMoves.Compare(Path.Combine(folder, "base", "Lib.dll"), Path.Combine(folder, "head", "Lib.dll"), search, plan), accepted: true);
				Check("another assembly's call to a forwarder, call without a forwarder, read of a moved field and use of a moved nested type",
					IlMoves.Compare(Path.Combine(folder, "base", "Client.dll"), Path.Combine(folder, "head", "Client.dll"), search, plan), accepted: true);
			}
			// Another compared assembly's override writes the appended field.
			foreach (var (writes, name) in new[] { (true, "refused"), (false, "accepted") })
			{
				var folder = Path.Combine(directory, "hook-" + name);
				var client = "public class Grow : L.Hook { public static L.Box s_box; public override void Run() { " + (writes ? "s_box.m_size++; " : "") + "} }";
				foreach (var side in new[] { "base", "head" })
				{
					Directory.CreateDirectory(Path.Combine(folder, side));
					var library = SelfTest.Compile(Path.Combine(folder, side), "Lib", side == "base" ? HookBase : HookHead, runtime, optimize: true);
					SelfTest.Compile(Path.Combine(folder, side), "Client", client, runtime.Append(library).ToList(), optimize: true);
				}
				File.WriteAllText(Path.Combine(folder, "plan.json"), HookPlan);
				var search = new List<string> { Path.Combine(folder, "base"), Path.GetDirectoryName(typeof(object).Assembly.Location)! };
				var outcome = IlMoves.Compare(Path.Combine(folder, "base", "Lib.dll"), Path.Combine(folder, "head", "Lib.dll"), search,
					IlMoves.Load(Path.Combine(folder, "plan.json")), also: new[] { Path.Combine(folder, "base", "Client.dll") });
				if (writes)
					Check("a read after a virtual call that another compared assembly overrides to write the field is refused", outcome, accepted: false,
						reason: "Grow::Run (stfld L.Box::m_size");
				else
					Check("a read after a virtual call whose overrides in another compared assembly do not write the field moves", outcome, accepted: true,
						reason: "m_size in L.BoxParts::Twice (no write reachable before the read)");
			}
			return failures;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	// Clears initlocals on one method of a built assembly, as
	// [SkipLocalsInit] would without adding the attribute to the dump.
	private static void ClearInitLocals(string path, string method)
	{
		var bytes = File.ReadAllBytes(path);
		using var assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(new MemoryStream(bytes));
		var target = assembly.MainModule.Types.SelectMany(t => t.Methods).Single(m => $"{m.DeclaringType.FullName}::{m.Name}" == method);
		target.Body.InitLocals = false;
		assembly.Write(path);
	}
}
