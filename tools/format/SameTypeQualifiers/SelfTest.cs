using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SameTypeQualifiers;

// Each case is a small file in C# 9, the language Unity compiles, compiled in
// one or more configurations (define sets), and the text the pass must
// produce, part of the reason a site is left, or part of the reason the whole
// pass is refused.
internal static class SelfTest
{
	private sealed record Case(string Name, string Source, string? Expected, string? Left = null, string? Refused = null,
		string[][]? Configurations = null, string File = "Case.cs");

	private static readonly Case[] Cases =
	{
		new("a nested type in an expression",
			"class BasePart { public enum Direction { Up } Direction d = BasePart.Direction.Up; }",
			"class BasePart { public enum Direction { Up } Direction d = Direction.Up; }"),
		new("a static method call",
			"class BasePart { static int RotationTo(int x) => x; int M() => BasePart.RotationTo(1); }",
			"class BasePart { static int RotationTo(int x) => x; int M() => RotationTo(1); }"),
		new("a static field assigned",
			"class BasePart { static int m_groundLayer; void M() { BasePart.m_groundLayer = 1; } }",
			"class BasePart { static int m_groundLayer; void M() { m_groundLayer = 1; } }"),
		new("a nested type in a signature",
			"class C { public enum D { A } C.D F(C.D d) => d; }",
			"class C { public enum D { A } D F(D d) => d; }"),
		new("a member of the enclosing type, from a nested type",
			"class Outer { static int S; class Inner { int M() => Outer.S; } }",
			"class Outer { static int S; class Inner { int M() => S; } }"),
		new("the generic type itself",
			"class G<T> { static int S; int M() => G<T>.S; }",
			"class G<T> { static int S; int M() => S; }"),
		new("another construction of the generic type is not a site",
			"class G<T> { static int S; int M() => G<int>.S; }",
			"class G<T> { static int S; int M() => G<int>.S; }"),
		new("a nested qualifier goes whole; the shorter one inside it goes with it",
			"class A { public class B { public static int X; int M() => A.B.X; } }",
			"class A { public class B { public static int X; int M() => X; } }"),
		new("a nested qualifier that must stay; the shorter one inside it goes",
			"class A { public class B { public static int X; int M(int X) => A.B.X + X; } }",
			"class A { public class B { public static int X; int M(int X) => B.X + X; } }", Left: "the parameter `X` would capture"),
		new("a namespace-qualified and a global-qualified type",
			"namespace N { class C { static int S; int M() => N.C.S + global::N.C.S; } }",
			"namespace N { class C { static int S; int M() => S + S; } }"),
		new("a constant in a case label",
			"class C { const int K = 1; int M(int x) { switch (x) { case C.K: return 1; } return 0; } }",
			"class C { const int K = 1; int M(int x) { switch (x) { case K: return 1; } return 0; } }"),
		new("an inherited static member through the type's own name",
			"class B { protected static int S; } class C : B { int M() => C.S; }",
			"class B { protected static int S; } class C : B { int M() => S; }"),
		new("a switch over a nested enum",
			"class B { public enum D { L, R } public static B.D F(B.D d) { switch (d) { case B.D.L: return B.D.R; default: return B.D.L; } } }",
			"class B { public enum D { L, R } public static D F(D d) { switch (d) { case D.L: return D.R; default: return D.L; } } }"),
		new("a site only one configuration compiles",
			"class C\n{\n\tstatic int S;\n#if A\n\tint M() => C.S;\n#endif\n}\n",
			"class C\n{\n\tstatic int S;\n#if A\n\tint M() => S;\n#endif\n}\n", Configurations: new[] { new[] { "A" }, new string[0] }),
		new("a site no configuration compiles is not touched",
			"class C\n{\n\tstatic int S;\n#if B\n\tint M() => C.S;\n#endif\n}\n",
			"class C\n{\n\tstatic int S;\n#if B\n\tint M() => C.S;\n#endif\n}\n", Configurations: new[] { new[] { "A" }, new string[0] }),

		new("a local of the same name",
			"class C { static int S; int M() { int S = 2; return C.S + S; } }", null, Left: "the local `S` would capture"),
		new("a parameter of the same name",
			"class C { static int S; int M(int S) => C.S + S; }", null, Left: "the parameter `S` would capture"),
		new("a member of a nested type",
			"class Outer { static int S; class Inner { int S; int M() => Outer.S + S; } }", null, Left: "`S` alone binds to Field int global::Outer.Inner.S"),
		new("a member a nested type inherits",
			"class Other { protected int S; } class Outer { static int S; class Inner : Other { int M() => Outer.S; } }", null,
			Left: "`S` alone binds to Field int global::Other.S"),
		new("a nested type of the same name",
			"class Outer { static int X; class Inner { class X { } int M() => Outer.X; } }", null, Left: "the rewrite does not compile"),
		new("a type parameter of the same name",
			"class C { public class T { } System.Type M<T>() => typeof(C.T); }", null, Left: "the type parameter `T` would capture"),
		new("an instance overload a simple name can reach",
			"class C { static int F(object o) => 1; int F(int i) => 2; int M() => C.F(1); }", null, Left: "binds to Method"),
		new("a method called nameof stays a method",
			"class C { static int nameof(int x) => x; int M(int y) => C.nameof(y); }",
			"class C { static int nameof(int x) => x; int M(int y) => nameof(y); }"),
		new("a site that binds differently in another configuration",
			"class C\n{\n\tstatic int S;\n\tint M()\n\t{\n#if A\n\t\tint S = 1;\n#endif\n\t\treturn C.S;\n\t}\n}\n", null,
			Left: "would capture the name in config0", Configurations: new[] { new[] { "A" }, new string[0] }),
		new("in nameof",
			"class C { static int S; string N() => nameof(C.S); }", null, Left: "in nameof"),
		new("in an attribute",
			"class C { const string K = \"k\"; [System.Obsolete(C.K)] void M() { } }", null, Left: "in an attribute"),
		new("a comment in the qualifier",
			"class C { static int S; int M() => C /* why */ .S; }", null, Left: "a comment or directive"),
		new("a qualifier over two lines",
			"class C { static int S; int M() => C\n\t.S; }", null, Left: "spans lines"),
		new("third-party code",
			"class C { static int S; int M() => C.S; }", null, Refused: "third-party code is never rewritten",
			File: Pass.ThirdParty + "C.cs"),
	};

