using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace MoveStatics;

// A small game with an old base type whose static accessors move to a new
// static class and to an existing type, as H3g-2 moves WPFMonoBehaviour's:
// the moved code, every kind of use, the reset split and the reflection by
// name, then the refusals.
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
					return Far(1f) + Stays();
				}

				private static object Label(object field, string name) => field;
			}
		}
		""";

	private const string Plan = """
		{
		  "newTypes": [ { "name": "Game.Core.Scene", "file": "Assets/Scene.cs", "summary": "The scene's objects.", "usingsFrom": "Assets/Base.cs" } ],
		  "moves": [
		    { "assembly": "Game", "old": "P:Game.Core.Base.manager", "new": "P:Game.Core.Scene.Manager" },
		    { "assembly": "Game", "old": "F:Game.Core.Base.s_manager", "new": "F:Game.Core.Scene.CachedManager", "access": "internal" },
		    { "assembly": "Game", "old": "P:Game.Core.Base.data", "new": "P:Game.Core.Data.Current" },
		    { "assembly": "Game", "old": "F:Game.Core.Base.s_data", "new": "F:Game.Core.Data.s_current", "access": "private" },
		    { "assembly": "Game", "old": "M:Game.Core.Base.Far(System.Single)", "new": "M:Game.Core.Scene.Far(System.Single)", "locals": { "camera2": "camera", "result2": "far" } },
		    { "assembly": "Game", "old": "M:Game.Core.Base.Find``1", "new": "M:Game.Core.Scene.FindFirst``1" }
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
			["Assets/Engine.cs"] = Engine, ["Assets/Base.cs"] = Old, ["Assets/Data.cs"] = DataFile, ["Assets/User.cs"] = UserFile,
		};
		var result = Apply(sources, Plan, out var plan);
		Expect(result.Problems.Count == 0, "the plan applies: " + string.Join(" | ", result.Problems));
		if (result.Problems.Count > 0)
			return Done(failures);
		var after = new Dictionary<string, string>(sources);
		foreach (var (file, text) in result.Outputs)
			after[file] = text;
		var errors = Compile(after).GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
		Expect(errors.Count == 0, "the moved code compiles: " + string.Join(" | ", errors.Take(3)));

		var user = result.Outputs["Assets/User.cs"];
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
		Expect(result.Notes.Any(n => n.Contains("\"s_manager\"", StringComparison.Ordinal)), "a string naming a moved member is listed for review");

		var scene = result.Outputs["Assets/Scene.cs"];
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
		var data = result.Outputs["Assets/Data.cs"];
		foreach (var text in new[] { "public static Data Current", "if (s_current)", "s_current = UnityEngine.Object.FindAnyObjectByType<Data>();",
			"private static void ResetStatics()\n\t\t{\n\t\t\ts_current = null;\n\t\t}", "\t\tprivate static Data s_current;\n\t}\n}" })
		{
			Expect(data.Contains(text, StringComparison.Ordinal), $"Data.cs: {text.Split('\n').First(l => l.Trim().Length > 0).Trim()}");
		}
		var base_ = result.Outputs["Assets/Base.cs"];
		Expect(!base_.Contains("ResetStatics", StringComparison.Ordinal) && !base_.Contains("s_manager", StringComparison.Ordinal)
			&& base_.Contains("public static int Stays() => 1;", StringComparison.Ordinal) && !base_.Contains("Dead", StringComparison.Ordinal) && base_.Contains("public int Instance() => 2;", StringComparison.Ordinal),
			"Base.cs keeps only what stays, and the emptied reset is gone");
		Expect(result.ProofMapping.Any(m => m.Old == "M:Game.Core.Base.ResetStatics" && m.New == "M:Game.Core.Scene.ResetStatics")
			&& result.ProofMapping.Count == plan.Moves.Count + 1, "the proof mapping has every move and the reset");
		Expect(result.ExpectedDifferences.Count == 4 && result.ExpectedDifferences.Any(d => d.StartsWith("Game.Play.User.Use()", StringComparison.Ordinal)), "the two reset methods, the deleted member and the reflection are the expected IL differences: " + string.Join(" | ", result.ExpectedDifferences));

		void Refused(string what, string planText, string needle, Dictionary<string, string>? changed = null)
		{
			var refused = Apply(changed ?? sources, planText, out _);
			Expect(refused.Problems.Any(p => p.Contains(needle, StringComparison.Ordinal)), $"refuses {what}: {string.Join(" | ", refused.Problems)}");
		}
		Refused("an instance member", Plan.Replace("\"moves\": [", "\"moves\": [ { \"assembly\": \"Game\", \"old\": \"M:Game.Core.Base.Instance\", \"new\": \"M:Game.Core.Scene.Instance\" },"), "not static");
		Refused("deleting a member that is used", Plan.Replace("Base.Dead", "Base.Stays"), "still has 2 uses");
		Refused("a member that does not exist", Plan.Replace("Base.Far(System.Single)", "Base.Near(System.Single)"), "not found");
		Refused("a new type in another namespace", Plan.Replace("Game.Core.Scene", "Game.Other.Scene"), "another namespace");
		Refused("a use inside nameof", Plan, "inside nameof",
			new Dictionary<string, string>(sources) { ["Assets/User.cs"] = UserFile.Replace("var g = \"s_manager\";", "var g = nameof(Base.manager);") });
		return Done(failures);
	}

	private static int Done(int failures)
	{
		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}

	private static Result Apply(Dictionary<string, string> sources, string planText, out Plan plan)
	{
		var path = Path.GetTempFileName();
		File.WriteAllText(path, planText);
		plan = MoveStatics.Plan.Load(path);
		File.Delete(path);
		var compilation = Compile(sources);
		var trees = compilation.SyntaxTrees.ToDictionary(t => t.FilePath, t => t, StringComparer.Ordinal);
		var project = new Project("Game", compilation, trees);
		return Mover.Apply(new List<Project> { project }, plan, sources.Keys.ToHashSet(StringComparer.Ordinal), file => sources[file]);
	}

	private static CSharpCompilation Compile(Dictionary<string, string> sources)
	{
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p));
		return CSharpCompilation.Create("Game", sources.Select(s => CSharpSyntaxTree.ParseText(s.Value, path: s.Key)), references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
	}
}
