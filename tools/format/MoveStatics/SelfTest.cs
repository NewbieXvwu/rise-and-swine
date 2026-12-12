using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MoveStatics;

// A small game with an old base type whose static accessors move to a new
// static class and to an existing type, as H3g-2 moves WPFMonoBehaviour's,
// and a second assembly that uses them: the moved code, every kind of use,
// the reset split, the reflection by name and the deletion, then the
// refusals and the checks on the edited sources (Pipeline.Verify), all
// through the path the tool runs.
internal static class SelfTest
{
	private const string Engine = """
		namespace UnityEngine
		{
			public class Object
			{
				public static implicit operator bool(Object o) => o is not null;
				public static T[] FindObjectsByType<T>() => null;
				public static T FindAnyObjectByType<T>() => default;
			}
			public class Component : Object { }
			public class MonoBehaviour : Component { }
			public class ScriptableObject : Object { }
			public class Camera : Component { public static Camera main => null; public float farClipPlane; }
			public enum RuntimeInitializeLoadType { SubsystemRegistration }
			public sealed class RuntimeInitializeOnLoadMethodAttribute : System.Attribute
			{
				public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { }
			}
		}
		""";

	private const string Old = """
		using UnityEngine;

		namespace Game.Core
		{
			public class Manager : MonoBehaviour { }

			public class Base : MonoBehaviour
			{
				public static Manager manager
				{
					get
					{
						if (Base.s_manager)
						{
							return Base.s_manager;
						}
						Manager[] array = FindObjectsByType<Manager>();
						if (array.Length > 0)
						{
							Base.s_manager = array[0];
						}
						return Base.s_manager;
					}
				}

				public static Data data
				{
					get
					{
						if (Base.s_data)
						{
							return Base.s_data;
						}
						Base.s_data = FindAnyObjectByType<Data>();
						return Base.s_data;
					}
				}

				public static float Far(float z)
				{
					Camera camera2 = Camera.main;
					float result2 = camera2.farClipPlane + z + Stays();
					return result2;
				}

				public static int Stays() => 1;

				#if EDITOR
				public static Data EditorData
				{
					get => s_editorData;
					set => s_editorData = value;
				}
				#endif

				public static int AfterEditor() => 4;

				public static int Dead() => 3;

				public static T Find<T>() where T : Object => FindAnyObjectByType<T>();

				public int Instance() => 2;

				// Without a domain reload, put back what the type initializer set.
				[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
				private static void ResetStatics()
				{
					Base.s_manager = null;
					Base.s_data = null;
				}

				protected static Manager s_manager;

				protected static Data s_data;

				protected static Data s_editorData;
			}
		}
		""";

	private const string DataFile = """
		using UnityEngine;

		namespace Game.Core
		{
			public class Data : ScriptableObject
			{
				public int Value;
			}
		}
		""";

	private const string UserFile = """
		using System.Reflection;
		using Game.Core;

		namespace Game.Play
		{
			public class User : Base
			{
				public float Use()
				{
					var a = manager;
					var b = Base.manager;
					var c = data.Value + Base.data.Value;
					var d = Find<Manager>();
					var e = Base.s_manager;
					var f = Label(typeof(Base).GetField("s_data", BindingFlags.Static | BindingFlags.NonPublic), "Base.s_data");
					var g = "s_manager";
					var h = Base.EditorData;
					var i = AfterEditor();
					return Far(1f) + Stays();
				}

				private static object Label(object field, string name) => field;
			}
		}
		""";

	private const string ClientFile = """
		namespace Game.Client
		{
			public static class Remote
			{
				public static object Use() => Game.Core.Base.manager;

				public static int Count() => Game.Core.Base.Stays();
			}
		}
		""";

