using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// How a string names Assembly-CSharp, the assembly the H4d split removes
/// (.agents/notes/proposed/architecture/2026-12-05-assembly-split.md). Both
/// tools that read such strings use these rules, so they agree on what a
/// string means: the split (tools/analysis/AssemblySplit, Sites, which links
/// this file) rewrites or refuses every string that Mentions the assembly,
/// and the name checker's guard (AssemblyNameStrings, README check 32)
/// counts the ones that name it as an assembly. Every string the guard
/// counts is one the split rewrites or refuses; the rest is prose the split
/// keeps or rewords (Sites.s_messages), which looks nothing up.
/// </summary>
internal static class AssemblyNameText
{
	public const string Split = "Assembly-CSharp";

	/// <summary>The text names Assembly-CSharp itself, not
	/// Assembly-CSharp-Editor or -firstpass, anywhere in it.</summary>
	public static bool Mentions(string text)
	{
		for (var at = text.IndexOf(Split, StringComparison.Ordinal); at >= 0; at = text.IndexOf(Split, at + 1, StringComparison.Ordinal))
		{
			var end = at + Split.Length;
			if (end == text.Length || text[end] != '-')
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// The text names Assembly-CSharp where .NET reads an assembly name: the
	/// whole text ("Assembly-CSharp", for Assembly.Load or a GetName().Name
	/// comparison), or one comma-separated part of an assembly-qualified type
	/// name or an assembly identity, inside generic brackets too
	/// ("T, Assembly-CSharp", ", Assembly-CSharp" appended to a type name,
	/// "Assembly-CSharp, Version=...", "List`1[[T, Assembly-CSharp]], mscorlib").
	/// A message that mentions the assembly ("Assembly-CSharp is not loaded")
	/// does not.
	/// </summary>
	public static bool NamesAssembly(string text) =>
		Mentions(text) && text.Split(',', '[', ']').Any(part => part.Trim() == Split);

	/// <summary>
	/// The forms the split rewrites with certainty, and nothing else:
	///   "qualified"  "T, Assembly-CSharp": a type and the bare assembly name,
	///                any spacing around the comma, nothing after it;
	///   "fragment"   ", Assembly-CSharp", which code appends to a type name;
	///   "bare"       "Assembly-CSharp" alone.
	/// Anything else that mentions Assembly-CSharp is "unclear": a full
	/// identity ("…, Version=…, Culture=…, PublicKeyToken=…", which
	/// Assembly.Load and the CLR's type lookup also accept), a generic type
	/// name with brackets, a message. The split refuses those; they are
	/// rewritten by hand first. Null when the text does not mention it.
	/// </summary>
	public static string? Kind(string text)
	{
		if (!Mentions(text))
		{
			return null;
		}
		if (text == Split)
		{
			return "bare";
		}
		var parts = text.Split(',');
		if (parts.Length != 2 || parts[1].Trim() != Split || text.IndexOfAny(new[] { '[', ']' }) >= 0)
		{
			return "unclear";
		}
		return parts[0].Trim().Length == 0 ? "fragment" : "qualified";
	}

	/// <summary>
	/// The string value of the largest constant expression around expression,
	/// when expression is a string constant; null otherwise. A constant
	/// inside a larger non-string constant (a folded comparison) is not one.
	/// "Ns.T" + ", Assembly-CSharp" is one constant, "Ns.T, Assembly-CSharp".
	/// </summary>
	public static string? Topmost(ExpressionSyntax expression, SemanticModel model)
	{
		if (model.GetConstantValue(expression) is not { HasValue: true, Value: string })
		{
			return null;
		}
		var top = expression;
		while (top.Parent is ExpressionSyntax parent && model.GetConstantValue(parent).HasValue)
		{
			top = parent;
		}
		return model.GetConstantValue(top) is { HasValue: true, Value: string value } ? value : null;
	}
}
