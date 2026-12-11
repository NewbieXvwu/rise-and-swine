using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SplitPartial;

// The splitter on small files: what it writes for the moves it accepts (and
// that the result compiles), and every refusal.
internal static class SelfTest
{
	private const string Folder = "Assets/Scripts/Game/Construction";

	private const string Widget = """
		using System;
		using UnityEngine;

		namespace RiseAndSwine.Construction
		{
			[Serializable]
			public class Widget : Base
			{
				private int m_count;

				public event Action m_changed;

				// The number of parts.
				public int Count => m_count;

				/// <summary>Adds one.</summary>
				public void Add()
				{
					m_count++;
				}

				public int Find(int index) => index;

				public int Find(string name)
				{
		#if UNITY_EDITOR
					return name.Length;
		#else
					return 0;
		#endif
				}

				public event Action Changed { add { m_changed += value; } remove { m_changed -= value; } }

				public int Auto { get; set; }

				public int Initialized => 3;

				public enum Kind { A, B }

				public Widget() { }

		#if UNITY_EDITOR
				public void EditorOnly() { }
		#endif

				#region Helpers
				private void Region() { }
				#endregion

				private void Last() { }
			}
		}

		""";

	private static int s_failures;

	public static int Run()
	{
		CheckAccepted();
		CheckNested();
		CheckRefusals();
		CheckWrite();
		Console.WriteLine(s_failures == 0 ? "Self-test passed." : $"Self-test: {s_failures} cases failed.");
		return s_failures == 0 ? 0 : 1;
	}

