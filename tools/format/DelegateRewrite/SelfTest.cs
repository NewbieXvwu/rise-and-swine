using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DelegateRewrite;

// Each case is one statement in a small compilation, with the rewrite it must
// produce or the reason it must be skipped for.
internal static class SelfTest
{
	private const string Declarations = @"
using System;
public class Other { public Action F; public Action P { get; set; } }
public static class G<T> { public static Action<T> Handler; }
public class C
{
	public static Action S;
	public Action F;
	public event Action E;
	public Action[] Array = new Action[1];
	public void H() { }
	public void M(Action h, Other parameter, Delegate saved, Action<int> other)
	{
		Action local = null;
		Other x = parameter;
		STATEMENT
	}
}";

	private static readonly (string Statement, string? Rewritten, string? Reason)[] Cases =
	{
		("local = (Action)Delegate.Combine(local, h);", "local += h;", null),
		("local = (Action)Delegate.Remove(local, h);", "local -= h;", null),
		("S = (Action)Delegate.Combine(S, h);", "S += h;", null),
		("C.S = (Action)Delegate.Combine(C.S, h);", "C.S += h;", null),
		("F = (Action)Delegate.Combine(F, new Action(H));", "F += new Action(H);", null),
		("this.F = (Action)Delegate.Remove(this.F, h);", "this.F -= h;", null),
		("x.F = (Action)Delegate.Combine(x.F, h);", "x.F += h;", null),
		("G<int>.Handler = (Action<int>)Delegate.Combine(G<int>.Handler, other);", "G<int>.Handler += other;", null),
		("parameter.F = (Action)Delegate.Combine(parameter.F, h);", null, "field on a parameter"),
		("x.P = (Action)Delegate.Combine(x.P, h);", null, "property"),
		("E = (Action)Delegate.Combine(E, h);", null, "field-like event"),
		("x.F = (Action)Delegate.Combine(saved, h);", null, "saved delegate"),
		("Array[0] = (Action)Delegate.Combine(Array[0], h);", null, "not a local or field"),
		("h = (Action)Delegate.Combine(h, h);", null, "parameter"),
		("local = (Action)Delegate.Combine(local, (Action)h);", "local += (Action)h;", null),
		("local = (Action)Delegate.Combine(local, saved);", null, "handler is not of the variable's delegate type"),
		("local = (Action)Delegate.Combine(local, new Action(delegate () { S = (Action)Delegate.Combine(S, h); }));",
			"local += new Action(delegate () { S += h; });", null),
		("var y = (Action)Delegate.Combine(local, h);", null, "result is not assigned"),
		("local = (Action)(Delegate.Combine(local, h));", null, "result is not cast"),
	};

	public static int Run()
	{
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
		var failures = 0;
		foreach (var (statement, rewritten, reason) in Cases)
		{
			var source = Declarations.Replace("STATEMENT", statement);
			var tree = CSharpSyntaxTree.ParseText(source);
			var compilation = CSharpCompilation.Create("Case", new[] { tree }, references,
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
			var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
			string? problem = null;
			if (errors.Count > 0)
			{
				problem = "case does not compile: " + errors[0];
			}
			else
			{
				var (sites, text) = Program.RewriteTree(compilation, tree, "Case.cs");
				var site = sites.FirstOrDefault();
				if (site == null)
					problem = "no site found";
				else if (reason != null && (site.Reason == null || !site.Reason.Contains(reason, StringComparison.Ordinal)))
					problem = $"expected to skip ({reason}), got {site.Reason ?? "rewritten"}";
				else if (rewritten != null && sites.Any(s => s.Reason != null))
					problem = "skipped: " + sites.First(s => s.Reason != null).Reason;
				else if (text != source.Replace(statement, rewritten ?? statement))
					problem = "rewritten text differs: " + text.Split('\n').First(l => l.Contains("Delegate") || l.Contains("+=") || l.Contains("-=") || l.Contains("var y")).Trim();
			}
			Console.WriteLine($"{(problem == null ? "ok  " : "FAIL")} {statement}{(problem == null ? "" : ": " + problem)}");
			failures += problem == null ? 0 : 1;
		}
		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}
}
