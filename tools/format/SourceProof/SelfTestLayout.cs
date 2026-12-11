using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SourceProof;

// --partial-split and --member-moves (IlLayout, IlMoves): a class split into
// partial files and members moved to another type are accepted; a field
// order change, a changed body, a new type, a moved nested type, a type
// defined in another place and anything outside a move's mapping are not.
internal static partial class SelfTest
{
	private const string LayoutFolder = "Assets/Scripts/Game";

	// The program a partial split works on. {0} is Widget's fields, {1} its
	// other members; the members of a part file are passed separately.
	private const string WidgetMembers = """
			public int Count => m_count;
			public event Action Changed { add { } remove { } }
			private void Lambdas() { Func<int> f = () => 1; f(); int x = m_count; Action g = () => x++; g(); }
			private IEnumerable<int> Items() { yield return m_count; yield return (int)m_scale; }
			public static int Twice(int v) => v * 2;
		""";

	private const string WidgetFields = "private int m_count; private float m_scale = 2f;";

	private static string Widget(string fields, string members, bool partial = true) =>
		"using System; using System.Collections.Generic;\n"
		+ $"public {(partial ? "partial " : "")}class Widget {{ {fields}\n{members}\n}}\n";

	private static string Part(string members) =>
		$"using System; using System.Collections.Generic;\npublic partial class Widget {{\n{members}\n}}\n";

	// Unity's generated MonoScript table for these files: "path|types", types
	// ";"-separated, each "Namespace|Name" or "Outer|Nested", "!" before a type
	// for the 01000000 flags the generator gives a type declared in several
	// files.
	private static string MonoScriptSource(params string[] entries)
	{
		var paths = new List<byte>();
		var types = new List<byte>();
		var typeCount = 0;
		foreach (var entry in entries)
		{
			var parts = entry.Split('|', 2);
			var names = parts[1].Length == 0 ? Array.Empty<string>() : parts[1].Split(';');
			// A long build folder keeps every array over 127 bytes on both
			// sides, as in a real assembly, so its length is loaded with the
			// same opcode (ldc.i4, not ldc.i4.s) and the body keeps its size.
			var path = Encoding.UTF8.GetBytes("\\private\\tmp\\sourceproof-self-test-build-folder-long-enough-for-the-paths-table\\" + parts[0].Replace('/', '\\'));
			paths.AddRange(BitConverter.GetBytes(names.Length).Reverse());
			paths.AddRange(BitConverter.GetBytes(path.Length).Reverse());
			paths.AddRange(path);
			foreach (var name in names)
			{
				var text = Encoding.UTF8.GetBytes(name.TrimStart('!'));
				types.AddRange(name.StartsWith('!') ? new byte[] { 1, 0, 0, 0 } : new byte[4]);
				types.Add((byte)text.Length);
				types.AddRange(text);
				typeCount++;
			}
		}
		return $$"""
			internal class UnitySourceGeneratedAssemblyMonoScriptTypes_v1
			{
				private struct MonoScriptData { public byte[] FilePathsData; public byte[] TypesData; public int TotalTypes; public int TotalFiles; public bool IsEditorOnly; }
				private static MonoScriptData Get()
				{
					MonoScriptData result = default;
					result.FilePathsData = new byte[] { {{string.Join(", ", paths)}} };
					result.TypesData = new byte[] { {{string.Join(", ", types)}} };
					result.TotalFiles = {{entries.Length}};
					result.TotalTypes = {{typeCount}};
					result.IsEditorOnly = false;
					return result;
				}
			}
			""";
	}

