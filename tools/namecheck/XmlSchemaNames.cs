using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// The XML shape XmlSerializer gives every type the game serializes with
/// `new XmlSerializer(typeof(T))`, as paths of element names with `@` before
/// an attribute: `ContraptionDataset/ContraptionDatasetList/ContraptionDatasetUnit@partType`.
/// The paths are data, not C# names, so renaming a member that keeps its XML
/// name changes nothing, while dropping [XmlAttribute] (the value would be read
/// from an element and old saves would load 0) or renaming an unattributed
/// public member does. XmlSerializer's rules are mirrored: only public
/// instance fields and properties with a setter (or a get-only collection),
/// [XmlIgnore] skipped, [XmlRoot]/[XmlElement]/[XmlAttribute]/[XmlArray]/
/// [XmlArrayItem] names, otherwise the member name, a list's items named after
/// their type. Members a class inherits from a base class of the game are
/// written first, as XmlSerializer writes them.
/// </summary>
internal static class XmlSchemaNames
{
	public static IEnumerable<(string Path, string File, int Line)> Collect(string root, IEnumerable<CompilationUnitSyntax> units, List<string> problems)
	{
		var unitList = units.ToList();
		var types = new Dictionary<string, TypeDeclarationSyntax>(StringComparer.Ordinal);
		foreach (var type in unitList.SelectMany(u => u.DescendantNodes().OfType<TypeDeclarationSyntax>()))
		{
			types.TryAdd(type.Identifier.ValueText, type);
		}
		var typeOfs = unitList.SelectMany(u => u.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
			.Where(c => c.Type.ToString().Split('.').Last() == "XmlSerializer" && c.ArgumentList?.Arguments.Count > 0)
			.Select(c => c.ArgumentList!.Arguments[0].Expression)
			.OfType<TypeOfExpressionSyntax>()
			.ToList();
		// typeof(T) of a type parameter (a generic serializer factory) writes
		// whatever T is at each call, which this snapshot cannot follow.
		foreach (var typeOf in typeOfs.Where(t => t.Type is IdentifierNameSyntax name && t.Ancestors().Any(a => a switch
		{
			MethodDeclarationSyntax method => method.TypeParameterList?.Parameters.Any(p => p.Identifier.ValueText == name.Identifier.ValueText) == true,
			TypeDeclarationSyntax type => type.TypeParameterList?.Parameters.Any(p => p.Identifier.ValueText == name.Identifier.ValueText) == true,
			_ => false,
		})))
		{
			problems.Add($"{Relative(root, typeOf)}:{typeOf.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: XmlSerializer for the type parameter "
				+ $"{typeOf.Type}: the XML names of the types it writes cannot be snapshotted; create it with typeof of a concrete type");
		}
		var roots = typeOfs
			.Select(t => t.Type.ToString().Split('.').Last())
			.Distinct()
			.OrderBy(n => n, StringComparer.Ordinal);
		var result = new List<(string, string, int)>();
		foreach (var name in roots)
		{
			if (!types.TryGetValue(name, out var type))
			{
				continue;
			}
			var rootName = AttributeName(type.AttributeLists, "XmlRoot") ?? name;
			result.Add((rootName, Relative(root, type), Line(type.Identifier)));
			Walk(root, types, type, rootName, new HashSet<string>(StringComparer.Ordinal) { name }, result);
		}
		return result;
	}

	private static void Walk(
		string root,
		Dictionary<string, TypeDeclarationSyntax> types,
		TypeDeclarationSyntax type,
		string path,
		HashSet<string> visiting,
		List<(string, string, int)> result)
	{
		if (type is ClassDeclarationSyntax { BaseList: { } bases }
			&& bases.Types.Select(b => SimpleName(b.Type)).FirstOrDefault(types.ContainsKey) is { } baseName
			&& types[baseName] is ClassDeclarationSyntax baseClass && visiting.Add(baseName))
		{
			Walk(root, types, baseClass, path, visiting, result);
			visiting.Remove(baseName);
		}
		foreach (var member in type.Members)
		{
			if (!member.Modifiers.Any(SyntaxKind.PublicKeyword) || member.Modifiers.Any(SyntaxKind.StaticKeyword) ||
				member.Modifiers.Any(SyntaxKind.ConstKeyword) || HasAttribute(member.AttributeLists, "XmlIgnore"))
			{
				continue;
			}
			TypeSyntax memberType;
			IEnumerable<SyntaxToken> names;
			switch (member)
			{
				case FieldDeclarationSyntax field when !field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword):
					memberType = field.Declaration.Type;
					names = field.Declaration.Variables.Select(v => v.Identifier);
					break;
				case PropertyDeclarationSyntax property:
					memberType = property.Type;
					names = new[] { property.Identifier };
					// A get-only property is serialized only when it is a
					// collection, which XmlSerializer fills in place.
					if (property.AccessorList?.Accessors.Any(a => a.IsKind(SyntaxKind.SetAccessorDeclaration)) != true &&
						ElementType(memberType) == null)
					{
						continue;
					}
					break;
				default:
					continue;
			}
			var file = Relative(root, type);
			foreach (var token in names)
			{
				var line = Line(token);
				var memberName = token.ValueText;
				var element = ElementType(memberType);
				if (HasAttribute(member.AttributeLists, "XmlAttribute"))
				{
					result.Add(($"{path}@{AttributeName(member.AttributeLists, "XmlAttribute") ?? memberName}", file, line));
				}
				else if (element != null && HasAttribute(member.AttributeLists, "XmlElement"))
				{
					// A list with [XmlElement] has no wrapper element.
					var itemPath = $"{path}/{AttributeName(member.AttributeLists, "XmlElement") ?? memberName}";
					result.Add((itemPath, file, line));
					Recurse(root, types, element, itemPath, visiting, result);
				}
				else if (element != null)
				{
					var listPath = $"{path}/{AttributeName(member.AttributeLists, "XmlArray") ?? memberName}";
					var itemPath = $"{listPath}/{AttributeName(member.AttributeLists, "XmlArrayItem") ?? SimpleName(element)}";
					result.Add((listPath, file, line));
					result.Add((itemPath, file, line));
					Recurse(root, types, element, itemPath, visiting, result);
				}
				else
				{
					var elementPath = $"{path}/{AttributeName(member.AttributeLists, "XmlElement") ?? memberName}";
					result.Add((elementPath, file, line));
					Recurse(root, types, memberType, elementPath, visiting, result);
				}
			}
		}
	}