	private const string Plan = """
		{
		  "newTypes": [ { "name": "Game.Core.Scene", "file": "Game/Scene.cs", "summary": "The scene's objects.", "usingsFrom": "Game/Base.cs" } ],
		  "moves": [
		    { "assembly": "Game", "old": "P:Game.Core.Base.manager", "new": "P:Game.Core.Scene.Manager" },
		    { "assembly": "Game", "old": "F:Game.Core.Base.s_manager", "new": "F:Game.Core.Scene.CachedManager", "access": "internal" },
		    { "assembly": "Game", "old": "P:Game.Core.Base.data", "new": "P:Game.Core.Data.Current" },
		    { "assembly": "Game", "old": "F:Game.Core.Base.s_data", "new": "F:Game.Core.Data.s_current", "access": "private" },
		    { "assembly": "Game", "old": "M:Game.Core.Base.Far(System.Single)", "new": "M:Game.Core.Scene.Far(System.Single)", "locals": { "camera2": "camera", "result2": "far" } },
		    { "assembly": "Game", "old": "M:Game.Core.Base.Find``1", "new": "M:Game.Core.Scene.FindFirst``1" },
		    { "assembly": "Game", "old": "P:Game.Core.Base.EditorData", "new": "P:Game.Core.Data.CurrentForTests", "editorOnly": true },
		    { "assembly": "Game", "old": "F:Game.Core.Base.s_editorData", "new": "F:Game.Core.Data.s_editorCurrent", "access": "private" },
		    { "assembly": "Game", "old": "M:Game.Core.Base.AfterEditor", "new": "M:Game.Core.Scene.AfterEditor" }
		  ],
		  "delete": [ "M:Game.Core.Base.Dead" ]
		}
		""";

