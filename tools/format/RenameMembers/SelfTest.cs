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

	private const string Unity = "namespace UnityEngine { public class Object { } public class MonoBehaviour : Object { public void Invoke(string methodName, float time) { } } "
		+ "public sealed class SerializeField : System.Attribute { } "
		+ "public static class JsonUtility { public static string ToJson(object o) => \"\"; public static T FromJson<T>(string s) => default; } }\n"
		+ "namespace UnityEngine.Serialization { public sealed class FormerlySerializedAsAttribute : System.Attribute "
		+ "{ public FormerlySerializedAsAttribute(string oldName) { } } }\n"
		+ "namespace RiseAndSwine.Core { [System.AttributeUsage(System.AttributeTargets.Field | System.AttributeTargets.Property, AllowMultiple = true)] "
		+ "public sealed class LevelDataNameAttribute : System.Attribute { public LevelDataNameAttribute(string name) { } } }\n";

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
	};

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
		failures += Overlay();
		failures += CurvePath();
		failures += StripCases();
		failures += MoveCases();
		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}
}