	private static void Recurse(
		string root,
		Dictionary<string, TypeDeclarationSyntax> types,
		TypeSyntax type,
		string path,
		HashSet<string> visiting,
		List<(string, string, int)> result)
	{
		var name = SimpleName(type);
		if (types.TryGetValue(name, out var declaration) && visiting.Add(name))
		{
			Walk(root, types, declaration, path, visiting, result);
			visiting.Remove(name);
		}
	}

	private static TypeSyntax? ElementType(TypeSyntax type) => type switch
	{
		ArrayTypeSyntax array => array.ElementType,
		GenericNameSyntax { Identifier.ValueText: "List", TypeArgumentList.Arguments.Count: 1 } list => list.TypeArgumentList.Arguments[0],
		QualifiedNameSyntax { Right: GenericNameSyntax { Identifier.ValueText: "List", TypeArgumentList.Arguments.Count: 1 } list } => list.TypeArgumentList.Arguments[0],
		_ => null,
	};

	private static string SimpleName(TypeSyntax type) => type.ToString().Split('.').Last();

	private static bool HasAttribute(SyntaxList<AttributeListSyntax> lists, string name) =>
		lists.SelectMany(l => l.Attributes).Any(a => CodeModel.IsAttribute(a, name));

	// The name an attribute gives: its first positional string argument, or
	// the ElementName/AttributeName argument.
	private static string? AttributeName(SyntaxList<AttributeListSyntax> lists, string name)
	{
		foreach (var attribute in lists.SelectMany(l => l.Attributes).Where(a => CodeModel.IsAttribute(a, name)))
		{
			foreach (var argument in attribute.ArgumentList?.Arguments ?? default)
			{
				if ((argument.NameEquals == null || argument.NameEquals.Name.Identifier.ValueText is "ElementName" or "AttributeName") &&
					argument.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression) &&
					literal.Token.ValueText.Length > 0)
				{
					return literal.Token.ValueText;
				}
			}
		}
		return null;
	}

	private static string Relative(string root, SyntaxNode node) => CodeModel.Relative(root, node.SyntaxTree.FilePath);

	private static int Line(SyntaxToken token) => token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
}
