using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace NamespacePass;

// Where code that a configuration does not compile (an inactive #if branch)
// names a type the pass moves or a namespace it renames, read from its tokens:
// no semantic model sees that code, so the pass cannot prove any rewrite of
// it and refuses instead. A mention is a moved type's name (also without the
// Attribute suffix, as an attribute is written) that is not a member after a
// dot, the same after `global::` or after a renamed namespace and a dot, a
// renamed namespace's name, or a string that names a moved type as
// Type.GetType reads it.
internal sealed class Mentions
{
	private readonly HashSet<string> m_types = new(StringComparer.Ordinal);
	private readonly HashSet<string> m_namespaces = new(StringComparer.Ordinal);
	private readonly Dictionary<(string Assembly, string Name), string> m_typeMap;
	private readonly HashSet<string> m_oldFullNames;

	public Mentions(Dictionary<(string Assembly, string Name), string> typeMap, Layout layout)
	{
		m_typeMap = typeMap;
		var moved = typeMap.Where(t => t.Key.Name != t.Value).Select(t => t.Key.Name).ToList();
		m_oldFullNames = moved.ToHashSet(StringComparer.Ordinal);
		foreach (var name in moved)
		{
			var simple = name[(name.LastIndexOf('.') + 1)..].Split('`')[0];
			m_types.Add(simple);
			if (simple.EndsWith("Attribute", StringComparison.Ordinal) && simple.Length > "Attribute".Length)
				m_types.Add(simple[..^"Attribute".Length]);
		}
		foreach (var renamed in layout.NamespaceRenames.Keys)
			m_namespaces.Add(renamed.Split('.')[0]);
	}

	public IEnumerable<(int Position, string Mention)> In(SyntaxTrivia disabled)
	{
		var tokens = SyntaxFactory.ParseTokens(disabled.ToFullString(), initialTokenPosition: disabled.FullSpan.Start).ToList();
		for (var i = 0; i < tokens.Count; i++)
		{
			var token = tokens[i];
			if (token.IsKind(SyntaxKind.StringLiteralToken))
			{
				var value = token.ValueText;
				if (Pass.QualifiedTypeName(value) is { } named && m_typeMap.TryGetValue(named, out var target) && target != named.Outer
					|| m_oldFullNames.Contains(value.Split('+')[0]) && (value.Contains('.') || value.Contains('+')))
					yield return (token.SpanStart, $"the moved type in the string \"{value}\"");
				continue;
			}
			if (!token.IsKind(SyntaxKind.IdentifierToken))
				continue;
			var name = token.ValueText;
			var previous = i > 0 ? tokens[i - 1] : default;
			if (previous.IsKind(SyntaxKind.ColonColonToken))
			{
				if (m_types.Contains(name) || m_namespaces.Contains(name))
					yield return (token.SpanStart, $"`{name}` after ::");
			}
			else if (previous.IsKind(SyntaxKind.DotToken))
			{
				// A member, unless the chain before it starts with a renamed namespace.
				var start = i;
				while (start >= 2 && tokens[start - 1].IsKind(SyntaxKind.DotToken) && tokens[start - 2].IsKind(SyntaxKind.IdentifierToken))
					start -= 2;
				if (m_namespaces.Contains(tokens[start].ValueText) && (m_types.Contains(name) || start == i - 2))
					yield return (token.SpanStart, $"`{tokens[start].ValueText}...{name}`");
			}
			else if (m_types.Contains(name))
				yield return (token.SpanStart, $"the moved type `{name}`");
			else if (m_namespaces.Contains(name))
				yield return (token.SpanStart, $"the renamed namespace `{name}`");
		}
	}
}
