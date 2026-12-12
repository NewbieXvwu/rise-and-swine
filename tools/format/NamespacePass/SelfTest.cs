using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace NamespacePass;

// Shows that the pass wraps, imports and fixes what it must, keeps every
// byte it must keep, and refuses what it cannot prove. Each case is a small
// workspace in memory: an engine assembly (standing in for UnityEngine), the
// game, and a test assembly that references the game.
internal static class SelfTest
{
	private const string Engine = "namespace Lib { public class Sprite { } public class Camera { } public class Helper { } public class Pair<A, B> { } }\n";

	public static int Run()
	{
		var failures = 0;
		void Check(string name, bool ok, string detail)
		{
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}{(ok ? "" : ": " + detail)}");
			failures += ok ? 0 : 1;
		}

		// The pass on a small game: a moved type that collides with an engine
		// type (alias), a generic one (qualification), global::, an extension
		// method, a CRLF file with a verbatim string and an inactive branch,
		// and a test assembly that finds a game type by name.
		var game = new Dictionary<string, string>
		{
			["Assets/Scripts/Assembly-CSharp/Sprite.cs"] = "public class Sprite { public static Sprite Make() => new Sprite(); }\n",
			["Assets/Scripts/Assembly-CSharp/Pair.cs"] = "public class Pair<A, B> { }\n",
			["Assets/Scripts/Assembly-CSharp/Ext.cs"] = "public static class Ext { public static int Twice(this int x) => x * 2; }\n",
			["Assets/Scripts/Assembly-CSharp/Painter.cs"] =
				"using Lib;\r\n\r\n// Draws.\r\npublic class Painter\r\n{\r\n\tpublic Sprite S = Sprite.Make();\r\n\tpublic Pair<int, int> P;\r\n\tpublic global::Sprite G;\r\n"
				+ "\tpublic int N = 3.Twice();\r\n\tpublic string T = @\"a\r\n\tb\";\r\n#if NOPE\r\n\tint x;\r\n#endif\r\n}\r\n",
		};
		var tests = new Dictionary<string, string>
		{
			["Assets/Tests/Probe.cs"] = "public class Probe { Sprite s; System.Type t = System.Type.GetType(\"Sprite, Game\"); }\n",
		};
		var layout = Layout.Parse("""
			{ "namespaces": [
			  { "namespace": "Game.Ui", "folder": "Assets/Scripts/Game/Ui", "files": [ "Assets/Scripts/Assembly-CSharp/Sprite.cs" ] },
			  { "namespace": "Game.Core", "folder": "Assets/Scripts/Game/Core", "files": [ "Assets/Scripts/Assembly-CSharp/Pair.cs", "Assets/Scripts/Assembly-CSharp/Ext.cs" ] },
			  { "namespace": "Game.Draw", "folder": "Assets/Scripts/Game/Draw", "files": [ "Assets/Scripts/Assembly-CSharp/Painter.cs" ] } ] }
			""", "self-test layout");
		var result = Run(layout, game, tests);
		var painter = result.Outputs.GetValueOrDefault("Assets/Scripts/Assembly-CSharp/Painter.cs") ?? "";
		var probe = result.Outputs.GetValueOrDefault("Assets/Tests/Probe.cs") ?? "";
		Check("a clean pass has no problems", result.Problems.Count == 0, string.Join("; ", result.Problems));
		Check("wraps the types in the namespace after the usings", painter.Contains("// Draws.") && painter.Contains("\r\nnamespace Game.Draw\r\n{\r\n\t// Draws.\r\n"), painter);
		Check("adds the usings the file needs, sorted", painter.StartsWith("using Game.Core;\r\nusing Game.Ui;\r\nusing Lib;\r\n", StringComparison.Ordinal), painter);
		Check("gives an ambiguous name its old meaning with an alias", painter.Contains("using Sprite = Game.Ui.Sprite;\r\n"), painter);
		Check("qualifies a generic type an alias cannot name", painter.Contains("public Game.Core.Pair<int, int> P;"), painter);
		Check("qualifies global::", painter.Contains("global::Game.Ui.Sprite G;"), painter);
		Check("keeps a verbatim string's lines", painter.Contains("@\"a\r\n\tb\";"), painter);
		Check("keeps a directive at column 0 and indents inactive code", painter.Contains("\r\n#if NOPE\r\n\t\tint x;\r\n#endif\r\n"), painter);
		Check("keeps CRLF", !painter.Replace("\r\n", "").Contains('\n'), painter);
		Check("adds a using to a file of another assembly", probe.StartsWith("using Game.Ui;\n\npublic class Probe", StringComparison.Ordinal), probe);
		Check("writes the new name into a \"Type, Assembly\" string", probe.Contains("\"Game.Ui.Sprite, Game\""), probe);
		Check("moves each file to its folder", result.Moves.GetValueOrDefault("Assets/Scripts/Assembly-CSharp/Painter.cs") == "Assets/Scripts/Game/Draw/Painter.cs",
			string.Join(", ", result.Moves));
		Check("maps each type to its new name", result.Types.Any(t => t.Old == "Pair`2" && t.New == "Game.Core.Pair`2"), string.Join(", ", result.Types));

