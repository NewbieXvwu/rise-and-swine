using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace RenameMembers;

// Each case is two small projects (Game, and Tools referencing it), the
// renames asked for, and either the texts the renames must produce or part of
// the reason they must be refused.
internal static class SelfTest
{
	// With Guards, the H3 refusals run too, and Game also compiles Unity.cs,
	// stand-ins for the engine types they know.
	private sealed record Case(string Name, string Game, string Tools, MemberRename[] Renames, (string Game, string Tools)? Expected, string? Refusal,
		NameGuards? Guards = null);

	private static MemberRename R(string member, string newName, bool serialized = false, bool level = false) => new("Game", member, newName, serialized, level);

	private const string Unity = "namespace UnityEngine { public class Object { } public class Component : Object { } public class Behaviour : Component { } "
		+ "public class MonoBehaviour : Behaviour { public void Invoke(string methodName, float time) { } } "
		+ "public sealed class SerializeField : System.Attribute { } "
		+ "public static class JsonUtility { public static string ToJson(object o) => \"\"; public static T FromJson<T>(string s) => default; } }\n"
		+ "namespace UnityEngine.Serialization { public sealed class FormerlySerializedAsAttribute : System.Attribute "
		+ "{ public FormerlySerializedAsAttribute(string oldName) { } } }\n"
		+ "namespace RiseAndSwine.Core { [System.AttributeUsage(System.AttributeTargets.Field | System.AttributeTargets.Property, AllowMultiple = true)] "
		+ "public sealed class LevelDataNameAttribute : System.Attribute { public LevelDataNameAttribute(string name) { } } }\n"
		+ "namespace UnityEditor { public class SerializedObject { public SerializedObject(UnityEngine.Object obj) { } "
		+ "public SerializedProperty FindProperty(string path) => null; } public class SerializedProperty "
		+ "{ public SerializedProperty FindPropertyRelative(string path) => null; public SerializedProperty GetArrayElementAtIndex(int index) => null; "
		+ "public SerializedProperty Copy() => null; public string stringValue; } }\n";

	private static readonly NameGuards Private = new();
	private static readonly NameGuards Public = new() { AllowPublic = true };

	private static NameGuards Data(params (string Check, string Type, string Name)[] lookups) => new() { Lookups = lookups, AllowPublic = true };

	private static NameGuards Listed(params (string Member, string Call)[] sites) =>
		new() { ReflectionSites = sites.Select(s => (s.Member, s.Call, "names from data")).ToList() };

	private const string Flags = "System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic";

	private const string Behaviour = "public class G : UnityEngine.MonoBehaviour\n{\n";

	// A base class standing in for UnityEngine.Component's obsolete properties.
	private const string Engine = "public class Component { public object animation => null; }\n";

