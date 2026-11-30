using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// The keys a save call can use, written as patterns: literal text, with
/// `{}` for a value the checker cannot know (a level name, an index) and
/// `{Type}` for an enum value, whose ToString() is its member name. The
/// argument is followed through constants, concatenation, string.Format,
/// interpolation and the initializer and assignments of a local, so
/// `levelName + "_part_" + part.ToString()` becomes `{}_part_{BasePart.PartType}`.
/// The enums seen are collected so their member names can be snapshotted:
/// renaming a member changes every key of the family.
/// </summary>
internal sealed class SaveKeys
{
	private const int MaxDepth = 6;

	private readonly Dictionary<(string Type, string Field), string> _constants;
	private readonly ExpressionTypes _types;
	private readonly HashSet<ModelType> _enums = new();

	public SaveKeys(Dictionary<(string Type, string Field), string> constants, ExpressionTypes types)
	{
		_constants = constants;
		_types = types;
	}

	public IReadOnlyCollection<ModelType> Enums => _enums;

	public static string Display(ModelType type) => type.FullName.Replace('+', '.');

	/// <summary>
	/// The patterns that name something: those with literal text or an enum
	/// value. A key that is only `{}` (a parameter passed through) is left to
	/// the call that built it.
	/// </summary>
	public IEnumerable<string> Patterns(ExpressionSyntax expression)
	{
		foreach (var pattern in Build(expression, 0).Distinct(StringComparer.Ordinal))
		{
			if (pattern.Replace("{}", "", StringComparison.Ordinal).Length > 0)
			{
				yield return pattern;
			}
		}
	}

	private List<string> Build(ExpressionSyntax expression, int depth)
	{
		while (expression is ParenthesizedExpressionSyntax parenthesized)
		{
			expression = parenthesized.Expression;
		}
		if (depth > MaxDepth)
		{
			return new List<string> { "{}" };
		}
		switch (expression)
		{
			case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) ||
													 literal.IsKind(SyntaxKind.NumericLiteralExpression) ||
													 literal.IsKind(SyntaxKind.CharacterLiteralExpression):
				return new List<string> { literal.Token.ValueText };
			case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
				return Concat(Build(binary.Left, depth + 1), Build(binary.Right, depth + 1));
			case InterpolatedStringExpressionSyntax interpolated:
				var parts = new List<string> { "" };
				foreach (var content in interpolated.Contents)
				{
					parts = Concat(parts, content switch
					{
						InterpolatedStringTextSyntax text => new List<string> { text.TextToken.ValueText },
						InterpolationSyntax interpolation => Build(interpolation.Expression, depth + 1),
						_ => new List<string> { "{}" },
					});
				}
				return parts;
			case InvocationExpressionSyntax invocation:
				return BuildInvocation(invocation, depth);
		}
		if (StringChecks.ConstantValue(expression, _constants) is { } constant)
		{
			return new List<string> { constant };
		}
		if (expression is IdentifierNameSyntax identifier && LocalValues(identifier) is { Count: > 0 } values)
		{
			return values.SelectMany(v => Build(v, depth + 1)).ToList();
		}
		return new List<string> { Placeholder(expression) };
	}

	private List<string> BuildInvocation(InvocationExpressionSyntax invocation, int depth)
	{
		var arguments = invocation.ArgumentList.Arguments;
		if (invocation.Expression is MemberAccessExpressionSyntax access)
		{
			var method = access.Name.Identifier.ValueText;
			if (method == "ToString" && arguments.Count == 0)
			{
				return new List<string> { Placeholder(access.Expression) };
			}
			if (method == "Format" && access.Expression.ToString() is "string" or "String" or "System.String" &&
				arguments.Count > 0 && StringChecks.ConstantValue(arguments[0].Expression, _constants) is { } format)
			{
				return Format(format, arguments.Skip(1).Select(a => a.Expression).ToList(), depth);
			}
		}
		return new List<string> { "{}" };
	}

	// string.Format with {n} and {n:format} items and {{ }} escapes.
	private List<string> Format(string format, List<ExpressionSyntax> arguments, int depth)
	{
		var result = new List<string> { "" };
		var text = new StringBuilder();
		for (var i = 0; i < format.Length; i++)
		{
			var c = format[i];
			if ((c == '{' || c == '}') && i + 1 < format.Length && format[i + 1] == c)
			{
				text.Append(c);
				i++;
				continue;
			}
			if (c != '{')
			{
				text.Append(c);
				continue;
			}
			var end = format.IndexOf('}', i);
			if (end < 0)
			{
				return new List<string> { "{}" };
			}
			var item = format[(i + 1)..end].Split(',', ':')[0].Trim();
			result = Concat(result, new List<string> { text.ToString() });
			text.Clear();
			result = Concat(result, int.TryParse(item, out var index) && index < arguments.Count
				? Build(arguments[index], depth + 1)
				: new List<string> { "{}" });
			i = end;
		}
		return Concat(result, new List<string> { text.ToString() });
	}

	// The initializer and every plain assignment of a local in its method.
	private static List<ExpressionSyntax>? LocalValues(IdentifierNameSyntax identifier)
	{
		var name = identifier.Identifier.ValueText;
		foreach (var block in identifier.Ancestors().OfType<BlockSyntax>())
		{
			var declarator = block.Statements.OfType<LocalDeclarationStatementSyntax>()
				.Where(d => d.SpanStart < identifier.SpanStart)
				.SelectMany(d => d.Declaration.Variables)
				.FirstOrDefault(v => v.Identifier.ValueText == name);
			if (declarator == null)
			{
				continue;
			}
			var values = new List<ExpressionSyntax>();
			if (declarator.Initializer != null)
			{
				values.Add(declarator.Initializer.Value);
			}
			values.AddRange(block.DescendantNodes().OfType<AssignmentExpressionSyntax>()
				.Where(a => a.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
							a.Left is IdentifierNameSyntax left && left.Identifier.ValueText == name)
				.Select(a => a.Right));
			return values;
		}
		return null;
	}

	private string Placeholder(ExpressionSyntax expression)
	{
		if (_types.TypeOf(expression) is { IsEnum: true } type)
		{
			_enums.Add(type);
			return "{" + Display(type) + "}";
		}
		return "{}";
	}

	private static List<string> Concat(List<string> left, List<string> right)
	{
		var result = new List<string>(left.Count * right.Count);
		foreach (var a in left)
		{
			foreach (var b in right)
			{
				result.Add(a + b);
			}
		}
		return result;
	}
}
