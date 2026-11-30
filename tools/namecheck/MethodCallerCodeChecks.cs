using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// MethodCaller.SetMethod(component, name) stores a method name that
/// MethodCaller later resolves with Type.GetMethod(name) on the component.
/// The name must be written as nameof(...) (or a const string), so renaming
/// the method renames the call too, and it must be a public method of the
/// component's type that GetMethod can resolve. The type comes from the first
/// argument when its declared type can be read from syntax, otherwise from
/// the nameof qualifier, which must then be written: nameof(Type.Method).
/// </summary>
internal static class MethodCallerCodeChecks
{
	private const string SetMethod = "SetMethod";

	public static void Run(string root, CodeModel model, List<string> problems)
	{
		// The class that declares SetMethod(Component, string, ...): found by
		// that shape rather than by its name.
		var owners = model.Types
			.Where(t => t.Methods.Any(m => m.Name == SetMethod && m.ParameterTypes.Count >= 2 &&
										   CodeModel.NormalizeTypeName(m.ParameterTypes[0]) is "Component" or "UnityEngine.Component"))
			.ToList();
		if (owners.Count != 1)
		{
			problems.Add($"Assets/Scripts: expected one class with SetMethod(Component, string), found {owners.Count}");
			return;
		}
		var owner = owners[0];

		var scripts = Path.Combine(root, "Assets", "Scripts");
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var types = new ExpressionTypes(model);
		var constants = StringChecks.ConstantStrings(Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
			.Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, path: file).GetCompilationUnitRoot()));
		foreach (var file in Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
					 .OrderBy(p => p, StringComparer.Ordinal))
		{
			var relative = CodeModel.Relative(root, file);
			var unit = CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, path: file).GetCompilationUnitRoot();
			foreach (var invocation in unit.DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				if (invocation.Expression is not MemberAccessExpressionSyntax access ||
					access.Name.Identifier.ValueText != SetMethod ||
					invocation.ArgumentList.Arguments.Count is < 2 or > 3)
				{
					continue;
				}
				// MethodCaller's own overloads forward their parameter.
				if (types.EnclosingType(invocation) == owner)
				{
					continue;
				}
				var line = invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
				var arguments = invocation.ArgumentList.Arguments;
				var target = types.TypeOf(arguments[0].Expression);
				foreach (var name in Names(arguments[1].Expression))
				{
					Check(relative, line, model, types, constants, target, arguments[0].Expression, name,
						PassedParameters(arguments.Count > 2 ? arguments[2].Expression : null), problems);
				}
			}
		}
	}

	// How many parameter values SetMethod sets: none, the elements of an
	// object[] written in place, or one value (the object overload).
	private static int PassedParameters(ExpressionSyntax? argument)
	{
		return argument switch
		{
			null => 0,
			ArrayCreationExpressionSyntax { Initializer: { } initializer } => initializer.Expressions.Count,
			ImplicitArrayCreationExpressionSyntax implicitArray => implicitArray.Initializer.Expressions.Count,
			_ => 1,
		};
	}

	// The alternatives of a name argument: both branches of `c ? a : b`.
	private static IEnumerable<ExpressionSyntax> Names(ExpressionSyntax expression)
	{
		while (expression is ParenthesizedExpressionSyntax parenthesized)
		{
			expression = parenthesized.Expression;
		}
		if (expression is ConditionalExpressionSyntax conditional)
		{
			return Names(conditional.WhenTrue).Concat(Names(conditional.WhenFalse));
		}
		return new[] { expression };
	}

	private static void Check(
		string relative,
		int line,
		CodeModel model,
		ExpressionTypes types,
		Dictionary<(string Type, string Field), string> constants,
		ModelType? target,
		ExpressionSyntax targetExpression,
		ExpressionSyntax nameExpression,
		int passed,
		List<string> problems)
	{
		string method;
		ModelType? qualifier = null;
		if (nameExpression is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } nameOf &&
			nameOf.ArgumentList.Arguments.Count == 1)
		{
			var argument = nameOf.ArgumentList.Arguments[0].Expression;
			switch (argument)
			{
				case IdentifierNameSyntax identifier:
					method = identifier.Identifier.ValueText;
					break;
				case MemberAccessExpressionSyntax member:
					method = member.Name.Identifier.ValueText;
					qualifier = model.ResolveQualifiedTypeName(member.Expression.ToString(), types.EnclosingType(nameOf));
					if (qualifier == null)
					{
						problems.Add($"{relative}: SetMethod names {argument}, whose type {member.Expression} is not a game class (line {line})");
						return;
					}
					break;
				default:
					problems.Add($"{relative}: SetMethod names nameof({argument}); write nameof(Method) or nameof(Type.Method) (line {line})");
					return;
			}
			if (target == null && qualifier == null)
			{
				problems.Add($"{relative}: SetMethod target {targetExpression} has no type the checker can read; write nameof(Type.{method}) (line {line})");
				return;
			}
		}
		else if (nameExpression is not LiteralExpressionSyntax &&
				 StringChecks.ConstantValue(nameExpression, constants) is { } constant)
		{
			method = constant;
			if (target == null)
			{
				problems.Add($"{relative}: SetMethod target {targetExpression} has no type the checker can read; write nameof(Type.{method}) (line {line})");
				return;
			}
		}
		else
		{
			var text = nameExpression is LiteralExpressionSyntax literal ? $"\"{literal.Token.ValueText}\"" : nameExpression.ToString();
			problems.Add($"{relative}: SetMethod names its method with {text}; use nameof(...) so a rename renames it too (line {line})");
			return;
		}

		// GetMethod runs on the component's runtime type, so a method of a
		// base class (the nameof qualifier) is found on a derived target.
		var type = target ?? qualifier!;
		if (target != null && qualifier != null && target != qualifier && !model.BaseChain(target).Contains(qualifier))
		{
			problems.Add($"{relative}: SetMethod calls {method} on {target.FullName}, but nameof names {qualifier.FullName} (line {line})");
			return;
		}
		var methods = model.FindPublicMethods(type, method);
		if (methods.Count == 0)
		{
			problems.Add($"{relative}: SetMethod calls {type.FullName}.{method}, which is not a public method; MethodCaller resolves it with Type.GetMethod(name) (line {line})");
		}
		else if (methods.Count > 1)
		{
			problems.Add($"{relative}: SetMethod calls overloaded {type.FullName}.{method}; GetMethod(name) throws AmbiguousMatchException (line {line})");
		}
		else if (methods[0].ParameterTypes.Count < passed)
		{
			// SetParameter(s) writes parameter i of the method for every value.
			problems.Add($"{relative}: SetMethod passes {passed} parameter(s) to {type.FullName}.{method}, which takes {methods[0].ParameterTypes.Count} (line {line})");
		}
	}
}