	private static readonly Case[] Cases =
	{
		new("a hiding property, its uses in both projects, its `new` dropped; not comments, strings or other symbols",
			Engine + "public class W : Component { public new object animation { get { return null; } set { } } }\n"
				+ "public class D : W { void M() { animation = this.animation; /* animation */ var s = \"animation\"; } }\n"
				+ "public class X { public object animation; }",
			"class T { void M(W w, X x) { w.animation = x.animation; } }",
			new[] { R("P:W.animation", "CachedAnimation") },
			(Engine + "public class W : Component { public object CachedAnimation { get { return null; } set { } } }\n"
				+ "public class D : W { void M() { CachedAnimation = this.CachedAnimation; /* animation */ var s = \"animation\"; } }\n"
				+ "public class X { public object animation; }",
				"class T { void M(W w, X x) { w.CachedAnimation = x.animation; } }"),
			null),
		new("`this.` is dropped from a renamed field when nothing shadows it",
			"public class W { private int x; void M() { this.x = 1; } }", "",
			new[] { R("F:W.x", "m_x") },
			("public class W { private int m_x; void M() { m_x = 1; } }", ""),
			null, Private),
		new("`this.` stays on a renamed field when a parameter has the new name",
			"public class W { private int x; void M(int m_x) { this.x = m_x; } }", "",
			new[] { R("F:W.x", "m_x") },
			("public class W { private int m_x; void M(int m_x) { this.m_x = m_x; } }", ""),
			null, Private),
		new("`this.` stays when a local later in the block has the new name",
			"public class W { private int x; void M() { this.x = 1; int m_x = 2; System.Console.WriteLine(m_x); } }", "",
			new[] { R("F:W.x", "m_x") },
			("public class W { private int m_x; void M() { this.m_x = 1; int m_x = 2; System.Console.WriteLine(m_x); } }", ""),
			null, Private),
		new("a serialized property path on another type does not refuse a field rename",
			"public class W { private int m_x; int Use() => m_x; } public class V : UnityEngine.Object { }",
			"class T { void M() { new UnityEditor.SerializedObject(new V()).FindProperty(\"m_x\"); } }",
			new[] { R("F:W.m_x", "m_y") },
			("public class W { private int m_y; int Use() => m_y; } public class V : UnityEngine.Object { }",
				"class T { void M() { new UnityEditor.SerializedObject(new V()).FindProperty(\"m_x\"); } }"),
			null, Private),
		new("a serialized property path on the renamed type still refuses",
			"public class W : UnityEngine.Object { private int m_x; int Use() => m_x; }",
			"class T { void M() { new UnityEditor.SerializedObject(new W()).FindProperty(\"m_x\"); } }",
			new[] { R("F:W.m_x", "m_y") }, null, "serialized property path", Private),
		new("a serialized property path on an unbounded SerializedObject still refuses",
			"public class W { private int m_x; int Use() => m_x; }",
			"class T { void M(UnityEditor.SerializedObject serialized) { serialized.FindProperty(\"m_x\"); } }",
			new[] { R("F:W.m_x", "m_y") }, null, "resolved on a type that cannot be told", Private),
		new("a SerializedObject of a component added by Type.GetType is bounded",
			"public class V : UnityEngine.MonoBehaviour { private int m_x; int Use() => m_x; } "
				+ "public class W : UnityEngine.MonoBehaviour { private int m_x; int Use() => m_x; } "
				+ "namespace UnityEngine { public class GameObject : Object { public T AddComponent<T>() where T : Component => default; "
				+ "public Component AddComponent(System.Type type) => null; } }",
			"class T { void M(UnityEngine.GameObject owner) { System.Type type = System.Type.GetType(\"V, Game\"); "
				+ "UnityEngine.Component added = owner.AddComponent(type); var serialized = new UnityEditor.SerializedObject(added); "
				+ "serialized.FindProperty(\"m_x\").stringValue = \"\"; } }",
			new[] { R("F:W.m_x", "m_y") },
			("public class V : UnityEngine.MonoBehaviour { private int m_x; int Use() => m_x; } "
				+ "public class W : UnityEngine.MonoBehaviour { private int m_y; int Use() => m_y; } "
				+ "namespace UnityEngine { public class GameObject : Object { public T AddComponent<T>() where T : Component => default; "
				+ "public Component AddComponent(System.Type type) => null; } }",
				"class T { void M(UnityEngine.GameObject owner) { System.Type type = System.Type.GetType(\"V, Game\"); "
					+ "UnityEngine.Component added = owner.AddComponent(type); var serialized = new UnityEditor.SerializedObject(added); "
					+ "serialized.FindProperty(\"m_x\").stringValue = \"\"; } }"),
			null, Private),
		new("a FindPropertyRelative path on another type does not refuse a field rename",
			"public class Icon { private int m_x; } public class V : UnityEngine.Object { private Icon[] m_icons; } "
				+ "public class W { private int m_x; int Use() => m_x; }",
			"class T { void M() { UnityEditor.SerializedObject serialized = new UnityEditor.SerializedObject(new V()); "
				+ "UnityEditor.SerializedProperty icons = serialized.FindProperty(\"m_icons\"); "
				+ "UnityEditor.SerializedProperty first = icons.GetArrayElementAtIndex(0); first.FindPropertyRelative(\"m_x\"); } }",
			new[] { R("F:W.m_x", "m_y") },
			("public class Icon { private int m_x; } public class V : UnityEngine.Object { private Icon[] m_icons; } "
				+ "public class W { private int m_y; int Use() => m_y; }",
				"class T { void M() { UnityEditor.SerializedObject serialized = new UnityEditor.SerializedObject(new V()); "
					+ "UnityEditor.SerializedProperty icons = serialized.FindProperty(\"m_icons\"); "
					+ "UnityEditor.SerializedProperty first = icons.GetArrayElementAtIndex(0); first.FindPropertyRelative(\"m_x\"); } }"),
			null, Private),
		new("a FindPropertyRelative path on the renamed type still refuses",
			"public class Icon { private int m_x; } public class V : UnityEngine.Object { private Icon[] m_icons; }",
			"class T { void M() { UnityEditor.SerializedObject serialized = new UnityEditor.SerializedObject(new V()); "
				+ "serialized.FindProperty(\"m_icons\").GetArrayElementAtIndex(0).FindPropertyRelative(\"m_x\"); } }",
			new[] { R("F:Icon.m_x", "m_y") }, null, "names a field of Icon or a type derived from it", Private),
		new("a field and a method",
			"public class W { public int count; public int Get() => count; }",
			"class T { int M(W w) => w.count + w.Get(); }",
			new[] { R("F:W.count", "Count"), R("M:W.Get", "Read") },
			("public class W { public int Count; public int Read() => Count; }", "class T { int M(W w) => w.Count + w.Read(); }"),
			null),
		new("the new name is taken in a derived type",
			"public class W { public int a; } public class D : W { public int B; }", "", new[] { R("F:W.a", "B") }, null, "in a derived type"),
		new("the new name is shadowed by a local where the member is used",
			"public class W { public int a; void M() { int B = 1; a = B; } }", "", new[] { R("F:W.a", "B") }, null, "collide with or shadow local"),
		new("the member is used in nameof",
			"public class W { public int a; string N() => nameof(a); }", "", new[] { R("F:W.a", "B") }, null, "nameof"),
		new("the old name is in an inactive #if branch",
			"public class W { public int a;\n#if NEVER\n void M() { a = 1; }\n#endif\n}", "", new[] { R("F:W.a", "B") }, null, "inactive #if branch"),
		new("a virtual member",
			"public class W { public virtual int a => 1; }", "", new[] { R("P:W.a", "B") }, null, "virtual"),
		new("a member that does not exist",
			"public class W { public int a; }", "", new[] { R("F:W.b", "B") }, null, "declares no such member"),
		new("an interface member implemented for a derived type",
			"public interface I { void Run(); } public class B { public void Run() { } } public class D : B, I { }", "",
			new[] { R("M:B.Run", "Go") }, null, "implements an interface member"),
		new("a hiding method a derived type's interface dispatches to",
			"public interface I { int Run(); } public class A { public int Run() => 1; } public class B : A { public new int Run() => 2; } public class D : B, I { }", "",
			new[] { R("M:B.Run", "Go") }, null, "implements an interface member"),
		new("a hiding method another assembly's derived type dispatches to",
			"public interface I { int Run(); } public class A { public int Run() => 1; } public class B : A { public new int Run() => 2; }",
			"class D : B, I { }", new[] { R("M:B.Run", "Go") }, null, "implements an interface member"),

		// H3: names stored in data, and the batch's scope.
		new("a private field and a private method with a lambda",
			"public class W { int count; int Get() { System.Func<int> f = () => count; return f(); } public int Use() => Get(); }", "",
			new[] { R("F:W.count", "total"), R("M:W.Get", "Read") },
			("public class W { int total; int Read() { System.Func<int> f = () => total; return f(); } public int Use() => Read(); }", ""), null, Private),
		new("a public member in a private batch", "public class W { public int count; }", "", new[] { R("F:W.count", "total") }, null, "H3 batches rename private", Private),
		new("an enum member", "public class W { enum E { A, B } }", "", new[] { R("F:W.E.A", "C") }, null, "enum member", Public),
		new("a Unity message", Behaviour + "\tvoid Update() { }\n}\n", "", new[] { R("M:G.Update", "Tick") }, null, "Unity calls Update by its name", Private),
		new("a method renamed to a Unity message", Behaviour + "\tvoid Tick() { }\n}\n", "", new[] { R("M:G.Tick", "Start") }, null, "Unity would call Start", Private),
		new("a serialized field without [FormerlySerializedAs]", Behaviour + "\t[UnityEngine.SerializeField]\n\tprivate int speed;\n}\n", "",
			new[] { R("F:G.speed", "velocity") }, null, "formerlySerializedAs", Private),
		new("a serialized field with [FormerlySerializedAs], and the using",
			Behaviour + "\t[UnityEngine.SerializeField]\n\tprivate int speed;\n\tint M() => speed;\n}\n", "",
			new[] { R("F:G.speed", "velocity", serialized: true) },
			("using UnityEngine.Serialization;\n" + Behaviour + "\t[FormerlySerializedAs(\"speed\")]\n\t[UnityEngine.SerializeField]\n\tprivate int velocity;\n\tint M() => velocity;\n}\n", ""),
			null, Private),
		new("[FormerlySerializedAs] for a field Unity does not serialize", Behaviour + "\tprivate int speed;\n}\n", "",
			new[] { R("F:G.speed", "velocity", serialized: true) }, null, "does not serialize it", Private),
		new("[FormerlySerializedAs] on a declaration of two fields", Behaviour + "\t[UnityEngine.SerializeField]\n\tprivate int speed, size;\n}\n", "",
			new[] { R("F:G.speed", "velocity", serialized: true) }, null, "split it first", Private),
		new("a serialized backing field", Behaviour + "\t[field: UnityEngine.SerializeField]\n\tint Speed { get; set; }\n}\n", "",
			new[] { R("P:G.Speed", "Velocity") }, null, "backing field", Private),
		new("a level data field without [LevelDataName]", Behaviour + "\tpublic float m_limit;\n}\n", "",
			new[] { R("F:G.m_limit", "Limit", serialized: true) }, null, "levelDataName", Data(("level data", "G", "m_limit"))),
		new("a level data field with [LevelDataName] and [FormerlySerializedAs]", "using RiseAndSwine.Core;\n" + Behaviour + "\tpublic float m_limit;\n}\n", "",
			new[] { R("F:G.m_limit", "Limit", serialized: true, level: true) },
			("using RiseAndSwine.Core;\nusing UnityEngine.Serialization;\n" + Behaviour + "\t[FormerlySerializedAs(\"m_limit\")]\n\t[LevelDataName(\"m_limit\")]\n\tpublic float Limit;\n}\n", ""),
			null, Data(("level data", "G", "m_limit"))),
		new("[LevelDataName] in a file without `using RiseAndSwine.Core;`", Behaviour + "\tpublic float m_limit;\n}\n", "",
			new[] { R("F:G.m_limit", "Limit", serialized: true, level: true) },
			("using RiseAndSwine.Core;\nusing UnityEngine.Serialization;\n" + Behaviour + "\t[FormerlySerializedAs(\"m_limit\")]\n\t[LevelDataName(\"m_limit\")]\n\tpublic float Limit;\n}\n", ""),
			null, Data(("level data", "G", "m_limit"))),
		new("[LevelDataName] inside RiseAndSwine.Core needs no using", "namespace RiseAndSwine.Core.Levels\n{\n\tpublic class W\n\t{\n\t\tpublic float m_limit;\n\t}\n}\n", "",
			new[] { R("F:RiseAndSwine.Core.Levels.W.m_limit", "Limit", level: true) },
			("namespace RiseAndSwine.Core.Levels\n{\n\tpublic class W\n\t{\n\t\t[LevelDataName(\"m_limit\")]\n\t\tpublic float Limit;\n\t}\n}\n", ""),
			null, Data(("level data", "RiseAndSwine.Core.Levels.W", "m_limit"))),
		new("[LevelDataName] that no level names", "public class W { int limit; }", "", new[] { R("F:W.limit", "maximum", level: true) }, null, "no level data names it", Public),
		new("a method data calls on a derived type", "public class W { void Pull() { } } public class D : W { }", "",
			new[] { R("M:W.Pull", "Drag") }, null, "prefab, scene and asset YAML", Data(("prefab, scene and asset YAML", "D", "Pull"))),
		new("a field an animation curve animates, even with [FormerlySerializedAs]", Behaviour + "\t[UnityEngine.SerializeField]\n\tprivate float alpha;\n}\n", "",
			new[] { R("F:G.alpha", "opacity", serialized: true) }, null, "animation curves", Data(("animation clips", "G", "alpha"))),
		new("a new name data looks up", "public class W { void Push() { } }", "", new[] { R("M:W.Push", "Pull") }, null, "under its new name",
			Data(("prefab, scene and asset YAML", "W", "Pull"))),
		new("the old name as a string in another assembly",
			"public class W { int count; }", "class T { object M() => typeof(W).GetField(\"count\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); }",
			new[] { R("F:W.count", "total") }, null, "the string \"count\"", Private),
		new("the new name given to Invoke", Behaviour + "\tvoid Tick() { }\n\tvoid Go() { Invoke(\"Step\", 1f); }\n}\n", "",
			new[] { R("M:G.Tick", "Step") }, null, "looks a member up by the new name", Private),
		new("a new call on another receiver ahead of a listed call in the same member",
			"public class W { int count; } public class V { }",
			"class T { object Find(string name) { typeof(W).GetField(name, " + Flags + "); return typeof(V).GetField(name, " + Flags + "); } }",
			new[] { R("F:W.count", "total") }, null, "finds members of W by a name that is not a constant", Listed(("T.Find(string)", "typeof(V).GetField(name)"))),
		new("a concatenated name in an inactive #if branch", "public class W { int count; }",
			"class T {\n#if UNITY_ANDROID\n object M() => typeof(W).GetField(\"co\" + \"unt\");\n#endif\n}",
			new[] { R("F:W.count", "total") }, null, "finds members by a name that is not a single string literal", Private),
		new("a name with IgnoreCase in an inactive #if branch", "public class W { int Count; }",
			"class T {\n#if UNITY_ANDROID\n object M() => typeof(W).GetField(\"count\", System.Reflection.BindingFlags.IgnoreCase);\n#endif\n}",
			new[] { R("F:W.Count", "Total") }, null, "ignores case and matches `Count`", Public),
		new("members listed in an inactive #if branch", "public class W { int count; }",
			"class T {\n#if UNITY_ANDROID\n object M() => typeof(W).GetFields();\n#endif\n}",
			new[] { R("F:W.count", "total") }, null, "GetFields() lists members", Private),
		new("a coroutine started from a method in an inactive #if branch", "public class W { int count; int Use() => count; }",
			"class T {\n#if UNITY_ANDROID\n void M(UnityEngine.MonoBehaviour b) { b.StartCoroutine(Run()); b.Invoke(action, 1); }\n#endif\n}",
			new[] { R("F:W.count", "total") }, ("public class W { int total; int Use() => total; }",
				"class T {\n#if UNITY_ANDROID\n void M(UnityEngine.MonoBehaviour b) { b.StartCoroutine(Run()); b.Invoke(action, 1); }\n#endif\n}"), null, Private),
		new("the old name as a string in an inactive #if branch", "public class W { int count; }",
			"class T {\n#if UNITY_ANDROID\n object M() => typeof(W).GetField(\"count\");\n#endif\n}",
			new[] { R("F:W.count", "total") }, null, "the string \"count\" appears in an inactive #if branch", Private),
		new("the new name as a string in an inactive #if branch", "public class W { int count; }",
			"class T {\n#if UNITY_ANDROID\n object M() => typeof(W).GetField($\"total\");\n#endif\n}",
			new[] { R("F:W.count", "total") }, null, "the string \"total\" appears in an inactive #if branch", Private),
		new("an unlisted call in a member with a listed call",
			"public class W { int count; }",
			"class T { object Find(string name, string extra) { typeof(W).GetField(name, " + Flags + "); return typeof(W).GetField(extra, " + Flags + "); } }",
			new[] { R("F:W.count", "total") }, null, "typeof(W).GetField(extra", Listed(("T.Find(string,string)", "typeof(W).GetField(name)"))),
		new("a constant name given to a lookup that ignores case", "public class W { int Count; }",
			"class T { object M() => typeof(W).GetField(\"count\", System.Reflection.BindingFlags.IgnoreCase | " + Flags + "); }",
			new[] { R("F:W.Count", "Total") }, null, "may ignore case", Public),
		new("a constant name given to a lookup whose flags are not a constant", "public class W { int Count; }",
			"class T { object M(System.Reflection.BindingFlags flags) => typeof(W).GetField(\"count\", flags); }",
			new[] { R("F:W.Count", "Total") }, null, "may ignore case", Public),
		new("a field of a type a generic serializer factory is given",
			"public class Report { public int count; } public static class F { public static object For<TModel>() => new System.Xml.Serialization.XmlSerializer(typeof(TModel)); }",
			"class T { object M() => F.For<Report>(); }",
			new[] { R("F:Report.count", "total") }, null, "through For<TModel>", Public),
		new("a member that passes its name to an indexer's [CallerMemberName] through ?[]",
			"public class W { int this[int i, [System.Runtime.CompilerServices.CallerMemberName] string name = null] => i; int? Step(W w) => w?[0]; }", "",
			new[] { R("M:W.Step(W)", "Advance") }, null, "CallerMemberName", Private),
		new("the old name as a constant concatenation", "public class W { int count; }",
			"class T { object M() => typeof(W).GetField(\"co\" + \"unt\", " + Flags + "); }",
			new[] { R("F:W.count", "total") }, null, "the string \"count\"", Private),
		new("the old name as a constant passed through a helper", "public class W { int count; }",
			"class T { const string Prefix = \"co\"; object M() => Find(Prefix + \"unt\"); object Find(string name) => typeof(W).GetField(name, " + Flags + "); }",
			new[] { R("F:W.count", "total") }, null, "the string \"count\"", Listed(("T.Find(string)", "typeof(W).GetField(name)"))),
		new("reflection by a name that is not a constant on the member's type",
			"public class W { int count; }", "class T { object Find(string name) => typeof(W).GetField(name, " + Flags + "); }",
			new[] { R("F:W.count", "total") }, null, "finds members of W by a name that is not a constant", Private),
		new("reflection by a name that is not a constant on a derived type's runtime type",
			"public class W { int count; } public class D : W { }", "class T { object Find(W w, string name) => w.GetType().GetField(name, " + Flags + "); }",
			new[] { R("F:W.count", "total") }, null, "finds members of W by a name that is not a constant", Private),
		new("reflection by a name that is not a constant on another type",
			"public class W { int count; int Use() => count; } public class V { }", "class T { object Find(string name) => typeof(V).GetField(name, " + Flags + "); }",
			new[] { R("F:W.count", "total") }, ("public class W { int total; int Use() => total; } public class V { }",
				"class T { object Find(string name) => typeof(V).GetField(name, " + Flags + "); }"), null, Private),
		new("members listed by reflection", "public class W { int count; }", "class T { object M() => typeof(W).GetFields(" + Flags + "); }",
			new[] { R("F:W.count", "total") }, null, "finds members of W by a name that is not a constant", Private),
		new("reflection on a type the tool cannot tell", "public class W { int count; }", "class T { object Find(System.Type type, string name) => type.GetField(name); }",
			new[] { R("F:W.count", "total") }, null, "types it cannot tell", Private),
		new("reflection on a type the tool cannot tell, listed with where its names come from",
			"public class W { int count; int Use() => count; }", "class T { object Find(System.Type type, string name) => type.GetField(name); }",
			new[] { R("F:W.count", "total") }, ("public class W { int total; int Use() => total; }",
				"class T { object Find(System.Type type, string name) => type.GetField(name); }"), null, Listed(("T.Find(System.Type,string)", "type.GetField(name)"))),
		new("SendMessage by a name that is not a constant reaches every MonoBehaviour method",
			Behaviour + "\tvoid Tick() { }\n}\npublic class S : UnityEngine.MonoBehaviour { public void Send(UnityEngine.GameObject o, string m) => o.SendMessage(m); }\n"
				+ "namespace UnityEngine { public class GameObject : Object { public void SendMessage(string methodName) { } } }\n", "",
			new[] { R("M:G.Tick", "Step") }, null, "finds members of G by a name that is not a constant", Private),
		new("a field of a base class XmlSerializer writes", "public class A { public int count; } public class D : A { } "
			+ "public class W { object M() => new System.Xml.Serialization.XmlSerializer(typeof(D)); }", "",
			new[] { R("F:A.count", "total") }, null, "a serializer writes A's members", Public),
		new("a field of a type a serializer in another assembly writes", "public class Report { public int count; }",
			"class T { object M() => new System.Xml.Serialization.XmlSerializer(typeof(Report)); }",
			new[] { R("F:Report.count", "total") }, null, "a serializer writes Report's members", Public),
		new("a method a derived type implements an interface with, through a generic base",
			"public interface I { int Run(); } public class B<T> { public int Run() => 1; } public class D : B<int>, I { }", "",
			new[] { R("M:B`1.Run", "Go") }, null, "implements an interface member", Public),
		new("a member that passes its name to an indexer's [CallerMemberName]",
			"public class W { int this[int i, [System.Runtime.CompilerServices.CallerMemberName] string name = null] => i; int Step() => this[0]; }", "",
			new[] { R("M:W.Step", "Advance") }, null, "CallerMemberName", Private),
		new("a field of a type JsonUtility writes", "public class Report { public int count; } public class W { string M() => UnityEngine.JsonUtility.ToJson(new Report()); }", "",
			new[] { R("F:Report.count", "total") }, null, "a serializer writes Report's members", Public),
		new("a member that passes its name to [CallerMemberName]",
			"public class W { static void Log([System.Runtime.CompilerServices.CallerMemberName] string name = null) { } void Step() { Log(); } }", "",
			new[] { R("M:W.Step", "Advance") }, null, "CallerMemberName", Private),
		new("an inferred anonymous-type member", "public class W { int count; object M() => new { this.count }; }", "",
			new[] { R("F:W.count", "total") }, null, "anonymous-type member", Private),
		new("an inferred tuple element", "public class W { int count; object M() => (count, 1); }", "",
			new[] { R("F:W.count", "total") }, null, "tuple element", Private),
		new("an expression tree", "public class W { int count; object M() { System.Linq.Expressions.Expression<System.Func<W, int>> e = w => w.count; return e; } }", "",
			new[] { R("F:W.count", "total") }, null, "expression tree", Private),
		new("the new name in an inactive #if branch", "public class W { int count;\n#if NEVER\n int total;\n#endif\n}", "",
			new[] { R("F:W.count", "total") }, null, "inactive #if branch", Private),
		// The replay writes every field's name as a JSON key (SimIds.Fields):
		// the rename is made, and ReplayKeyCases checks that it is reported.
		new("a field a [field-names] site lists", "public class W { int count; int M() => count; }\n" + FieldLister, "",
			new[] { R("F:W.count", "total") }, ("public class W { int total; int M() => total; }\n" + FieldLister, ""), null,
			new NameGuards { ReflectionSites = new[] { (FieldListerMember, FieldListerCall, NameGuards.FieldNamesOut + " replay JSON keys") } }),
		new("a static field a [field-names] site of instance fields lists", "public class W { static int count; int M() => count; }\n" + FieldLister, "",
			new[] { R("F:W.count", "total") }, ("public class W { static int total; int M() => total; }\n" + FieldLister, ""), null,
			new NameGuards { ReflectionSites = new[] { (FieldListerMember, FieldListerCall, NameGuards.FieldNamesOut + " replay JSON keys") } }),
	};

