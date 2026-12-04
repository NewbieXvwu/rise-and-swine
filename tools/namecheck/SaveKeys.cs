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
	private readonly Dictionary<(string Type, string Method), List<MethodDeclarationSyntax>> _methods = new();

	public SaveKeys(
		Dictionary<(string Type, string Field), string> constants,
		ExpressionTypes types,
		IEnumerable<CompilationUnitSyntax> units)
	{
		_constants = constants;
		_types = types;
		foreach (var method in units.SelectMany(u => u.DescendantNodes().OfType<MethodDeclarationSyntax>()))
		{
			if (method.Parent is BaseTypeDeclarationSyntax owner)
			{
				var key = (owner.Identifier.ValueText, method.Identifier.ValueText);
				if (!_methods.TryGetValue(key, out var list))
				{
					_methods[key] = list = new List<MethodDeclarationSyntax>();
				}
				list.Add(method);
			}
		}
	}

	public IReadOnlyCollection<ModelType> Enums => _enums;

	// Without the namespace: the key text holds member names, never the namespace.
	public static string Display(ModelType type) => type.NameWithoutNamespace.Replace('+', '.');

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
		if (FieldName(expression) is { } field && FieldValues(expression, field) is { Count: > 0 } fieldValues)
		{
			return fieldValues.SelectMany(v => Build(v, depth + 1)).ToList();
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
		// A helper that builds the key (LootCrateSlot.GetSlotIdentifier):
		// the values it returns, with its parameters as `{}` or `{Enum}`.
		var returns = Callees(invocation).SelectMany(ReturnValues).ToList();
		if (returns.Count > 0)
		{
			return returns.SelectMany(r => Build(r, depth + 1)).ToList();
		}
		return new List<string> { "{}" };
	}

	// The game methods an invocation can call, matched by owner type and name
	// and argument count: `Type.Method(...)`, `this.Method(...)`, `Method(...)`,
	// `field.Method(...)` and `this.field.Method(...)`.
	private IEnumerable<MethodDeclarationSyntax> Callees(InvocationExpressionSyntax invocation)
	{
		var count = invocation.ArgumentList.Arguments.Count;
		IEnumerable<string> owners;
		string name;
		switch (invocation.Expression)
		{
			case IdentifierNameSyntax identifier:
				name = identifier.Identifier.ValueText;
				owners = invocation.Ancestors().OfType<BaseTypeDeclarationSyntax>().Select(t => t.Identifier.ValueText);
				break;
			case MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access:
				name = access.Name.Identifier.ValueText;
				owners = invocation.Ancestors().OfType<BaseTypeDeclarationSyntax>().Select(t => t.Identifier.ValueText).Take(1);
				break;
			case MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax owner } access:
				name = access.Name.Identifier.ValueText;
				owners = new[] { _types.TypeOf(owner)?.SimpleName ?? owner.Identifier.ValueText };
				break;
			// `this.field.Method(...)` is `field.Method(...)`; the keys must not
			// depend on a redundant qualifier.
			case MemberAccessExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } owner } access:
				name = access.Name.Identifier.ValueText;
				owners = _types.TypeOf(owner) is { } ownerType ? new[] { ownerType.SimpleName } : Array.Empty<string>();
				break;
			default:
				return Array.Empty<MethodDeclarationSyntax>();
		}
		foreach (var owner in owners)
		{
			if (_methods.TryGetValue((owner, name), out var methods))
			{
				return methods.Where(m => m.ParameterList.Parameters.Count == count);
			}
		}
		return Array.Empty<MethodDeclarationSyntax>();
	}

	private static IEnumerable<ExpressionSyntax> ReturnValues(MethodDeclarationSyntax method)
	{
		if (method.ExpressionBody != null)
		{
			return new[] { method.ExpressionBody.Expression };
		}
		if (method.Body == null)
		{
			return Array.Empty<ExpressionSyntax>();
		}
		return method.Body.DescendantNodes(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
			.OfType<ReturnStatementSyntax>()
			.Where(r => r.Expression != null)
			.Select(r => r.Expression!);
	}

	// `name` or `this.name` when it is not a local.
	private static string? FieldName(ExpressionSyntax expression)
	{
		return expression switch
		{
			IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
			MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access => access.Name.Identifier.ValueText,
			_ => null,
		};
	}

	// The initializer and every plain assignment of a field of the type the
	// expression is in (LootCrateSlot.identifier is set from a helper).
	private static List<ExpressionSyntax>? FieldValues(ExpressionSyntax expression, string name)
	{
		var type = expression.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
		// A serialized field's value comes from the prefab, not its initializer.
		var field = type?.Members.OfType<FieldDeclarationSyntax>()
			.Where(f => !f.Modifiers.Any(SyntaxKind.ConstKeyword) &&
						(f.Modifiers.Any(SyntaxKind.StaticKeyword) ||
						 (!f.Modifiers.Any(SyntaxKind.PublicKeyword) &&
						  !f.AttributeLists.SelectMany(l => l.Attributes).Any(a => CodeModel.IsAttribute(a, "SerializeField")))))
			.SelectMany(f => f.Declaration.Variables)
			.FirstOrDefault(v => v.Identifier.ValueText == name);
		if (type == null || field == null)
		{
			return null;
		}
		var values = new List<ExpressionSyntax>();
		if (field.Initializer != null)
		{
			values.Add(field.Initializer.Value);
		}
		values.AddRange(type.DescendantNodes().OfType<AssignmentExpressionSyntax>()
			.Where(a => a.IsKind(SyntaxKind.SimpleAssignmentExpression) && FieldName(a.Left) == name &&
						(a.Left is not IdentifierNameSyntax left || LocalValues(left) == null))
			.Select(a => a.Right));
		return values;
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
