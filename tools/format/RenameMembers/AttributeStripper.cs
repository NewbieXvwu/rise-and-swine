using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace RenameMembers;

// H3c: deletes every [FormerlySerializedAs] that the renames added, once
// Unity's data holds only the new names (NameCheck --former-names finds
// nothing). An attribute is the one the semantic model binds to
// UnityEngine.Serialization.FormerlySerializedAsAttribute, in every project;
// one with that name from another namespace stays.
//
// A list that holds only such attributes goes with its line; a comment
// written above it (a doc comment, when the list came first) moves to what
// follows, and a list written on the declaration's own line leaves the
// indentation in place. From a list with other attributes, only the
// attribute and its comma go. `using UnityEngine.Serialization;` goes when
// the compiler reports it unused (CS8019) afterwards. An attribute in an
// inactive `#if` branch cannot be bound, so it is reported and nothing is
// written.
internal static class AttributeStripper
{
	public const string AttributeType = "UnityEngine.Serialization.FormerlySerializedAsAttribute";

	// Found: each attribute deleted, as (file, line, name), to compare with
	// the verifier's list (NameCheck.FormerNames.Attributes).
	public sealed record Result(Dictionary<string, string> Outputs, int Attributes, int Usings, List<string> Problems,
		List<(string File, int Line, string Old)> Found);

