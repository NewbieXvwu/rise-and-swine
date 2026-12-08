using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NameCheck;

namespace SingletonSpellingPass;

// Each case is one statement in a small compilation, with the text the pass
// must write or the reason it must skip the site for. A rewritten case must
// also compile to the same bytes (a deterministic build without debug
// information), which is the IL proof in miniature; the hidden Instance case
// shows that writing it the short way anyway would change them.
internal static class SelfTest
{
	private const string Declarations = @"
namespace N
{
	using GM = N.GameManager;
	public class MonoBehaviour { }
	public class Singleton<T> : MonoBehaviour where T : MonoBehaviour
	{
		public static T Instance => instance;
		public static bool IsInstantiated() => instance != null;
		protected static T instance;
	}
	public class GameManager : Singleton<GameManager> { public int Level; }
	public class Runner : Singleton<Runner> { public new static Runner Instance => null; }
	public class Box<U> : Singleton<Box<U>> where U : MonoBehaviour { }
	public class Plain : MonoBehaviour { }
	public class Derived : GameManager { }
	public class Other : Singleton<GameManager> { }
	public class Outer<V> { public class Inner : Singleton<Inner> { } }
	public class Hider : Singleton<Hider> { public new static bool IsInstantiated() => true; }
	public class Mid : Singleton<Mid> { }
	public class Leaf : Mid { public new static Leaf Instance => null; }
	public class Color : Singleton<Color> { }
	public class User : MonoBehaviour
	{
		public Color Color;
		public int M<T>() where T : MonoBehaviour
		{
			STATEMENT
			return 0;
		}
	}
}";

	private static readonly (string Statement, string? Rewritten, string? Reason)[] Cases =
	{
		("var a = Singleton<GameManager>.Instance;", "var a = GameManager.Instance;", null),
		("var a = Singleton<GameManager>.IsInstantiated();", "var a = GameManager.IsInstantiated();", null),
		("var a = N.Singleton<GameManager>.Instance.Level;", "var a = GameManager.Instance.Level;", null),
		("var a = global::N.Singleton<N.GameManager>.Instance;", "var a = N.GameManager.Instance;", null),
		("var a = Singleton<Box<GameManager>>.Instance;", "var a = Box<GameManager>.Instance;", null),
		("Singleton<GameManager>.Instance.Level = Singleton<GameManager>.Instance.Level + 1;", "GameManager.Instance.Level = GameManager.Instance.Level + 1;", null),
		("var a = Singleton<GameManager> /* kept */ .Instance;", "var a = GameManager /* kept */ .Instance;", null),
		("System.Func<GameManager> a = () => Singleton<GameManager>.Instance;", "System.Func<GameManager> a = () => GameManager.Instance;", null),
		("var a = Singleton<Runner>.Instance;", null, "binds to the property N.Runner.Instance"),
		("var a = Singleton<T>.Instance;", null, "is a type parameter"),
		("var a = Singleton<Box<T>>.Instance;", null, "contains a type parameter"),
		("var a = Singleton<Plain>.Instance;", null, "binds to nothing"),
		("var a = Singleton<Color>.Instance;", null, "binds to the field N.User.Color"),
		("var a = Singleton<GM>.Instance;", "var a = GM.Instance;", null),
		// A subclass of a singleton, or a type whose base is another type's
		// singleton, reaches Singleton<GameManager>.Instance, not the member written.
		("var a = Singleton<Derived>.Instance;", null, "binds to the property N.Singleton<N.GameManager>.Instance"),
		("var a = Singleton<Other>.Instance;", null, "binds to the property N.Singleton<N.GameManager>.Instance"),
		("var a = Singleton<Outer<GameManager>.Inner>.Instance;", "var a = Outer<GameManager>.Inner.Instance;", null),
		("var a = Singleton<Hider>.IsInstantiated();", null, "binds to the method N.Hider.IsInstantiated()"),
		// Leaf hides Instance, which does not change what Mid.Instance is.
		("var a = Singleton<Mid>.Instance;", "var a = Mid.Instance;", null),
		("System.Func<bool> a = Singleton<GameManager>.IsInstantiated;", "System.Func<bool> a = GameManager.IsInstantiated;", null),
		("var a = nameof(Singleton<GameManager>.Instance);", null, "inside nameof"),
	};

	public static int Run()
	{
		var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
			.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
		var failures = 0;
		foreach (var (statement, rewritten, reason) in Cases)
		{
			var source = Declarations.Replace("STATEMENT", statement);
			var (compilation, tree) = Compile(source, references);
			var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
			string? problem = null;
			if (errors.Count > 0)
			{
				problem = "case does not compile: " + errors[0];
			}
			else
			{
				var sites = SingletonSpelling.Find(compilation.GetSemanticModel(tree), tree.GetRoot());
				var text = SingletonSpelling.Rewrite(tree.GetRoot(), sites).ToFullString();
				var skipped = sites.FirstOrDefault(s => s.Reason != null);
				if (sites.Count == 0)
					problem = "no site found";
				else if (reason != null && (skipped == null || !skipped.Reason!.Contains(reason, StringComparison.Ordinal)))
					problem = $"expected to skip ({reason}), got {skipped?.Reason ?? "rewritten"}";
				else if (rewritten != null && skipped != null)
					problem = "skipped: " + skipped.Reason;
				else if (text != source.Replace(statement, rewritten ?? statement))
					problem = "rewritten text differs: " + text.Split('\n').First(l => l.Contains("var a") || l.Contains("Level =") || l.Contains("Func")).Trim();
				else if (rewritten != null && !SameBytes(compilation, Compile(text, references).Compilation, out var why))
					problem = "the rewrite does not compile to the same bytes: " + why;
			}
			Console.WriteLine($"{(problem == null ? "ok  " : "FAIL")} {statement}{(problem == null ? "" : ": " + problem)}");
			failures += problem == null ? 0 : 1;
		}

		// Why the hidden member must be skipped: the short form calls Runner's own property.
		var hidden = Declarations.Replace("STATEMENT", "var a = Singleton<Runner>.Instance;");
		if (SameBytes(Compile(hidden, references).Compilation, Compile(hidden.Replace("Singleton<Runner>.Instance", "Runner.Instance"), references).Compilation, out _))
		{
			Console.WriteLine("FAIL the short form of a hidden Instance compiles to the same bytes; the case proves nothing");
			failures++;
		}
		else
		{
			Console.WriteLine("ok   the short form of a hidden Instance compiles to other bytes");
		}

		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}

	private static (CSharpCompilation Compilation, SyntaxTree Tree) Compile(string source, List<MetadataReference> references)
	{
		var tree = CSharpSyntaxTree.ParseText(source);
		return (CSharpCompilation.Create("Case", new[] { tree }, references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true)), tree);
	}

	private static bool SameBytes(CSharpCompilation a, CSharpCompilation b, out string why)
	{
		using var first = new MemoryStream();
		using var second = new MemoryStream();
		var emitted = new[] { a.Emit(first), b.Emit(second) };
		var failed = emitted.FirstOrDefault(result => !result.Success);
		if (failed != null)
		{
			why = "does not emit: " + failed.Diagnostics.First(d => d.Severity == DiagnosticSeverity.Error);
			return false;
		}
		why = $"{first.Length} and {second.Length} bytes differ";
		return first.ToArray().AsSpan().SequenceEqual(second.ToArray());
	}
}
