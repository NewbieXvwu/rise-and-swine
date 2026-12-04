using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NamespacePass;

// What every name in a file binds to, written so that two compilations can be
// compared: a type by its assembly and full metadata name, a member by its
// type, name and signature, a local or parameter by kind and name. Rename
// turns a type's (assembly, full name) into the name it has after the pass,
// so a base binding and a head binding are equal exactly when they name the
// same entity.
public static class Bindings
{
	public delegate string TypeRename(string assembly, string fullName);
	public delegate string NamespaceRename(string name);

	// The names to compare in a file: every simple name in code and in
	// documentation comments, without the names of using directives and
	// namespace declarations (the pass adds and renames those; a using that
	// names nothing is a compile error) and without names of namespaces in a
	// qualified name (the pass adds those to qualify a type; the type after
	// them is compared). With no model, every name.
	public static List<SimpleNameSyntax> Names(SyntaxNode root, SemanticModel? model = null) =>
		root.DescendantNodes(descendIntoTrivia: true).OfType<SimpleNameSyntax>()
			.Where(n => !n.Ancestors().Any(a => a is UsingDirectiveSyntax)
				&& !n.AncestorsAndSelf().Any(a => a.Parent is BaseNamespaceDeclarationSyntax ns && ns.Name == a)
				&& !(model != null && IsQualifier(n) && model.GetSymbolInfo(n).Symbol is INamespaceSymbol or IAliasSymbol { Target: INamespaceSymbol }))
			.ToList();

	// A name inside what stands to the left of a dot or `::` in a qualified
	// name (`RiseAndSwine` and `Core` in `RiseAndSwine.Core.Tuple`).
	private static bool IsQualifier(SimpleNameSyntax node)
	{
		SyntaxNode current = node;
		while (current.Parent is QualifiedNameSyntax or AliasQualifiedNameSyntax or MemberAccessExpressionSyntax)
		{
			if (current.Parent is QualifiedNameSyntax q && q.Left == current || current.Parent is AliasQualifiedNameSyntax a && a.Alias == current
				|| current.Parent is MemberAccessExpressionSyntax m && m.Expression == current)
				return true;
			current = current.Parent;
		}
		return false;
	}

	public static string Of(SemanticModel model, SimpleNameSyntax node, TypeRename types, NamespaceRename namespaces)
	{
		var info = model.GetSymbolInfo(node);
		if (info.Symbol != null)
			return Key(info.Symbol, types, namespaces);
		if (info.CandidateSymbols.Length > 0)
			return $"?{info.CandidateReason}[{string.Join(", ", info.CandidateSymbols.Select(s => Key(s, types, namespaces)).OrderBy(s => s, StringComparer.Ordinal))}]";
		var type = model.GetTypeInfo(node).Type;
		return type is null or IErrorTypeSymbol ? "-" : "type " + Key(type, types, namespaces);
	}

	// The binding of a name without its type arguments: `List<Tuple<A, B>>`
	// binds to the same List when only Tuple changed.
	public static string? Definition(SemanticModel model, SimpleNameSyntax node, TypeRename types, NamespaceRename namespaces) =>
		model.GetSymbolInfo(node).Symbol is { } symbol ? Key(symbol.OriginalDefinition, types, namespaces) : null;