		// Refusals.
		void Refused(string name, Layout caseLayout, Dictionary<string, string> caseGame, string expected, Dictionary<string, string>? caseTests = null,
			IEnumerable<string>? thirdParty = null, string? alsoPlace = null)
		{
			if (alsoPlace != null)
				caseLayout = Layout.Parse(System.Text.Json.JsonSerializer.Serialize(new
				{
					namespaces = caseLayout.Namespaces.Select(e => new { @namespace = e.Namespace, folder = e.Folder, files = e.Files.Append(alsoPlace) }),
				}), "case");
			var refused = Run(caseLayout, caseGame, caseTests ?? new Dictionary<string, string>(), thirdParty);
			Check(name, refused.Problems.Any(p => p.Contains(expected, StringComparison.Ordinal)), string.Join("; ", refused.Problems.DefaultIfEmpty("no problems")));
		}
		Layout One(string ns, params string[] files) => Layout.Parse(
			$"{{ \"namespaces\": [ {{ \"namespace\": \"{ns}\", \"folder\": \"Assets/Scripts/Game/X\", \"files\": [ {string.Join(", ", files.Select(f => $"\"{f}\""))} ] }} ] }}", "case");
		const string A = "Assets/Scripts/Assembly-CSharp/A.cs";
		const string B = "Assets/Scripts/Assembly-CSharp/B.cs";
		Refused("a namespace segment that is a type name the sources import", One("Game.Camera", A),
			new() { [A] = "using Lib;\npublic class A { Camera c; }\n" }, "segment Camera");
		Refused("a first-party file the layout leaves out", One("Game.X", A),
			new() { [A] = "public class A { }\n", [B] = "public class B { }\n" }, "does not place");
		// --partial: a layout that lists one file places it and leaves the
		// other where and as it is, with a using where it names the moved type.
		var partialResult = Run(One("Game.X", A), new() { [A] = "public class A { }\n", [B] = "public class B { A a; }\n" },
			new Dictionary<string, string>(), partial: true);
		var mixed = Run(One("Game.X", A), new() { [A] = "public class A { }\n", [B] = "public class B { A a; }\nnamespace N { public class C { A a; } }\n" },
			new Dictionary<string, string>(), partial: true);
		Check("--partial adds a using to a file it leaves that has types inside and outside a namespace", mixed.Problems.Count == 0
			&& mixed.Outputs.GetValueOrDefault(B) == "using Game.X;\n\npublic class B { A a; }\nnamespace N { public class C { A a; } }\n",
			string.Join("; ", mixed.Problems.Concat(mixed.Outputs.Select(o => o.Key + ": " + o.Value))));
		Check("--partial places only the listed files", partialResult.Problems.Count == 0 && partialResult.Moves.Keys.SequenceEqual(new[] { A })
			&& partialResult.Outputs.GetValueOrDefault(B) == "using Game.X;\n\npublic class B { A a; }\n",
			string.Join("; ", partialResult.Problems.Concat(partialResult.Outputs.Select(o => o.Key + ": " + o.Value))));
		Refused("an #if the namespace would cross", One("Game.X", A),
			new() { [A] = "#if !NOPE\nusing Lib;\npublic class A { }\n#else\npublic class Other { }\n#endif\n" }, "would cross");
		Refused("a partial type split over two namespaces", Layout.Parse("""
			{ "namespaces": [ { "namespace": "Game.X", "folder": "Assets/Scripts/Game/X", "files": [ "Assets/Scripts/Assembly-CSharp/A.cs" ] },
			                  { "namespace": "Game.Y", "folder": "Assets/Scripts/Game/Y", "files": [ "Assets/Scripts/Assembly-CSharp/B.cs" ] } ] }
			""", "case"), new() { [A] = "public partial class P { }\n", [B] = "public partial class P { }\n" }, "partial type");
		Refused("third-party code that would need a using", One("Game.X", A),
			new() { [A] = "public class A { }\n", ["Assets/Scripts/Assembly-CSharp/Vendor/V.cs"] = "public class V { A a; }\n" }, "third-party code would need",
			thirdParty: new[] { "Assets/Scripts/Assembly-CSharp/Vendor/V.cs" });
		// Old.Helper becomes Game.Util.Helper; B, moved into Game.Util, meant
		// Lib.Helper through its using, and now finds Game.Util.Helper first.
		// No alias outside the namespace can give it back.
		Refused("a name an enclosing namespace now shadows", Layout.Parse("""
			{ "namespaces": [ { "namespace": "Game.Util", "folder": "Assets/Scripts/Game/Util",
			                    "files": [ "Assets/Scripts/Assembly-CSharp/A.cs", "Assets/Scripts/Assembly-CSharp/B.cs" ] } ],
			  "namespaceRenames": { "Old": "Game.Util" } }
			""", "case"), new() { [A] = "namespace Old { public class Helper { } }\n", [B] = "using Lib;\npublic class B { Helper h; }\n" }, "even with the fix");

		// Code no configuration compiles: no semantic model sees it, so a mention
		// of a moved type there is refused, but a member after a dot is not one.
		Refused("a moved type in an inactive #if branch", One("Game.X", A),
			new() { [A] = "public class A { }\n", [B] = "public class B\n{\n#if NOPE\n\tA a;\n#endif\n}\n" }, "code that no configuration compiles mentions the moved type `A`",
			thirdParty: Array.Empty<string>(), alsoPlace: B);
		var memberAfterDot = Run(One("Game.X", A, B), new() { [A] = "public class Empty { }\n", [B] = "public class B\n{\n#if NOPE\n\tstring s = string.Empty;\n#endif\n}\n" },
			new Dictionary<string, string>());
		Check("a member after a dot in an inactive branch is not a mention", memberAfterDot.Problems.Count == 0, string.Join("; ", memberAfterDot.Problems));

		// "Type, Assembly" strings: rewritten only where Type.GetType or
		// Assembly.GetType reads them.
		Refused("a \"Type, Assembly\" string used for something else", One("Game.X", A),
			new() { [A] = "public class A { public string Name = \"A, Game\"; }\n" }, "is not only read by Type.GetType");
		Refused("a \"Type, Assembly\" string written with an escape", One("Game.X", A),
			new() { [A] = "public class A { System.Type T = System.Type.GetType(\"\\u0041, Game\"); }\n" }, "through an escape sequence");
		var plain = Run(One("Game.X", A), new() { [A] = "public class A { const string N = \"A\"; System.Type T = System.Type.GetType(N); }\n" },
			new Dictionary<string, string>());
		Check("a plain type name a constant passes to Type.GetType gets the namespace",
			plain.Problems.Count == 0 && (plain.Outputs.GetValueOrDefault(A) ?? "").Contains("\"Game.X.A\""),
			string.Join("; ", plain.Problems) + (plain.Outputs.GetValueOrDefault(A) ?? ""));

		// using static and alias targets are not rewritten.
		Refused("a using static of a moved type", One("Game.X", A),
			new() { [A] = "public static class A { public static int N; }\n", [B] = "using static A;\npublic class B { int n = N; }\n" }, "using static or alias targets", alsoPlace: B);
		Refused("an alias of a moved type", One("Game.X", A),
			new() { [A] = "public class A { }\n", [B] = "using Other = A;\npublic class B { Other o; }\n" }, "using static or alias targets", alsoPlace: B);

		// #define and #undef stay first.
		var defines = Run(One("Game.X", A), new() { [A] = "#define FEATURE\n// Note.\npublic class A { }\n" }, new Dictionary<string, string>());
		var defined = defines.Outputs.GetValueOrDefault(A) ?? "";
		Check("keeps #define before the namespace", defines.Problems.Count == 0 && defined.StartsWith("#define FEATURE\nnamespace Game.X\n{\n\t// Note.", StringComparison.Ordinal),
			string.Join("; ", defines.Problems) + defined);

		failures += MoveCases();

		// The text proof, on its own.
		var request = new Rewriter.Request("Game.X", new[] { "Game.Y" }, Array.Empty<(string, string)>(), n => n);
		var options = new CSharpParseOptions(LanguageVersion.CSharp9);
		const string original = "using Lib;\n\n// Note.\npublic class A { string s = \"a b\"; }\n";
		var rewritten = Rewriter.Rewrite(original, options, request);
		Check("the text proof accepts the rewrite", TextProof.Check(original, rewritten, options, request) == null, rewritten);
		Check("the text proof rejects a changed comment", TextProof.Check(original, rewritten.Replace("Note.", "Note!"), options, request) != null, rewritten);
		Check("the text proof rejects a changed string", TextProof.Check(original, rewritten.Replace("a b", "a  b"), options, request) != null, rewritten);
		Check("the text proof rejects a using it did not ask for", TextProof.Check(original, "using System;\n" + rewritten, options, request) != null, rewritten);
		Check("the text proof rejects a changed line terminator", TextProof.Check(original, rewritten.Replace("// Note.\n", "// Note.\r\n"), options, request) != null, rewritten);

		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}

	// The moves on a real Git repository: all of them, the commit of exactly
	// the moved paths, refusal before anything changes, and undo on failure.
	private static int MoveCases()
	{
		var failures = 0;
		void Check(string name, bool ok, string detail)
		{
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} moves: {name}{(ok ? "" : ": " + detail)}");
			failures += ok ? 0 : 1;
		}
		string Repo()
		{
			var root = Path.Combine(Path.GetTempPath(), "namespacepass-moves-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(Path.Combine(root, "Assets", "Old"));
			foreach (var name in new[] { "A", "B" })
			{
				File.WriteAllText(Path.Combine(root, "Assets", "Old", name + ".cs"), $"public class {name} {{ }}\n");
				File.WriteAllText(Path.Combine(root, "Assets", "Old", name + ".cs.meta"), Moves.FolderMeta(Guid.NewGuid().ToString("N")));
			}
			File.WriteAllText(Path.Combine(root, "Assets", "Old.meta"), Moves.FolderMeta(Guid.NewGuid().ToString("N")));
			File.WriteAllText(Path.Combine(root, "Other.txt"), "x\n");
			foreach (var args in new[] { new[] { "init", "-q" }, new[] { "config", "user.email", "self-test@example.invalid" },
				new[] { "config", "user.name", "self-test" }, new[] { "add", "-A" }, new[] { "commit", "-q", "-m", "base" } })
				Workspace.Git(root, args);
			return root;
		}
		Pass.Result Result(params (string From, string To)[] moves) => new(new Dictionary<string, string>(),
			moves.ToDictionary(m => m.From, m => m.To), new List<Pass.TypeMove>(), new(), new(), new(), new List<string>(), new List<string>());
		string Status(string root) => Workspace.Git(root, "status", "--porcelain").Trim();
		var both = new[] { ("Assets/Old/A.cs", "Assets/New/A.cs"), ("Assets/Old/B.cs", "Assets/New/B.cs") };

		var repo = Repo();
		try
		{
			File.AppendAllText(Path.Combine(repo, "Other.txt"), "y\n");
			Moves.Apply(repo, Result(both), new HashSet<string>(), commitMoves: "moves");
			var committed = Workspace.Git(repo, "show", "--no-renames", "--name-status", "--format=", "HEAD").Trim().Split('\n')
				.Select(l => l.Trim().Replace('\t', ' ')).OrderBy(l => l, StringComparer.Ordinal).ToList();
			var expected = new[]
			{
				"A Assets/New.meta", "A Assets/New/A.cs", "A Assets/New/A.cs.meta", "A Assets/New/B.cs", "A Assets/New/B.cs.meta",
				"D Assets/Old.meta", "D Assets/Old/A.cs", "D Assets/Old/A.cs.meta", "D Assets/Old/B.cs", "D Assets/Old/B.cs.meta",
			};
			var unchanged = Workspace.Git(repo, "show", "-M100%", "--name-status", "--format=", "HEAD").Split('\n').Count(l => l.StartsWith("R100", StringComparison.Ordinal));
			Check("moves each file with its .meta and commits only those paths and the folder .meta files",
				committed.SequenceEqual(expected) && unchanged == 4 && Status(repo) == "M Other.txt",
				string.Join(" | ", committed) + " / " + Status(repo));
		}
		finally
		{
			Directory.Delete(repo, recursive: true);
		}

		repo = Repo();
		try
		{
			Directory.CreateDirectory(Path.Combine(repo, "Assets", "New"));
			File.WriteAllText(Path.Combine(repo, "Assets", "New", "B.cs.meta"), Moves.FolderMeta(Guid.NewGuid().ToString("N")));
			string? error = null;
			try
			{
				Moves.Apply(repo, Result(both), new HashSet<string>(), commitMoves: "moves");
			}
			catch (InvalidOperationException e)
			{
				error = e.Message;
			}
			Check("refuses a stale .meta at a destination before moving anything",
				error != null && error.Contains("Assets/New/B.cs.meta: already exists") && File.Exists(Path.Combine(repo, "Assets", "Old", "A.cs"))
				&& Status(repo) == "?? Assets/New/", error + " / " + Status(repo));
		}
		finally
		{
			Directory.Delete(repo, recursive: true);
		}

		repo = Repo();
		try
		{
			Workspace.Git(repo, "add", "Other.txt");
			File.AppendAllText(Path.Combine(repo, "Other.txt"), "y\n");
			Workspace.Git(repo, "add", "Other.txt");
			string? error = null;
			try
			{
				Moves.Apply(repo, Result(both), new HashSet<string>(), commitMoves: "moves");
			}
			catch (InvalidOperationException e)
			{
				error = e.Message;
			}
			Check("refuses to commit the moves over staged changes", error != null && error.Contains("staged changes"), error ?? "no error");
		}
		finally
		{
			Directory.Delete(repo, recursive: true);
		}

		repo = Repo();
		try
		{
			var head = Workspace.Git(repo, "rev-parse", "HEAD").Trim();
			string? error = null;
			try
			{
				Moves.Apply(repo, Result(both), new HashSet<string>(), commitMoves: "moves",
					beforeMove: file => { if (file.EndsWith("B.cs", StringComparison.Ordinal)) throw new IOException("disk full"); });
			}
			catch (InvalidOperationException e)
			{
				error = e.Message;
			}
			Check("undoes every step when a move fails",
				error != null && error.Contains("disk full") && Status(repo).Length == 0 && Workspace.Git(repo, "rev-parse", "HEAD").Trim() == head
				&& File.Exists(Path.Combine(repo, "Assets", "Old", "A.cs.meta")) && !Directory.Exists(Path.Combine(repo, "Assets", "New")),
				error + " / " + Status(repo));
		}
		finally
		{
			Directory.Delete(repo, recursive: true);
		}
		return failures;
	}

	private static Pass.Result Run(Layout layout, Dictionary<string, string> game, Dictionary<string, string> tests, IEnumerable<string>? thirdParty = null,
		bool partial = false)
	{
		var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
		var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
		var texts = game.Concat(tests).Append(new KeyValuePair<string, string>("Engine/Lib.cs", Engine)).ToDictionary(t => t.Key, t => t.Value);
		var projects = new List<ProjectInput>
		{
			new("Lib", new[] { "Engine/Lib.cs" }, runtime, Array.Empty<string>(), options, LanguageVersion.CSharp9, Array.Empty<string>()),
			new("Game", game.Keys.ToList(), runtime, new[] { "Lib" }, options, LanguageVersion.CSharp9, Array.Empty<string>()),
			new("Tests", tests.Keys.ToList(), runtime, new[] { "Lib", "Game" }, options, LanguageVersion.CSharp9, Array.Empty<string>()),
		};
		var workspace = new Workspace
		{
			Root = Path.Combine(Path.GetTempPath(), "namespacepass-selftest-does-not-exist"),
			Projects = projects,
			Configurations = new[] { new Configuration("editor", projects.ToDictionary(p => p.Name, _ => (IReadOnlyList<string>)Array.Empty<string>())) },
		};
		var editable = game.Keys.Concat(tests.Keys).Except(thirdParty ?? Array.Empty<string>()).ToHashSet(StringComparer.Ordinal);
		return Pass.Run(workspace, layout, editable, partial ? Array.Empty<string>() : new[] { "Assets/Scripts/" }, texts);
	}
}
