using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// The declared type of a simple expression, from syntax and the code model
/// only: `this`, locals, parameters, fields and properties (also through
/// `a.b`), casts, `as`, and `GetComponent&lt;T&gt;()`-style calls. Anything
/// else is unknown (null), never guessed. There is no semantic model because
/// the game does not compile outside Unity.
/// </summary>
internal sealed class ExpressionTypes
{
	private static readonly HashSet<string> TypedComponentCalls = new(StringComparer.Ordinal)
	{
		"GetComponent", "GetComponentInChildren", "GetComponentInParent", "AddComponent",
	};

	private readonly CodeModel _model;

	public ExpressionTypes(CodeModel model)
	{
		_model = model;
	}

	/// <summary>The model type of the innermost type declaration around a node.</summary>
	public ModelType? EnclosingType(SyntaxNode node)
	{
		var declaration = node.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
		if (declaration == null)
		{
			return null;
		}
		var names = declaration.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>()
			.Select(t => t.Identifier.ValueText)
			.Reverse();
		var ns = string.Join(".", declaration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
			.Select(n => n.Name.ToString())
			.Reverse());
		var fullName = string.Join("+", names);
		return _model.ByFullName(ns.Length == 0 ? fullName : ns + "." + fullName);
	}

	public ModelType? TypeOf(ExpressionSyntax expression)
	{
		var context = EnclosingType(expression);
		switch (expression)
		{
			case ParenthesizedExpressionSyntax parenthesized:
				return TypeOf(parenthesized.Expression);
			case ThisExpressionSyntax:
				return context;
			case BaseExpressionSyntax:
				return context == null ? null : _model.ResolveBaseClass(context);
			case CastExpressionSyntax cast:
				return Resolve(cast.Type.ToString(), context);
			case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression):
				return Resolve(binary.Right.ToString(), context);
			case IdentifierNameSyntax identifier:
				return TypeOfIdentifier(identifier, context);
			case MemberAccessExpressionSyntax access:
				if (access.Expression is ThisExpressionSyntax or BaseExpressionSyntax)
				{
					return context == null ? null : MemberType(TypeOf(access.Expression), access.Name.Identifier.ValueText);
				}
				return MemberType(TypeOf(access.Expression), access.Name.Identifier.ValueText);
			case InvocationExpressionSyntax invocation:
				var name = invocation.Expression switch
				{
					GenericNameSyntax generic => generic,
					MemberAccessExpressionSyntax { Name: GenericNameSyntax generic } => generic,
					_ => null,
				};
				if (name != null && TypedComponentCalls.Contains(name.Identifier.ValueText) &&
					name.TypeArgumentList.Arguments.Count == 1)
				{
					return Resolve(name.TypeArgumentList.Arguments[0].ToString(), context);
				}
				return null;
			default:
				return null;
		}
	}

	private ModelType? TypeOfIdentifier(IdentifierNameSyntax identifier, ModelType? context)
	{
		var name = identifier.Identifier.ValueText;
		var position = identifier.SpanStart;
		// Locals, foreach variables and parameters, innermost scope first.
		foreach (var scope in identifier.Ancestors())
		{
			switch (scope)
			{
				case ForEachStatementSyntax forEach when forEach.Identifier.ValueText == name && !forEach.Type.IsVar:
					return Resolve(forEach.Type.ToString(), context);
				case BlockSyntax block:
					foreach (var declaration in block.Statements.OfType<LocalDeclarationStatementSyntax>()
								 .Where(d => d.SpanStart < position))
					{
						var variable = declaration.Declaration.Variables.FirstOrDefault(v => v.Identifier.ValueText == name);
						if (variable == null)
						{
							continue;
						}
						if (!declaration.Declaration.Type.IsVar)
						{
							return Resolve(declaration.Declaration.Type.ToString(), context);
						}
						return variable.Initializer == null ? null : TypeOf(variable.Initializer.Value);
					}
					break;
				case BaseMethodDeclarationSyntax method when Parameter(method.ParameterList, name) is { } parameter:
					return parameter.Type == null ? null : Resolve(parameter.Type.ToString(), context);
				case LocalFunctionStatementSyntax function when Parameter(function.ParameterList, name) is { } parameter:
					return parameter.Type == null ? null : Resolve(parameter.Type.ToString(), context);
				case ParenthesizedLambdaExpressionSyntax lambda when Parameter(lambda.ParameterList, name) is { } parameter:
					return parameter.Type == null ? null : Resolve(parameter.Type.ToString(), context);
				case SimpleLambdaExpressionSyntax lambda when lambda.Parameter.Identifier.ValueText == name:
					return null;
				case AccessorDeclarationSyntax { Keyword.ValueText: "set" or "init" } when name == "value":
					return null;
			}
		}
		// A field or property of this type or one it is nested in.
		for (var current = context; current != null; current = current.Outer)
		{
			if (MemberType(current, name) is { } type)
			{
				return type;
			}
		}
		return null;
	}

	private static ParameterSyntax? Parameter(ParameterListSyntax list, string name) =>
		list.Parameters.FirstOrDefault(p => p.Identifier.ValueText == name);

	private ModelType? MemberType(ModelType? owner, string name)
	{
		if (owner == null)
		{
			return null;
		}
		foreach (var current in _model.BaseChain(owner).Prepend(owner))
		{
			if (current.Fields.FirstOrDefault(f => f.Name == name) is { } field)
			{
				return Resolve(field.TypeName, current);
			}
			if (current.Properties.FirstOrDefault(p => p.Name == name && !p.IsIndexer) is { } property)
			{
				return Resolve(property.TypeName, current);
			}
		}
		return null;
	}

	private ModelType? Resolve(string typeName, ModelType? context)
	{
		return _model.ResolveQualifiedTypeName(typeName, context);
	}
}