	// Compiles the files in the order given (Unity's: sorted by path), each
	// a syntax tree with its path.
	private static void CompileFiles(string directory, string name, (string Path, string Source)[] files, List<MetadataReference> references)
	{
		var trees = files.Select(f => CSharpSyntaxTree.ParseText(f.Source, path: f.Path)).ToArray();
		var compilation = CSharpCompilation.Create(name, trees, references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
		var result = compilation.Emit(Path.Combine(directory, name + ".dll"));
		if (!result.Success)
			throw new InvalidOperationException($"self-test source {name} does not compile: {string.Join("; ", result.Diagnostics)}");
	}

	private static int LayoutCases()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var search = new List<string> { directory, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
			var failures = 0;
			var index = 0;
			const string main = LayoutFolder + "/Widget.cs";
			const string part = LayoutFolder + "/Widget.Parts.cs";
			const string other = LayoutFolder + "/Widget.Other.cs";
			const string table = "Assets/Scripts/MonoScript.g.cs";
			var baseFiles = new[]
			{
				(other, "public class Other { }"),
				(main, Widget(WidgetFields, WidgetMembers, partial: false)),
				(table, MonoScriptSource(other + "||Other", main + "||Widget")),
			};
			// The members after Count, moved to Widget.Parts.cs, which sorts
			// before Widget.cs, so they are compiled first.
			var countLine = WidgetMembers.Split('\n')[0];
			var moved = WidgetMembers[(countLine.Length + 1)..];
			var splitFiles = new[]
			{
				(other, "public class Other { }"),
				(part, Part(moved)),
				(main, Widget(WidgetFields, countLine)),
				(table, MonoScriptSource(other + "||Other", part + "|!|Widget", main + "|!|Widget")),
			};
			void Check(string name, (string, string)[] before, (string, string)[] after, bool same, string? expected = null,
				List<MetadataReference>? references = null)
			{
				var folder = Path.Combine(directory, (index++).ToString());
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				CompileFiles(Path.Combine(folder, "base"), "Client", before, references ?? runtime);
				CompileFiles(Path.Combine(folder, "head"), "Client", after, references ?? runtime);
				var output = new StringWriter();
				var previous = Console.Out;
				Console.SetOut(output);
				int result;
				try
				{
					result = IlLayout.Run(Path.Combine(folder, "base", "Client.dll"), Path.Combine(folder, "head", "Client.dll"), null, search, false, null);
				}
				finally
				{
					Console.SetOut(previous);
				}
				var text = output.ToString().Trim().Replace("\n", " ");
				var ok = (same ? result == 0 : result != 0) && (expected == null || text.Contains(expected, StringComparison.Ordinal));
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (partial split): {name}: {text}");
				failures += ok ? 0 : 1;
			}
			(string, string)[] Replace((string, string)[] files, string path, string source) =>
				files.Select(f => f.Item1 == path ? (path, source) : f).ToArray();

			Check("the same source built twice", baseFiles, baseFiles, same: true);
			Check("methods, an event, an iterator and lambdas moved to a part file that sorts first", baseFiles, splitFiles, same: true);
			Check("members reordered in one file", baseFiles,
				Replace(baseFiles, main, Widget(WidgetFields, string.Join("\n", WidgetMembers.Split('\n').Reverse()), partial: false)), same: true);
			Check("two fields swapped", baseFiles,
				Replace(baseFiles, main, Widget("private float m_scale = 2f; private int m_count;", WidgetMembers, partial: false)), same: false);
			Check("a field moved to a part file", baseFiles,
				Replace(Replace(splitFiles, part, Part("private float m_scale = 2f;\n" + moved)), main, Widget("private int m_count;", countLine)),
				same: false, expected: "m_scale");
			var auto = Widget(WidgetFields, "public int Size { get; set; }\n" + WidgetMembers, partial: false);
			Check("an auto-property moved to a part file (its backing field moves)", Replace(baseFiles, main, auto),
				Replace(Replace(splitFiles, part, Part("public int Size { get; set; }\n" + moved)), main, Widget(WidgetFields, countLine)),
				same: false, expected: "k__BackingField");
			Check("a moved method's body changed", baseFiles,
				Replace(splitFiles, part, Part(moved.Replace("v * 2", "v + v"))), same: false);
			Check("a part file that declares a new type", baseFiles,
				Replace(Replace(splitFiles, part, Part(moved) + "public class Gadget { }\n"), table,
					MonoScriptSource(other + "||Other", part + "|!|Widget;|Gadget", main + "|!|Widget")),
				same: false, expected: "declares |Gadget, a type the base does not have");
			Check("the type left the file named after it", baseFiles,
				Replace(splitFiles, table, MonoScriptSource(other + "||Other", part + "|!|Widget", main + "|")),
				same: false, expected: "Widget.cs lists other types");
			Check("a part file without the flag of a type in several files", baseFiles,
				Replace(splitFiles, table, MonoScriptSource(other + "||Other", part + "||Widget", main + "|!|Widget")),
				same: false, expected: "expected 01000000");
			Check("the flag of a type in several files on a type in one file", baseFiles,
				Replace(baseFiles, table, MonoScriptSource(other + "||Other", main + "|!|Widget")),
				same: false, expected: "expected 00000000");
			var nested = "public enum Kind { A, B }\n";
			Check("a nested type moved to a part file", Replace(Replace(baseFiles, main, Widget(WidgetFields, nested + WidgetMembers, partial: false)), table,
					MonoScriptSource(other + "||Other", main + "||Widget;Widget|Kind")),
				Replace(Replace(splitFiles, part, Part(nested + moved)), table,
					MonoScriptSource(other + "||Other", part + "|!|Widget;Widget|Kind", main + "|!|Widget")),
				same: false, expected: "Widget.cs lists other types");
			// A MonoBehaviour in several files binds to the file named after it.
			const string engine = "Assets/Scripts/Engine.cs";
			const string stubs = "namespace UnityEngine { public class Object { } public class Component : Object { } "
				+ "public class Behaviour : Component { } public class MonoBehaviour : Behaviour { } }";
			const string legacy = LayoutFolder + "/Widget.Legacy.cs";
			string Component(string members) =>
				"using System; using System.Collections.Generic;\npublic partial class Widget : UnityEngine.MonoBehaviour {\n" + members + "\n}\n";
			Check("a MonoBehaviour split beside the file named after it",
				new[] { (engine, stubs), (main, Component(WidgetFields + "\n" + WidgetMembers)), (table, MonoScriptSource(main + "||Widget")) },
				new[] { (engine, stubs), (part, Part(moved)), (main, Component(WidgetFields + "\n" + countLine)),
					(table, MonoScriptSource(part + "|!|Widget", main + "|!|Widget")) }, same: true);
			Check("a MonoBehaviour split with no file named after it",
				new[] { (engine, stubs), (legacy, Component(WidgetFields + "\n" + WidgetMembers)), (table, MonoScriptSource(legacy + "||Widget")) },
				new[] { (engine, stubs), (legacy, Component(WidgetFields + "\n" + countLine)), (part, Part(moved)),
					(table, MonoScriptSource(legacy + "|!|Widget", part + "|!|Widget")) }, same: false, expected: "none is Widget.cs");
			Check("a MonoBehaviour split into a new file named after it",
				new[] { (engine, stubs), (legacy, Component(WidgetFields + "\n" + WidgetMembers)), (table, MonoScriptSource(legacy + "||Widget")) },
				new[] { (engine, stubs), (legacy, Component(WidgetFields + "\n" + countLine)), (main, Part(moved)),
					(table, MonoScriptSource(legacy + "|!|Widget", main + "|!|Widget")) }, same: false, expected: "binds it to another file, Assets/Scripts/Game/Widget.cs");
			// Caller information: the compiler passes the path and line of the
			// call to a Unity method's [CallerFilePath] and [CallerLineNumber]
			// parameters, and a moved call has others; an argument written out
			// to a first-party method is compared as written.
			var unity = Compile(directory, "Unity.RenderPipelines.Core.Runtime", """
				using System.Runtime.CompilerServices;
				namespace UnityEngine.Rendering { public static class Graph { public static int Pass(string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => line; } }
				""", runtime);
			var withUnity = runtime.Append(unity).ToList();
			const string readMethod = "public static int Read(string label, [System.Runtime.CompilerServices.CallerFilePath] string file = \"\") => file.Length;";
			string Calls(string read) => "private int Render() => UnityEngine.Rendering.Graph.Pass(\"draw\") + " + read + ";\n" + readMethod;
			const string absoluteMain = "/tmp/tree/" + main;
			const string absolutePart = "/tmp/tree/" + part;
			Check("a call to a Unity method with caller information moved to a part file",
				new[] { (absoluteMain, Widget(WidgetFields, Calls("Read(\"x\", \"before\")") + "\n" + WidgetMembers, partial: false)) },
				new[] { (absolutePart, Part(Calls("Read(\"x\", \"before\")"))), (absoluteMain, Widget(WidgetFields, "\n\n\n" + WidgetMembers)) },
				same: true, references: withUnity);
			Check("an argument written out to a first-party caller information parameter that changed",
				new[] { (absoluteMain, Widget(WidgetFields, Calls("Read(\"x\", \"before\")") + "\n" + WidgetMembers, partial: false)) },
				new[] { (absoluteMain, Widget(WidgetFields, Calls("Read(\"x\", \"after\")") + "\n" + WidgetMembers, partial: false)) },
				same: false, expected: "after", references: withUnity);
			Check("a written-out path that looks like the compiler's, to a first-party method, that changed",
				new[] { (absoluteMain, Widget(WidgetFields, Calls("Read(\"x\", \"/a/Assets/A.cs\")") + "\n" + WidgetMembers, partial: false)) },
				new[] { (absoluteMain, Widget(WidgetFields, Calls("Read(\"x\", \"/a/Assets/B.cs\")") + "\n" + WidgetMembers, partial: false)) },
				same: false, expected: "B.cs", references: withUnity);
			// A part file that sorts before another type's file puts the split
			// type's definition ahead of that type's.
			const string early = LayoutFolder + "/Widget.Aaa.cs";
			Check("a part file that moves the type ahead of another", baseFiles, new[]
				{
					(early, Part(moved)),
					(other, "public class Other { }"),
					(main, Widget(WidgetFields, countLine)),
					(table, MonoScriptSource(early + "|!|Widget", other + "||Other", main + "|!|Widget")),
				}, same: false, expected: "defined in another order");
			return failures;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	// --member-moves: a static property and its cache field move from a base
	// class to a new static class under new names, the way H3g-2 moves the
	// WPFMonoBehaviour accessors; a second assembly calls them.
	private static int MoveCases()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var search = new List<string> { directory, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
			var mapping = new List<IlMoves.Move>
			{
				new("Game", "P:Behaviour.levelManager", "P:Game.Core.SceneObjects.LevelManager"),
				new("Game", "F:Behaviour.s_levelManager", "F:Game.Core.SceneObjects.s_levelManager"),
				new("Game", "M:Behaviour.Find(System.String)", "M:Game.Core.SceneObjects.Find(System.String)"),
			};
			const string behaviourPath = "Assets/Scripts/Game/Behaviour.cs";
			const string scenePath = "Assets/Scripts/Game/SceneObjects.cs";
			const string table = "Assets/Scripts/MonoScript.g.cs";
			const string accessor = """
					private static object s_levelManager;
					public static object {0}
					{
						get
						{
							if (s_levelManager == null)
								s_levelManager = {1}("LevelManager");
							return s_levelManager;
						}
					}
					public static object {1}(string name) => name.Length > 3 ? name : null;
				""";
			string Before(string extra = "") =>
				"public class Behaviour { public int m_kept; public int Kept() => m_kept;\n"
				+ accessor.Replace("{0}", "levelManager").Replace("{1}", "Find") + extra + "\n}\n";
			string After(string body = "name.Length > 3", string extra = "") =>
				"namespace Game.Core { public static class SceneObjects {\n"
				+ accessor.Replace("{0}", "LevelManager").Replace("{1}", "Find").Replace("public static object Find(string name) => name.Length > 3",
					"public static object Find(string name) => " + body) + extra + "\n} }\n";
			var beforeTable = MonoScriptSource(behaviourPath + "||Behaviour");
			var afterTable = MonoScriptSource(behaviourPath + "||Behaviour", scenePath + "|Game.Core|SceneObjects");
			var failures = 0;
			var index = 0;
			void Check(string name, string baseGame, string headBehaviour, string headScene, string baseClient, string headClient, bool same,
				string? expected = null, List<IlMoves.Move>? moves = null, string? headTable = null)
			{
				var folder = Path.Combine(directory, (index++).ToString());
				var differences = new List<string>();
				var ok = true;
				foreach (var side in new[] { "base", "head" })
				{
					Directory.CreateDirectory(Path.Combine(folder, side));
					var game = side == "base"
						? new[] { (behaviourPath, baseGame), (table, beforeTable) }
						: new[] { (behaviourPath, headBehaviour), (scenePath, headScene), (table, headTable ?? afterTable) };
					CompileFiles(Path.Combine(folder, side), "Game", game, runtime);
					CompileFiles(Path.Combine(folder, side), "Client", new[] { ("Assets/Tests/Client.cs", side == "base" ? baseClient : headClient) },
						runtime.Append(MetadataReference.CreateFromFile(Path.Combine(folder, side, "Game.dll"))).ToList());
				}
				foreach (var assembly in new[] { "Game", "Client" })
				{
					var output = new StringWriter();
					var previous = Console.Out;
					Console.SetOut(output);
					int result;
					try
					{
						var assemblySearch = new List<string> { Path.Combine(folder, "base") }.Concat(search).ToList();
						result = IlLayout.Run(Path.Combine(folder, "base", assembly + ".dll"), Path.Combine(folder, "head", assembly + ".dll"), null,
							assemblySearch, false, moves ?? mapping);
					}
					finally
					{
						Console.SetOut(previous);
					}
					if (result != 0)
						differences.Add(output.ToString().Trim().Replace("\n", " "));
				}
				var text = string.Join(" | ", differences);
				ok = (same ? differences.Count == 0 : differences.Count > 0) && (expected == null || text.Contains(expected, StringComparison.Ordinal));
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (member moves): {name}: {(text.Length == 0 ? "identical" : text)}");
				failures += ok ? 0 : 1;
			}
			const string kept = "public class Behaviour { public int m_kept; public int Kept() => m_kept;\n}\n";
			const string baseClient = "public static class Client { public static object Use() => Behaviour.levelManager ?? Behaviour.Find(\"x\"); }";
			const string headClient = "public static class Client { public static object Use() => Game.Core.SceneObjects.LevelManager ?? Game.Core.SceneObjects.Find(\"x\"); }";
			Check("a property, its cache field and a method moved to a new type under new names, called from another assembly",
				Before(), kept, After(), baseClient, headClient, same: true);
			Check("a moved method's body changed", Before(), kept, After(body: "name.Length > 4"), baseClient, headClient, same: false);
			Check("a member outside the mapping moved too", Before("public static int Other() => 1;"), kept, After(extra: "public static int Other() => 1;"),
				baseClient, headClient, same: false);
			Check("a caller in another assembly that calls something else", Before(), kept, After(),
				baseClient, headClient.Replace("SceneObjects.Find(\"x\")", "SceneObjects.Find(\"y\")"), same: false);
			Check("a moved method with a lambda", Before("public static System.Func<int> Make() => () => 1;"), kept,
				After(extra: "public static System.Func<int> Make() => () => 1;"), baseClient, headClient, same: false, expected: "compiler-generated code",
				moves: mapping.Append(new IlMoves.Move("Game", "M:Behaviour.Make", "M:Game.Core.SceneObjects.Make")).ToList());
			Check("a member the head still has at its old place", Before(), kept.Replace("Kept() => m_kept;", "Kept() => m_kept; public static object Find(string name) => null;"),
				After(), baseClient, headClient, same: false, expected: "the head still has it");
			// Old.Tick used to run Behaviour's static constructor; SceneObjects.Tick runs none.
			const string initializer = "static Behaviour() { System.Console.WriteLine(1); }";
			Check("a static member moved away from a type with a static constructor", Before(initializer), kept.Replace("m_kept;\n}", "m_kept;\n" + initializer + "\n}"),
				After(), baseClient, headClient, same: false, expected: "static constructor");
			Check("a static member moved to a type with static field initializers", Before(), kept,
				After(extra: "private static int s_ready = System.Environment.ProcessorCount;"), baseClient, headClient, same: false, expected: "static constructor");
			// H3g-2: a protected static cache becomes private in its new type.
			var protectedCache = Before().Replace("private static object s_levelManager;", "protected static object s_levelManager;");
			Check("a moved field's accessibility changed as the mapping says", protectedCache, kept, After(), baseClient, headClient, same: true,
				moves: mapping.Select(m => m.Old.StartsWith("F:", StringComparison.Ordinal) ? m with { Access = "private" } : m).ToList());
			Check("a moved field's accessibility changed without the mapping saying so", protectedCache, kept, After(), baseClient, headClient, same: false);
			// A property's and a method's accessibility (accessors carry it).
			const string findClient = "public static class Client { public static object Use() => Behaviour.Find(\"x\"); }";
			const string findHeadClient = "public static class Client { public static object Use() => Game.Core.SceneObjects.Find(\"x\"); }";
			var internalProperty = After().Replace("public static object LevelManager", "internal static object LevelManager");
			Check("a moved property's and method's accessibility as the mapping says", Before(), kept, internalProperty, findClient, findHeadClient, same: true,
				moves: mapping.Select(m => m.Old.StartsWith("P:", StringComparison.Ordinal) ? m with { Access = "internal" }
					: m.Old.StartsWith("M:", StringComparison.Ordinal) ? m with { Access = "public" } : m).ToList());
			Check("a moved property's accessibility changed without the mapping saying so", Before(), kept, internalProperty, findClient, findHeadClient, same: false);
			Check("the new type's file declares another new type", Before(), kept, After() + "namespace Game.Core { public class Extra { } }\n",
				baseClient, headClient, same: false,
				headTable: MonoScriptSource(behaviourPath + "||Behaviour", scenePath + "|Game.Core|SceneObjects;Game.Core|Extra"));
			return failures;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	// `partials`: a part file's top-level types, partial or not, also in
	// either branch of an #if, with nested types marked nested.
	private static int PartialsCase()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(directory, "A"));
		try
		{
			File.WriteAllText(Path.Combine(directory, "A", "W.Part.cs"),
				"namespace N { public partial class W<T> { class Inner { } } }\n#if UNITY_EDITOR\nclass Editor { }\n#elif REVIEW_B\nclass OnlyB { }\n#else\nclass Player { }\n#endif\n");
			var output = new StringWriter();
			var previous = Console.Out;
			Console.SetOut(output);
			try
			{
				Partials.Run(directory, new List<string> { "A/W.Part.cs" });
			}
			finally
			{
				Console.SetOut(previous);
			}
			var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
			var expected = new[]
			{
				"A/W.Part.cs\tEditor\tplain\ttop", "A/W.Part.cs\tN.W`1\tpartial\ttop", "A/W.Part.cs\tN.W`1.Inner\tplain\tnested", "A/W.Part.cs\tOnlyB\tplain\ttop",
				"A/W.Part.cs\tPlayer\tplain\ttop",
			};
			var ok = lines.SequenceEqual(expected);
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} partials: top-level and nested types, partial or not, in every #if, #elif and #else branch: {string.Join(" | ", lines)}");
			return ok ? 0 : 1;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