	// The replay's field listing (SimIds.InstanceFields): every instance
	// field of a Type its callers pass, which cannot be told.
	private const string FieldLister = "public static class Ids { public static object Fields(System.Type current) => "
		+ "current.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic); }\n";
	private const string FieldListerMember = "Ids.Fields(System.Type)";
	private const string FieldListerCall = "current.GetFields()";

	// apply runs namecheck on the renamed sources before writing them, by
	// handing it their text: a problem only the new text has must show.
	private static int Overlay()
	{
		var root = Path.Combine(Path.GetTempPath(), "renamemembers-selftest-" + Guid.NewGuid().ToString("N"));
		var file = Path.Combine(root, "Assets", "Scripts", "Save.cs");
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		try
		{
			File.WriteAllText(file, "class Save { string Path() => WPFPrefs.PersistentDataPath; }\n");
			var before = NameCheck.Program.CheckAll(root);
			NameCheck.Sources.Overlay = new Dictionary<string, string> { [Path.GetFullPath(file)] = "class Save { string Path() => UnityEngine.Application.persistentDataPath; }\n" };
			var after = NameCheck.Program.CheckAll(root);
			NameCheck.Sources.Overlay = null;
			var added = after.Except(before).ToList();
			var ok = added.Count == 1 && added[0].Contains("persistentDataPath", StringComparison.Ordinal);
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} namecheck reads the renamed sources it is handed{(ok ? "" : ": " + string.Join("; ", added))}");
			return ok ? 0 : 1;
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	// An animation curve on a nested field binds by every name in its path, so
	// namecheck must report each one as looked up, on its own type.
	private static int CurvePath()
	{
		var root = Path.Combine(Path.GetTempPath(), "renamemembers-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(root, "Assets", "Scripts"));
		try
		{
			const string guid = "0123456789abcdef0123456789abcdef";
			File.WriteAllText(Path.Combine(root, "Assets", "Scripts", "Fader.cs"),
				"using UnityEngine;\npublic class Fader : MonoBehaviour { [SerializeField] private Settings settings; }\n"
				+ "[System.Serializable] public class Settings { public float weight; public Color tint; public Example.Color shade; }\n"
				+ "namespace Example { [System.Serializable] public class Color { public float depth; } }\n");
			File.WriteAllText(Path.Combine(root, "Assets", "Scripts", "Fader.cs.meta"), $"fileFormatVersion: 2\nguid: {guid}\n");
			File.WriteAllText(Path.Combine(root, "Assets", "Fade.anim"),
				"%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!74 &7400000\nAnimationClip:\n  m_Name: Fade\n  m_FloatCurves:\n"
				+ "  - curve:\n      serializedVersion: 2\n    attribute: settings.weight\n    path: \n    classID: 114\n"
				+ $"    script: {{fileID: 11500000, guid: {guid}, type: 3}}\n"
				+ "  - curve:\n      serializedVersion: 2\n    attribute: settings.tint.a\n    path: \n    classID: 114\n"
				+ $"    script: {{fileID: 11500000, guid: {guid}, type: 3}}\n"
				+ "  - curve:\n      serializedVersion: 2\n    attribute: settings.shade.depth\n    path: \n    classID: 114\n"
				+ $"    script: {{fileID: 11500000, guid: {guid}, type: 3}}\n");
			var lookups = new List<(string Check, string Type, string Name)>();
			NameCheck.Program.CheckAll(root, lookups: lookups);
			var curves = lookups.Where(l => l.Check == NameGuards.Animation).Distinct().ToList();
			var ok = curves.Contains((NameGuards.Animation, "Fader", "settings")) && curves.Contains((NameGuards.Animation, "Settings", "weight"))
				&& curves.Contains((NameGuards.Animation, "Settings", "tint")) && !curves.Any(l => l.Name == "a")
				&& curves.Contains((NameGuards.Animation, "Example.Color", "depth"));
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} namecheck reports every name of a nested curve path, up to a Unity type, past a game type named Color"
				+ (ok ? "" : ": " + string.Join("; ", curves)));
			return ok ? 0 : 1;
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	// strip-formerly-serialized-as (AttributeStripper): the before and after
	// texts of Game.cs, or part of the reason it is refused.
	private static readonly (string Name, string Before, string? After, string? Refusal)[] StripCases_ =
	{
		("a list on its own line, a list with another attribute, a doc comment above a list, the using",
			"using UnityEngine;\nusing UnityEngine.Serialization;\n\npublic class G : MonoBehaviour\n{\n"
			+ "\t[SerializeField]\n\t[FormerlySerializedAs(\"a\")]\n\tprivate int m_a;\n\n"
			+ "\t[SerializeField, FormerlySerializedAs(\"b\")]\n\tprivate int m_b;\n\n"
			+ "\t[FormerlySerializedAs(\"c\"), SerializeField]\n\tprivate int m_c;\n\n"
			+ "\t/// <summary>The d.</summary>\n\t[FormerlySerializedAs(\"d\")]\n\tpublic int D;\n\n"
			+ "\t// A comment.\n\t[FormerlySerializedAs(\"e\")]\n\t[SerializeField]\n\tprivate int m_e;\n\n"
			+ "\t[FormerlySerializedAs(\"f\")] public int F;\n}\n",
			"using UnityEngine;\n\npublic class G : MonoBehaviour\n{\n"
			+ "\t[SerializeField]\n\tprivate int m_a;\n\n"
			+ "\t[SerializeField]\n\tprivate int m_b;\n\n"
			+ "\t[SerializeField]\n\tprivate int m_c;\n\n"
			+ "\t/// <summary>The d.</summary>\n\tpublic int D;\n\n"
			+ "\t// A comment.\n\t[SerializeField]\n\tprivate int m_e;\n\n"
			+ "\tpublic int F;\n}\n",
			null),
		("the using stays while the file uses the namespace otherwise; another namespace's attribute of the same name stays",
			"using UnityEngine.Serialization;\nnamespace Other { public sealed class FormerlySerializedAsAttribute : System.Attribute "
			+ "{ public FormerlySerializedAsAttribute(string o) { } } }\n"
			+ "public class G\n{\n\t[FormerlySerializedAs(\"a\")]\n\tpublic int A;\n\t[Other.FormerlySerializedAs(\"b\")]\n\tpublic int B;\n"
			+ "\tpublic Kept K;\n}\nnamespace UnityEngine.Serialization { public class Kept { } }\n",
			"using UnityEngine.Serialization;\nnamespace Other { public sealed class FormerlySerializedAsAttribute : System.Attribute "
			+ "{ public FormerlySerializedAsAttribute(string o) { } } }\n"
			+ "public class G\n{\n\tpublic int A;\n\t[Other.FormerlySerializedAs(\"b\")]\n\tpublic int B;\n"
			+ "\tpublic Kept K;\n}\nnamespace UnityEngine.Serialization { public class Kept { } }\n",
			null),
		("an attribute in an inactive #if branch",
			"using UnityEngine.Serialization;\npublic class G\n{\n#if NEVER\n\t[FormerlySerializedAs(\"a\")]\n#endif\n\tpublic int A;\n"
			+ "\t[FormerlySerializedAs(\"b\")]\n\tpublic int B;\n}\n",
			null, "inactive #if branch"),
	};

	private static int StripCases()
	{
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
		var failures = 0;
		foreach (var (name, before, after, refusal) in StripCases_)
		{
			var parse = new CSharpParseOptions(LanguageVersion.CSharp10, DocumentationMode.Parse);
			var trees = new[] { CSharpSyntaxTree.ParseText(Unity, parse, "Unity.cs"), CSharpSyntaxTree.ParseText(before, parse, "Game.cs") };
			var result = AttributeStripper.Strip(new[] { new Project("Game", trees, references, Array.Empty<string>(),
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)) });
			var text = result.Outputs.GetValueOrDefault("Game.cs", before);
			var ok = refusal == null ? result.Problems.Count == 0 && text == after : result.Problems.Any(p => p.Contains(refusal, StringComparison.Ordinal));
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} strip: {name}{(ok ? "" : ": " + (result.Problems.Count > 0 ? string.Join("; ", result.Problems) : "got:\n" + text))}");
			failures += ok ? 0 : 1;
		}
		{
			// A file the verifier does not model is refused, not stripped.
			var parse = new CSharpParseOptions(LanguageVersion.CSharp10, DocumentationMode.Parse);
			var trees = new[] { CSharpSyntaxTree.ParseText(Unity, parse, "Unity.cs"),
				CSharpSyntaxTree.ParseText("using UnityEngine.Serialization;\npublic class G\n{\n\t[FormerlySerializedAs(\"a\")]\n\tpublic int A;\n}\n", parse, "Tests/G.cs") };
			var result = AttributeStripper.Strip(new[] { new Project("Game", trees, references, Array.Empty<string>(),
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)) }, path => path != "Tests/G.cs");
			var ok = result.Outputs.Count == 0 && result.Problems.Any(p => p.Contains("does not model", StringComparison.Ordinal));
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} strip: an attribute in a file the verifier does not model{(ok ? "" : ": " + string.Join("; ", result.Problems))}");
			failures += ok ? 0 : 1;
		}
		{
			// Equal totals are not agreement: one attribute on two variables
			// counted twice must not cover an attribute the verifier missed.
			var verified = new[] { ("A.cs", 3, "pair"), ("A.cs", 3, "pair") };
			var found = new[] { ("A.cs", 3, "pair"), ("A.cs", 7, "oldProp") };
			var problems = AttributeStripper.Disagreements(verified, found);
			var ok = problems.Count == 1 && problems[0].StartsWith("A.cs:7:", StringComparison.Ordinal);
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} strip: the verifier and the stripper compared attribute by attribute{(ok ? "" : ": " + string.Join("; ", problems))}");
			failures += ok ? 0 : 1;
		}
		return failures;
	}

	// check-accessors (AccessorChecks): entries that turn methods and fields
	// into properties, checked on the sources before the change.
	private static MemberRename G(string member, string name, string becomes, string? field = null, bool serialized = false) =>
		new("Game", member, name, serialized, Becomes: becomes, Field: field);

	private const string Accessors = "public class C { int m; public int GetCount() => m; public void SetCount(int v) { m = v; } public virtual bool IsBroken() => false; }\n"
		+ "public class D : C { public override bool IsBroken() => true; }\n";

	private const string AccessorTools = "class T { int M(C c) { c.SetCount(c.GetCount() + 1); System.Action a = () => c.SetCount(2); return c.IsBroken() ? 1 : 0; } }";

	private static readonly MemberRename[] AccessorMapping =
	{
		G("M:C.GetCount", "Count", MemberRename.Getter), G("M:C.SetCount(System.Int32)", "Count", MemberRename.Setter),
		G("M:C.IsBroken", "IsBroken", MemberRename.Getter), G("M:D.IsBroken", "IsBroken", MemberRename.Getter),
	};

	private const string Fields = "public class P : UnityEngine.MonoBehaviour { public float speed; public V v; void Tick() { Bump(ref speed); v.N(); } "
		+ "public static void Bump(ref float f) { } }\npublic struct V { public float x; public void N() { } }\n";

	private const string FieldTools = "class T { float M(P p) { p.speed = 1; p.speed += 2; return p.speed + p.v.x; } }";

	private static readonly MemberRename[] FieldMapping = { G("F:P.speed", "Speed", MemberRename.Property), G("F:P.v", "V", MemberRename.Property) };

	private static readonly (string Name, string Game, string Tools, MemberRename[] Mapping, NameGuards Guards, string? Refusal)[] AccessorCaseList =
	{
		("getters, a setter called in a statement and a lambda, and an override", Accessors, AccessorTools, AccessorMapping, Public, null),
		("an override left out", Accessors, AccessorTools, AccessorMapping.Where(m => m.Member != "M:D.IsBroken").ToArray(), Public,
			"is not mapped to the getter of IsBroken"),
		("an override mapped to another name", Accessors, AccessorTools,
			AccessorMapping.Select(m => m.Member == "M:D.IsBroken" ? m with { New = "Broken" } : m).ToArray(), Public, "is not mapped to the getter of IsBroken"),
		("a method group", Accessors, "class T { System.Func<int> M(C c) => c.GetCount; }", AccessorMapping, Public, "is not a call"),
		("a setter call that is not a statement", Accessors, "class T { void M(C c) { for (int i = 0; i < 2; c.SetCount(i++)) { } } }", AccessorMapping, Public,
			"not a statement"),
		("nameof", Accessors, "class T { string M() => nameof(C.GetCount); }", AccessorMapping, Public, "is used in nameof"),
		("an override of a method outside the game", "public class C { public override string ToString() => \"c\"; }", "class T { }",
			new[] { G("M:C.ToString", "Text", MemberRename.Getter) }, Public, "not in the game's sources"),
		("a property name already taken", Accessors.Replace("int m;", "int m; public int Count;"), AccessorTools, AccessorMapping, Public, "`Count` is already"),
		("a setter of another type than its getter", Accessors.Replace("SetCount(int v) { m = v; }", "SetCount(float v) { m = (int)v; }"),
			"class T { int M(C c) { c.SetCount(c.GetCount() + 1); return 0; } }",
			AccessorMapping.Select(m => m.Becomes == MemberRename.Setter ? m with { Member = "M:C.SetCount(System.Single)" } : m).ToArray(), Public, "the setter takes"),
		("a getter with a parameter in the code", "public class C { public int GetCount(int x = 0) => x; }", "class T { int M(C c) => c.GetCount(); }",
			new[] { G("M:C.GetCount(System.Int32)", "Count", MemberRename.Getter) }, Public, "a getter takes no parameters"),
		("an animation event calls the method", Accessors, AccessorTools, AccessorMapping, Data(("animation clips", "C", "GetCount")), "namecheck finds `GetCount`"),
		("data looks the property's name up", Accessors, AccessorTools, AccessorMapping, Data(("level data", "C", "Count")), "namecheck looks up `Count`"),
		("a string names the method", Accessors, "class T { string S = \"GetCount\"; }", AccessorMapping, Public, "the string \"GetCount\""),
		("a public method without --allow-public", Accessors, AccessorTools, AccessorMapping, Private, "it is public"),
		("the method in an inactive #if branch", Accessors + "#if NEVER\nclass X { int M(C c) => c.GetCount(); }\n#endif\n", AccessorTools, AccessorMapping, Public,
			"appears in an inactive #if branch"),
		("a plain rename in the mapping", Accessors, AccessorTools, AccessorMapping.Append(new MemberRename("Game", "F:C.m", "n")).ToArray(), Public, "a plain rename"),
		("fields that become private, written and read outside, by ref inside", Fields, FieldTools, FieldMapping, Public, null),
		("a field passed by ref outside its type", Fields, "class T { void M(P p) { P.Bump(ref p.speed); } }", FieldMapping, Public, "passed by reference"),
		("a struct method called on a field outside its type", Fields, "class T { void M(P p) { p.v.N(); } }", FieldMapping, Public, "act on a copy"),
		("a struct field's field written outside its type", Fields, "class T { void M(P p) { p.v.x = 1; } }", FieldMapping, Public, "act on a copy"),
		("a constant", "public class K { public const int Max = 3; }", "class T { int M() => K.Max; }",
			new[] { G("F:K.Max", "MaxValue", MemberRename.Property) }, Public, "a constant"),
		("a struct's field", "public struct S { public int x; }", "class T { int M(S s) => s.x; }", new[] { G("F:S.x", "X", MemberRename.Property) }, Public,
			"only a class's field"),
		("level data finds the field on a derived type", Fields + "public class Q : P { }\n", FieldTools, FieldMapping, Data(("level data", "Q", "speed")),
			"GetField finds no private field of a base class"),
		("a serializer writes the type", Fields + "public class J { string M(P p) => UnityEngine.JsonUtility.ToJson(p); }\n", FieldTools, FieldMapping, Public,
			"a serializer writes"),
		("a serialized field renamed without formerlySerializedAs", Fields, FieldTools,
			new[] { G("F:P.speed", "Speed", MemberRename.Property, field: "m_speed") }, Public, "formerlySerializedAs"),
		("a serialized field renamed with formerlySerializedAs", Fields, FieldTools,
			new[] { G("F:P.speed", "Speed", MemberRename.Property, field: "m_speed", serialized: true) }, Public, null),
		// A serializer that writes public properties would write the new one.
		("a getter on a type XmlSerializer writes", Accessors + "public class X { object M() => new System.Xml.Serialization.XmlSerializer(typeof(C)); }\n",
			AccessorTools, AccessorMapping, Public, "a serializer writes C's members by name"),
		("a getter, with a serializer made for a Type that is not typeof",
			Accessors + "public class X { object M(System.Type t) => new System.Xml.Serialization.XmlSerializer(t); }\n", AccessorTools, AccessorMapping, Public,
			"may write any type's members"),
		("a getter, with System.Text.Json writing an object", Accessors + "public class X { string M(C c) => System.Text.Json.JsonSerializer.Serialize(c); }\n",
			AccessorTools, AccessorMapping, Public, "a serializer writes C's members by name"),
		("a getter named for XmlSerializer's ShouldSerialize convention", "public class C { int m; public bool ShouldSerializeM() => m > 0; }\n",
			"class T { bool M(C c) => c.ShouldSerializeM(); }", new[] { G("M:C.ShouldSerializeM", "SerializesM", MemberRename.Getter) }, Public, "ShouldSerializeX"),
		// Reflection that lists only public fields, even at a listed site: the
		// replay's event dump (SimAttempt.EventData) through an object
		// parameter, an interface and a type parameter's constraint.
		("a public field a listed public-only GetFields reaches through an object parameter", EventDump, "class T { int M(E e) => e.count; }",
			new[] { G("F:E.count", "Count", MemberRename.Property) }, ListedPublic(("D.Data(object)", "data.GetType().GetFields()")), "stop listing count"),
		("the same, the dump listing public and non-public fields", EventDump.Replace("Flags.Public)", "Flags.Public | System.Reflection.BindingFlags.NonPublic)"),
			"class T { int M(E e) => e.count; }", new[] { G("F:E.count", "Count", MemberRename.Property) }, ListedPublic(("D.Data(object)", "data.GetType().GetFields()")), null),
		("the same, on a type no event reaches", EventDump + "public class Q { public int count; }\n", "class T { int M(Q q) => q.count; }",
			new[] { G("F:Q.count", "Count", MemberRename.Property) }, ListedPublic(("D.Data(object)", "data.GetType().GetFields()")), null),
		("a getter a listed public-only GetProperties reaches", "public class C { int m; public int GetCount() => m; }\n"
			+ "public class D { object M(C c) => c.GetType().GetProperties(); }\n", "class T { int M(C c) => c.GetCount(); }",
			new[] { G("M:C.GetCount", "Count", MemberRename.Getter) }, ListedPublic(("D.M(C)", "c.GetType().GetProperties()")), "would list Count"),
		("the same, its listing marked [shape-neutral]", "public class C { int m; public int GetCount() => m; }\n"
			+ "public class D { object M(C c) => c.GetType().GetProperties(); }\n", "class T { int M(C c) => c.GetCount(); }",
			new[] { G("M:C.GetCount", "Count", MemberRename.Getter) }, ListedPublic(("D.M(C)", "c.GetType().GetProperties()"), NameGuards.ShapeNeutral + " engine types only"), null),
		("the new getter's name in a string", Accessors, "class T { string S = \"get_Count\"; }", AccessorMapping, Public, "may name the new accessor"),
		("a property's setter name looked up by data", Fields, FieldTools, FieldMapping, Data(("animation clips", "P", "set_Speed")), "namecheck looks up `set_Speed`"),
		("a dynamic call by the old name", Accessors, "class T { void M(dynamic d) { d.GetCount(); } }", AccessorMapping, Public, "dynamic value"),
		("a field given to an `in` parameter without the keyword", Fields + "public static class Ins { public static float Read(in float f) => f; }\n",
			"class T { float M(P p) => Ins.Read(p.speed); }", FieldMapping, Public, "`in` parameter"),
		("a setter called through ?.", Accessors, "class T { void M(C c) { c?.SetCount(1); } }", AccessorMapping, Public, "through `?.`"),
		// A property read is no statement.
		("a getter call whose value is discarded", Accessors, "class T { void M(C c) { c.GetCount(); } }", AccessorMapping, Public, "value is discarded"),
		("the same, through ?.", Accessors, "class T { void M(C c) { c?.GetCount(); } }", AccessorMapping, Public, "value is discarded"),
		("the same, as the body of an Action", Accessors, "class T { System.Action M(C c) => () => c.GetCount(); }", AccessorMapping, Public, "value is discarded"),
		// --allow-access: a field made private with no property.
		("a field used only in its type made private", Fields, "class T { }", new[] { G("F:P.speed", "speed", MemberRename.Private) }, Access, null),
		("the same, renamed", Fields, "class T { }", new[] { G("F:P.speed", "m_speed", MemberRename.Private, serialized: true) }, Access, null),
		("the same, without --allow-access", Fields, "class T { }", new[] { G("F:P.speed", "speed", MemberRename.Private) }, Public, "needs --allow-access"),
		("a field made private that is used outside its type", Fields, FieldTools, new[] { G("F:P.speed", "speed", MemberRename.Private) }, Access,
			"is used outside its type"),
		("a field made private that a listed public-only GetFields lists", EventDump, "class T { }", new[] { G("F:E.count", "count", MemberRename.Private) },
			ListedPublic(("D.Data(object)", "data.GetType().GetFields()"), access: true), "stop listing count"),
		// A PascalCase field: the property takes its name, the field a new one.
		("a property that takes the name of the field it renames", Fields.Replace("speed", "Speed"), FieldTools.Replace("speed", "Speed"),
			new[] { G("F:P.Speed", "Speed", MemberRename.Property, field: "m_speed", serialized: true) }, Data(("prefab, scene and asset YAML", "P", "Speed")), null),
		// Unity serializes no delegate.
		("a delegate field needs no [SerializeField] and keeps no [FormerlySerializedAs]",
			"public class B : UnityEngine.MonoBehaviour { public System.Action onDone; }\n", "class T { void M(B b) { b.onDone(); } }",
			new[] { G("F:B.onDone", "OnDone", MemberRename.Property, field: "m_onDone", serialized: true) }, Public, "Unity does not serialize it"),
		// [FormerlySerializedAs("x")] names an old key of its own field.
		("a field whose old name is another field's [FormerlySerializedAs]",
			Fields + "public class Q : UnityEngine.MonoBehaviour { [UnityEngine.Serialization.FormerlySerializedAs(\"speed\")] [UnityEngine.SerializeField] float m_speed; }\n",
			FieldTools, FieldMapping, Public, null),
		// The replay lists every field by name (SimIds, [field-names]): its
		// keys follow the field names, so a renamed field is accepted and
		// reported (ReplayKeyCases).
		("a field renamed on a type a [field-names] site lists", Fields + FieldLister, FieldTools,
			new[] { G("F:P.speed", "Speed", MemberRename.Property, field: "m_speed", serialized: true) },
			ListedPublic((FieldListerMember, FieldListerCall), NameGuards.FieldNamesOut + " replay JSON keys"), null),
		("the same, the field keeping its name", Fields + FieldLister, FieldTools, FieldMapping,
			ListedPublic((FieldListerMember, FieldListerCall), NameGuards.FieldNamesOut + " replay JSON keys"), null),
		("the same, made private and renamed", Fields + FieldLister, "class T { }", new[] { G("F:P.speed", "m_speed", MemberRename.Private, serialized: true) },
			ListedPublic((FieldListerMember, FieldListerCall), NameGuards.FieldNamesOut + " replay JSON keys", access: true), null),
		("the same, made private under its name", Fields + FieldLister, "class T { }", new[] { G("F:P.speed", "speed", MemberRename.Private) },
			ListedPublic((FieldListerMember, FieldListerCall), NameGuards.FieldNamesOut + " replay JSON keys", access: true), null),
		// More serializers: JObject.FromObject, and one used as a method group.
		("a getter on a type JObject.FromObject writes", Accessors + Newtonsoft + "public class X { object M(C c) => Newtonsoft.Json.Linq.JObject.FromObject(c); }\n",
			AccessorTools, AccessorMapping, Public, "a serializer writes C's members by name"),
		("a getter on a type JArray.FromObject writes", Accessors + Newtonsoft + "public class X { object M(C[] c) => Newtonsoft.Json.Linq.JArray.FromObject(c); }\n",
			AccessorTools, AccessorMapping, Public, "a serializer writes C's members by name"),
		("a getter, with a serializer used as a method group", Accessors + "public class X { System.Func<object, string> F = UnityEngine.JsonUtility.ToJson; }\n",
			AccessorTools, AccessorMapping, Public, "(a method group)"),
		// Reflection that is not a call, or lists through type descriptors.
		("a field TypeInfo.DeclaredFields lists",
			Fields + "public class R { object M() => System.Reflection.IntrospectionExtensions.GetTypeInfo(typeof(P)).DeclaredFields; }\n",
			FieldTools, FieldMapping, Public, "finds members of P"),
		("a getter on a type TypeDescriptor.GetProperties lists",
			Accessors + "public class R { object M(C c) => System.ComponentModel.TypeDescriptor.GetProperties(c); }\n",
			AccessorTools, AccessorMapping, Public, "finds members of C"),
		("the same, listed", "public class C { int m; public int GetCount() => m; }\n"
			+ "public class R { object M(C c) => System.ComponentModel.TypeDescriptor.GetProperties(c); }\n", "class T { int M(C c) => c.GetCount(); }",
			new[] { G("M:C.GetCount", "Count", MemberRename.Getter) }, ListedPublic(("R.M(C)", "System.ComponentModel.TypeDescriptor.GetProperties()")), "would list Count"),
		// A public field that has [SerializeField] already gets no second one.
		("a public field with [SerializeField] already", "public class P : UnityEngine.MonoBehaviour { [UnityEngine.SerializeField] public float speed; }\n",
			"class T { float M(P p) => p.speed; }", new[] { G("F:P.speed", "Speed", MemberRename.Property) }, Public, null),
		// A type parameter's value may be a struct.
		("a type parameter's field used in place outside its type", "public class B<T> { public T v; }\n",
			"class X { bool M(B<System.Collections.Generic.List<int>.Enumerator> b) => b.v.MoveNext(); }",
			new[] { G("F:B`1.v", "V", MemberRename.Property) }, Public, "act on a copy"),
		("a struct field enumerated outside its type", "public struct Bag { public System.Collections.Generic.List<int>.Enumerator GetEnumerator() => default; }\n"
			+ "public class Q { public Bag bag; }\n", "class X { void M(Q q) { foreach (var i in q.bag) { } } }",
			new[] { G("F:Q.bag", "Items", MemberRename.Property) }, Public, "may be a struct"),
		// A new name that an interface of a derived type has.
		("a property name a derived type's interface has", "public interface I { int Count { get; } }\npublic class C { int m; public int GetCount() => m; }\n"
			+ "public class D : C, I { int I.Count => 0; }\n", "class T { int M(C c) => c.GetCount(); }",
			new[] { G("M:C.GetCount", "Count", MemberRename.Getter) }, Public, "a member of an interface"),
	};

	// Stand-ins for Newtonsoft's JToken family.
	private const string Newtonsoft = "namespace Newtonsoft.Json.Linq { public class JToken { } public class JObject : JToken { public static JObject FromObject(object o) => null; } "
		+ "public class JArray : JToken { public static JArray FromObject(object o) => null; } }\n";

	// The replay's event dump: every public field of every event, through an
	// object parameter whose callers pass a type parameter constrained to the
	// event interface.
	private const string EventDump = "public interface IEvent { } public class E : IEvent { public int count; }\n"
		+ "public class D { void Send<T>(T e) where T : IEvent { Data(e); } "
		+ "object Data(object data) => data.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public); "
		+ "void Go() { Send(new E()); } }\n";

	private static readonly NameGuards Access = new() { AllowPublic = true, AllowAccess = true };

	private static NameGuards ListedPublic((string Member, string Call) site, string reason = "names from data", bool access = false) =>
		new() { AllowPublic = true, AllowAccess = access, ReflectionSites = new[] { (site.Member, site.Call, reason) } };

	// `apply` for accessor entries (AccessorRewriter): the texts it writes, or
	// part of why it refuses.
	private static readonly (string Name, string Game, string Tools, MemberRename[] Mapping, NameGuards Guards, (string Game, string Tools)? Expected, string? Refusal)[]
		ApplyCaseList =
	{
		("a getter and its setter, an override, and their calls",
			"public class C\n{\n\tint m;\n\n\t// The count.\n\tpublic int GetCount()\n\t{\n\t\treturn m;\n\t}\n\n\tpublic virtual bool IsBroken() => false;\n\n"
				+ "\t// Sets the count.\n\tpublic void SetCount(int v)\n\t{\n\t\tm = v;\n\t}\n\n\tvoid Use() { SetCount(GetCount() + 1); }\n}\n\n"
				+ "public class D : C\n{\n\tpublic override bool IsBroken()\n\t{\n\t\tvar broken = GetCount() > 1;\n\t\treturn broken;\n\t}\n}\n",
			"class T { int M(C c) { c.SetCount(c.GetCount() + 1); System.Action a = () => c.SetCount(2); return c?.IsBroken() == true ? 1 : 0; } }",
			AccessorMapping, Public,
			("public class C\n{\n\tint m;\n\n\t// The count.\n\tpublic int Count\n\t{\n\t\tget => m;\n\t\t// Sets the count.\n\t\tset => m = value;\n\t}\n\n"
				+ "\tpublic virtual bool IsBroken => false;\n\n\tvoid Use() { Count = Count + 1; }\n}\n\n"
				+ "public class D : C\n{\n\tpublic override bool IsBroken\n\t{\n\t\tget\n\t\t{\n\t\t\tvar broken = Count > 1;\n\t\t\treturn broken;\n\t\t}\n\t}\n}\n",
			"class T { int M(C c) { c.Count = c.Count + 1; System.Action a = () => c.Count = 2; return c?.IsBroken == true ? 1 : 0; } }"), null),
		("an abstract getter and setter, and a setter with a block body",
			"public abstract class A\n{\n\tpublic abstract int GetSize();\n\tpublic abstract void SetSize(int s);\n}\n\n"
				+ "public class B : A\n{\n\tint m;\n\tpublic override int GetSize() => m;\n\tpublic override void SetSize(int s)\n\t{\n\t\tif (s > 0)\n\t\t\tm = s;\n\t}\n}\n",
			"class T { void M(A a) { a.SetSize(a.GetSize()); } }",
			new[] { G("M:A.GetSize", "Size", MemberRename.Getter), G("M:A.SetSize(System.Int32)", "Size", MemberRename.Setter),
				G("M:B.GetSize", "Size", MemberRename.Getter), G("M:B.SetSize(System.Int32)", "Size", MemberRename.Setter) }, Public,
			("public abstract class A\n{\n\tpublic abstract int Size { get; set; }\n}\n\n"
				+ "public class B : A\n{\n\tint m;\n\tpublic override int Size\n\t{\n\t\tget => m;\n\t\tset\n\t\t{\n\t\t\tif (value > 0)\n\t\t\t\tm = value;\n\t\t}\n\t}\n}\n",
			"class T { void M(A a) { a.Size = a.Size; } }"), null),
		("public fields become [SerializeField] private fields behind properties, one written outside",
			"using UnityEngine;\n\npublic class P : MonoBehaviour\n{\n\t[Header(\"x\")]\n\tpublic float speed = 1f;\n\tpublic int count;\n\n\tvoid Tick() { speed = speed + count; }\n}\n"
				+ "namespace UnityEngine { public class HeaderAttribute : System.Attribute { public HeaderAttribute(string s) { } } }\n",
			"class T { float M(P p) { p.count = 2; return p.speed; } }",
			new[] { G("F:P.speed", "Speed", MemberRename.Property, field: "m_speed", serialized: true), G("F:P.count", "Count", MemberRename.Property, field: "m_count", serialized: true) },
			Public,
			("using UnityEngine;\nusing UnityEngine.Serialization;\n\npublic class P : MonoBehaviour\n{\n\t[Header(\"x\")]\n\t[FormerlySerializedAs(\"speed\")]\n\t[SerializeField]\n"
				+ "\tprivate float m_speed = 1f;\n\tpublic float Speed => m_speed;\n\t[FormerlySerializedAs(\"count\")]\n\t[SerializeField]\n\tprivate int m_count;\n"
				+ "\tpublic int Count { get => m_count; set => m_count = value; }\n\n\tvoid Tick() { m_speed = m_speed + m_count; }\n}\n"
				+ "namespace UnityEngine { public class HeaderAttribute : System.Attribute { public HeaderAttribute(string s) { } } }\n",
			"class T { float M(P p) { p.Count = 2; return p.Speed; } }"), null),
		("a PascalCase field takes m_ and leaves its name to the property; a delegate field gets no [SerializeField]",
			"public class P : UnityEngine.MonoBehaviour\n{\n\tpublic int Speed;\n\tpublic System.Action onDone;\n}\n",
			"class T { int M(P p) { p.onDone(); return p.Speed; } }",
			new[] { G("F:P.Speed", "Speed", MemberRename.Property, field: "m_speed", serialized: true), G("F:P.onDone", "OnDone", MemberRename.Property, field: "m_onDone") },
			Data(("prefab, scene and asset YAML", "P", "Speed")),
			("using UnityEngine.Serialization;\npublic class P : UnityEngine.MonoBehaviour\n{\n\t[FormerlySerializedAs(\"Speed\")]\n\t[UnityEngine.SerializeField]\n\tprivate int m_speed;\n"
				+ "\tpublic int Speed => m_speed;\n\tprivate System.Action m_onDone;\n\tpublic System.Action OnDone => m_onDone;\n}\n",
			"class T { int M(P p) { p.OnDone(); return p.Speed; } }"), null),
		("a field whose this. is needless after the rename",
			"using UnityEngine;\nusing UnityEngine.Serialization;\n\npublic class P : MonoBehaviour\n{\n\tpublic float speed;\n\n\tvoid Tick() { this.speed += 1f; }\n}\n",
			"class T { }", new[] { G("F:P.speed", "m_speed", MemberRename.Private, serialized: true) }, Access,
			("using UnityEngine;\nusing UnityEngine.Serialization;\n\npublic class P : MonoBehaviour\n{\n\t[FormerlySerializedAs(\"speed\")]\n\t[SerializeField]\n"
				+ "\tprivate float m_speed;\n\n\tvoid Tick() { m_speed += 1f; }\n}\n", "class T { }"), null),
		("a field used only in its type made [SerializeField] private and renamed",
			"using UnityEngine;\nusing UnityEngine.Serialization;\n\npublic class P : MonoBehaviour\n{\n\tpublic float speed;\n\tinternal static int count;\n\n\tvoid Tick() { speed += count; }\n}\n",
			"class T { }",
			new[] { G("F:P.speed", "m_speed", MemberRename.Private, serialized: true), G("F:P.count", "s_count", MemberRename.Private) }, Access,
			("using UnityEngine;\nusing UnityEngine.Serialization;\n\npublic class P : MonoBehaviour\n{\n\t[FormerlySerializedAs(\"speed\")]\n\t[SerializeField]\n\tprivate float m_speed;\n"
				+ "\tprivate static int s_count;\n\n\tvoid Tick() { m_speed += s_count; }\n}\n", "class T { }"), null),
		("an interface's getter and setter, and an abstract setter that is narrower",
			"public interface I\n{\n\tint GetSize();\n\tvoid SetSize(int s);\n}\n\npublic abstract class A\n{\n\tpublic abstract int GetLength();\n\tprotected abstract void SetLength(int s);\n}\n",
			"class T { void M(I i) { i.SetSize(i.GetSize()); } }",
			new[] { G("M:I.GetSize", "Size", MemberRename.Getter), G("M:I.SetSize(System.Int32)", "Size", MemberRename.Setter),
				G("M:A.GetLength", "Length", MemberRename.Getter), G("M:A.SetLength(System.Int32)", "Length", MemberRename.Setter) }, Public,
			("public interface I\n{\n\tint Size { get; set; }\n}\n\npublic abstract class A\n{\n\tpublic abstract int Length { get; protected set; }\n}\n",
				"class T { void M(I i) { i.Size = i.Size; } }"), null),
		("a getter with attributes", "public class C\n{\n\t[System.Obsolete]\n\tpublic int GetCount() => 1;\n}\n", "class T { }",
			new[] { G("M:C.GetCount", "Count", MemberRename.Getter) }, Public, null, "the getter has attributes"),
		("a field declared with another", "public class C\n{\n\tpublic int a, b;\n}\n", "class T { int M(C c) => c.a + c.b; }",
			new[] { G("F:C.a", "A", MemberRename.Property) }, Public, null, "split it first"),
		("what check-accessors refuses", Accessors, "class T { System.Func<int> M(C c) => c.GetCount; }", AccessorMapping, Public, null, "is not a call"),
		("a bare call where the property's name means a local", "public class C\n{\n\tpublic int GetCount() => 1;\n\tint M() { int Count = 2; return GetCount() + Count; }\n}\n",
			"class T { }", new[] { G("M:C.GetCount", "Count", MemberRename.Getter) }, Public, null, "`Count` already means"),
		("a public field with [SerializeField] already keeps one",
			"public class P : UnityEngine.MonoBehaviour\n{\n\t[UnityEngine.SerializeField]\n\tpublic float speed;\n}\n", "class T { float M(P p) => p.speed; }",
			new[] { G("F:P.speed", "Speed", MemberRename.Property) }, Public,
			("public class P : UnityEngine.MonoBehaviour\n{\n\t[UnityEngine.SerializeField]\n\tprivate float speed;\n\tpublic float Speed => speed;\n}\n",
				"class T { float M(P p) => p.Speed; }"), null),
		("a setter whose parameter is spelled in nameof",
			"public class C\n{\n\tint m;\n\tpublic int GetCount() => m;\n\tpublic void SetCount(int v)\n\t{\n\t\tm = v;\n\t\tSystem.Console.WriteLine(nameof(v));\n\t}\n}\n",
			"class T { void M(C c) { c.SetCount(c.GetCount()); } }",
			new[] { G("M:C.GetCount", "Count", MemberRename.Getter), G("M:C.SetCount(System.Int32)", "Count", MemberRename.Setter) }, Public, null,
			"the setter's parameter is used in nameof"),
		("a getter that passes its name to [CallerMemberName]",
			"public class C\n{\n\tstatic int Log([System.Runtime.CompilerServices.CallerMemberName] string name = null) => 0;\n\tpublic int GetCount() => Log();\n}\n",
			"class T { int M(C c) => c.GetCount(); }", new[] { G("M:C.GetCount", "Count", MemberRename.Getter) }, Public, null, "its body calls"),
		// The compiler does not check text in an inactive #if branch, so the
		// parameter rename and the caller-info check cannot see it.
		("a setter with an inactive #if branch that uses its parameter",
			"public class C\n{\n\tint m;\n\tpublic int GetCount() => m;\n\tpublic void SetCount(int v)\n\t{\n\t\tm = v;\n#if NEVER\n\t\tm = v + 1;\n#endif\n\t}\n}\n",
			"class T { void M(C c) { c.SetCount(c.GetCount()); } }",
			new[] { G("M:C.GetCount", "Count", MemberRename.Getter), G("M:C.SetCount(System.Int32)", "Count", MemberRename.Setter) }, Public, null,
			"Game.cs:5: its body has text in an inactive #if branch (from line 9)"),
		("a getter with an inactive #if branch that calls [CallerMemberName]",
			"public class C\n{\n\tstatic int Log([System.Runtime.CompilerServices.CallerMemberName] string name = null) => 0;\n"
				+ "\tpublic int GetCount()\n\t{\n\t\treturn 1;\n#if NEVER\n\t\tLog();\n#endif\n\t}\n}\n",
			"class T { int M(C c) => c.GetCount(); }", new[] { G("M:C.GetCount", "Count", MemberRename.Getter) }, Public, null,
			"inactive #if branch"),
		("a [CallerLineNumber] call in a file whose lines move",
			"public class C\n{\n\tstatic int Line([System.Runtime.CompilerServices.CallerLineNumber] int line = 0) => line;\n\tpublic int GetCount()\n\t{\n\t\treturn 1;\n\t}\n"
				+ "\tint M() => Line();\n}\n",
			"class T { int M(C c) => c.GetCount(); }", new[] { G("M:C.GetCount", "Count", MemberRename.Getter) }, Public, null, "takes the caller's line number"),
		// A bare setter call where the getter of the same property is in scope.
		("a bare setter call next to its own getter",
			"public class C\n{\n\tbool m;\n\tpublic bool IsEnabled() => m;\n\tpublic void SetEnabled(bool v)\n\t{\n\t\tm = v;\n\t}\n\n\tvoid Use() { SetEnabled(!IsEnabled()); }\n}\n",
			"class T { }", new[] { G("M:C.IsEnabled", "IsEnabled", MemberRename.Getter), G("M:C.SetEnabled(System.Boolean)", "IsEnabled", MemberRename.Setter) }, Public,
			("public class C\n{\n\tbool m;\n\tpublic bool IsEnabled\n\t{\n\t\tget => m;\n\t\tset => m = value;\n\t}\n\n\tvoid Use() { IsEnabled = !IsEnabled; }\n}\n", "class T { }"), null),
		// An inherited property is found before an outer type's member.
		("a property that captures a name an outer type's member had",
			"public class C\n{\n\tpublic int GetCount() => 1;\n}\n\npublic class Outer\n{\n\tstatic int Count = 5;\n\n\tclass D : C\n\t{\n\t\tint M() => Count;\n\t}\n}\n",
			"class T { int M(C c) => c.GetCount(); }", new[] { G("M:C.GetCount", "Count", MemberRename.Getter) }, Public, null, "now to Property"),
	};

	private static int ApplyAccessorCases(List<MetadataReference> references, CSharpCompilationOptions options)
	{
		var failures = 0;
		// As Unity compiles: /nowarn:0169 and 0649 (a serialized field is set by Unity).
		options = options.WithSpecificDiagnosticOptions(new[] { "CS0169", "CS0649" }.Select(id => KeyValuePair.Create(id, ReportDiagnostic.Suppress)));
		foreach (var (name, gameText, toolsText, mapping, guards, expected, refusal) in ApplyCaseList)
		{
			var parse = new CSharpParseOptions(LanguageVersion.CSharp9);
			var projects = new[]
			{
				new Project("Game", new[] { CSharpSyntaxTree.ParseText(Unity, parse, "Unity.cs"), CSharpSyntaxTree.ParseText(gameText, parse, "Game.cs") },
					references, Array.Empty<string>(), options),
				new Project("Tools", new[] { CSharpSyntaxTree.ParseText(toolsText, parse, "Tools.cs") }, references, new[] { "Game" }, options),
			};
			var result = AccessorRewriter.Apply(projects, mapping, guards, "");
			bool ok;
			string verdict;
			if (expected is { } texts)
			{
				var game = result.Outputs.GetValueOrDefault("Game.cs", gameText);
				var tools = result.Outputs.GetValueOrDefault("Tools.cs", toolsText);
				ok = result.Problems.Count == 0 && game == texts.Game && tools == texts.Tools;
				verdict = result.Problems.Count > 0 ? "refused: " + string.Join("; ", result.Problems) : $"got:\n{game}\n{tools}";
			}
			else
			{
				ok = result.Problems.Any(p => p.Contains(refusal!, StringComparison.Ordinal));
				verdict = result.Problems.Count == 0 ? "accepted" : string.Join("; ", result.Problems);
			}
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} apply (accessors): {name}{(ok ? "" : ": " + verdict)}");
			failures += ok ? 0 : 1;
		}
		return failures;
	}

	private static int AccessorCases(List<MetadataReference> references, CSharpCompilationOptions options)
	{
		var failures = 0;
		foreach (var (name, gameText, toolsText, mapping, guards, refusal) in AccessorCaseList)
		{
			var parse = new CSharpParseOptions(LanguageVersion.CSharp10);
			var projects = new[]
			{
				new Project("Game", new[] { CSharpSyntaxTree.ParseText(Unity, parse, "Unity.cs"), CSharpSyntaxTree.ParseText(gameText, parse, "Game.cs") },
					references, Array.Empty<string>(), options),
				new Project("Tools", new[] { CSharpSyntaxTree.ParseText(toolsText, parse, "Tools.cs") }, references, new[] { "Game" }, options),
			};
			var result = AccessorChecks.Check(projects, mapping, guards);
			var ok = refusal == null ? result.Problems.Count == 0 : result.Problems.Any(p => p.Contains(refusal, StringComparison.Ordinal));
			var verdict = result.Problems.Count == 0 ? "accepted" + (result.Notes.Count > 0 ? "; " + string.Join("; ", result.Notes) : "") : string.Join("; ", result.Problems);
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} check-accessors: {name}: {verdict}");
			failures += ok ? 0 : 1;
		}
		return failures;
	}

	// The guards also read each player configuration's compilations
	// (NameGuards.Players): a serializer a player compiles under `#if` is
	// inactive text in the Editor's.
	private static int PlayerCases(List<MetadataReference> references, CSharpCompilationOptions options)
	{
		const string game = "public class Q : UnityEngine.MonoBehaviour { public int count; }\n"
			+ "#if PLAYER\npublic class J { string M(object o) => UnityEngine.JsonUtility.ToJson((Q)o); }\n#endif\n";
		const string tools = "class T { int M(Q q) => q.count; }";
		Project[] Projects(params string[] defines)
		{
			var parse = new CSharpParseOptions(LanguageVersion.CSharp10, preprocessorSymbols: defines);
			return new[]
			{
				new Project("Game", new[] { CSharpSyntaxTree.ParseText(Unity, parse, "Unity.cs"), CSharpSyntaxTree.ParseText(game, parse, "Game.cs") },
					references, Array.Empty<string>(), options),
				new Project("Tools", new[] { CSharpSyntaxTree.ParseText(tools, parse, "Tools.cs") }, references, new[] { "Game" }, options),
			};
		}
		var players = new List<(string, IReadOnlyDictionary<string, CSharpCompilation>)> { ("test", MemberRenamer.Compile(Projects("PLAYER"))) };
		var failures = 0;
		void Expect(string name, List<string> problems, string? refusal)
		{
			var ok = refusal == null ? problems.Count == 0 : problems.Any(p => p.Contains(refusal, StringComparison.Ordinal));
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} players: {name}: {(problems.Count == 0 ? "accepted" : string.Join("; ", problems))}");
			failures += ok ? 0 : 1;
		}
		var entry = new[] { G("F:Q.count", "Count", MemberRename.Property, field: "m_count", serialized: true) };
		Expect("a field a player's serializer writes, Editor only", AccessorChecks.Check(Projects(), entry, Public).Problems, null);
		Expect("the same, with the player", AccessorChecks.Check(Projects(), entry, new NameGuards { AllowPublic = true, Players = players }).Problems,
			"in the test player: a serializer writes Q's members");
		Expect("a plain rename of that field, with the player",
			MemberRenamer.Apply(Projects(), new[] { new MemberRename("Game", "F:Q.count", "m_count", true) }, new NameGuards { AllowPublic = true, Players = players }).Problems,
			"in the test player: a serializer writes Q's members");
		return failures;
	}

	// The replay keys an accepted field rename changes
	// (NameGuards.ReplayKeyChanges): one line per [field-names] site that can
	// list the field, none for a field that keeps its name, a method, a field
	// the site cannot list or an entry that is refused.
	private static int ReplayKeyCases(List<MetadataReference> references, CSharpCompilationOptions options)
	{
		var failures = 0;
		var guards = ListedPublic((FieldListerMember, FieldListerCall), NameGuards.FieldNamesOut + " replay JSON keys", access: true);
		void Expect(string name, string game, MemberRename[] entries, string? key, string[]? problems = null)
		{
			var parse = new CSharpParseOptions(LanguageVersion.CSharp10);
			var compilations = MemberRenamer.Compile(new[]
			{
				new Project("Game", new[] { CSharpSyntaxTree.ParseText(Unity, parse, "Unity.cs"), CSharpSyntaxTree.ParseText(game + FieldLister, parse, "Game.cs") },
					references, Array.Empty<string>(), options),
			});
			var lines = guards.ReplayKeyChanges(entries, problems ?? Array.Empty<string>(), compilations, "");
			var ok = key == null ? lines.Count == 0 : lines.Count == 1 && lines[0].Contains(key, StringComparison.Ordinal) && lines[0].Contains(FieldListerMember, StringComparison.Ordinal);
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} replay keys: {name}{(ok ? "" : ": " + (lines.Count == 0 ? "none" : string.Join("; ", lines)))}");
			failures += ok ? 0 : 1;
		}
		Expect("a plain rename", "public class W { int count; }\n", new[] { R("F:W.count", "total") }, "Game W.count -> total");
		Expect("a static field the site does not list", "public class W { static int count; }\n", new[] { R("F:W.count", "total") }, null);
		Expect("a field that becomes m_speed and a property", Fields, new[] { G("F:P.speed", "Speed", MemberRename.Property, field: "m_speed", serialized: true) },
			"Game P.speed -> m_speed");
		Expect("a field that becomes a property and keeps its name", Fields, FieldMapping, null);
		Expect("a field made private and renamed", Fields, new[] { G("F:P.speed", "m_speed", MemberRename.Private, serialized: true) }, "Game P.speed -> m_speed");
		// The site lists the compiler-generated backing field, which
		// SimIds.FieldName writes as the property's name.
		Expect("an auto-property rename", "public class W { public int Count { get; set; } }\n", new[] { R("P:W.Count", "Total") }, "Game W.Count -> Total");
		Expect("a property with a body", "public class W { int m; public int Count => m; }\n", new[] { R("P:W.Count", "Total") }, null);
		Expect("a method that becomes a getter", Accessors, AccessorMapping, null);
		Expect("a refused entry", "public class W { int count; }\n", new[] { R("F:W.count", "total") }, null, new[] { "F:W.count: refused" });
		return failures;
	}


	private const string MoveOuter = "namespace N\n{\n\tpublic class Outer\n\t{\n\t\tpublic Kind Field = Kind.A;\n\n"
		+ "\t\tpublic enum Kind\n\t\t{\n\t\t\tA = 1,\n\t\t\tB = 2\n\t\t}\n\n"
		+ "\t\t/// <summary>See <see cref=\"Kind\" /> and <see cref=\"Outer.Kind.B\" />.</summary>\n"
		+ "\t\tpublic static Outer.Kind Get() => Outer.Kind.B;\n\t}\n\n"
		+ "\tpublic class D : Outer\n\t{\n\t\tprivate Kind m_kind;\n\t}\n}\n";

	private const string MovedOuter = "namespace N\n{\n\tpublic class Outer\n\t{\n\t\tpublic LegacyKind Field = LegacyKind.A;\n\n"
		+ "\t\t/// <summary>See <see cref=\"LegacyKind\" /> and <see cref=\"LegacyKind.B\" />.</summary>\n"
		+ "\t\tpublic static LegacyKind Get() => LegacyKind.B;\n\t}\n\n"
		+ "\tpublic enum LegacyKind\n\t{\n\t\tA = 1,\n\t\tB = 2\n\t}\n\n"
		+ "\tpublic class D : Outer\n\t{\n\t\tprivate LegacyKind m_kind;\n\t}\n}\n";

	// Each case: the Game and Tools sources, either the texts the move of
	// N.Outer+Kind (or the type the case names) to N.LegacyKind must produce
	// or part of why it is refused, and the type to move.
	private static readonly (string Name, string Game, string Tools, (string Game, string Tools)? Expected, string? Refusal, string Type)[] MoveCases_ =
	{
		("uses in code, crefs, a derived type, another assembly, a namespace-qualified name, an alias's target and nameof of a member",
			MoveOuter,
			"using N;\nusing K = N.Outer.Kind;\n\nclass T\n{\n\tOuter.Kind a = Outer.Kind.A;\n\tN.Outer.Kind b = N.Outer.Kind.B;\n\tK c = K.A;\n"
				+ "\tD.Kind d = D.Kind.A;\n\tstring e = nameof(Outer.Kind.A);\n\tstring Kind = \"Outer.Kind\"; // Outer.Kind\n}\n",
			(MovedOuter,
				"using N;\nusing K = N.LegacyKind;\n\nclass T\n{\n\tLegacyKind a = LegacyKind.A;\n\tN.LegacyKind b = N.LegacyKind.B;\n\tK c = K.A;\n"
				+ "\tLegacyKind d = LegacyKind.A;\n\tstring e = nameof(LegacyKind.A);\n\tstring Kind = \"Outer.Kind\"; // Outer.Kind\n}\n"),
			null, MoveType),
		("the type's own name in nameof", MoveOuter, "using N;\nclass T\n{\n\tstring a = nameof(Outer.Kind);\n}\n", null, "argument of nameof", MoveType),
		("the old name in an inactive #if branch", MoveOuter, "using N;\nclass T\n{\n#if NEVER\n\tOuter.Kind a;\n#endif\n}\n", null, "inactive #if branch", MoveType),
		("the declaring type reached through an alias", MoveOuter, "using O = N.Outer;\nclass T\n{\n\tO.Kind a;\n}\n", null, "not the moved type", MoveType),
		("the new name means another type where it is used", MoveOuter,
			"using N;\nnamespace M\n{\n\tclass LegacyKind { }\n\tclass T\n\t{\n\t\tOuter.Kind a;\n\t}\n}\n", null, "not the moved type", MoveType),
		("the new name is taken in the namespace", MoveOuter + "namespace N { public class LegacyKind { } }\n", "", null, "already exists", MoveType),
		("a private nested type", MoveOuter.Replace("public enum Kind", "private enum Kind").Replace("public Kind Field", "private Kind Field")
			.Replace("public static Outer.Kind Get", "private static Outer.Kind Get").Replace("private Kind m_kind;", ""), "", null, "which a top-level type cannot be", MoveType),
		("a comment in front of the declaration", MoveOuter.Replace("\t\tpublic enum Kind", "\t\t// The kinds.\n\t\tpublic enum Kind"), "", null, "comment or directive", MoveType),
		("a directive in front of the declaration", MoveOuter.Replace("\t\tpublic enum Kind", "\t\t#region Kinds\n\t\tpublic enum Kind")
			.Replace("\t\t\tB = 2\n\t\t}\n", "\t\t\tB = 2\n\t\t}\n\t\t#endregion\n"), "", null, "comment or directive", MoveType),
		("a declaring type with two declarations", MoveOuter.Replace("public class Outer", "public partial class Outer")
			+ "namespace N { public partial class Outer { } }\n", "", null, "more than one declaration", MoveType),
		("a nested type in a generic type", "namespace N\n{\n\tpublic class Outer<T>\n\t{\n\t\tpublic enum Kind\n\t\t{\n\t\t\tA\n\t\t}\n\t}\n}\n",
			"", null, "is generic", "N.Outer`1+Kind"),
		// The attribute moves with the declaration; the type as an attribute
		// argument and as a generic argument is rewritten like any use.
		("an attribute on the moved type, and the type in attribute and generic arguments",
			MoveOuter.Replace("\t\tpublic enum Kind", "\t\t[My(1)]\n\t\tpublic enum Kind") + MoveAttribute,
			"using System.Collections.Generic;\nusing N;\n\n[My(Outer.Kind.B)]\nclass T\n{\n\tList<Outer.Kind> a;\n"
				+ "\tDictionary<N.Outer.Kind, Outer.Kind[]> b;\n}\n",
			(MovedOuter.Replace("\tpublic enum LegacyKind", "\t[My(1)]\n\tpublic enum LegacyKind") + MoveAttribute,
				"using System.Collections.Generic;\nusing N;\n\n[My(LegacyKind.B)]\nclass T\n{\n\tList<LegacyKind> a;\n"
				+ "\tDictionary<N.LegacyKind, LegacyKind[]> b;\n}\n"),
			null, MoveType),
		// A name inside the moved text would need rewriting where it moves to;
		// the tool refuses it instead (NestedTypeMover's header).
		("an attribute on the moved type that names the type itself",
			MoveOuter.Replace("\t\tpublic enum Kind", "\t\t[My(Kind.A)]\n\t\tpublic enum Kind") + MoveAttribute, "", null, "names itself", MoveType),
		("the new name changes what another name means", MoveOuter,
			"namespace M\n{\n\tpublic class LegacyKind { }\n}\n\nnamespace N\n{\n\tusing M;\n\n\tclass T\n\t{\n\t\tLegacyKind a;\n\t}\n}\n",
			null, "`LegacyKind` bound to", MoveType),
	};

	private const string MoveType = "N.Outer+Kind";

	private const string MoveAttribute = "\nnamespace N\n{\n\tpublic class MyAttribute : System.Attribute\n\t{\n\t\tpublic MyAttribute(object value) { }\n\t}\n}\n";

	private static int MoveCases()
	{
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
		var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
		var parse = new CSharpParseOptions(LanguageVersion.CSharp10, DocumentationMode.Parse);
		var failures = 0;
		foreach (var (name, game, tools, expected, refusal, type) in MoveCases_)
		{
			var projects = new[]
			{
				new Project("Game", new[] { CSharpSyntaxTree.ParseText(game, parse, "Game.cs") }, references, Array.Empty<string>(), options),
				new Project("Tools", new[] { CSharpSyntaxTree.ParseText(tools, parse, "Tools.cs") }, references, new[] { "Game" }, options),
			};
			var result = NestedTypeMover.Apply(projects, type, "LegacyKind");
			bool ok;
			string verdict;
			if (expected is { } texts)
			{
				var gameText = result.Outputs.GetValueOrDefault("Game.cs", game);
				var toolsText = result.Outputs.GetValueOrDefault("Tools.cs", tools);
				ok = result.Problems.Count == 0 && gameText == texts.Game && toolsText == texts.Tools;
				verdict = result.Problems.Count > 0 ? "refused: " + string.Join("; ", result.Problems) : $"got:\n{gameText}\n{toolsText}";
			}
			else
			{
				ok = result.Problems.Any(p => p.Contains(refusal!, StringComparison.Ordinal));
				verdict = result.Problems.Count == 0 ? "accepted" : string.Join("; ", result.Problems);
			}
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} move: {name}{(ok ? "" : ": " + verdict)}");
			failures += ok ? 0 : 1;
		}
		return failures;
	}

	public static int Run()
	{
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
		var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
		var failures = 0;
		foreach (var test in Cases)
		{
			var parse = new CSharpParseOptions(LanguageVersion.CSharp10);
			var game = CSharpSyntaxTree.ParseText(test.Game, parse, "Game.cs");
			var tools = CSharpSyntaxTree.ParseText(test.Tools, parse, "Tools.cs");
			var gameTrees = test.Guards == null ? new[] { game } : new[] { CSharpSyntaxTree.ParseText(Unity, parse, "Unity.cs"), game };
			var projects = new[]
			{
				new Project("Game", gameTrees, references, Array.Empty<string>(), options),
				new Project("Tools", new[] { tools }, references, new[] { "Game" }, options),
			};
			string verdict;
			bool ok;
			try
			{
				var result = MemberRenamer.Apply(projects, test.Renames, test.Guards);
				if (test.Expected is { } expected)
				{
					var gameText = result.Outputs.GetValueOrDefault("Game.cs", test.Game);
					var toolsText = result.Outputs.GetValueOrDefault("Tools.cs", test.Tools);
					ok = result.Problems.Count == 0 && gameText == expected.Game && toolsText == expected.Tools;
					verdict = result.Problems.Count > 0 ? "refused: " + string.Join("; ", result.Problems) : $"got:\n{gameText}\n{toolsText}";
				}
				else
				{
					ok = result.Problems.Any(p => p.Contains(test.Refusal!, StringComparison.Ordinal));
					verdict = result.Problems.Count == 0 ? "accepted" : string.Join("; ", result.Problems);
				}
			}
			catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
			{
				ok = false;
				verdict = e.Message;
			}
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {test.Name}{(ok ? "" : ": " + verdict)}");
			failures += ok ? 0 : 1;
		}
		failures += AccessorCases(references, options);
		failures += ApplyAccessorCases(references, options);
		failures += PlayerCases(references, options);
		failures += ReplayKeyCases(references, options);
		failures += Overlay();
		failures += CurvePath();
		failures += StripCases();
		failures += MoveCases();
		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}
}
