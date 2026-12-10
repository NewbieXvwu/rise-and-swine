using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ModernizeSyntax;

// Each case is a small file in C# 9, the language Unity compiles, and either
// the text the rewrite must produce, or part of the reason a site is left,
// or part of the reason the whole rewrite is refused.
internal static class SelfTest
{
	private const string Prelude = "using System; using System.Linq.Expressions;\n";

	private sealed record Case(string Name, string Source, string? Expected, string? Left = null, string? Refused = null);

	private static readonly Case[] Cases =
	{
		new("an accessor beside a setter",
			"class C { int m; int P { get { return m; } set { m = value; } } }",
			"class C { int m; int P { get => m; set { m = value; } } }"),
		new("a getter-only property on several lines",
			"class C\n{\n\tint m;\n\tint P\n\t{\n\t\tget\n\t\t{\n\t\t\treturn m;\n\t\t}\n\t}\n}\n",
			"class C\n{\n\tint m;\n\tint P => m;\n}\n"),
		new("a getter-only indexer",
			"class C { int this[int i] { get { return i; } } }",
			"class C { int this[int i] => i; }"),
		new("an accessor with a modifier keeps the accessor",
			"class C { int m; public int P { private get { return m; } set { } } }",
			"class C { int m; public int P { private get => m; set { } } }"),
		new("a comment in the getter",
			"class C { int m; int P { get { /* why */ return m; } } }", null, Left: "a comment or directive in the getter"),
		new("a returned expression over two lines",
			"class C { int m; int P { get { return m +\n m; } } }", null, Left: "spans lines"),
		new("two statements are not a site",
			"class C { int m; int P { get { var n = m; return n; } } }",
			"class C { int m; int P { get { var n = m; return n; } } }"),
		new("an anonymous method with parameters",
			"class C { Func<int, int> F() { return delegate (int x) { return x; }; } }",
			"class C { Func<int, int> F() { return (int x) => { return x; }; } }"),
		new("no space after delegate",
			"class C { Func<int, int> F() { return delegate(int x){ return x; }; } }",
			"class C { Func<int, int> F() { return (int x) => { return x; }; } }"),
		new("a comment after delegate",
			"class C { Func<int, int> F() { return delegate /* why */ (int x) { return x; }; } }", null, Left: "a comment after delegate"),
		new("a comment on its own line before the parameter list",
			"class C { Func<int, int> F() { return delegate\n\t// why\n\t(int x) { return x; }; } }", null, Left: "a comment after delegate"),
		new("no parameter list for a delegate without parameters",
			"class C { Action F() { return delegate { }; } }",
			"class C { Action F() { return () => { }; } }"),
		new("no parameter list for a delegate with parameters",
			"class C { Action<int> F() { return delegate { }; } }", null, Left: "no parameter list, and the delegate type takes 1"),
		new("an async anonymous method",
			"class C { Func<System.Threading.Tasks.Task> F() { return async delegate () { await System.Threading.Tasks.Task.Yield(); }; } }",
			"class C { Func<System.Threading.Tasks.Task> F() { return async () => { await System.Threading.Tasks.Task.Yield(); }; } }"),
		new("an anonymous method that creates another stays; the inner one does not",
			"class C { Action F() { return delegate () { Func<int> g = delegate () { return 1; }; g(); }; } }",
			"class C { Action F() { return delegate () { Func<int> g = () => { return 1; }; g(); }; } }",
			Left: "creates another anonymous function"),
		new("a lambda that would pick another overload",
			"class C { static void M(Func<int> f) { } static void M(Expression<Func<int>> e) { } void N() { M(delegate { return 1; }); } }",
			null, Refused: "the rewrite does not compile"),
		new("a format with mixed arguments",
			"class C { string F(int n, string s) { return string.Format(\"{0} of {1}\", n, s); } }",
			"class C { string F(int n, string s) { return $\"{n} of {s}\"; } }"),
		new("String.Format, alignment, format and escaped braces",
			"class C { string F(float f) { return String.Format(\"{{{0,5:F2}}}\", f); } }",
			"class C { string F(float f) { return $\"{{{f,5:F2}}}\"; } }"),
		new("a verbatim format",
			"class C { string F(int n) { return string.Format(@\"{0}\\n\"\"\", n); } }",
			"class C { string F(int n) { return $@\"{n}\\n\"\"\"; } }"),
		new("a conditional argument goes in parentheses",
			"class C { string F(bool b) { return string.Format(\"{0}\", b ? 1 : 2); } }",
			"class C { string F(bool b) { return $\"{(b ? 1 : 2)}\"; } }"),
		new("only strings: string.Concat",
			"class C { string F(string a, string b) { return string.Format(\"{0} {1}\", a, b); } }", null, Left: "string.Concat"),
		new("only strings with a format: still string.Format",
			"class C { string F(string a) { return string.Format(\"{0,4}\", a); } }",
			"class C { string F(string a) { return $\"{a,4}\"; } }"),
		new("arguments out of order",
			"class C { string F(int a, int b) { return string.Format(\"{1} {0}\", a, b); } }", null, Left: "each argument once, in order"),
		new("an argument used twice",
			"class C { string F(int a) { return string.Format(\"{0} {0}\", a); } }", null, Left: "each argument once, in order"),
		new("an unused argument",
			"class C { string F(int a, int b) { return string.Format(\"{0}\", a, b); } }", null, Left: "argument 1 is not in the format"),
		new("no arguments",
			"class C { string F() { return string.Format(\"{{x}}\"); } }", null, Left: "a constant"),
		new("a space in a placeholder",
			"class C { string F(int a) { return string.Format(\"{0, 4}\", a); } }", null, Left: "is not {index[,alignment][:format]}"),
		new("a quoted argument",
			"class C { string F(int a) { return string.Format(\"{0}{1}\", a, \"x\"); } }", null, Left: "argument 1 cannot be written"),
		new("a provider or an array is not a site",
			"class C { string F(int a, object[] all) { return string.Format(System.Globalization.CultureInfo.InvariantCulture, \"{0}\", a) + string.Format(\"{0}\", all); } }",
			"class C { string F(int a, object[] all) { return string.Format(System.Globalization.CultureInfo.InvariantCulture, \"{0}\", a) + string.Format(\"{0}\", all); } }"),
		new("a format inside a getter and a delegate",
			"class C { int m; string P { get { return string.Format(\"{0}\", m); } } Func<string> F() { return delegate () { return string.Format(\"{0}\", m); }; } }",
			"class C { int m; string P => $\"{m}\"; Func<string> F() { return () => { return $\"{m}\"; }; } }"),
		new("a cast lambda goes in parentheses; a format cannot hold it",
			"class C { string F() { return string.Format(\"{0}\", (Func<int>)delegate () { return 1; }) + (Action)delegate { }; } }",
			"class C { string F() { return string.Format(\"{0}\", (Func<int>)(() => { return 1; })) + (Action)(() => { }); } }",
			Left: "argument 0 cannot be written"),
	};

