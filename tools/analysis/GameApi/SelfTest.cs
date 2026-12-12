using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using RenameMembers;

namespace GameApi;

// The inventory on a fixture: a game assembly with two subsystem folders and
// a folder step 2a moves out, an Editor assembly that references it, and a
// test assembly that only names it in strings, as the real tests do. Each
// expectation is a member's reach and the bindings it must have.
internal static class SelfTest
{
	private const string Stub = """
		namespace UnityEngine
		{
			public class Object { }
			public class Component : Object { }
			public class Behaviour : Component { }
			public class MonoBehaviour : Behaviour { public void StartCoroutine(string name) { } }
			public class ScriptableObject : Object { }
			public sealed class SerializeField : System.Attribute { }
		}
		""";

	private static readonly Dictionary<string, (string Project, string Text)> Files = new(StringComparer.Ordinal)
	{
		["Assets/Scripts/Stub/Unity.cs"] = ("Assembly-CSharp", Stub),
		["Assets/Scripts/Game/Core/Widget.cs"] = ("Assembly-CSharp", """
			using UnityEngine;
			public class Widget : MonoBehaviour
			{
				public int m_count;
				public static int Shared;
				private bool m_ready;
				public bool IsReady() => m_ready;
				public void SetReady(bool ready) { m_ready = ready; Helper(); }
				public void Awake() { }
				public override string ToString() => "Widget";
				public void Helper() { }
				public void LoadLevel() { }
				public void Record() { }
				public void Glow() { }
				public void Snapshot() { }
				protected virtual void Hit() { }
				public sealed class Part { public int Size { get; set; } }
			}
			public interface IThing { void Do(); }
			public class Thing : IThing { public void Do() { } }
			public class Lamp : Widget { protected override void Hit() { } }
			""" ),
		["Assets/Scripts/Game/Core/WidgetUser.cs"] = ("Assembly-CSharp", """
			public static class WidgetUser
			{
				public static void Use(Widget widget) => widget.SetReady(true);
			}
			""" ),
		["Assets/Scripts/Game/Levels/Level.cs"] = ("Assembly-CSharp", """
			public class Level
			{
				public bool Check(Widget widget, IThing thing) { thing.Do(); return widget.IsReady(); }
				public void Light(UnityEngine.MonoBehaviour behaviour) => behaviour.StartCoroutine("Glow");
			}
			""" ),
		["Assets/Scripts/Game/Replay/Recorder.cs"] = ("Assembly-CSharp", """
			public class Recorder
			{
				public void Run(Widget widget) { widget.Record(); new PhysicsReplay().Begin(widget); }
			}
			""" ),
		// A file 2a moves out alone, from a folder that stays: its uses of
		// its own folder are uses from outside, and Replay's uses of it are
		// from inside the group it moves with.
		["Assets/Scripts/Game/Core/PhysicsReplay.cs"] = ("Assembly-CSharp", """
			public class PhysicsReplay
			{
				public void Begin(Widget widget) => widget.Snapshot();
			}
			""" ),
		["Assets/Editor/Tool.cs"] = ("Assembly-CSharp-Editor", """
			public static class Tool
			{
				public static int Count(Widget widget) => widget.m_count + new Widget.Part().Size;
			}
			""" ),
		["Assets/Tests/Samples/SampleTests.cs"] = ("RiseAndSwine.SampleTests", """
			public static class SampleTests
			{
				private const string TypeName = "Level, Assembly-CSharp";
				public static System.Type Find() => System.Type.GetType(TypeName);
				private const string WidgetName = "Widget, Assembly-CSharp";
				public static string Method => "Load" + "Level";
				public static string Unrelated => "Do";
			}
			""" ),
	};

	// Display → expected reach and bindings ("-x" must be absent).
	private static readonly (string Display, Reach Reach, string[] Bindings)[] Expected =
	{
		("Widget.m_count", Reach.Outside, new[] { Bindings.Serialized, Bindings.LevelData }),
		("Widget.Shared", Reach.Unused, new[] { "-" + Bindings.Serialized, "-" + Bindings.LevelData }),
		("Widget.IsReady()", Reach.Game, Array.Empty<string>()),
		("Widget.SetReady(bool)", Reach.Folder, Array.Empty<string>()),
		("Widget.Awake()", Reach.Unused, new[] { Bindings.UnityMessage }),
		("Widget.ToString()", Reach.Unused, new[] { Bindings.External }),
		("Widget.Helper()", Reach.Type, Array.Empty<string>()),
		("Widget.LoadLevel()", Reach.Outside, new[] { Bindings.TestString, Bindings.Animation }),
		("Widget.Record()", Reach.Outside, Array.Empty<string>()),
		("Widget.Glow()", Reach.Unused, new[] { Bindings.Reflection }),
		("Widget.Hit()", Reach.Unused, Array.Empty<string>()),
		("Widget.Part.Size", Reach.Outside, Array.Empty<string>()),
		("Thing.Do()", Reach.Game, new[] { "-" + Bindings.TestString }),
		("IThing.Do()", Reach.Game, Array.Empty<string>()),
		("Lamp.Hit()", Reach.Unused, new[] { "-" + Bindings.External }),
		("Widget", Reach.Outside, new[] { Bindings.UnityScript, Bindings.LevelComponent }),
		("Level", Reach.Outside, new[] { Bindings.TestString }),
		("Recorder", Reach.Unused, Array.Empty<string>()),
		("Widget.Snapshot()", Reach.Outside, Array.Empty<string>()),
		("PhysicsReplay.Begin(Widget)", Reach.Folder, Array.Empty<string>()),
		("PhysicsReplay", Reach.Folder, Array.Empty<string>()),
	};

