using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FormatShared;

// The key of the member a node is in, from syntax alone, so a rename mapping
// can name it and both the rename tool and the token proof (which compile
// this same file) agree on it:
//
//   Namespace.Type.Nested.Method(int,ref Vector3)   method, with parameter types as written
//   Type..ctor(float)  Type..cctor()  Type.Finalize()  Type.operator+(A,B)
//   Type.Property.get  Type.Property.set  Type.this[int].get  Type.Event.add
//   Type.field         a field or event initializer
//
// Whitespace inside parameter types is removed. Local functions and lambdas
// belong to the member they are written in.
public static class MemberKey
{
	public static string? Of(SyntaxNode node)
	{
		foreach (var ancestor in node.AncestorsAndSelf())
		{
			switch (ancestor)
			{
				case AccessorDeclarationSyntax accessor when accessor.Parent?.Parent is BasePropertyDeclarationSyntax property:
					return Owner(property) + "." + PropertyName(property) + "." + accessor.Keyword.ValueText;
				case PropertyDeclarationSyntax { ExpressionBody: not null } property:
					return Owner(property) + "." + PropertyName(property) + ".get";
				case IndexerDeclarationSyntax { ExpressionBody: not null } indexer:
					return Owner(indexer) + "." + PropertyName(indexer) + ".get";
				case PropertyDeclarationSyntax property when property.Initializer != null && node.Span.IntersectsWith(property.Initializer.Span):
					return Owner(property) + "." + property.Identifier.ValueText;
				case MethodDeclarationSyntax method:
					return Owner(method) + "." + method.Identifier.ValueText + method.TypeParameterList?.ToString() + Parameters(method.ParameterList);
				case ConstructorDeclarationSyntax constructor:
					return Owner(constructor) + (constructor.Modifiers.Any(SyntaxKind.StaticKeyword) ? "..cctor" : "..ctor") + Parameters(constructor.ParameterList);
				case DestructorDeclarationSyntax destructor:
					return Owner(destructor) + ".Finalize()";
				case OperatorDeclarationSyntax op:
					return Owner(op) + ".operator" + op.OperatorToken.ValueText + Parameters(op.ParameterList);
				case ConversionOperatorDeclarationSyntax conversion:
					return Owner(conversion) + "." + conversion.ImplicitOrExplicitKeyword.ValueText + "operator" + Compact(conversion.Type) + Parameters(conversion.ParameterList);
				case BaseFieldDeclarationSyntax field:
					var declarator = field.Declaration.Variables.FirstOrDefault(v => v.FullSpan.Contains(node.SpanStart)) ?? field.Declaration.Variables.First();
					return Owner(field) + "." + declarator.Identifier.ValueText;
				case BaseTypeDeclarationSyntax:
					return null;
			}
		}
		return null;
	}

	private static string PropertyName(BasePropertyDeclarationSyntax property) => property switch
	{
		PropertyDeclarationSyntax p => p.Identifier.ValueText,
		IndexerDeclarationSyntax i => "this" + Compact(i.ParameterList.Parameters.Select(p => p.Type), "[", "]"),
		EventDeclarationSyntax e => e.Identifier.ValueText,
		_ => property.ToString(),
	};

	private static string Owner(SyntaxNode member)
	{
		var parts = new List<string>();
		foreach (var ancestor in member.Ancestors())
		{
			if (ancestor is BaseTypeDeclarationSyntax type)
				parts.Add(type.Identifier.ValueText + (type is TypeDeclarationSyntax { TypeParameterList: { } list } ? list.ToString() : ""));
			else if (ancestor is BaseNamespaceDeclarationSyntax ns)
				parts.Add(ns.Name.ToString());
		}
		parts.Reverse();
		return string.Join(".", parts);
	}

	private static string Parameters(ParameterListSyntax list) =>
		"(" + string.Join(",", list.Parameters.Select(p =>
			string.Concat(p.Modifiers.Select(m => m.Text + " ")) + (p.Type == null ? "" : Compact(p.Type)))) + ")";

	private static string Compact(IEnumerable<TypeSyntax?> types, string open, string close) =>
		open + string.Join(",", types.Select(t => t == null ? "" : Compact(t))) + close;

	private static string Compact(SyntaxNode node)
	{
		var builder = new StringBuilder();
		foreach (var token in node.DescendantTokens())
			builder.Append(token.Text);
		return builder.ToString();
	}
}