	public static int Run()
	{
		var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
		var references = new[] { "System.Private.CoreLib.dll", "System.Runtime.dll", "System.Linq.Expressions.dll" }
			.Select(file => MetadataReference.CreateFromFile(Path.Combine(runtime, file))).ToArray();
		var options = new CSharpParseOptions(LanguageVersion.CSharp9);
		var failures = new List<string>();
		foreach (var test in Cases)
		{
			var tree = CSharpSyntaxTree.ParseText(Prelude + test.Source, options, "Case.cs");
			var compilation = CSharpCompilation.Create("Case", [tree], references,
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
			var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
			if (errors.Count > 0)
			{
				failures.Add($"{test.Name}: the case does not compile: {errors[0]}");
				continue;
			}
			var result = Program.Rewrite(compilation, [("Case.cs", tree)], Enum.GetValues<Form>().ToHashSet());
			var text = result.Texts.TryGetValue("Case.cs", out var written) ? written[Prelude.Length..] : test.Source;
			var left = result.Sites.Where(site => site.Skipped != null).Select(site => site.Skipped!).ToList();
			if (test.Refused != null)
			{
				if (!result.Problems.Any(problem => problem.Contains(test.Refused, StringComparison.Ordinal)))
					failures.Add($"{test.Name}: expected the rewrite to be refused with `{test.Refused}`; got {string.Join(" | ", result.Problems)}");
				continue;
			}
			if (result.Problems.Count > 0)
				failures.Add($"{test.Name}: unexpected refusal: {string.Join(" | ", result.Problems)}");
			if (test.Left != null)
			{
				if (!left.Any(reason => reason.Contains(test.Left, StringComparison.Ordinal)))
					failures.Add($"{test.Name}: expected a site left with `{test.Left}`; got {string.Join(" | ", left)}");
			}
			else if (left.Count > 0)
				failures.Add($"{test.Name}: unexpected sites left: {string.Join(" | ", left)}");
			if (test.Expected != null && text != test.Expected)
				failures.Add($"{test.Name}: expected\n{test.Expected}\ngot\n{text}");
		}
		foreach (var failure in failures)
			Console.Error.WriteLine("FAIL " + failure);
		Console.WriteLine(failures.Count == 0 ? $"ModernizeSyntax self-test passed ({Cases.Length} cases)." : $"{failures.Count} of {Cases.Length} cases failed.");
		return failures.Count == 0 ? 0 : 1;
	}
}
