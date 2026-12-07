using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Restricts <c>UnityEngine.PlayerPrefs</c> to <c>InstallId</c>, <c>ScreenshotCapture</c>,
/// and <c>CheatsUtility</c> (where calls must be guarded by <c>InstallId.CanClearPlayerPrefs</c>).
/// </summary>
internal static class PlayerPrefsChecks
{
	private const string Advice =
		"use InstallId or guard CheatsUtility behind InstallId.CanClearPlayerPrefs";

	private static readonly HashSet<string> StaticPlayerPrefsMembers = new(StringComparer.Ordinal)
	{
		"DeleteAll",
		"DeleteKey",
		"GetFloat",
		"GetInt",
		"GetString",
		"HasKey",
		"Save",
		"SetFloat",
		"SetInt",
		"SetString",
	};

	public static void Run(string root, List<string> problems)
	{
		var parses = new List<(string Relative, CompilationUnitSyntax Unit)>();
		foreach (string file in SaveDirectoryChecks.EnumerateGameScripts(root, problems))
		{
			string relative = CodeModel.Relative(root, file);
			string text = Sources.Read(file);
			if (!MightReferencePlayerPrefs(text))
			{
				continue;
			}
			foreach (string[] symbols in PhysicsQueryChecks.SymbolSets(text))
			{
				var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);
				parses.Add((relative, CSharpSyntaxTree.ParseText(text, options, path: file).GetCompilationUnitRoot()));
			}
		}

		string? installIdNs = GameCode.OnlyClass(
			"InstallId",
			parses.Select(p => (SyntaxNode)p.Unit),
			problems,
			"the PlayerPrefs check");
		string? cheatsNs = GameCode.OnlyClass(
			"CheatsUtility",
			parses.Select(p => (SyntaxNode)p.Unit),
			problems,
			"the PlayerPrefs check");
		string? captureNs = GameCode.OnlyClass(
			"ScreenshotCapture",
			parses.Select(p => (SyntaxNode)p.Unit),
			problems,
			"the PlayerPrefs check");

