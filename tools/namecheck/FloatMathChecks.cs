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
/// (.agents/notes/proposed/architecture/2026-12-05-desktop-scripting-backend.md).
///
/// Rejected in every first-party file Assembly-CSharp compiles (GameCode),
/// except code inside the class FloatMath:
/// - Mathf.&lt;function&gt; and MathF.&lt;function&gt;, called or not, with or
///   without the UnityEngine/System qualifier, for the functions below;
/// - `using static UnityEngine.Mathf` or `System.MathF`, and aliases of them.
/// Rejected everywhere, FloatMath included: FloatMath.Pow with a constant
/// exponent of 0.5, 1 or 2. IL2CPP compiled Mathf.Pow there as sqrtf, x and
/// x * x (clang simplifies powf with those exponents), which a FloatMath call
/// no longer is; write Mathf.Sqrt(x), x or x * x.
/// Mathf.Sqrt, Abs, Floor, Ceil and Round give the same bits either way and
/// stay allowed. System.Math (double) is not checked: IL2CPP and CoreCLR both
/// call the same C double functions for it.
/// Vendored code (e2d, MentalTools) is not edited and not checked.
/// Every preprocessor branch is checked (PhysicsQueryChecks.SymbolSets).
/// </summary>
internal static class FloatMathChecks
{
	private const string Advice = "call FloatMath so every backend computes what IL2CPP does";

	private static readonly HashSet<string> Functions = new(StringComparer.Ordinal)
	{
		"Sin", "Cos", "Tan", "Asin", "Acos", "Atan", "Atan2", "Pow", "Exp", "Log", "Log10",
		// MathF only.
		"Log2", "Sinh", "Cosh", "Tanh", "Asinh", "Acosh", "Atanh", "Cbrt", "SinCos",
	};

	private static readonly double[] SimplifiedExponents = { 0.5, 1, 2 };

	public static void Run(string root, List<string> problems)
	{
		var parses = new List<(string Relative, CompilationUnitSyntax Unit)>();
		foreach (var file in GameCode.Files(root, problems))
		{
			var relative = CodeModel.Relative(root, file);
			var text = Sources.Read(file);
			foreach (var symbols in PhysicsQueryChecks.SymbolSets(text))
			{
				var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);
				parses.Add((relative, CSharpSyntaxTree.ParseText(text, options, path: file).GetCompilationUnitRoot()));
			}
		}
		var floatMathNamespace = GameCode.OnlyClass("FloatMath", parses.Select(p => (SyntaxNode)p.Unit), problems, "the float math check");
		foreach (var group in parses.GroupBy(p => p.Relative))
		{
			var found = new SortedSet<(int Line, string Message)>();
			foreach (var (_, unit) in group)
			{
				Collect(unit, found, node => GameCode.InsideClass(node, "FloatMath", floatMathNamespace));
			}
			foreach (var (line, message) in found)
			{
				problems.Add($"{group.Key}:{line}: {message}");
			}
		}
	}

	private static void Collect(CompilationUnitSyntax unit, SortedSet<(int, string)> found, Func<SyntaxNode, bool> exempt)
	{
		foreach (var directive in unit.DescendantNodes().OfType<UsingDirectiveSyntax>())
		{
			var type = MathType(directive.NamespaceOrType);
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

		foreach (var access in unit.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
		{
			var member = access.Name.Identifier.ValueText;
			if (!Functions.Contains(member))
			{
				continue;
			}
			var type = MathType(access.Expression);
			if (type != null && !exempt(access))
			{
				found.Add((Line(access), $"{type}.{member} rounds differently on IL2CPP and on Mono and CoreCLR; {Advice}"));
			}
			if (member == "Pow" && IsName(access.Expression, "FloatMath")
				&& access.Parent is InvocationExpressionSyntax invocation && invocation.ArgumentList.Arguments.Count == 2
				&& Constant(invocation.ArgumentList.Arguments[1].Expression) is double exponent
				&& SimplifiedExponents.Contains(exponent))
			{
				found.Add((Line(access), $"FloatMath.Pow with the constant exponent {exponent} is not what IL2CPP compiled for Mathf.Pow (sqrtf, x or x * x); write Mathf.Sqrt(x), x or x * x"));
			}
		}
	}

	// "UnityEngine.Mathf" or "System.MathF" when the expression names one of them.
	private static string? MathType(SyntaxNode node)
	{
		if (IsQualifiedName(node, "Mathf", "UnityEngine"))
		{
			return "Mathf";
		}
		return IsQualifiedName(node, "MathF", "System") ? "MathF" : null;
	}

	private static bool IsQualifiedName(SyntaxNode node, string name, string ns) => node switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText == name,
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText == name && IsName(qualified.Left, ns),
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == name && IsName(access.Expression, ns),
		AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText == name,
		_ => false,
	};

	// A simple name, or one qualified by namespaces (RiseAndSwine.Core.FloatMath).
	private static bool IsName(SyntaxNode node, string name) => node switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText == name,
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText == name,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == name,
		AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText == name,
		_ => false,
	};

	// The value of a numeric literal, a negated or parenthesized one, or a
	// const local or field of the enclosing code declared with one; else null.
	private static double? Constant(ExpressionSyntax expression)
	{
		switch (expression)
		{
			case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NumericLiteralExpression):
				return Convert.ToDouble(literal.Token.Value, System.Globalization.CultureInfo.InvariantCulture);
			case ParenthesizedExpressionSyntax parenthesized:
				return Constant(parenthesized.Expression);
			case PrefixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.UnaryMinusExpression):
				return -Constant(unary.Operand);
			case CastExpressionSyntax cast:
				return Constant(cast.Expression);
			case IdentifierNameSyntax identifier:
				var name = identifier.Identifier.ValueText;
				foreach (var ancestor in identifier.Ancestors())
				{
					var declarators = ancestor switch
					{
						BlockSyntax block => block.Statements.OfType<LocalDeclarationStatementSyntax>()
							.Where(d => d.IsConst).SelectMany(d => d.Declaration.Variables),
						TypeDeclarationSyntax type => type.Members.OfType<FieldDeclarationSyntax>()
							.Where(f => f.Modifiers.Any(SyntaxKind.ConstKeyword)).SelectMany(f => f.Declaration.Variables),
						_ => Enumerable.Empty<VariableDeclaratorSyntax>(),
					};
					var match = declarators.FirstOrDefault(v => v.Identifier.ValueText == name);
					if (match?.Initializer != null)
					{
						return Constant(match.Initializer.Value);
					}
				}
				return null;
			default:
				return null;
		}
	}

	private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
}