	public static string Key(ISymbol symbol, TypeRename types, NamespaceRename namespaces)
	{
		switch (symbol)
		{
			case IAliasSymbol alias:
				return Key(alias.Target, types, namespaces);
			case INamespaceSymbol ns:
				return "N:" + (ns.IsGlobalNamespace ? "<global>" : namespaces(ns.ToDisplayString()));
			case IArrayTypeSymbol array:
				return Key(array.ElementType, types, namespaces) + "[" + new string(',', array.Rank - 1) + "]";
			case IPointerTypeSymbol pointer:
				return Key(pointer.PointedAtType, types, namespaces) + "*";
			case IFunctionPointerTypeSymbol function:
				return "fnptr " + Signature(function.Signature, types, namespaces);
			case ITypeParameterSymbol parameter:
				return (parameter.TypeParameterKind == TypeParameterKind.Method ? "!!" : "!") + parameter.Ordinal + parameter.Name;
			case IDynamicTypeSymbol:
				return "dynamic";
			case IErrorTypeSymbol error:
				return "error " + error.Name;
			case INamedTypeSymbol type:
			{
				if (type.IsTupleType && type.TupleUnderlyingType != null && !SymbolEqualityComparer.Default.Equals(type.TupleUnderlyingType, type))
					return Key(type.TupleUnderlyingType, types, namespaces);
				var builder = new StringBuilder();
				if (type.ContainingType != null)
					builder.Append(Key(type.ContainingType, types, namespaces)).Append('/').Append(type.MetadataName);
				else
				{
					var assembly = type.ContainingAssembly?.Name ?? "?";
					var name = type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + type.MetadataName : type.MetadataName;
					builder.Append('[').Append(assembly).Append(']').Append(types(assembly, name));
				}
				if (type.TypeArguments.Length > 0 && !type.IsUnboundGenericType && !SymbolEqualityComparer.Default.Equals(type, type.OriginalDefinition))
					builder.Append('<').Append(string.Join(", ", type.TypeArguments.Select(t => Key(t, types, namespaces)))).Append('>');
				return builder.ToString();
			}
			case IMethodSymbol method:
			{
				var reduced = method.ReducedFrom != null;
				var definition = method.ReducedFrom ?? method;
				var arguments = method.TypeArguments.Length > 0 && !SymbolEqualityComparer.Default.Equals(method, method.OriginalDefinition)
					? "<" + string.Join(", ", method.TypeArguments.Select(t => Key(t, types, namespaces))) + ">" : "";
				return Key(definition.ContainingType, types, namespaces) + "::" + definition.Name + arguments
					+ Signature(definition, types, namespaces) + (reduced ? " (extension)" : "");
			}
			case IPropertySymbol property:
				return Key(property.ContainingType, types, namespaces) + "::" + property.MetadataName
					+ (property.Parameters.Length > 0 ? "[" + string.Join(", ", property.Parameters.Select(p => Key(p.Type, types, namespaces))) + "]" : "");
			case IFieldSymbol or IEventSymbol:
				return Key(symbol.ContainingType, types, namespaces) + "::" + symbol.MetadataName;
			case IParameterSymbol parameter:
				return $"parameter {parameter.Ordinal} {parameter.Name}";
			default:
				return symbol.Kind + " " + symbol.Name;
		}
	}

	private static string Signature(IMethodSymbol method, TypeRename types, NamespaceRename namespaces) =>
		"(" + string.Join(", ", method.Parameters.Select(p => (p.RefKind == RefKind.None ? "" : p.RefKind + " ") + Key(p.Type, types, namespaces))) + ")"
		+ Key(method.ReturnType, types, namespaces);

	// The top-level type a simple name has to be able to see by its own name,
	// and the namespace it is in: a type named without a qualifier (also in an
	// attribute and in a cref), and the type of an extension method called as
	// one. Names after a dot, nested types and members do not need a using.
	public static INamedTypeSymbol? NeedsImport(SemanticModel model, SimpleNameSyntax node)
	{
		if (node.Parent is QualifiedNameSyntax q && q.Right == node || node.Parent is MemberAccessExpressionSyntax m && m.Name == node
			|| node.Parent is AliasQualifiedNameSyntax a && a.Name == node || node.Parent is MemberBindingExpressionSyntax
			|| node.Ancestors().OfType<QualifiedCrefSyntax>().Any(c => c.Member.Span.Contains(node.Span)))
		{
			if (Extension(model, node) is { } viaDot)
				return viaDot;
			return null;
		}
		var symbol = model.GetSymbolInfo(node).Symbol;
		if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor && node.Parent is AttributeSyntax)
			symbol = constructor.ContainingType;
		if (symbol is INamedTypeSymbol type)
		{
			type = type.OriginalDefinition;
			return type.ContainingType == null ? type : null;
		}
		return Extension(model, node);
	}

	private static INamedTypeSymbol? Extension(SemanticModel model, SimpleNameSyntax node) =>
		model.GetSymbolInfo(node).Symbol is IMethodSymbol { ReducedFrom: { } definition } ? definition.ContainingType.OriginalDefinition : null;
}