		foreach (var group in parses.GroupBy(p => p.Relative))
		{
			var found = new SortedSet<(int Line, string Message)>();
			foreach (var (_, unit) in group)
			{
				Collect(unit, found, installIdNs, cheatsNs, captureNs);
			}
			foreach (var (line, message) in found)
			{
				problems.Add($"{group.Key}:{line}: {message}; {Advice}");
			}
		}
	}

	private static void Collect(
		CompilationUnitSyntax unit,
		SortedSet<(int Line, string Message)> found,
		string? installIdNs,
		string? cheatsNs,
		string? captureNs)
	{
		var aliases = new HashSet<string>(StringComparer.Ordinal);
		var installIdAliases = new HashSet<string>(StringComparer.Ordinal);
		bool hasStaticPlayerPrefs = false;

		foreach (UsingDirectiveSyntax directive in unit.DescendantNodes().OfType<UsingDirectiveSyntax>())
		{
			if (directive.Name == null)
			{
				continue;
			}
			string target = UnaliasGlobal(directive.Name.ToString());
			if (!directive.StaticKeyword.IsKind(SyntaxKind.None))
			{
				if (target is "UnityEngine.PlayerPrefs" or "PlayerPrefs")
				{
					hasStaticPlayerPrefs = true;
					found.Add((Line(directive), "using static UnityEngine.PlayerPrefs bypasses session-aware PlayerPrefs routing"));
				}
				continue;
			}

			if (directive.Alias != null)
			{
				string alias = directive.Alias.Name.Identifier.ValueText;
				if (target is "UnityEngine.PlayerPrefs" or "PlayerPrefs")
				{
					aliases.Add(alias);
				}
				else if (target is "RiseAndSwine.Online.InstallId" or "InstallId")
				{
					installIdAliases.Add(alias);
				}
			}
		}

		foreach (MemberAccessExpressionSyntax access in unit.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
		{
			if (!IsPlayerPrefs(access.Expression, aliases))
			{
				continue;
			}
			ReportIfDisallowed(access, installIdNs, cheatsNs, captureNs, installIdAliases, found);
		}

		if (hasStaticPlayerPrefs)
		{
			foreach (InvocationExpressionSyntax call in unit.DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				if (call.Expression is IdentifierNameSyntax id
					&& StaticPlayerPrefsMembers.Contains(id.Identifier.ValueText))
				{
					ReportIfDisallowed(call, installIdNs, cheatsNs, captureNs, installIdAliases, found);
				}
			}
		}
	}

	private static void ReportIfDisallowed(
		SyntaxNode node,
		string? installIdNs,
		string? cheatsNs,
		string? captureNs,
		HashSet<string> installIdAliases,
		SortedSet<(int Line, string Message)> found)
	{
		if (GameCode.InsideClass(node, "InstallId", installIdNs)
			|| GameCode.InsideClass(node, "ScreenshotCapture", captureNs))
		{
			return;
		}
		if (GameCode.InsideClass(node, "CheatsUtility", cheatsNs))
		{
			if (!IsGuardedByCanClearPlayerPrefs(node, installIdAliases))
			{
				found.Add((Line(node), "PlayerPrefs in CheatsUtility must be guarded by InstallId.CanClearPlayerPrefs"));
			}
			return;
		}
		found.Add((Line(node), "PlayerPrefs is used directly"));
	}

	private static bool IsGuardedByCanClearPlayerPrefs(SyntaxNode node, HashSet<string> installIdAliases)
	{
		StatementSyntax? currentStatement = node.Ancestors().OfType<StatementSyntax>().FirstOrDefault();
		if (currentStatement == null)
		{
			return false;
		}

		for (SyntaxNode? cursor = currentStatement; cursor != null; cursor = cursor.Parent)
		{
			if (cursor is AnonymousFunctionExpressionSyntax
				|| cursor is LocalFunctionStatementSyntax
				|| cursor is BaseMethodDeclarationSyntax
				|| cursor is AccessorDeclarationSyntax)
			{
				break;
			}

			if (cursor is IfStatementSyntax ifStatement)
			{
				bool inThen = ifStatement.Statement.Contains(currentStatement);
				if (inThen && IsPositiveCanClearCheck(ifStatement.Condition, installIdAliases))
				{
					return true;
				}
				bool inElse = ifStatement.Else != null && ifStatement.Else.Contains(currentStatement);
				if (inElse && IsNegativeCanClearCheck(ifStatement.Condition, installIdAliases))
				{
					return true;
				}
			}

			if (cursor is BlockSyntax block && currentStatement != null)
			{
				foreach (StatementSyntax statement in block.Statements)
				{
					if (statement == currentStatement || statement.SpanStart >= node.SpanStart)
					{
						break;
					}
					if (statement is IfStatementSyntax guard
						&& IsNegativeCanClearCheck(guard.Condition, installIdAliases)
						&& UnconditionallyExits(guard.Statement))
					{
						return true;
					}
				}
			}
		}

		return false;
	}

	private static bool IsPositiveCanClearCheck(ExpressionSyntax expression, HashSet<string> installIdAliases)
	{
		ExpressionSyntax unwrapped = UnwrapParens(expression);
		if (IsCanClearMember(unwrapped, installIdAliases))
		{
			return true;
		}
		if (unwrapped is BinaryExpressionSyntax binary && binary.IsKind(SyntaxKind.EqualsExpression))
		{
			return (IsCanClearMember(binary.Left, installIdAliases) && IsBoolLiteral(binary.Right, true))
				|| (IsCanClearMember(binary.Right, installIdAliases) && IsBoolLiteral(binary.Left, true));
		}
		return false;
	}

	private static bool IsNegativeCanClearCheck(ExpressionSyntax expression, HashSet<string> installIdAliases)
	{
		ExpressionSyntax unwrapped = UnwrapParens(expression);
		if (unwrapped is PrefixUnaryExpressionSyntax prefix && prefix.IsKind(SyntaxKind.LogicalNotExpression))
		{
			return IsCanClearMember(prefix.Operand, installIdAliases);
		}
		if (unwrapped is BinaryExpressionSyntax binary && binary.IsKind(SyntaxKind.EqualsExpression))
		{
			return (IsCanClearMember(binary.Left, installIdAliases) && IsBoolLiteral(binary.Right, false))
				|| (IsCanClearMember(binary.Right, installIdAliases) && IsBoolLiteral(binary.Left, false));
		}
		if (unwrapped is BinaryExpressionSyntax notEquals && notEquals.IsKind(SyntaxKind.NotEqualsExpression))
		{
			return (IsCanClearMember(notEquals.Left, installIdAliases) && IsBoolLiteral(notEquals.Right, true))
				|| (IsCanClearMember(notEquals.Right, installIdAliases) && IsBoolLiteral(notEquals.Left, true));
		}
		return false;
	}

	private static bool IsCanClearMember(ExpressionSyntax expression, HashSet<string> installIdAliases)
	{
		if (UnwrapParens(expression) is not MemberAccessExpressionSyntax access
			|| access.Name.Identifier.ValueText != "CanClearPlayerPrefs")
		{
			return false;
		}
		return access.Expression switch
		{
			IdentifierNameSyntax id => id.Identifier.ValueText == "InstallId"
				|| installIdAliases.Contains(id.Identifier.ValueText),
			MemberAccessExpressionSyntax outer => outer.Name.Identifier.ValueText == "InstallId"
				&& IsOnlineNamespace(outer.Expression),
			_ => false,
		};
	}

	private static bool IsBoolLiteral(ExpressionSyntax expression, bool value) =>
		UnwrapParens(expression) is LiteralExpressionSyntax literal
		&& literal.IsKind(value ? SyntaxKind.TrueLiteralExpression : SyntaxKind.FalseLiteralExpression);

	private static bool UnconditionallyExits(StatementSyntax statement) =>
		statement switch
		{
			ReturnStatementSyntax => true,
			ThrowStatementSyntax => true,
			BlockSyntax block => block.Statements.LastOrDefault() is StatementSyntax last && UnconditionallyExits(last),
			_ => false,
		};

	private static ExpressionSyntax UnwrapParens(ExpressionSyntax expression)
	{
		while (expression is ParenthesizedExpressionSyntax parens)
		{
			expression = parens.Expression;
		}
		return expression;
	}

	private static bool IsPlayerPrefs(ExpressionSyntax expression, HashSet<string> aliases) =>
		expression switch
		{
			IdentifierNameSyntax id => id.Identifier.ValueText == "PlayerPrefs"
				|| aliases.Contains(id.Identifier.ValueText),
			AliasQualifiedNameSyntax alias => alias.Alias.Identifier.ValueText == "global"
				&& alias.Name.Identifier.ValueText == "PlayerPrefs",
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "PlayerPrefs"
				&& IsUnityEngine(access.Expression),
			_ => false,
		};

	private static bool IsUnityEngine(ExpressionSyntax expression) =>
		expression switch
		{
			IdentifierNameSyntax id => id.Identifier.ValueText == "UnityEngine",
			AliasQualifiedNameSyntax alias => alias.Alias.Identifier.ValueText == "global"
				&& alias.Name.Identifier.ValueText == "UnityEngine",
			_ => false,
		};

	private static bool IsOnlineNamespace(ExpressionSyntax expression) =>
		expression switch
		{
			IdentifierNameSyntax id => id.Identifier.ValueText == "Online",
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "Online"
				&& IsRiseAndSwineNamespace(access.Expression),
			_ => false,
		};

	private static bool IsRiseAndSwineNamespace(ExpressionSyntax expression) =>
		expression switch
		{
			IdentifierNameSyntax id => id.Identifier.ValueText == "RiseAndSwine",
			AliasQualifiedNameSyntax alias => alias.Alias.Identifier.ValueText == "global"
				&& alias.Name.Identifier.ValueText == "RiseAndSwine",
			_ => false,
		};

	private static string UnaliasGlobal(string name) =>
		name.StartsWith("global::", StringComparison.Ordinal) ? name["global::".Length..] : name;

	private static bool MightReferencePlayerPrefs(string text) =>
		text.Contains("PlayerPrefs", StringComparison.Ordinal)
		|| text.Contains("InstallId", StringComparison.Ordinal)
		|| text.Contains("CheatsUtility", StringComparison.Ordinal)
		|| text.Contains("ScreenshotCapture", StringComparison.Ordinal)
		|| text.Contains("\\u", StringComparison.OrdinalIgnoreCase);

	private static int Line(SyntaxNode node) =>
		node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
}
