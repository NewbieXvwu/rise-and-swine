using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace RenameLocals;

// Each case is a small file, the renames asked for, and either the text the
// rename must produce or part of the reason it must be refused.
internal static class SelfTest
{
	private const string Prelude = "using System; using System.Collections.Generic; using System.Runtime.CompilerServices;\n";

	private sealed record Case(string Name, string Source, Rename[] Renames, string? Expected, string? Refusal);

	private static Rename R(string member, string oldName, string newName, int? line = null) => new("Case.cs", member, oldName, newName, line);

	private static readonly Case[] Cases =
	{
		new("a local, its uses, not comments or strings",
			"class C { int M() { int num = 1; // num\n return num + \"num\".Length; } }",
			new[] { R("C.M()", "num", "count") },
			"class C { int M() { int count = 1; // num\n return count + \"num\".Length; } }", null),
		new("foreach, catch, out, pattern, using and for variables",
			"class C { void M(object o, List<int> l) { foreach (var a in l) { } try { } catch (Exception e) { e.ToString(); } int.TryParse(\"1\", out var b); if (o is int c) { } using (var d = new System.IO.MemoryStream()) { } for (int f = 0; f < 1; f++) { } } }",
			new[] { R("C.M(object,List<int>)", "a", "item"), R("C.M(object,List<int>)", "e", "error"), R("C.M(object,List<int>)", "b", "parsed"),
				R("C.M(object,List<int>)", "c", "number"), R("C.M(object,List<int>)", "d", "stream"), R("C.M(object,List<int>)", "f", "index") },
			"class C { void M(object o, List<int> l) { foreach (var item in l) { } try { } catch (Exception error) { error.ToString(); } int.TryParse(\"1\", out var parsed); if (o is int number) { } using (var stream = new System.IO.MemoryStream()) { } for (int index = 0; index < 1; index++) { } } }", null),
		new("a local inside a lambda and a property accessor",
			"class C { int P { get { Func<int> f = () => { int n = 2; return n; }; return f(); } } }",
			new[] { R("C.P.get", "n", "two"), R("C.P.get", "f", "getTwo") },
			"class C { int P { get { Func<int> getTwo = () => { int two = 2; return two; }; return getTwo(); } } }", null),
		new("the same name twice, told apart by line",
			"class C { void M() {\n { int n = 1; n++; }\n { int n = 2; n++; } } }",
			new[] { R("C.M()", "n", "second", 3) },
			"class C { void M() {\n { int n = 1; n++; }\n { int second = 2; second++; } } }", null),
		new("the same name twice without a line", "class C { void M() {\n { int n = 1; }\n { int n = 2; } } }",
			new[] { R("C.M()", "n", "x") }, null, "give \"line\""),
		new("a parameter is not a local", "class C { void M(int p) { p++; } }", new[] { R("C.M(int)", "p", "q") }, null, "no such local"),
		new("collides with another local", "class C { void M() { int a = 1; int b = 2; a += b; } }", new[] { R("C.M()", "a", "b") }, null, "collide with or shadow the local"),
		new("shadows a field", "class C { int count; void M() { int n = count; } }", new[] { R("C.M()", "n", "count") }, null, "shadow the field"),
		new("shadows a parameter", "class C { void M(int size) { int n = size; } }", new[] { R("C.M(int)", "n", "size") }, null, "shadow the parameter"),
		new("shadows a lambda parameter where it is used", "class C { void M() { int n = 1; Func<int, int> f = v => v + n; } }",
			new[] { R("C.M()", "n", "v") }, null, "collide with or shadow"),
		new("collides with a later nested local", "class C { void M() { int n = 1; { int total = 2; } n++; } }",
			new[] { R("C.M()", "n", "total") }, null, "after the renames"),
		new("two locals renamed to the same name", "class C { void M() { int a = 1; int b = 2; a += b; } }",
			new[] { R("C.M()", "a", "same"), R("C.M()", "b", "same") }, null, "after the renames"),
		new("a keyword", "class C { void M() { int n = 1; } }", new[] { R("C.M()", "n", "event") }, null, "keyword"),
		new("a contextual keyword", "class C { void M() { int n = 1; } }", new[] { R("C.M()", "n", "var") }, null, "keyword"),
		new("not camelCase", "class C { void M() { int n = 1; } }", new[] { R("C.M()", "n", "Count") }, null, "lowercase"),
		new("nameof", "class C { string M() { int n = 1; return nameof(n); } }", new[] { R("C.M()", "n", "count") }, null, "nameof"),
		new("inferred anonymous-type member", "class C { object M() { int n = 1; return new { n }; } }", new[] { R("C.M()", "n", "count") }, null, "anonymous-type"),
		new("explicit anonymous-type member is fine", "class C { object M() { int n = 1; return new { N = n }; } }",
			new[] { R("C.M()", "n", "count") }, "class C { object M() { int count = 1; return new { N = count }; } }", null),
		new("inferred tuple element", "class C { object M() { int n = 1; var t = (n, 2); return t; } }", new[] { R("C.M()", "n", "count") }, null, "tuple element"),
		new("captured by CallerArgumentExpression",
			"class C { static void Check(bool b, [CallerArgumentExpression(\"b\")] string s = null) { } void M() { bool ok = true; Check(ok); } }",
			new[] { R("C.M()", "ok", "valid") }, null, "CallerArgumentExpression"),
		new("string interpolation is fine", "class C { string M() { int n = 1; return $\"{n}\"; } }",
			new[] { R("C.M()", "n", "count") }, "class C { string M() { int count = 1; return $\"{count}\"; } }", null),
		new("used in an inactive branch", "class C { void M() { int n = 1;\n#if NOPE\n n++;\n#endif\n } }",
			new[] { R("C.M()", "n", "count") }, null, "inactive #if branch"),
		new("new name used in an inactive branch", "class C { void M() { int n = 1;\n#if NOPE\n int count = 2;\n#endif\n } }",
			new[] { R("C.M()", "n", "count") }, null, "inactive #if branch"),
		new("a verbatim keyword local, named without the @",
			"class C { int M() { int @int = 1; // @int\n return @int + \"@int\".Length; } }",
			new[] { R("C.M()", "int", "count") },
			"class C { int M() { int count = 1; // @int\n return count + \"@int\".Length; } }", null),
		new("a verbatim local named with the @", "class C { int M() { int @int = 1; return @int; } }",
			new[] { R("C.M()", "@int", "count") }, null, "without the verbatim"),
		new("a wrong member key", "class C { void M() { int n = 1; } }", new[] { R("C.M(int)", "n", "count") }, null, "is the member key right"),
	};

