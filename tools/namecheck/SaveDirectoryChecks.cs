using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Game code reads and writes saves only through WPFPrefs.PersistentDataPath.
/// A macOS player's Application.persistentDataPath switches to the Editor's
/// &lt;company&gt;/&lt;product&gt; folder when that exists, so the property pins the
/// bundle-identifier folder there; a direct use would bypass it.
/// </summary>
internal static class SaveDirectoryChecks
{
	private const string OwnerType = "WPFPrefs";
	private const string OwnerProperty = "PersistentDataPath";

	public static void Run(string root, List<string> problems)
	{
		var scripts = Path.Combine(root, "Assets", "Scripts");
		if (!Directory.Exists(scripts))
		{
			return;
		}
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		foreach (var file in Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
					 .OrderBy(p => p, StringComparer.Ordinal))
		{
			var unit = CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, path: file).GetCompilationUnitRoot();
			foreach (var access in unit.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
			{
				if (access.Name.Identifier.ValueText != "persistentDataPath" || !IsApplication(access.Expression))
				{
					continue;
				}
				var property = access.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
				var type = access.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
				if (property?.Identifier.ValueText == OwnerProperty && type?.Identifier.ValueText == OwnerType)
				{
					continue;
				}
				var line = access.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
				problems.Add($"{CodeModel.Relative(root, file)}: Application.persistentDataPath is used directly; use {OwnerType}.{OwnerProperty}, which keeps macOS saves in the bundle identifier folder (line {line})");
			}
		}
	}

	private static bool IsApplication(ExpressionSyntax expression)
	{
		return expression switch
		{
			IdentifierNameSyntax identifier => identifier.Identifier.ValueText == "Application",
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "Application",
			AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText == "Application",
			_ => false,
		};
	}
}