	public static int Run()
	{
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
		var failures = 0;
		foreach (var @case in Cases)
		{
			var configurations = @case.Configurations ?? new[] { new string[0] };
			List<Unit> Compile(IReadOnlyDictionary<string, string> texts) => configurations.Select((defines, i) =>
			{
				var options = new CSharpParseOptions(LanguageVersion.CSharp9, DocumentationMode.Parse, SourceCodeKind.Regular, defines);
				var tree = CSharpSyntaxTree.ParseText(texts[@case.File], options, @case.File);
				return new Unit($"config{i}", CSharpCompilation.Create("Case", new[] { tree }, references,
					new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)));
			}).ToList();
			var texts = new Dictionary<string, string> { [@case.File] = @case.Source };
			string? problem = null;
			try
			{
				var result = Pass.Run(Compile, texts, new[] { @case.File }, file => file);
				var text = result.Texts.GetValueOrDefault(@case.File, @case.Source);
				var left = result.Sites.Where(s => s.Left != null).Select(s => s.Left!).ToList();
				if (@case.Refused != null)
				{
					if (!result.Problems.Any(p => p.Contains(@case.Refused, StringComparison.Ordinal)))
						problem = $"expected a refusal ({@case.Refused}), got {(result.Problems.Count == 0 ? "none" : result.Problems[0])}";
				}
				else if (result.Problems.Count > 0)
					problem = "refused: " + result.Problems[0];
				else if (@case.Left != null && !left.Any(l => l.Contains(@case.Left, StringComparison.Ordinal)))
					problem = $"expected a site left ({@case.Left}), got {(left.Count == 0 ? "none" : string.Join("; ", left))}";
				else if (text != (@case.Expected ?? @case.Source))
					problem = "rewritten text differs: " + text.Replace("\n", "\\n").Replace("\t", "\\t");
			}
			catch (Exception e)
			{
				problem = "threw " + e;
			}
			Console.WriteLine($"{(problem == null ? "ok  " : "FAIL")} {@case.Name}{(problem == null ? "" : ": " + problem)}");
			failures += problem == null ? 0 : 1;
		}
		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}
}
