using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Game code calls the single-precision math functions through FloatMath, so
/// every scripting backend computes what the shipped IL2CPP player does.
/// IL2CPP compiles UnityEngine.Mathf.Sin ... Log10 into the C float functions,
/// while Mono and CoreCLR round the double function to float, and a last-bit
/// difference in a wheel's wobble or a rope's stretch changes whole replays
/// (.agents/notes/implemented/bug-fix/2026-12-07-coreclr-float-math.md).
///
/// Checked in every first-party file Assembly-CSharp compiles (GameCode), in
/// every #if branch (PhysicsQueryChecks.SymbolSets). Roslyn binds the game code
/// against a UnityEngine.Mathf stub, the real System.MathF and the real
/// FloatMath, so namespace aliases, type aliases, `using static`, named
/// arguments and constant expressions are resolved as the compiler does:
/// - outside the class FloatMath, any reference to one of the functions below
///   on Mathf or MathF (a call or a method group) is rejected, except inside
///   nameof; so is `using static` of either type or an alias of it;
/// - FloatMath.Pow whose exponent is a compile-time constant 0.5, 1 or 2 is
///   rejected everywhere. IL2CPP compiled Mathf.Pow there as fabsf(sqrtf(x))
///   (with +inf for -inf), x and x * x (clang simplifies powf with those
///   exponents), which a FloatMath call no longer is. The rewrite is not
///   mechanical: Mathf.Sqrt(x) equals it only for x &gt;= +0 (Mathf.Sqrt(-0f) is
///   -0, and -inf gives NaN), and x * x needs an x without side effects; the
///   call sites rewritten so far are all in that domain.
/// Mathf.Sqrt, Abs, Floor, Ceil and Round give the same bits either way and
/// stay allowed, and so does Mathf.Log(f, p), which IL2CPP does not map. System.Math (double) is not checked: IL2CPP and CoreCLR both
/// call the same C double functions for it.
/// Vendored code (e2d, MentalTools) is not edited and not checked.
/// </summary>
internal static class FloatMathChecks
{
	private const string Advice = "call FloatMath so every backend computes what IL2CPP does";

	private const string MathfType = "UnityEngine.Mathf";
	private const string MathFType = "System.MathF";

	// The Mathf members the game code can name, so that calls bind; the checked
	// functions are listed in Functions.
	private const string Stub = @"namespace UnityEngine
{
	public struct Mathf
	{
		public const float PI = 3.14159274f;
		public static float Sin(float f) { return 0f; }
		public static float Cos(float f) { return 0f; }
		public static float Tan(float f) { return 0f; }
		public static float Asin(float f) { return 0f; }
		public static float Acos(float f) { return 0f; }
		public static float Atan(float f) { return 0f; }
		public static float Atan2(float y, float x) { return 0f; }
		public static float Pow(float f, float p) { return 0f; }
		public static float Exp(float f) { return 0f; }
		public static float Log(float f) { return 0f; }
		public static float Log(float f, float p) { return 0f; }
		public static float Log10(float f) { return 0f; }
		public static float Sqrt(float f) { return 0f; }
		public static float Abs(float f) { return 0f; }
		public static int Abs(int value) { return 0; }
	}
}";

	private static readonly HashSet<string> Functions = new(StringComparer.Ordinal)
	{
		"Sin", "Cos", "Tan", "Asin", "Acos", "Atan", "Atan2", "Pow", "Exp", "Log", "Log10",
		// MathF only.
		"Log2", "Sinh", "Cosh", "Tanh", "Asinh", "Acosh", "Atanh", "Cbrt", "SinCos",
	};

	private static readonly double[] SimplifiedExponents = { 0.5, 1, 2 };