	private static void Expect(string name, bool ok, string detail = "")
	{
		Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}{(ok || detail.Length == 0 ? "" : ": " + detail)}");
		s_failures += ok ? 0 : 1;
	}

	private static string Tabs(string text) => text.Replace("    ", "\t");

	private static void CheckAccepted()
	{
		var text = Tabs(Widget);
		var result = Splitter.Split(text, Folder + "/Widget.cs", "RiseAndSwine.Construction.Widget", Folder + "/Widget.Counting.cs",
			new[] { "Count", "Add", "Find(string)", "Changed" });
		Expect("methods, a property with a body, one overload and an event with accessors move", result.Problems.Count == 0,
			string.Join(" | ", result.Problems));
		const string part = """
			using System;
			using UnityEngine;

			namespace RiseAndSwine.Construction
			{
				public partial class Widget
				{
					// The number of parts.
					public int Count => m_count;

					/// <summary>Adds one.</summary>
					public void Add()
					{
						m_count++;
					}

					public int Find(string name)
					{
			#if UNITY_EDITOR
						return name.Length;
			#else
						return 0;
			#endif
					}

					public event Action Changed { add { m_changed += value; } remove { m_changed -= value; } }
				}
			}

			""";
		Expect("the part file has the usings, the namespace, the type as partial and the members verbatim", result.Part == Tabs(part),
			"\n" + result.Part);
		var original = text.Replace("\tpublic class Widget", "\tpublic partial class Widget");
		foreach (var moved in new[]
		{
			"\n\t\t// The number of parts.\n\t\tpublic int Count => m_count;\n",
			"\n\t\t/// <summary>Adds one.</summary>\n\t\tpublic void Add()\n\t\t{\n\t\t\tm_count++;\n\t\t}\n",
			"\n\t\tpublic int Find(string name)\n\t\t{\n#if UNITY_EDITOR\n\t\t\treturn name.Length;\n#else\n\t\t\treturn 0;\n#endif\n\t\t}\n",
			"\n\t\tpublic event Action Changed { add { m_changed += value; } remove { m_changed -= value; } }\n",
		})
			original = original.Replace(moved, "");
		Expect("the original loses exactly those members and gains partial", result.Original == original, "\n" + result.Original);
		Expect("the result compiles", Compiles(result.Original, result.Part), Diagnostics(result.Original, result.Part));
		Expect("the original compiled before the split", Compiles(text), Diagnostics(text));

		var crlf = Splitter.Split(text.Replace("\n", "\r\n"), Folder + "/Widget.cs", "RiseAndSwine.Construction.Widget", Folder + "/Widget.Counting.cs",
			new[] { "Count", "Add", "Find(string)", "Changed" });
		Expect("CRLF files keep CRLF", crlf.Problems.Count == 0 && crlf.Part == Tabs(part).Replace("\n", "\r\n")
			&& crlf.Original == original.Replace("\n", "\r\n"), string.Join(" | ", crlf.Problems));

		// The first member after the brace moves: the next one keeps its
		// comments but not the blank line that separated them.
		const string first = "class First\n{\n\tvoid A() { }\n\n\t// B\n\tvoid B() { }\n}\n";
		var head = Splitter.Split(first, Folder + "/First.cs", "First", Folder + "/First.A.cs", new[] { "A" });
		Expect("moving the first member leaves no blank line after the brace",
			head.Problems.Count == 0 && head.Original == "partial class First\n{\n\t// B\n\tvoid B() { }\n}\n"
			&& head.Part == "partial class First\n{\n\tvoid A() { }\n}\n", head.Original + head.Part + string.Join(" | ", head.Problems));
	}

	private static void CheckNested()
	{
		const string text = "namespace N;\n\npublic static class Outer\n{\n\tinternal sealed class Inner<T> where T : class\n\t{\n\t\tprivate T m_value;\n\n\t\tpublic T Get() => m_value;\n\t}\n}\n";
		var result = Splitter.Split(text, Folder + "/Outer.cs", "N.Outer.Inner", Folder + "/Outer.Inner.cs", new[] { "Get" });
		Expect("a nested type's members move with the outer types made partial", result.Problems.Count == 0
			&& result.Part == "namespace N;\n\npublic static partial class Outer\n{\n\tinternal sealed partial class Inner<T>\n\t{\n\t\tpublic T Get() => m_value;\n\t}\n}\n"
			&& result.Original.Contains("public static partial class Outer", StringComparison.Ordinal)
			&& result.Original.Contains("internal sealed partial class Inner<T> where T : class", StringComparison.Ordinal)
			&& Compiles(result.Original, result.Part), result.Part + string.Join(" | ", result.Problems));
		var named = Splitter.Split(text, Folder + "/Outer.cs", "N.Outer.Inner", Folder + "/Inner.Get.cs", new[] { "Get" });
		Expect("a nested type's part is named after the outer type", named.Problems.Any(p => p.Contains("Outer.<Part>.cs", StringComparison.Ordinal)),
			string.Join(" | ", named.Problems));
	}

	private static void CheckRefusals()
	{
		var text = Tabs(Widget);
		void Refused(string name, string selector, string expected, string? target = null, string? source = null)
		{
			var result = Splitter.Split(source ?? text, Folder + "/Widget.cs", "RiseAndSwine.Construction.Widget", target ?? Folder + "/Widget.Part.cs",
				new[] { selector });
			Expect($"refused: {name}", result.Problems.Any(p => p.Contains(expected, StringComparison.Ordinal)),
				result.Problems.Count == 0 ? "accepted" : string.Join(" | ", result.Problems));
		}
		Refused("a field", "m_count", "a field stays in its file");
		Refused("a field-like event", "m_changed", "field-like event");
		Refused("an auto-property", "Auto", "auto-property");
		Refused("a property with an initializer", "Initialized", "",
			source: text.Replace("public int Initialized => 3;", "public int Initialized { get; } = 3;"));
		Refused("a nested type", "Kind", "a nested type stays in its file");
		Refused("a constructor", "Widget", "constructors and finalizers");
		Refused("a member an #if leaves out", "EditorOnly", "has no member EditorOnly");
		Refused("a member after code an #if leaves out", "Region", "has preprocessor directives before it");
		Refused("a member in the active branch of an #if", "Active", "is inside #if",
			source: text.Replace("private void Last() { }", "#if !UNITY_WEBGL\n\t\tprivate void Active() { }\n#endif\n\t\tprivate void Last() { }"));
		Refused("a member whose text closes a #region it did not open", "Closing", "#region",
			source: text.Replace("private void Last() { }", "#region R\n\t\tprivate void Opening() { }\n\t\tprivate void Closing() { }\n\t\t#endregion\n\t\tprivate void Last() { }")
				.Replace("private void Closing() { }\n\t\t#endregion", "private void Closing()\n\t\t{\n\t\t#endregion\n\t\t}"));
		Refused("an unknown member", "Missing", "has no member Missing");
		Refused("an overload that does not exist", "Find(float)", "has no member Find(float)");
		Refused("a part file in another folder", "Add", "goes in the folder of", target: "Assets/Scripts/Game/Widget.Part.cs");
		Refused("a part file not named after the type", "Add", "is named Widget.<Part>.cs", target: Folder + "/Gadget.cs");
		Refused("a part file named like the type", "Add", "is named Widget.<Part>.cs", target: Folder + "/Widget.cs");
		Refused("a file with #define", "Add", "#define", source: "#define LOCAL\n" + text);
		// A component in Widget.Legacy.cs with no Widget.cs: once it is in two
		// files Unity binds it to neither, and the asset loses the component.
		var legacy = Splitter.Split(text, Folder + "/Widget.Legacy.cs", "RiseAndSwine.Construction.Widget", Folder + "/Widget.Part.cs",
			new[] { "Add" }, name => null);
		Expect("refused: splitting a type whose file is not named after it, with no file that is",
			legacy.Problems.Any(p => p.Contains("is split only from Widget.cs", StringComparison.Ordinal)), string.Join(" | ", legacy.Problems));
		var beside = Splitter.Split(text.Replace("public class Widget : Base", "public partial class Widget"), Folder + "/Widget.Legacy.cs",
			"RiseAndSwine.Construction.Widget", Folder + "/Widget.Part.cs", new[] { "Add" },
			name => name == "Widget.cs" ? "namespace RiseAndSwine.Construction { public partial class Widget : Base { } }" : null);
		Expect("a part file split again beside the file named after the type", beside.Problems.Count == 0, string.Join(" | ", beside.Problems));
		Refused("a type inside #if", "Add", "declared inside #if",
			source: text.Replace("namespace RiseAndSwine.Construction\n{", "#if !UNITY_WEBGL\nnamespace RiseAndSwine.Construction\n{") + "#endif\n");
	}

	// The command line on a scratch folder: the encoding mark, the .meta with
	// a new random GUID each time, and no overwriting.
	private static void CheckWrite()
	{
		var root = Path.Combine(Path.GetTempPath(), "splitpartial-selftest-" + Guid.NewGuid().ToString("N"));
		var folder = Path.Combine(root, Folder);
		Directory.CreateDirectory(folder);
		try
		{
			var source = Path.Combine(folder, "Widget.cs");
			File.WriteAllText(source, Tabs(Widget), new UTF8Encoding(true));
			int Split(string to, params string[] extra)
			{
				var previous = Console.Out;
				Console.SetOut(TextWriter.Null);
				try
				{
					return Program.Run(new[] { "--root", root, "--file", Folder + "/Widget.cs", "--type", "RiseAndSwine.Construction.Widget",
						"--to", Folder + "/" + to, "--member", "Add", "--write" }.Concat(extra).ToArray());
				}
				finally
				{
					Console.SetOut(previous);
				}
			}
			var first = Split("Widget.Adding.cs");
			var part = File.ReadAllBytes(Path.Combine(folder, "Widget.Adding.cs"));
			var meta = File.ReadAllText(Path.Combine(folder, "Widget.Adding.cs.meta"));
			var guid = meta.Split('\n')[1]["guid: ".Length..];
			Expect("--write writes both files with the encoding mark and a .meta", first == 0 && part.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })
				&& File.ReadAllBytes(source).AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })
				&& meta == Program.Meta(Guid.ParseExact(guid, "N")) && guid.Length == 32);
			Expect("an existing part file is refused", Split("Widget.Adding.cs", "--member", "Count") == 1);
			File.WriteAllText(source, Tabs(Widget), new UTF8Encoding(true));
			Split("Widget.Other.cs");
			var other = File.ReadAllText(Path.Combine(folder, "Widget.Other.cs.meta")).Split('\n')[1];
			Expect("each .meta gets a new GUID", other != "guid: " + guid);
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	private static bool Compiles(params string[] sources) => Diagnostics(sources).Length == 0;

	private static string Diagnostics(params string[] sources)
	{
		const string stubs = "namespace UnityEngine { public class Base { } } namespace RiseAndSwine.Construction { public class Base { } }";
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p));
		var compilation = CSharpCompilation.Create("Split", sources.Append(stubs).Select(s => CSharpSyntaxTree.ParseText(s,
			new CSharpParseOptions(LanguageVersion.Latest).WithPreprocessorSymbols("UNITY_EDITOR"))), references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		return string.Join(" | ", compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
	}
}