	// verified says which files NameCheck --former-names vouches for (the
	// game code it models); an attribute anywhere else is refused, so the
	// tool never deletes one the verifier did not check. Null: every file.
	public static Result Strip(IReadOnlyList<Project> projects, Func<string, bool>? verified = null)
	{
		var compilations = MemberRenamer.Compile(projects);
		var outputs = new Dictionary<string, string>(StringComparer.Ordinal);
		var problems = new List<string>();
		int attributes = 0, usings = 0;
		var found = new List<(string File, int Line, string Old)>();
		foreach (var project in projects)
		{
			var compilation = compilations[project.Name];
			foreach (var tree in project.Trees)
			{
				var root = tree.GetRoot();
				foreach (var disabled in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)
					&& t.ToString().Contains("FormerlySerializedAs", StringComparison.Ordinal)))
				{
					problems.Add($"{tree.FilePath}:{disabled.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: FormerlySerializedAs in an inactive #if branch");
				}
				var model = compilation.GetSemanticModel(tree);
				var targets = root.DescendantNodes().OfType<AttributeSyntax>()
					.Where(a => model.GetSymbolInfo(a).Symbol?.ContainingType.ToDisplayString() == AttributeType)
					.ToHashSet();
				if (targets.Count == 0)
					continue;
				if (verified != null && !verified(tree.FilePath))
				{
					problems.Add($"{tree.FilePath}: {targets.Count} [FormerlySerializedAs] in a file NameCheck --former-names does not model; "
						+ "extend the verifier to its assets first");
					continue;
				}
				attributes += targets.Count;
				foreach (var target in targets)
				{
					var argument = target.ArgumentList?.Arguments.FirstOrDefault();
					var value = argument == null ? default : model.GetConstantValue(argument.Expression);
					found.Add((tree.FilePath, target.GetLocation().GetLineSpan().StartLinePosition.Line + 1, value.HasValue ? value.Value as string ?? "" : ""));
				}
				var owners = targets.Select(a => a.Parent!.Parent!).Distinct().ToList();
				var rewritten = root.ReplaceNodes(owners, (original, _) => WithoutTargets(original, targets));
				var newTree = tree.WithRootAndOptions(rewritten, tree.Options);
				var newModel = compilation.ReplaceSyntaxTree(tree, newTree).GetSemanticModel(newTree);
				var unused = newModel.GetDiagnostics().Where(d => d.Id == "CS8019").Select(d => d.Location.SourceSpan).ToList();
				var newRoot = (CompilationUnitSyntax)newTree.GetRoot();
				var drop = newRoot.DescendantNodes().OfType<UsingDirectiveSyntax>()
					.Where(u => u.Alias == null && u.Name?.ToString() == "UnityEngine.Serialization" && unused.Any(s => s.IntersectsWith(u.Span)))
					.ToList();
				usings += drop.Count;
				foreach (var directive in drop)
				{
					var current = newRoot.DescendantNodes().OfType<UsingDirectiveSyntax>().First(u => u.IsEquivalentTo(directive));
					var comments = Comments(current.GetLeadingTrivia());
					newRoot = newRoot.RemoveNode(current, SyntaxRemoveOptions.KeepNoTrivia)!;
					if (comments.Count > 0)
						newRoot = newRoot.WithLeadingTrivia(comments.AddRange(newRoot.GetLeadingTrivia()));
				}
				outputs[tree.FilePath] = newRoot.ToFullString();
			}
		}
		return new Result(outputs, attributes, usings, problems, found);
	}

	// Where the verifier's list of attributes and the ones found here differ,
	// each as (file relative to the repository, line, name).
	public static List<string> Disagreements(IEnumerable<(string File, int Line, string Old)> verified, IEnumerable<(string File, int Line, string Old)> found)
	{
		var checkedSet = verified.ToHashSet();
		var foundSet = found.ToHashSet();
		return foundSet.Except(checkedSet).OrderBy(a => a.File, StringComparer.Ordinal).ThenBy(a => a.Line)
			.Select(a => $"{a.File}:{a.Line}: [FormerlySerializedAs(\"{a.Old}\")] is one NameCheck --former-names does not check")
			.Concat(checkedSet.Except(foundSet).OrderBy(a => a.File, StringComparer.Ordinal).ThenBy(a => a.Line)
				.Select(a => $"{a.File}:{a.Line}: [FormerlySerializedAs(\"{a.Old}\")] that NameCheck --former-names checks, this tool does not find"))
			.ToList();
	}

	// A declaration's attribute lists without the targets.
	private static SyntaxNode WithoutTargets(SyntaxNode owner, HashSet<AttributeSyntax> targets)
	{
		var original = owner switch
		{
			MemberDeclarationSyntax member => member.AttributeLists,
			ParameterSyntax parameter => parameter.AttributeLists,
			_ => throw new InvalidOperationException($"FormerlySerializedAs on a {owner.Kind()}, which this tool does not edit"),
		};
		var lists = new List<AttributeListSyntax>();
		var carried = SyntaxTriviaList.Empty;
		foreach (var list in original)
		{
			var kept = list.Attributes.Where(a => !targets.Contains(a)).ToList();
			if (kept.Count == list.Attributes.Count)
			{
				lists.Add(carried.Count > 0 ? list.WithLeadingTrivia(carried.AddRange(list.GetLeadingTrivia())) : list);
				carried = SyntaxTriviaList.Empty;
				continue;
			}
			if (kept.Count > 0)
			{
				var separated = SyntaxFactory.SeparatedList(kept.Select((a, i) => i == 0 ? a.WithLeadingTrivia() : a),
					Enumerable.Repeat(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space), kept.Count - 1));
				var edited = list.WithAttributes(separated);
				lists.Add(carried.Count > 0 ? edited.WithLeadingTrivia(carried.AddRange(edited.GetLeadingTrivia())) : edited);
				carried = SyntaxTriviaList.Empty;
				continue;
			}
			// The whole list goes. On a line of its own, its comments stay and
			// the next line keeps its own indentation; on the declaration's
			// line, its indentation stays too.
			var ownLine = list.GetTrailingTrivia().Any(t => t.IsKind(SyntaxKind.EndOfLineTrivia));
			carried = carried.AddRange(ownLine ? Comments(list.GetLeadingTrivia()) : list.GetLeadingTrivia());
		}
		var result = owner switch
		{
			MemberDeclarationSyntax member => (SyntaxNode)member.WithAttributeLists(SyntaxFactory.List(lists)),
			ParameterSyntax parameter => parameter.WithAttributeLists(SyntaxFactory.List(lists)),
			_ => owner,
		};
		if (carried.Count > 0)
		{
			// The removed lists were the last: what they carried goes before the modifiers or type.
			var target = result.DescendantTokens().First(t => !t.Parent!.AncestorsAndSelf().OfType<AttributeListSyntax>().Any());
			result = result.ReplaceToken(target, target.WithLeadingTrivia(carried.AddRange(target.LeadingTrivia)));
		}
		return result;
	}

	// The trivia up to and including the last line break: what is written
	// above a node, without the indentation of its own line.
	private static SyntaxTriviaList Comments(SyntaxTriviaList leading)
	{
		var last = -1;
		for (var i = 0; i < leading.Count; i++)
		{
			if (leading[i].IsKind(SyntaxKind.EndOfLineTrivia) || leading[i].HasStructure)
				last = i;
		}
		if (last < 0 || !leading.Take(last + 1).Any(t => !t.IsKind(SyntaxKind.WhitespaceTrivia) && !t.IsKind(SyntaxKind.EndOfLineTrivia)))
			return SyntaxTriviaList.Empty;
		return SyntaxFactory.TriviaList(leading.Take(last + 1));
	}
}