	public static int Run()
	{
		var failures = 0;
		void Expect(bool ok, string what)
		{
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
			failures += ok ? 0 : 1;
		}

		var sources = new Dictionary<string, string>
		{
			["Game/Engine.cs"] = Engine, ["Game/Base.cs"] = Old, ["Game/Data.cs"] = DataFile, ["Game/User.cs"] = UserFile,
			["Client/Client.cs"] = ClientFile,
		};
		var result = Run(sources, Plan, out var plan);
		Expect(result.Problems.Count == 0, "the plan applies and the edited sources pass Verify: " + string.Join(" | ", result.Problems));
		if (result.Problems.Count > 0)
			return Done(failures);

		var user = result.Outputs["Game/User.cs"];
		foreach (var line in new[]
		{
			"var a = Scene.Manager;", "var b = Scene.Manager;", "var c = Data.Current.Value + Data.Current.Value;",
			"var d = Scene.FindFirst<Manager>();", "var e = Scene.CachedManager;",
			"var f = Label(typeof(Data).GetField(\"s_current\", BindingFlags.Static | BindingFlags.NonPublic), \"Data.s_current\");",
			"return Scene.Far(1f) + Stays();",
		})
		{
			Expect(user.Contains(line, StringComparison.Ordinal), $"User.cs: {line}");
		}
		Expect(user.Contains("var h = Data.CurrentForTests;", StringComparison.Ordinal) && user.Contains("var i = Scene.AfterEditor();", StringComparison.Ordinal),
			"an Editor-only property and the member after its block move and their uses are rewritten");
		Expect(result.Outputs.TryGetValue("Client/Client.cs", out var client) && client.Contains("public static object Use() => Game.Core.Scene.Manager;", StringComparison.Ordinal)
			&& client.Contains("Game.Core.Base.Stays()", StringComparison.Ordinal), "another assembly's qualified use is rewritten with its namespace");
		Expect(result.Notes.Any(n => n.Contains("\"s_manager\"", StringComparison.Ordinal)), "a string naming a moved member is listed for review");

		var scene = result.Outputs["Game/Scene.cs"];
		foreach (var text in new[]
		{
			"namespace Game.Core\n{\n\t/// <summary>\n\t/// The scene's objects.\n\t/// </summary>\n\tpublic static class Scene\n\t{",
			"\t\tpublic static Manager Manager\n", "if (CachedManager)", "Manager[] array = UnityEngine.Object.FindObjectsByType<Manager>();",
			"Camera camera = Camera.main;", "float far = camera.farClipPlane + z + Base.Stays();", "return far;",
			"public static T FindFirst<T>() where T : Object => UnityEngine.Object.FindAnyObjectByType<T>();",
			"\t\t// Without a domain reload, put back what the type initializer set.\n\t\t[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]\n\t\tprivate static void ResetStatics()\n\t\t{\n\t\t\tCachedManager = null;\n\t\t}",
			"\t\tinternal static Manager CachedManager;\n",
		})
		{
			Expect(scene.Contains(text, StringComparison.Ordinal), $"Scene.cs: {text.Split('\n').Last(l => l.Trim().Length > 0).Trim()}");
		}
		var data = result.Outputs["Game/Data.cs"];
		Expect(data.Contains("#if EDITOR", StringComparison.Ordinal) && data.Contains("#endif", StringComparison.Ordinal)
			&& data.IndexOf("#if EDITOR", StringComparison.Ordinal) < data.IndexOf("public static Data CurrentForTests", StringComparison.Ordinal)
			&& data.IndexOf("public static Data CurrentForTests", StringComparison.Ordinal) < data.IndexOf("#endif", StringComparison.Ordinal)
			&& !data.Contains("EditorData", StringComparison.Ordinal), "Data.cs: the Editor-only property keeps its #if block");
		foreach (var text in new[] { "public static Data Current", "if (s_current)", "s_current = UnityEngine.Object.FindAnyObjectByType<Data>();",
			"private static void ResetStatics()\n\t\t{\n\t\t\ts_current = null;\n\t\t}", "\t\tprivate static Data s_current;" })
		{
			Expect(data.Contains(text, StringComparison.Ordinal), $"Data.cs: {text.Split('\n').First(l => l.Trim().Length > 0).Trim()}");
		}
		var base_ = result.Outputs["Game/Base.cs"];
		Expect(!base_.Contains("#if", StringComparison.Ordinal) && !base_.Contains("#endif", StringComparison.Ordinal)
			&& !scene.Contains("#endif", StringComparison.Ordinal) && scene.Contains("public static int AfterEditor() => 4;", StringComparison.Ordinal),
			"the #if block leaves with the property and the next member carries no stray #endif");
		Expect(!base_.Contains("ResetStatics", StringComparison.Ordinal) && !base_.Contains("s_manager", StringComparison.Ordinal)
			&& base_.Contains("public static int Stays() => 1;", StringComparison.Ordinal) && !base_.Contains("Dead", StringComparison.Ordinal)
			&& base_.Contains("public int Instance() => 2;", StringComparison.Ordinal),
			"Base.cs keeps only what stays, and the emptied reset is gone");
		Expect(result.ExpectedDifferences.Count == 4 && result.ExpectedDifferences.Any(d => d.StartsWith("Game.Play.User.Use()", StringComparison.Ordinal)),
			"the two reset methods, the deleted member and the reflection are the expected IL differences: " + string.Join(" | ", result.ExpectedDifferences));

		// Pipeline.Verify on edited sources that break its invariants.
		void Broken(string what, Func<Dictionary<string, string>, Dictionary<string, string>> edit, string needle)
		{
			var workspace = Workspace(sources);
			var before = workspace.Build(overlay: null, plan: null);
			var applied = Mover.Apply(before, plan, sources.Keys.ToHashSet(StringComparer.Ordinal), workspace.ReadFile);
			var edited = edit(new Dictionary<string, string>(applied.Outputs));
			applied.Outputs.Clear();
			foreach (var (file, text) in edited)
				applied.Outputs[file] = text;
			Pipeline.Verify(workspace, before, plan, applied);
			Expect(applied.Problems.Any(p => p.Contains(needle, StringComparison.Ordinal)), $"Verify rejects {what}: {string.Join(" | ", applied.Problems)}");
		}
		Broken("a use rewritten to another member", o => { o["Game/User.cs"] = o["Game/User.cs"].Replace("var b = Scene.Manager;", "var b = Scene.FindFirst<Manager>();"); return o; },
			"P:Game.Core.Base.manager: 3 uses before, 3 rewritten, 2 uses of P:Game.Core.Scene.Manager after");
		Broken("an old member left in place", o => { o["Game/Base.cs"] = Old.Replace("public static int Dead() => 3;", ""); return o; },
			"P:Game.Core.Base.manager: still declared after the move");
		Broken("a deleted member left in place", o => { o["Game/Base.cs"] = o["Game/Base.cs"].Replace("public static int Stays() => 1;", "public static int Stays() => 1;\n\n\t\tpublic static int Dead() => 3;"); return o; },
			"M:Game.Core.Base.Dead: still declared after the move");
		Broken("a use the edit left out", o => { o.Remove("Client/Client.cs"); return o; }, "Client does not compile after the move");

		void Refused(string what, string planText, string needle, Dictionary<string, string>? changed = null)
		{
			var refused = Run(changed ?? sources, planText, out _);
			Expect(refused.Problems.Any(p => p.Contains(needle, StringComparison.Ordinal)), $"refuses {what}: {string.Join(" | ", refused.Problems)}");
		}
		Dictionary<string, string> With(string file, string text) => new(sources) { [file] = text };
		Refused("an instance member", Plan.Replace("\"moves\": [", "\"moves\": [ { \"assembly\": \"Game\", \"old\": \"M:Game.Core.Base.Instance\", \"new\": \"M:Game.Core.Scene.Instance\" },"), "not static");
		Refused("deleting a member that is used", Plan.Replace("Base.Dead", "Base.Stays"), "still has 3 uses");
		Refused("deleting a member another assembly uses", Plan, "M:Game.Core.Base.Dead: still has 1 uses",
			With("Client/Client.cs", ClientFile.Replace("Game.Core.Base.Stays()", "Game.Core.Base.Dead()")));
		Refused("a member that does not exist", Plan.Replace("Base.Far(System.Single)", "Base.Near(System.Single)"), "not found");
		Refused("a new type in another namespace", Plan.Replace("Game.Core.Scene", "Game.Other.Scene"), "another namespace");
		Refused("a use inside nameof", Plan, "inside nameof", With("Game/User.cs", UserFile.Replace("var g = \"s_manager\";", "var g = nameof(Base.manager);")));
		Refused("a move from a type with a static constructor", Plan, "Game.Core.Base has a static constructor",
			With("Game/Base.cs", Old.Replace("public int Instance() => 2;", "public int Instance() => 2;\n\n\t\tstatic Base() { }")));
		Refused("a move to a type with a static field initializer", Plan, "Game.Core.Data: has a static constructor or static initializers",
			With("Game/Data.cs", DataFile.Replace("public int Value;", "public int Value;\n\t\tprivate static int s_count = 1;")));
		Refused("a moved field with an initializer", Plan, "F:Game.Core.Base.s_data: has an initializer",
			With("Game/Base.cs", Old.Replace("protected static Data s_data;", "protected static Data s_data = null;")));
		Refused("a reset split across types that reads state", Plan, "reads state",
			With("Game/Base.cs", Old.Replace("Base.s_data = null;", "Base.s_data = Base.data;")));

		var defaulted = Run(With("Game/Base.cs", Old.Replace("protected static Data s_data;", "static Data s_data;")), Plan, out _);
		Expect(defaulted.Problems.Count == 0 && defaulted.Outputs["Game/Data.cs"].Contains("\t\tprivate static Data s_current;", StringComparison.Ordinal),
			"a field declared without an access modifier gets the plan's: " + string.Join(" | ", defaulted.Problems));
		return Done(failures);
	}

	private static int Done(int failures)
	{
		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}

	private static Result Run(Dictionary<string, string> sources, string planText, out Plan plan)
	{
		var path = Path.GetTempFileName();
		File.WriteAllText(path, planText);
		plan = MoveStatics.Plan.Load(path);
		File.Delete(path);
		return Pipeline.Run(Workspace(sources), plan, sources.Keys.ToHashSet(StringComparer.Ordinal));
	}

	// Game/ is one assembly, Client/ another that references it.
	private static Workspace Workspace(Dictionary<string, string> sources)
	{
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
		var parse = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: new[] { "EDITOR" });
		var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
		List<string> In(string folder) => sources.Keys.Where(k => k.StartsWith(folder, StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal).ToList();
		return new Workspace
		{
			Assemblies = new()
			{
				new("Game", In("Game/"), references, new(), parse, options),
				new("Client", In("Client/"), references, new() { "Game" }, parse, options),
			},
			ReadFile = file => sources[file],
		};
	}
}