	public static void Run(string root, List<string> problems)
	{
		var scripts = Path.Combine(root, "Assets", "Scripts");
		var files = GameCode.Files(root, problems);
		if (files.Count == 0)
		{
			return;
		}
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var variants = files.Select(file =>
		{
			var text = Sources.Read(file);
			return (File: file, Trees: PhysicsQueryChecks.SymbolSets(text)
				.Select(symbols => CSharpSyntaxTree.ParseText(text, options.WithPreprocessorSymbols(symbols), path: file))
				.ToList());
		}).ToList();
		var floatMathNamespace = GameCode.OnlyClass("FloatMath", variants.SelectMany(v => v.Trees).Select(t => t.GetRoot()), problems, "the float math check");
		var baseTrees = variants.Select(v => v.Trees[0]).ToList();
		var compilation = CSharpCompilation.Create(
			"FloatMathChecks",
			baseTrees.Append(CSharpSyntaxTree.ParseText(Stub, options, path: Path.Combine(scripts, "FloatMathChecksStub.cs"))),
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		var floatMathType = floatMathNamespace == null ? null : (floatMathNamespace.Length == 0 ? "" : floatMathNamespace + ".") + "FloatMath";

		foreach (var (file, trees) in variants)
		{
			var relative = CodeModel.Relative(root, file);
			var found = new SortedSet<(int Line, string Message)>();
			foreach (var tree in trees)
			{
				var variant = tree == trees[0] ? compilation : compilation.ReplaceSyntaxTree(trees[0], tree);
				Collect(tree, variant.GetSemanticModel(tree), found, floatMathType,
					node => floatMathNamespace != null && GameCode.InsideClass(node, "FloatMath", floatMathNamespace));
			}
			foreach (var (line, message) in found)
			{
				problems.Add($"{relative}:{line}: {message}");
			}
		}
	}

	private static void Collect(SyntaxTree tree, SemanticModel model, SortedSet<(int, string)> found, string? floatMathType, Func<SyntaxNode, bool> exempt)
	{
		var root = tree.GetRoot();
		foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
		{
			var type = MathType(model.GetSymbolInfo(directive.NamespaceOrType).Symbol as ITypeSymbol);
			if (type == null || exempt(directive))
			{
				continue;
			}
			if (directive.StaticKeyword.IsKind(SyntaxKind.StaticKeyword))
			{
				found.Add((Line(directive), $"using static {type} makes its math functions callable by name; {Advice}"));
			}
			else if (directive.Alias != null)
			{
				found.Add((Line(directive), $"the alias {directive.Alias.Name.Identifier.ValueText} names {type}; {Advice}"));
			}
		}

		// Every reference to a method ends in a simple name: Mathf.Sin, UE.Mathf.Sin
		// and Sin after `using static` all bind through their last identifier.
		foreach (var name in root.DescendantNodes().OfType<IdentifierNameSyntax>())
		{
			var member = name.Identifier.ValueText;
			if (!Functions.Contains(member) || name.Parent is UsingDirectiveSyntax || InsideNameof(name, model))
			{
				continue;
			}
			var method = Method(model, name);
			var type = MathType(method?.ContainingType);
			// Mathf.Log(f, p) is not in IL2CPP's table: every backend runs its
			// (float)Math.Log(f, p).
			if (type == "Mathf" && member == "Log" && method!.Parameters.Length == 2)
			{
				continue;
			}
			if (type != null && !exempt(name))
			{
				found.Add((Line(name), $"{type}.{member} rounds differently on IL2CPP and on Mono and CoreCLR; {Advice}"));
			}
		}

		foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
		{
			var method = Method(model, invocation.Expression);
			if (method == null || method.Name != "Pow" || floatMathType == null || method.ContainingType?.ToDisplayString() != floatMathType)
			{
				continue;
			}
			var exponent = Argument(invocation, method, 1);
			var value = exponent == null ? default : model.GetConstantValue(exponent);
			if (value.HasValue && value.Value is IConvertible convertible && !(value.Value is string or bool or char)
				&& SimplifiedExponents.Contains(convertible.ToDouble(System.Globalization.CultureInfo.InvariantCulture)))
			{
				found.Add((Line(invocation), $"FloatMath.Pow with the constant exponent {value.Value} is not what IL2CPP compiled for Mathf.Pow (sqrtf, x or x * x); write Mathf.Sqrt(x), x or x * x where that is exact (see FloatMathChecks)"));
			}
		}
	}

	// The method a name or call target binds to, or the single method its
	// candidates name when overload resolution fails on unbound game types.
	private static IMethodSymbol? Method(SemanticModel model, ExpressionSyntax expression)
	{
		var info = model.GetSymbolInfo(expression);
		if (info.Symbol is IMethodSymbol method)
		{
			return method;
		}
		var candidates = info.CandidateSymbols.OfType<IMethodSymbol>().ToList();
		return candidates.Count > 0 && candidates.All(c => c.Name == candidates[0].Name && SymbolEqualityComparer.Default.Equals(c.ContainingType, candidates[0].ContainingType))
			? candidates[0]
			: null;
	}

	// The expression passed for the parameter at `ordinal`, by name or by position.
	private static ExpressionSyntax? Argument(InvocationExpressionSyntax invocation, IMethodSymbol method, int ordinal)
	{
		var parameter = method.Parameters.Length > ordinal ? method.Parameters[ordinal].Name : null;
		var arguments = invocation.ArgumentList.Arguments;
		var named = arguments.FirstOrDefault(a => a.NameColon != null && a.NameColon.Name.Identifier.ValueText == parameter);
		if (named != null)
		{
			return named.Expression;
		}
		// Positional arguments come before any named one in C#.
		var positional = arguments.TakeWhile(a => a.NameColon == null).ToList();
		return positional.Count > ordinal ? positional[ordinal].Expression : null;
	}

	private static bool InsideNameof(SyntaxNode node, SemanticModel model) =>
		node.Ancestors().OfType<InvocationExpressionSyntax>().Any(invocation =>
			invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" } nameof
			&& model.GetSymbolInfo(nameof).Symbol == null);

	// "Mathf" or "MathF" when the type is UnityEngine.Mathf or System.MathF.
	private static string? MathType(ITypeSymbol? type) => type?.ToDisplayString() switch
	{
		MathfType => "Mathf",
		MathFType => "MathF",
		_ => null,
	};

	private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
}
