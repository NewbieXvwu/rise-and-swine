using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace RenameMembers;

// Each case is two small projects (Game, and Tools referencing it), the
// renames asked for, and either the texts the renames must produce or part of
// the reason they must be refused.
internal static class SelfTest
{
	private sealed record Case(string Name, string Game, string Tools, MemberRename[] Renames, (string Game, string Tools)? Expected, string? Refusal);

	private static MemberRename R(string member, string newName) => new("Game", member, newName);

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
	};

	public static int Run()
	{
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
		var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
		var failures = 0;
		foreach (var test in Cases)
		{
			var parse = new CSharpParseOptions(LanguageVersion.CSharp9);
			var game = CSharpSyntaxTree.ParseText(test.Game, parse, "Game.cs");
			var tools = CSharpSyntaxTree.ParseText(test.Tools, parse, "Tools.cs");
			var projects = new[]
			{
				new Project("Game", new[] { game }, references, Array.Empty<string>(), options),
				new Project("Tools", new[] { tools }, references, new[] { "Game" }, options),
			};
			string verdict;
			bool ok;
			try
			{
				var result = MemberRenamer.Apply(projects, test.Renames);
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
		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}
}
