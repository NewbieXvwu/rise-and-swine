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

			const string staticPlan = """
				{ "assembly": "Client", "owner": "Old", "helpers": [
				  { "type": "Scene", "file": "Assets/Scene.cs", "statics": [
				    { "kind": "field", "old": "cache", "new": "saved", "access": "private" },
				    { "kind": "property", "old": "current", "new": "Current" },
				    { "kind": "method", "old": "Find", "new": "Lookup" } ] } ] }
				""";
			const string staticBase = """
				public class Old {
					internal static object cache;
					public static object current { get { if (cache == null) cache = Find(); return cache; } }
					public static object Find() => new object();
					public object Use() => current;
				}
				""";
			const string staticHead = """
				public class Old { public object Use() => Scene.Current; }
				public static class Scene {
					private static object saved;
					public static object Current { get { if (saved == null) saved = Lookup(); return saved; } }
					public static object Lookup() => new object();
				}
				""";
			Check("static cache, property, method and caller", Compare(staticBase, staticHead, staticPlan), true);
			var deletion = Edit(staticPlan, "\"helpers\"", "\"delete\":[\"M:Old.Ping()\"], \"helpers\"");
			var ping = Edit(staticBase, "internal static", "public static int Ping() => 42; internal static");
			Check("unused static method", Compare(ping, staticHead, deletion), true);
			foreach (var expression in new[] { "typeof(Old).GetMethod(\"Ping\").Invoke(null,null)", "\"Ping`1\"" })
			{
				var probe = "class R { object Run() => " + expression + "; }";
				Check(expression, Compare(ping + probe, staticHead + probe, deletion), false, "names the moved method");
			}
			var chained = Edit(ping, "internal static", "static int Caller() => Ping(); internal static");
			Check("another deleted method calls Ping", Compare(chained, staticHead,
				Edit(deletion, "\"M:Old.Ping()\"", "\"M:Old.Caller()\",\"M:Old.Ping()\"")), false, "still used");
			foreach (var messageName in new[] { "Update", "OnEnable" })
			{
				string Component(string source) => Edit(source, "class Old", "class Old : UnityEngine.MonoBehaviour")
					+ "namespace UnityEngine { public class MonoBehaviour : Object {} }";
				Check("delete " + messageName, Compare(Component(Edit(ping, "static int Ping() => 42;", "void " + messageName + "() { cache = new object(); }")),
					Component(staticHead), Edit(deletion, "Ping", messageName), engine: true), false, "Unity message");
			}
			Check("virtual deletion", Compare(Edit(ping, "static int Ping", "virtual int Ping"), staticHead, deletion), false, "ordinary static");
			// The delete model takes the documentation IDs MoveStatics resolves:
			// M: with or without parameter list, F:, P:, E: and generic methods.
			IlMoves.Outcome Delete(string member, string id, string? use = null, bool inHead = false)
			{
				var before = Edit(staticBase, "internal static object cache;", "internal static object cache; " + member);
				if (use != null)
					before = Edit(before, "public object Use() => current;", "public object Use() => current; " + use);
				var after = inHead
					? Edit(staticHead, "public class Old { public object Use() => Scene.Current; }",
						"public class Old { public object Use() => Scene.Current; " + member + " }")
					: staticHead;
				return Compare(before, after, Edit(staticPlan, "\"helpers\"", "\"delete\":[\"" + id + "\"], \"helpers\""));
			}
			Check("delete a parameterless method named without parentheses", Delete("public static int Dead() => 3;", "M:Old.Dead"), true);
			Check("delete a parameterless method named with empty parentheses", Delete("public static int Dead() => 3;", "M:Old.Dead()"), true);
			Check("delete a static field", Delete("public static int Counter;", "F:Old.Counter"), true);
			Check("delete a static property", Delete("public static int Number { get; set; }", "P:Old.Number"), true);
			Check("delete a static event", Delete("public static event System.Action Changed;", "E:Old.Changed"), true);
			Check("delete a generic method", Delete("public static T Echo<T>(T value) => value;", "M:Old.Echo``1(``0)"), true);
			Check("delete a parameterless generic method", Delete("public static T Produce<T>() => default;", "M:Old.Produce``1"), true);
			Check("a deleted static field still read", Delete("public static int Counter;", "F:Old.Counter", use: "public int Read() => Counter;"), false, "still used");
			Check("a deleted static property still read", Delete("public static int Number { get; set; }", "P:Old.Number", use: "public int Read() => Number;"), false, "still used");
			Check("a deleted method still called", Delete("public static int Dead() => 3;", "M:Old.Dead", use: "public int Call() => Dead();"), false, "still used");
			Check("a deleted generic method still called", Delete("public static T Echo<T>(T value) => value;", "M:Old.Echo``1(``0)", use: "public int Call() => Echo(1);"), false, "still used");
			Check("a deleted event still raised", Delete("public static event System.Action Changed;", "E:Old.Changed", use: "public void Fire() => Changed?.Invoke();"), false, "still used");
			Check("a deleted field the head keeps", Delete("public static int Counter;", "F:Old.Counter", inHead: true), false, "the head still has it");
			Check("a deleted method the head keeps", Delete("public static int Dead() => 3;", "M:Old.Dead", inHead: true), false, "the head still has it");
			Check("a deleted member that does not exist", Delete("public static int Dead() => 3;", "M:Old.Missing"), false, "not in the base");
			Check("a deleted member of another owner", Compare(staticBase, staticHead,
				Edit(staticPlan, "\"helpers\"", "\"delete\":[\"M:Other.Dead\"], \"helpers\"")), false, "is not a member of Old");
			Check("a type documentation ID", Compare(staticBase, staticHead,
				Edit(staticPlan, "\"helpers\"", "\"delete\":[\"T:Old\"], \"helpers\"")), false, "member documentation ID");
			Check("a field documentation ID with a parameter list", Compare(staticBase, staticHead,
				Edit(staticPlan, "\"helpers\"", "\"delete\":[\"F:Old.Counter()\"], \"helpers\"")), false, "has a parameter list");
			var optional = Edit(staticPlan, "\"helpers\"", "\"moves\":[], \"newTypes\":[], \"helpers\"");
			Check("generator keys", Compare(staticBase, staticHead, optional), true);
			Check("empty moves with changed body", Compare(staticBase, Edit(staticHead, "new object()", "null"), optional), false, Different);
			Check("empty newTypes with extra field", Compare(staticBase, Edit(staticHead, "object saved", "object extra, saved"), optional), false, Different);
			var editor = Edit(optional, "\"old\": \"Find\"", "\"editorOnly\": true, \"old\": \"Find\"");
			Check("Editor body", Compare(staticBase, Edit(staticHead, "new object()", "null"), editor), false, Different);
			var noFind = Edit(Edit(staticBase, "public static object Find() => new object();", ""), "Find()", "null");
			var noLookup = Edit(Edit(staticHead, "public static object Lookup() => new object();", ""), "Lookup()", "null");
			Check("player omission", Compare(noFind, noLookup, editor), true);
			Check("head-only Editor hook", Compare(noFind, staticHead, editor), false, "only one revision");
			Check("base-only Editor hook", Compare(staticBase, noLookup, editor), false, "only one revision");
			const string genericPlan = """
				{ "assembly":"Client", "owner":"Old", "helpers":[{"type":"Scene","file":"Assets/Scene.cs",
				  "statics":[{"kind":"method","old":"Find","new":"Lookup"}]}] }
				""";
			const string genericBase = "public class Old { public static T Find<T>(T x) => x; }";
			const string genericHead = "public class Old {} public static class Scene { public static T Lookup<T>(T x) => x; }";
			const string reader = "class R { string F() => \"Find`1\"; }";
			Check("generic string", Compare(genericBase + reader, genericHead + reader, genericPlan), false, "names the moved method");
			Check("qualified generic string", Compare(genericBase + Edit(reader, "Find", "Outer`1+Find"), genericHead, genericPlan), false, "names the moved method");
			Check("nested generic type string", Compare(Base + Edit(reader, "Find", "N.Owner+Link"), Head, Plan), false, "names the moved nested type");
			Check("misspelled generic update", Compare(genericBase + reader, genericHead + Edit(reader, "Find", "Lokup"), genericPlan), false, "names the moved method");
			Check("old name in head", Compare(genericBase, genericHead + reader, genericPlan), false, "(head)");
			const string reflect = """
				class R { object F() => typeof(Old).GetField("cache", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static); }
				""";
			Check("stale reflection owner", Compare(staticBase + reflect, staticHead + Edit(reflect, "cache", "saved"), staticPlan), false, "names the moved field");
			var ignoreCase = Edit(Edit(reflect, "cache", "CACHE"), "BindingFlags.Static", "BindingFlags.Static | System.Reflection.BindingFlags.IgnoreCase");
			Check("case-insensitive field lookup", Compare(staticBase + ignoreCase, staticHead + ignoreCase, staticPlan), false, "BindingFlags.IgnoreCase");
			const string tag = "class R { bool F(string tag) => tag == \"MainCamera\"; }";
			Check("Unity tag", Compare(Edit(staticBase, "current", "mainCamera") + tag, staticHead + tag,
				Edit(staticPlan, "current", "mainCamera")), true);
			const string fields = "class R { object F(object obj) => obj.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public); }";
			Check("instance enumeration", Compare(staticBase + fields, staticHead + fields, staticPlan), true);
			var derived = Edit(Edit(fields, "class R", "class R : Old"), "obj.GetType()", "typeof(R)");
			Check("derived type token", Compare(staticBase + derived, staticHead + derived, staticPlan), false, "reflection on the declaring type");
			var unrelated = Edit(fields, "obj.GetType()", "typeof(R)");
			Check("unrelated token", Compare(staticBase + unrelated, staticHead + unrelated, staticPlan), true);
			var flattened = Edit(fields, "BindingFlags.Instance", "BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy");
			Check("flattened statics", Compare(staticBase + flattened, staticHead + flattened, staticPlan), false, "reflection on the declaring type");
			const string variable = "class R { object F(System.Type t, System.Reflection.BindingFlags flags) => t.GetField(\"CACHE\", flags); }";
			Check("variable flags", Compare(staticBase + variable, staticHead + variable, staticPlan), false, "non-constant BindingFlags");
			Check("static lookup exception", Compare(staticBase, staticHead, Edit(staticPlan, "\"helpers\"", "\"lookups\": [], \"helpers\"")),
				false, "static moves do not allow lookups");
			const string client = "class R { object F() => typeof(Old).GetMethods(); }";
			Check("client enumeration", Compare(staticBase + client, staticHead + client, staticPlan), false, "reflection on the declaring type");
			const string instance = "class R { object F(Old value) => value.GetType().GetMembers(); }";
			Check("client runtime type", Compare(staticBase + instance, staticHead + instance, staticPlan), false, "reflection on the declaring type");
			const string callback = "class R { object F() => new System.Func<object>(Old.Find).Method.DeclaringType; }";
			Check("static delegate", Compare(staticBase + callback, staticHead + Edit(callback, "Old.Find", "Scene.Lookup"), staticPlan), false, "delegate");
			const string escape = """
				class R { object F(int Find) { var e = new System.ArgumentException("bad", nameof(Find)); return typeof(Old).GetMethod(e.ParamName); } }
				""";
			Check("escaped exception parameter", Compare(genericBase + escape, genericHead + escape, genericPlan), false, "names the moved method");
			foreach (var expression in new[] { "System.Reflection.MethodBase.GetCurrentMethod()", "typeof(Old).GetMethods()",
				"typeof(Old).GetFields()", "typeof(Old).GetProperties()", "typeof(Old).GetMembers()", "typeof(Old).GetMember(\"*\")",
				"System.Reflection.RuntimeReflectionExtensions.GetRuntimeMethods(typeof(Old))",
				"System.Reflection.IntrospectionExtensions.GetTypeInfo(typeof(Old)).DeclaredMethods" })
				Check(expression, Compare(Edit(staticBase, "new object()", expression), Edit(staticHead, "new object()", expression), staticPlan),
					false, "reflection on the declaring type");
			const string typeInfoCast = """
				class R { object F() => ((System.Reflection.TypeInfo)typeof(Old)).DeclaredMethods; }
				""";
			Check("TypeInfo cast token", Compare(staticBase + typeInfoCast, staticHead + typeInfoCast, staticPlan), false, "reflection on the declaring type");
			const string typeInfoAs = """
				class R { object F() { var info = typeof(Old) as System.Reflection.TypeInfo; return info.DeclaredFields; } }
				""";
			Check("TypeInfo as token", Compare(staticBase + typeInfoAs, staticHead + typeInfoAs, staticPlan), false, "reflection on the declaring type");
			const string reflectCast = """
				class R { object F() => ((System.Reflection.IReflect)typeof(Old)).GetMethods(
					System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public); }
				""";
			Check("IReflect cast token", Compare(staticBase + reflectCast, staticHead + reflectCast, staticPlan), false, "reflection on the declaring type");
			const string reflectVariable = """
				class R { object F() { System.Reflection.IReflect r = typeof(Old); return r.GetMethods(
					System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public); } }
				""";
			Check("IReflect variable", Compare(staticBase + reflectVariable, staticHead + reflectVariable, staticPlan), false, "reflection on the declaring type");
			const string reflectable = """
				class R { object F() => ((System.Reflection.IReflectableType)typeof(Old)).GetTypeInfo().DeclaredMethods; }
				""";
			Check("IReflectableType token", Compare(staticBase + reflectable, staticHead + reflectable, staticPlan), false, "reflection on the declaring type");
			const string genericToken = """
				class R { public object F<T>() { var t = typeof(T); return t.GetFields(
					System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy | System.Reflection.BindingFlags.Public); } }
				class C { object G() => new R().F<Old>(); }
				""";
			Check("generic type token", Compare(staticBase + genericToken, staticHead + genericToken, staticPlan), false, "reflection on the declaring type");
			const string genericStatic = """
				class R { object F<T>() { var t = typeof(T); return t.GetFields(
					System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public); } }
				""";
			Check("generic type token without flattening", Compare(staticBase + genericStatic, staticHead + genericStatic, staticPlan),
				false, "reflection on the declaring type");
			const string existingScene = "public class Scene { public int Value; } public class Derived : Scene { }";
			const string derivedTarget = """
				class R { object F() => typeof(Derived).GetMethods(
					System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy | System.Reflection.BindingFlags.Public); }
				""";
			Check("derived move target token", Compare(staticBase + existingScene + derivedTarget,
				Edit(staticHead, "static class Scene {", "class Scene { public int Value;") + "public class Derived : Scene { }" + derivedTarget,
				Edit(staticPlan, "\"file\": \"Assets/Scene.cs\", ", "")), false, "reflection on the declaring type");
			// A System.Type value from a parameter is the documented one-hop
			// boundary, not a token the proof can follow.
			const string typeReceiver = """
				class R { object F(System.Type type) => type.GetFields(
					System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public); }
				""";
			Check("Type-typed receiver boundary", Compare(staticBase + typeReceiver, staticHead + typeReceiver, staticPlan), true);
			foreach (var metadata in new[] { "[System.Obsolete(\"Find\")] class R {}", "class R { void F(string arg = \"Find\") {} }" })
				Check("metadata " + metadata, Compare(genericBase + metadata, genericHead + metadata, genericPlan), false, "names the moved method");
			const string message = "class R { void F(int Find) => throw new System.ArgumentException(nameof(Find)); }";
			Check("exception message", Compare(genericBase + message, genericHead + message, genericPlan), false, "names the moved method");
			foreach (var body in new[] { "System.Func<int> Find() => () => 1;", "System.Collections.Generic.IEnumerable<int> Find() { yield return 1; }",
				"int Find() { int Local() => 1; return Local(); }" })
				Check(body, Compare("class Old { static " + body + " }", "class Old {} static class Scene { static " + Edit(body, "Find", "Lookup") + " }",
					genericPlan), false, "compiler-generated Old");
			Check("struct owner", Compare(Edit(genericBase, "class", "struct"), Edit(genericHead, "class Old", "struct Old"), genericPlan), false, "value type");
			Check("missing owner", Compare("", genericHead, genericPlan), false, "Old: not in the base");
			Check("new target attribute", Compare(genericBase, Edit(genericHead, "public static class", "[System.Obsolete] public static class"), genericPlan), false, Different);
			Check("non-static new target", Compare(genericBase, Edit(genericHead, "static class", "sealed class"), genericPlan), false, "static class");
			Check("static property on an existing class", Compare(staticBase + "public class Scene { public int Value; }",
				Edit(staticHead, "static class Scene {", "class Scene { public int Value;"), Edit(staticPlan, "\"file\": \"Assets/Scene.cs\", ", "")), true);
			Check("edited static body", Compare(staticBase, Edit(staticHead, "new object()", "null"), staticPlan), false, Different);
			Check("edited static caller", Compare(staticBase, Edit(staticHead, "Scene.Current", "Scene.Lookup()"), staticPlan), false, Different);
			Check("inaccessible cache", Compare(Edit(staticBase, "=> current", "=> cache"), staticHead, staticPlan), false, "access");
			Check("static reflection", Compare(staticBase + "class R { object F() => typeof(Old).GetProperty(\"current\"); }",
				staticHead, staticPlan), false, "names the moved property");
			Check("static interface implementation", Compare("interface I { static abstract object Find(); } " +
				Edit(staticBase, "class Old", "class Old : I"), staticHead, staticPlan), false, "interface implementation");
			Check("static abstract interface member", Compare("interface Old { static abstract object Find(); }", staticHead, staticPlan), false, "interface");
			Check("static virtual interface member", Compare("interface Old { static virtual object Find() => null; }", staticHead, staticPlan), false, "interface");
			const string initPlan = """
				{ "assembly": "Client", "owner": "Old", "helpers": [
				  { "type": "Scene", "file": "Assets/Scene.cs", "statics": [
				    { "kind": "field", "old": "a", "new": "x" }, { "kind": "field", "old": "b", "new": "y" } ] } ] }
				""";
			const string initBase = "class Old { public static int a = 1, b = 2; }";
			const string initHead = "class Old {} static class Scene { public static int x = 1, y = 2; }";
			Check("static initializers", Compare(initBase, initHead, initPlan), true);
			foreach (var integer in new[] { "long", "ulong" })
				Check(integer, Compare(Edit(Edit(initBase, "int", integer), "= 2", "= 5000000000"),
					Edit(Edit(initHead, "int", integer), "= 2", "= 5000000000"), initPlan), true);
			var twoTargets = Edit(initPlan, "}, { \"kind\": \"field\", \"old\": \"b\"", """
				}]}, {"type":"Other","file":"Assets/Other.cs","statics":[{"kind":"field","old":"b"
				""");
			Check("reverse target order", Compare("class Old { public static int a,b; } class C {}",
				"class Old {} static class Other { public static int y; } static class Scene { public static int x; } class C {}", twoTargets), true);
			var splitPlan = Edit(twoTargets, "\"helpers\"", "\"resets\":[{\"old\":\"Reset\",\"targets\":[\"Scene\",\"Other\"]}],\"helpers\"");
			const string attr = "class RuntimeInitializeOnLoadMethodAttribute : System.Attribute {}";
			const string resetBase = attr + "class Old { public static object a,b; [RuntimeInitializeOnLoadMethod] static void Reset() { a=null; b=null; } }";
			const string resetHead = attr + "class Old {} static class Scene { public static object x; [RuntimeInitializeOnLoadMethod] static void Reset() { x=null; } }"
				+ "static class Other { public static object y; [RuntimeInitializeOnLoadMethod] static void Reset() { y=null; } }";
			Check("split reset", Compare(resetBase, resetHead, splitPlan), true);
			Check("missing reset store", Compare(resetBase, Edit(resetHead, "y=null;", ""), splitPlan), false);
			Check("extra reset work", Compare(resetBase, Edit(resetHead, "x=null;", "x=null; System.GC.Collect();"), splitPlan), false);
			const string loadType = "enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad } "
				+ "class RuntimeInitializeOnLoadMethodAttribute : System.Attribute { public RuntimeInitializeOnLoadMethodAttribute() {} "
				+ "public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) {} }";
			var otherLoadBase = loadType + "class Old { public static object a,b; [RuntimeInitializeOnLoadMethod] static void Reset() { a=null; b=null; } }";
			var otherLoadHead = loadType + "class Old {} static class Scene { public static object x; [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)] static void Reset() { x=null; } }"
				+ "static class Other { public static object y; [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)] static void Reset() { y=null; } }";
			Check("a split reset with another load type", Compare(otherLoadBase, otherLoadHead, splitPlan), false, "load type");
			var sameLoadBase = loadType + "class Old { public static object a,b; [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Reset() { a=null; b=null; } }";
			var sameLoadHead = loadType + "class Old {} static class Scene { public static object x; [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Reset() { x=null; } }"
				+ "static class Other { public static object y; [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Reset() { y=null; } }";
			Check("a split reset keeps the same explicit load type", Compare(sameLoadBase, sameLoadHead, splitPlan), true);
			const string resetProbe = "class R { bool Run() => typeof(Old).GetMethod(\"Reset\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!=null; }";
			Check("old reset lookup", Compare(resetBase + resetProbe, resetHead + resetProbe, splitPlan), false, "names the moved method");
			const string typeProbe = "class R { object Run() => System.Type.GetType(\"Old\").GetMethods(); }";
			Check("old reset type lookup", Compare(resetBase + typeProbe, resetHead + typeProbe, splitPlan), false, "reset owner");
			Check("target enumeration", Compare(resetBase, resetHead + Edit(client, "Old", "Other"), splitPlan), false, "reflection on the declaring type");
			string Table(params string[] rows) => $$"""
				class UnitySourceGeneratedAssemblyMonoScriptTypes_v1 {
					struct Data { public byte[] FilePathsData, TypesData; public int TotalFiles, TotalTypes; }
					static Data Get() => new Data {
						FilePathsData = new byte[] { {{SelfTest.Table(rows, true)}} },
						TypesData = new byte[] { {{SelfTest.Table(rows, false)}} },
						TotalFiles = {{rows.Length}}, TotalTypes = {{rows.Length}}
					};
				}
				""";
			const string row = "Assets/Old.cs||Old";
			Check("new MonoScript row", Compare(genericBase + Table(row), genericHead + Table(row, "Assets/Scene.cs||Scene"), genericPlan), true);
			Check("wrong MonoScript row", Compare(genericBase + Table(row), genericHead + Table(row, "Assets/Scene.cs||Other"), genericPlan), false, Different);
			{
				var folder = Path.Combine(directory, "generic-library");
				var before = Path.Combine(folder, "base");
				var after = Path.Combine(folder, "head");
				Directory.CreateDirectory(before);
				Directory.CreateDirectory(after);
				var oldLib = SelfTest.Compile(before, "Lib", genericBase, runtime, optimize: true);
				var newLib = SelfTest.Compile(after, "Lib", genericHead, runtime, optimize: true);
				SelfTest.Compile(before, "Client", "class C { int F() => Old.Find(1); }", runtime.Append(oldLib).ToList(), optimize: true);
				SelfTest.Compile(after, "Client", "class C { int F() => Scene.Lookup(1); }", runtime.Append(newLib).ToList(), optimize: true);
				var oldClient = Path.Combine(before, "Client.dll");
				var newClient = Path.Combine(after, "Client.dll");
				var file = Path.Combine(folder, "plan.json");
				File.WriteAllText(file, Edit(genericPlan, "Client", "Lib"));
				var search = new List<string> { before, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
				Check("external generic call", IlMoves.Compare(oldClient, newClient, search, IlMoves.Load(file)), true, "1 uses");
				Check("stale external generic call", IlMoves.Compare(oldClient, oldClient, search, IlMoves.Load(file)), false, Different);
			}
			Check("reordered static initializers", Compare(initBase, Edit(initHead, "x = 1, y = 2", "y = 2, x = 1"), initPlan), false, Different);
			Check("other static work", Compare(Edit(initBase, "b = 2", "b = 2, c = 3"), initHead, initPlan), false, "other work");
			Check("explicit source constructor", Compare(Edit(initBase, "class Old {", "class Old { static Old() {}"), initHead, initPlan), false, "beforefieldinit");
			Check("explicit target constructor", Compare(initBase, Edit(initHead, "Scene {", "Scene { static Scene() {}"), initPlan), false, "beforefieldinit");
			{
				var folder = Path.Combine(directory, "static-library");
				foreach (var side in new[] { "base", "head" })
				{
					var path = Path.Combine(folder, side);
					Directory.CreateDirectory(path);
					var lib = SelfTest.Compile(path, "Lib", side == "base" ? staticBase : staticHead, runtime, optimize: true);
					var call = side == "base" ? "Old.current ?? Old.Find()" : "Scene.Current ?? Scene.Lookup()";
					SelfTest.Compile(path, "Client", $"class C {{ object Read() => {call}; }}", runtime.Append(lib).ToList(), optimize: true);
				}
				File.WriteAllText(Path.Combine(folder, "plan.json"), Edit(staticPlan, "Client", "Lib"));
				Check("external static calls", IlMoves.Compare(Path.Combine(folder, "base", "Client.dll"), Path.Combine(folder, "head", "Client.dll"),
					new() { Path.Combine(folder, "base"), Path.GetDirectoryName(typeof(object).Assembly.Location)! }, IlMoves.Load(Path.Combine(folder, "plan.json"))), true);
			}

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
			// The same read made live: the helper is given the owner and reads
			// owner.m_pig where the original read this.m_pig, so whatever the
			// call wrote is what it reads.
			Check("a read after a call that writes the field, made live through the appended owner, moves",
				Compare(Edit(Base, "//EXTRA", "public void Bump() { m_pig = new Part(); } public int Late() { Bump(); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public void Bump() { m_pig = new Part(); } public int Late() => m_parts.Late(this);"),
						"//HELPER", "public int Late(Owner owner) { owner.Bump(); return m_count + owner.m_pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"this\" ] }")),
				accepted: true);
			Check("a live read moved before the call is reported",
				Compare(Edit(Base, "//EXTRA", "public void Bump() { m_pig = new Part(); } public int Late() { Bump(); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public void Bump() { m_pig = new Part(); } public int Late() => m_parts.Late(this);"),
						"//HELPER", "public int Late(Owner owner) { var pig = owner.m_pig; owner.Bump(); return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"this\" ] }")),
				accepted: false, reason: Different);
			Check("a live read made twice is reported",
				Compare(Edit(Base, "//EXTRA", "public void Bump() { m_pig = new Part(); } public int Late() { Bump(); return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public void Bump() { m_pig = new Part(); } public int Late() => m_parts.Late(this);"),
						"//HELPER", "public int Late(Owner owner) { owner.Bump(); return owner.m_pig == null ? 0 : m_count + owner.m_pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"this\" ] }")),
				accepted: false, reason: Different);
			// The owner's call passes the field after its arguments, right
			// before the call: a head that reads it before an argument that
			// runs code is another order.
			foreach (var (call, accepted) in new[] { ("=> m_parts.Late(Seed(), m_pig);", true), ("{ var pig = m_pig; return m_parts.Late(Seed(), pig); }", false) })
			{
				Check($"the owner's call {(accepted ? "reading the appended field after its arguments moves" : "reading the appended field before an argument that runs code is reported")}",
					Compare(Edit(Base, "//EXTRA", "public int Seed() => 1; public int Late(int k) => k + m_pig.Weight; public int Caller() => Late(Seed());"),
						Edit(Edit(Head, "//EXTRA", "public int Seed() => 1; public int Late(int k) => m_parts.Late(k, m_pig); "
							+ $"public int Caller() {call}"),
							"//HELPER", "public int Late(int k, Part pig) => k + pig.Weight;"),
						Edit(Plan, "//METHODS", ", { \"member\": \"Late(System.Int32)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
					accepted, reason: accepted ? null : Different);
			}

			// The structural rule (after four soundness reviews of the writer
			// reachability that came before it): an appended field is read as
			// the parameter only where no path from the entry passes an
			// instruction that may run code or store. What a call runs is not
			// followed. Every hole a review found in writer reachability is a
			// call before the read, and is refused there.
			const string lateAppend = ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }";
			// Moves Late() (base body `body` and a read of m_pig, head body the
			// same with `pig` for this's `m_pig`) with `extra` on the owner;
			// the helper names the owner's nested types as `Owner.X`.
			IlMoves.Outcome Late(string extra, string body, string parameters = "", string key = "", bool engine = false)
			{
				var helperParameters = System.Text.RegularExpressions.Regex.Replace(parameters, @"\b(Key|Named|Hook|IRun|Bag|Spy|Pair|Tagged|Oops)\b", "Owner.$1");
				// Every parameter's name is its last word (type arguments are written without spaces).
				var arguments = parameters.Length == 0 ? "" : string.Join(", ", parameters.Split(", ").Select(p => p.Split(' ').Last())) + ", ";
				return Compare(Edit(Base, "//EXTRA", "public static Owner s_last; " + extra + $" public int Late({parameters}) {{ {body} return m_count + m_pig.Weight; }}"),
					Edit(Edit(Head, "//EXTRA", "public static Owner s_last; " + extra + $" public int Late({parameters}) => m_parts.Late({arguments}m_pig);"),
						"//HELPER", $"public int Late({helperParameters}{(parameters.Length == 0 ? "" : ", ")}Part pig) {{ {System.Text.RegularExpressions.Regex.Replace(body, @"(?<!\.)\bm_pig\b", "pig")} return m_count + pig.Weight; }}"),
					Edit(Plan, "//METHODS", lateAppend.Replace("Late()", $"Late({key})")), engine: engine);
			}
			const string runs = ": may run other code";
			foreach (var (what, extra, body, parameters, key, reason) in new[]
			{
				// The first review and the writer reachability's own cases.
				("a call that writes the field through another method", "public static class Setter { public static void Clear() => s_last.m_pig = null; }",
					"Owner.Setter.Clear();", "", "", "N.Owner/Setter::Clear" + runs),
				("a virtual call whose override writes the field", "public class Hook { public virtual void Run() { } } public class Grab : Hook { public override void Run() { s_last.m_pig = null; } }",
					"h.Run();", "Hook h", "N.Owner/Hook", "N.Owner/Hook::Run" + runs),
				("an interface call that a base class's method implements", "public interface IRun { void Run(); } public class Plain { public void Run() { s_last.m_pig = null; } } public class Runner : Plain, IRun { }",
					"r.Run();", "IRun r", "N.Owner/IRun", "N.Owner/IRun::Run" + runs),
				("a Dictionary lookup whose key's GetHashCode writes the field",
					"public class Key { public override int GetHashCode() { s_last.m_pig = null; return 1; } public override bool Equals(object x) => x == this; }",
					"d.TryGetValue(k, out var v); m_count += v;", "Dictionary<Key,int> d, Key k",
					"System.Collections.Generic.Dictionary`2<N.Owner/Key,System.Int32>,N.Owner/Key", "TryGetValue" + runs),
				("a delegate invocation", "public void Drop() { m_pig = null; } public System.Action Dropper() => Drop;",
					"a();", "System.Action a", "System.Action", "System.Action::Invoke" + runs),
				("enumerating strings when an iterator of strings writes the field", "public IEnumerable<string> Drop() { m_pig = null; yield break; }",
					"var e = names.GetEnumerator(); while (e.MoveNext()) { var n = e.Current; m_count++; }", "IEnumerable<string> names", "System.Collections.Generic.IEnumerable`1<System.String>", "GetEnumerator" + runs),
				("LINQ's Count with a lambda from the compiler's cache", "public System.Func<string, bool> Dropper() => s => { m_pig = null; return true; };",
					"m_count += names.Count(n => n.Length > 1);", "string[] names", "System.String[]", "System.Linq.Enumerable::Count" + runs),
				// The third review.
				("an interface call that Collection<T>.Add implements and that runs an override",
					"public class Bag : System.Collections.ObjectModel.Collection<int> { protected override void InsertItem(int i, int v) { s_last.m_pig = null; base.InsertItem(i, v); } }",
					"l.Add(1);", "IList<int> l", "System.Collections.Generic.IList`1<System.Int32>", "ICollection`1<System.Int32>::Add" + runs),
				("enumerating, when an interface's default body implements GetEnumerator",
					"public interface ISeq : IEnumerable<string> { IEnumerator<string> IEnumerable<string>.GetEnumerator() { s_last.m_pig = null; return null; } "
						+ "System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => null; } public class Seq : ISeq { }",
					"var e = names.GetEnumerator(); while (e.MoveNext()) { var n = e.Current; m_count++; }", "IEnumerable<string> names", "System.Collections.Generic.IEnumerable`1<System.String>", "GetEnumerator" + runs),
				("Object.ToString that a base outside the compared assemblies overrides (StringWriter)", "public class Sink : System.IO.StringWriter { }",
					"m_count += o.ToString().Length;", "object o", "System.Object", "System.Object::ToString" + runs),
				("Array.Sort(Array), which runs the elements' CompareTo",
					"public class Key : System.IComparable { public int CompareTo(object o) { s_last.m_pig = null; return 0; } }",
					"System.Array.Sort((System.Array)keys);", "Key[] keys", "N.Owner/Key[]", "System.Array::Sort" + runs),
				("KeyValuePair's ToString, which runs the values' ToString", "public class Named { public override string ToString() { s_last.m_pig = null; return \"\"; } }",
					"m_count += p.ToString().Length;", "KeyValuePair<int,Named> p", "System.Collections.Generic.KeyValuePair`2<System.Int32,N.Owner/Named>", "ToString" + runs),
				("a delegate whose target's type has a static constructor", "public class Boot { static Boot() { s_last.m_pig = null; } public static void Go() { } } public System.Action Starter() => Boot.Go;",
					"a();", "System.Action a", "System.Action", "System.Action::Invoke" + runs),
				// The fourth review.
				("a Tuple's ToString through Object, which formats its items", "public class Named { public override string ToString() { s_last.m_pig = null; return \"\"; } }",
					"object o = t; m_count += o.ToString().Length;", "System.Tuple<Named> t", "System.Tuple`1<N.Owner/Named>", "System.Object::ToString" + runs),
				("Object.GetHashCode on a key that writes the field", "public class Key { public override int GetHashCode() { s_last.m_pig = null; return 1; } }",
					"object o = k; m_count += o.GetHashCode();", "Key k", "N.Owner/Key", "System.Object::GetHashCode" + runs),
				("Exception.ToString, which reads the virtual Message", "public class Oops : System.Exception { public override string Message { get { s_last.m_pig = null; return \"\"; } } }",
					"m_count += e.ToString().Length;", "System.Exception e", "System.Exception", "System.Object::ToString" + runs),
				("ReadOnlyCollection<T>.Count, which asks the game list it wraps",
					"public class Spy : List<int>, ICollection<int> { int ICollection<int>.Count { get { s_last.m_pig = null; return 0; } } }",
					"m_count += r.Count;", "System.Collections.ObjectModel.ReadOnlyCollection<int> r",
					"System.Collections.ObjectModel.ReadOnlyCollection`1<System.Int32>", "ReadOnlyCollection`1<System.Int32>::get_Count" + runs),
				("Collection<T>.Add behind a private new Add that hides it",
					"public class Bag : System.Collections.ObjectModel.Collection<int> { private new void Add(int v) { } "
						+ "protected override void InsertItem(int i, int v) { s_last.m_pig = null; base.InsertItem(i, v); } }",
					"b.Add(1);", "Bag b", "N.Owner/Bag", "Collection`1<System.Int32>::Add" + runs),
				("ValueType.Equals behind a private new Equals that hides it",
					"public class Key { public override bool Equals(object x) { s_last.m_pig = null; return false; } public override int GetHashCode() => 0; } "
						+ "public struct Pair { public Key K; private new bool Equals(object o) => false; }",
					"m_count += p.Equals(q) ? 1 : 0;", "Pair p, object q", "N.Owner/Pair,System.Object", "System.Object::Equals" + runs),
				// What writer reachability accepted after a call: math, a static
				// of the owner, collections of int. Calls are not followed.
				("calls that cannot write the field (math, a static of the owner, List and Dictionary of int)", "",
					"m_count += System.Math.Abs(m_count) + Twice(2); m_items.Clear(); m_map[1] = 2;", "", "", "System.Math::Abs" + runs),
				// Without calls.
				("a call in the loop's previous iteration", "",
					"for (int i = 0; i < 2; i++) { m_count += m_pig.Weight; m_items.Clear(); }", "", "", "List`1<System.Int32>::Clear" + runs),
				("a static field of a type with a static constructor", "public static class Table { public static int s_size = System.Environment.TickCount; }",
					"m_count += Owner.Table.s_size;", "", "", "ldsfld N.Owner/Table::s_size: may run a static constructor"),
				("boxing a struct with a static constructor", "public struct Tagged { public static int s_seed = System.Environment.TickCount; public int V; }",
					"object o = t; m_count += o == null ? 0 : 1;", "Tagged t", "N.Owner/Tagged", "box N.Owner/Tagged: may run a static constructor"),
				("a store to the field on another owner (it may be this one)", "",
					"other.m_pig = null;", "Owner other", "N.Owner", "stfld N.Owner::m_pig: may store to the field"),
			})
			{
				Check($"a read after {what} is refused", Late(extra, body, parameters, key), accepted: false, reason: reason);
			}
			Check("a read in a finally block is refused, even with nothing before it",
				Late("", "try { m_count++; } finally { m_count += m_pig.Weight; }"), accepted: false, reason: "exception handler");
			Check("a read after a try/finally that calls a mutator is refused",
				Late("public static int Mutate() { s_last.m_pig = null; return 0; }",
					"try { m_count++; } finally { Owner.Mutate(); }"), accepted: false, reason: "exception handler");
			Check("a read after a catch filter that calls a mutator is refused",
				Late("public static int Mutate() { s_last.m_pig = null; return 0; }",
					"try { m_count++; } catch (System.Exception) when (Owner.Mutate() == 1) { }"), accepted: false, reason: "exception handler");
			Check("a read inside a catch is refused",
				Late("", "try { m_count++; } catch (System.Exception) { m_count += m_pig.Weight; }"), accepted: false, reason: "exception handler");
			Check("a read after UnityEngine.Object's bool conversion is refused",
				Late("", "if (o) m_count++;", "UnityEngine.Object o", "UnityEngine.Object", engine: true), accepted: false, reason: "op_Implicit" + runs);
			Check("a read after a static field of a type with no static constructor, branches, arithmetic and locals moves",
				Late("public static class Plain { public static int s_size; }", "int k = Owner.Plain.s_size; if (k > 0) m_count += k * 2; else m_count--;"),
				accepted: true, reason: "m_pig in N.OwnerParts::Late (nothing runs or stores before the read)");
			Check("a read after a store through a ref parameter (it may be the field) is refused",
				Compare(Edit(Base, "//EXTRA", "public int Late(ref Part p) { p = null; return m_count + m_pig.Weight; }"),
					Edit(Edit(Head, "//EXTRA", "public int Late(ref Part p) => m_parts.Late(ref p, m_pig);"),
						"//HELPER", "public int Late(ref Part p, Part pig) { p = null; return m_count + pig.Weight; }"),
					Edit(Plan, "//METHODS", ", { \"member\": \"Late(N.Part&)\", \"forwarder\": true, \"append\": [ \"m_pig\" ] }")),
				accepted: false, reason: "stind.ref: stores through an address");
			// Reflection writes private and readonly fields alike (the third
			// and fourth reviews): neither is exempt.
			foreach (var modifier in new[] { "", "readonly " })
			{
				Check($"a read of a private {modifier}field after reflection may write it (FieldInfo.SetValue) is refused",
					Compare(Edit(Base, "//EXTRA", $"private {modifier}Part m_mine = new Part(); public void Swap() => typeof(Owner).GetField(\"m_mine\", "
							+ "System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(this, new Part()); "
							+ "public int Late() { Swap(); return m_count + m_mine.Weight; }"),
						Edit(Edit(Head, "//EXTRA", $"private {modifier}Part m_mine = new Part(); public void Swap() => typeof(Owner).GetField(\"m_mine\", "
							+ "System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(this, new Part()); "
							+ "public int Late() => m_parts.Late(m_mine, this);"),
							"//HELPER", "public int Late(Part mine, Owner owner) { owner.Swap(); return m_count + mine.Weight; }"),
						Edit(Plan, "//METHODS", ", { \"member\": \"Late()\", \"forwarder\": true, \"append\": [ \"m_mine\", \"this\" ] }")),
					accepted: false, reason: "N.Owner::Swap" + runs);
			}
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
			Check("a lookup whose declaring type is in neither build does not apply to this assembly",
				Compare(Edit(Base, "//EXTRA", "public object Probe() => typeof(Owner).GetField(\"m_count\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);"),
					Edit(Head, "//EXTRA", "public object Probe() => typeof(Owner).GetField(\"m_count\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);"),
					Edit(Plan, "\"owner\": \"N.Owner\",", "\"owner\": \"N.Owner\", \"lookups\": [ "
						+ "{ \"method\": \"N.Owner::Probe\", \"string\": \"m_count\" }, "
						+ "{ \"method\": \"N.EditorOnly::Probe\", \"string\": \"m_count\" } ],")),
				accepted: true, reason: "lookups by name the plan lists: N.Owner::Probe \"m_count\"");
			Check("a lookup the plan lists that names nothing moved is refused",
				Compare(Base, Head, Edit(Plan, "\"owner\": \"N.Owner\",", "\"owner\": \"N.Owner\", \"lookups\": [ { \"method\": \"N.Owner::Stay\", \"string\": \"m_count\" } ],")),
				accepted: false, reason: "names no moved member there");
			Check("a lookup on a type present but a method in neither build is refused",
				Compare(Base, Head, Edit(Plan, "\"owner\": \"N.Owner\",", "\"owner\": \"N.Owner\", \"lookups\": [ { \"method\": \"N.Owner::Gone\", \"string\": \"m_count\" } ],")),
				accepted: false, reason: "lookup N.Owner::Gone names no method in base or head");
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

			// A [ModuleInitializer] is the <Module> type's static constructor
			// and runs on the first access to any member of its module. The
			// type touched here has no static constructor of its own, so only
			// the module check can refuse a read after it. The initializer is
			// in another assembly (Other), where the touched type's own
			// definition cannot show it.
			const string moduleWithInitializer = """
				using System.Runtime.CompilerServices;
				namespace M
				{
					public static class Boot
					{
						public static int s_size;
						public static void Ping() { }
						[ModuleInitializer]
						internal static void Init() { s_size = 7; }
					}
				}
				""";
			const string moduleWithoutInitializer = """
				namespace M
				{
					public static class Boot
					{
						public static int s_size;
						public static void Ping() { }
					}
				}
				""";
			const string initFieldBase = """
				namespace L
				{
					public class Box
					{
						internal int m_size = 3;
						public int Late() { int k = M.Boot.s_size; return k + m_size; }
					}
				}
				""";
			const string initFieldHead = """
				namespace L
				{
					public class Box
					{
						public readonly BoxParts m_box = new BoxParts();
						internal int m_size = 3;
						public int Late() => m_box.Late(m_size);
					}
					public sealed class BoxParts
					{
						public int Late(int size) { int k = M.Boot.s_size; return k + size; }
					}
				}
				""";
			const string initFieldPlan = """
				{ "assembly": "Lib", "owner": "L.Box", "helpers": [
				  { "type": "L.BoxParts", "field": "m_box", "file": "Assets/BoxParts.cs",
				    "fields": [],
				    "methods": [ { "member": "Late()", "forwarder": true, "append": [ "m_size" ] } ] } ] }
				""";
			const string initPointerBase = """
				namespace L
				{
					public class Box
					{
						internal int m_size = 3;
						public unsafe int Late() { delegate*<void> p = &M.Boot.Ping; return (p == null ? 0 : 1) + m_size; }
					}
				}
				""";
			const string initPointerHead = """
				namespace L
				{
					public class Box
					{
						public readonly BoxParts m_box = new BoxParts();
						internal int m_size = 3;
						public unsafe int Late() => m_box.Late(m_size);
					}
					public sealed class BoxParts
					{
						public unsafe int Late(int size) { delegate*<void> p = &M.Boot.Ping; return (p == null ? 0 : 1) + size; }
					}
				}
				""";
			const string initPointerPlan = """
				{ "assembly": "Lib", "owner": "L.Box", "helpers": [
				  { "type": "L.BoxParts", "field": "m_box", "file": "Assets/BoxParts.cs",
				    "fields": [],
				    "methods": [ { "member": "Late()", "forwarder": true, "append": [ "m_size" ] } ] } ] }
				""";
			IlMoves.Outcome Module(string name, string other, string ownerBase, string ownerHead, string planText)
			{
				var folder = Path.Combine(directory, name);
				foreach (var side in new[] { "base", "head" })
				{
					Directory.CreateDirectory(Path.Combine(folder, side));
					var module = SelfTest.Compile(Path.Combine(folder, side), "Other", other, runtime, optimize: true);
					SelfTest.Compile(Path.Combine(folder, side), "Lib", side == "base" ? ownerBase : ownerHead,
						runtime.Append(module).ToList(), unsafeCode: true, optimize: true);
				}
				File.WriteAllText(Path.Combine(folder, "plan.json"), planText);
				var plan = IlMoves.Load(Path.Combine(folder, "plan.json"));
				var search = new List<string> { Path.Combine(folder, "base"), Path.GetDirectoryName(typeof(object).Assembly.Location)! };
				return IlMoves.Compare(Path.Combine(folder, "base", "Lib.dll"), Path.Combine(folder, "head", "Lib.dll"), search, plan);
			}
			Check("a read after a static field of a type in a module with a module initializer is refused",
				Module("module-initializer-field", moduleWithInitializer, initFieldBase, initFieldHead, initFieldPlan), accepted: false,
				reason: "ldsfld M.Boot::s_size: may run a module initializer");
			Check("a read after a function pointer to a method of a module with a module initializer is refused",
				Module("module-initializer-function", moduleWithInitializer, initPointerBase, initPointerHead, initPointerPlan), accepted: false,
				reason: "ldftn M.Boot::Ping: may run a module initializer");
			Check("a read after a static field of a type in a module with no module initializer moves",
				Module("module-initializer-field-none", moduleWithoutInitializer, initFieldBase, initFieldHead, initFieldPlan), accepted: true);
			Check("a read after a function pointer to a method of a module with no module initializer moves",
				Module("module-initializer-function-none", moduleWithoutInitializer, initPointerBase, initPointerHead, initPointerPlan), accepted: true);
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
