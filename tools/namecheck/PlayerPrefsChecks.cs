using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// PlayerPrefs keys the game uses. Where the PlayerPrefs store moves with the
/// company and product name (Windows, Linux), the save location migration can
/// only copy keys it knows, so every key used in code must be a compile-time
/// constant and must be listed in SaveLocationStartup.MigratedStringKeys.
/// Keys are resolved through string literals and <c>const string</c> fields,
/// so <c>PlayerPrefs.GetString(HatchManager.InstallIdKey)</c> counts.
/// </summary>
internal static class PlayerPrefsChecks
{
	public const string ListType = "SaveLocationStartup";
	public const string ListField = "MigratedStringKeys";

	// The migration copies values with keys it is given; its own calls are not
	// uses of a key.
	private const string CopierType = "SaveLocationMigration";

	private static readonly HashSet<string> StringMethods = new(StringComparer.Ordinal) { "GetString", "SetString" };
	private static readonly HashSet<string> NumberMethods = new(StringComparer.Ordinal) { "GetInt", "SetInt", "GetFloat", "SetFloat" };
	private static readonly HashSet<string> AnyMethods = new(StringComparer.Ordinal) { "HasKey", "DeleteKey" };

	public sealed record Use(string Method, string? Key, string Expression, string Path, int Line);

	public sealed class Scan
	{
		public List<Use> Uses { get; } = new();
		public List<(string? Key, string Expression, int Line)>? Listed { get; set; }
		public string? ListPath { get; set; }
	}

	public static Scan Collect(string root)
	{
		var scan = new Scan();
		var scripts = Path.Combine(root, "Assets", "Scripts");
		if (!Directory.Exists(scripts))
		{
			return scan;
		}
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var units = Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
			.OrderBy(p => p, StringComparer.Ordinal)
			.Select(file => (Path: CodeModel.Relative(root, file),
				Unit: CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, path: file).GetCompilationUnitRoot()))
			.ToList();

		var constants = new Dictionary<(string Type, string Field), string>();
		foreach (var (_, unit) in units)
		{
			foreach (var field in unit.DescendantNodes().OfType<FieldDeclarationSyntax>())
			{
				if (!field.Modifiers.Any(SyntaxKind.ConstKeyword) ||
					field.Parent is not BaseTypeDeclarationSyntax type)
				{
					continue;
				}
				foreach (var variable in field.Declaration.Variables)
				{
					if (variable.Initializer?.Value is LiteralExpressionSyntax literal &&
						literal.IsKind(SyntaxKind.StringLiteralExpression))
					{
						constants[(type.Identifier.ValueText, variable.Identifier.ValueText)] = literal.Token.ValueText;
					}
				}
			}
		}