	public static int Run()
	{
		var failures = new List<string>();
		var options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
		var references = new List<MetadataReference> { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) };
		var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
		references.Add(MetadataReference.CreateFromFile(Path.Combine(runtime, "System.Runtime.dll")));
		var compilationOptions = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
		CSharpCompilation Project(string name, params MetadataReference[] extra) => CSharpCompilation.Create(name,
			Files.Where(f => f.Value.Project == name).Select(f => CSharpSyntaxTree.ParseText(f.Value.Text, options, f.Key)),
			references.Concat(extra), compilationOptions);
		var game = Project("Assembly-CSharp");
		var compilations = new Dictionary<string, CSharpCompilation>(StringComparer.Ordinal)
		{
			["Assembly-CSharp"] = game,
			["Assembly-CSharp-Editor"] = Project("Assembly-CSharp-Editor", game.ToMetadataReference()),
			["RiseAndSwine.SampleTests"] = Project("RiseAndSwine.SampleTests"),
		};
		foreach (var (name, compilation) in compilations)
		{
			foreach (var error in compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
				failures.Add($"fixture {name} does not compile: {error}");
		}
		var allTypes = compilations.Values.SelectMany(c => NameGuards.AllTypes(c.Assembly.GlobalNamespace)).ToList();
		var facts = new Facts
		{
			Guards = new NameGuards { Lookups = new[] { (NameGuards.Animation, "Widget", "LoadLevel") }, AllowPublic = true },
			Uses = ReflectionUses.Find(compilations, allTypes, ""),
			LevelComponents = new HashSet<string>(StringComparer.Ordinal) { "Widget" },
			LevelDataMembers = new HashSet<(string Type, string Name)> { ("Widget", "m_count") },
			Root = "",
		};
		// The player has everything but Recorder.Run: it is Editor-only.
		var entries = Inventory.Collect(compilations, facts, null);
		var byDisplay = entries.ToDictionary(e => e.Display, StringComparer.Ordinal);
		foreach (var (display, reach, bindings) in Expected)
		{
			if (!byDisplay.TryGetValue(display, out var entry))
			{
				failures.Add($"{display}: not listed");
				continue;
			}
			if (entry.Reach != reach)
				failures.Add($"{display}: reach {entry.Reach}, expected {reach} (consumers {string.Join(", ", entry.Consumers.Keys)})");
			foreach (var binding in bindings)
			{
				var absent = binding.StartsWith('-');
				if (entry.Bindings.Contains(binding.TrimStart('-')) == absent)
					failures.Add($"{display}: binding {binding.TrimStart('-')} {(absent ? "present" : "missing")} (has {string.Join(", ", entry.Bindings)})");
			}
		}
		void Expect(bool condition, string what)
		{
			if (!condition)
				failures.Add(what);
		}
		Expect(byDisplay.TryGetValue("Widget.IsReady()", out var query) && query.Candidate == "query", "Widget.IsReady() is a query candidate");
		Expect(byDisplay.TryGetValue("Widget.SetReady(bool)", out var setter) && setter.Candidate == "setter", "Widget.SetReady(bool) is a setter candidate");
		Expect(byDisplay.TryGetValue("Lamp.Hit()", out var hit) && hit.Follows == "M:Widget.Hit", "Lamp.Hit() follows Widget.Hit()");
		Expect(byDisplay.TryGetValue("Widget.m_count", out var count) && count.UnityObjectField && count.Consumers.ContainsKey("Editor"), "Widget.m_count is a public field used by the Editor");
		Expect(byDisplay.TryGetValue("Widget.Record()", out var record) && record.Consumers.ContainsKey("Replay (2a)"), "Widget.Record() is used by Replay, which 2a moves out");
		Expect(byDisplay.TryGetValue("Widget.Snapshot()", out var snapshot) && snapshot.Consumers.ContainsKey("Replay (2a)"),
			"Widget.Snapshot() is used by Core/PhysicsReplay.cs, which 2a moves out of Core");
		Expect(!byDisplay.ContainsKey("Widget.m_ready"), "a private field is not listed");
		Expect(entries.All(e => e.Bindings.All(b => !b.StartsWith('~'))), "no use marker is left among the bindings");
		Expect(!byDisplay.ContainsKey("Tool") && !byDisplay.ContainsKey("SampleTests"), "only game code is listed");

		// Editor-only: what the player's surface lacks.
		var player = entries.Select(e => e.Id).Where(id => id != "M:Recorder.Run(Widget)").ToHashSet(StringComparer.Ordinal);
		var withPlayer = Inventory.Collect(compilations, facts, player).ToDictionary(e => e.Display, StringComparer.Ordinal);
		Expect(withPlayer["Recorder.Run(Widget)"].EditorOnly && !withPlayer["Recorder"].EditorOnly, "Recorder.Run is Editor-only when the player lacks it");

		foreach (var failure in failures)
			Console.WriteLine("FAIL " + failure);
		Console.WriteLine(failures.Count == 0 ? $"GameApi self-test passed ({Expected.Length + 10} cases)." : $"{failures.Count} failure(s).");
		return failures.Count == 0 ? 0 : 1;
	}
}