	public static int Run()
	{
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
		var failures = 0;
		foreach (var test in Cases)
		{
			var tree = CSharpSyntaxTree.ParseText(Prelude + test.Source, new CSharpParseOptions(LanguageVersion.Preview), "Case.cs");
			var compilation = CSharpCompilation.Create("Case", new[] { tree }, references,
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Disable));
			var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
			string? problem;
			if (errors.Count > 0)
			{
				problem = "case does not compile: " + errors[0];
			}
			else
			{
				var lineShift = test.Renames.Select(r => r with { Line = r.Line + 1 }).ToList();
				var result = Renamer.Apply(compilation, tree, lineShift);
				if (test.Refusal != null)
					problem = result.Problems.Any(p => p.Contains(test.Refusal, StringComparison.Ordinal))
						? null : $"expected a refusal with \"{test.Refusal}\", got {(result.Problems.Count == 0 ? "none" : string.Join(" | ", result.Problems))}";
				else if (result.Problems.Count > 0)
					problem = "refused: " + string.Join(" | ", result.Problems);
				else
					problem = result.NewText == Prelude + test.Expected ? null : "produced: " + result.NewText?[Prelude.Length..];
			}
			Console.WriteLine($"{(problem == null ? "ok  " : "FAIL")} {test.Name}{(problem == null ? "" : ": " + problem)}");
			failures += problem == null ? 0 : 1;
		}
		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}
}