		foreach (var (path, unit) in units)
		{
			foreach (var invocation in unit.DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				if (invocation.Expression is not MemberAccessExpressionSyntax access ||
					!IsPlayerPrefs(access.Expression))
				{
					continue;
				}
				var method = access.Name.Identifier.ValueText;
				if (!StringMethods.Contains(method) && !NumberMethods.Contains(method) && !AnyMethods.Contains(method))
				{
					continue;
				}
				if (EnclosingTypes(invocation).FirstOrDefault() == CopierType)
				{
					continue;
				}
				var arguments = invocation.ArgumentList.Arguments;
				if (arguments.Count == 0)
				{
					continue;
				}
				var expression = arguments[0].Expression;
				scan.Uses.Add(new Use(method, Resolve(expression, invocation, constants), expression.ToString(), path, LineOf(expression)));
			}

			foreach (var type in unit.DescendantNodes().OfType<TypeDeclarationSyntax>())
			{
				if (type.Identifier.ValueText != ListType)
				{
					continue;
				}
				foreach (var field in type.Members.OfType<FieldDeclarationSyntax>())
				{
					foreach (var variable in field.Declaration.Variables)
					{
						if (variable.Identifier.ValueText != ListField || variable.Initializer == null)
						{
							continue;
						}
						var value = variable.Initializer.Value;
						var elements = Elements(value);
						scan.ListPath = path;
						scan.Listed = elements == null
							? new() { (null, value.ToString(), LineOf(value)) }
							: elements.Select(e => (Resolve(e, e, constants), e.ToString(), LineOf(e))).ToList();
					}
				}
			}
		}
		return scan;
	}

	public static void Run(string root, List<string> problems)
	{
		var scan = Collect(root);
		if (scan.Listed == null)
		{
			problems.Add($"Assets/Scripts: {ListType}.{ListField} not found; the save location migration needs the list of PlayerPrefs keys");
			return;
		}
		var listed = new HashSet<string>(StringComparer.Ordinal);
		foreach (var (key, expression, line) in scan.Listed)
		{
			if (key == null)
			{
				problems.Add($"{scan.ListPath}: {ListType}.{ListField} entry `{expression}` is not a string literal or const string (line {line})");
				continue;
			}
			listed.Add(key);
		}

		var used = new HashSet<string>(StringComparer.Ordinal);
		foreach (var use in scan.Uses)
		{
			if (use.Key == null)
			{
				problems.Add($"{use.Path}: PlayerPrefs.{use.Method} key `{use.Expression}` is not a string literal or const string, so the save location migration cannot list it (line {use.Line})");
				continue;
			}
			used.Add(use.Key);
			if (NumberMethods.Contains(use.Method))
			{
				problems.Add($"{use.Path}: PlayerPrefs.{use.Method}(\"{use.Key}\") stores a number, but the save location migration only copies strings; teach LegacyPlayerPrefs to read numbers first (line {use.Line})");
			}
			else if (!listed.Contains(use.Key))
			{
				problems.Add($"{use.Path}: PlayerPrefs key \"{use.Key}\" is not in {ListType}.{ListField}, so the save location migration would not copy it (line {use.Line})");
			}
		}
		foreach (var key in listed.Where(k => !used.Contains(k)).OrderBy(k => k, StringComparer.Ordinal))
		{
			problems.Add($"{scan.ListPath}: {ListType}.{ListField} lists \"{key}\", which no PlayerPrefs call uses");
		}
	}

	private static bool IsPlayerPrefs(ExpressionSyntax expression)
	{
		return expression switch
		{
			IdentifierNameSyntax identifier => identifier.Identifier.ValueText == "PlayerPrefs",
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "PlayerPrefs",
			AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText == "PlayerPrefs",
			_ => false,
		};
	}

	private static IEnumerable<ExpressionSyntax>? Elements(ExpressionSyntax initializer)
	{
		return initializer switch
		{
			ArrayCreationExpressionSyntax array => array.Initializer?.Expressions,
			ImplicitArrayCreationExpressionSyntax array => array.Initializer.Expressions,
			InitializerExpressionSyntax list => list.Expressions,
			CollectionExpressionSyntax collection => collection.Elements
				.Select(e => e is ExpressionElementSyntax element ? element.Expression : null)
				.Where(e => e != null)
				.Cast<ExpressionSyntax>(),
			_ => null,
		};
	}

	private static string? Resolve(ExpressionSyntax expression, SyntaxNode context, Dictionary<(string Type, string Field), string> constants)
	{
		while (expression is ParenthesizedExpressionSyntax parenthesized)
		{
			expression = parenthesized.Expression;
		}
		switch (expression)
		{
			case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
				return literal.Token.ValueText;
			case IdentifierNameSyntax identifier:
				// An unqualified name is a constant of this type or an outer one.
				foreach (var type in EnclosingTypes(context))
				{
					if (constants.TryGetValue((type, identifier.Identifier.ValueText), out var value))
					{
						return value;
					}
				}
				return null;
			case MemberAccessExpressionSyntax access:
				var owner = access.Expression switch
				{
					IdentifierNameSyntax name => name.Identifier.ValueText,
					MemberAccessExpressionSyntax qualified => qualified.Name.Identifier.ValueText,
					_ => null,
				};
				return owner != null && constants.TryGetValue((owner, access.Name.Identifier.ValueText), out var member) ? member : null;
			default:
				return null;
		}
	}

	private static IEnumerable<string> EnclosingTypes(SyntaxNode node)
	{
		return node.Ancestors().OfType<BaseTypeDeclarationSyntax>().Select(t => t.Identifier.ValueText);
	}

	private static int LineOf(SyntaxNode node)
	{
		return node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
	}
}
