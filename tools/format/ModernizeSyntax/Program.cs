using System.Text;
using FormatShared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using RenameLocals;

namespace ModernizeSyntax;

// Rewrites the old syntax forms namecheck counts in tools/namecheck/style-syntax
// to their modern spelling, with the semantic model of the exact Unity
// compilation (see Rewriter for each form and what it leaves).
//
//   ModernizeSyntax --root REPO [--inputs SNAPSHOT | --unity-project DIR --rsp FILE ...]
//                   [--forms block-getter,anonymous-delegate,string-format] [--write] [--files-from LIST] FILE...
//   ModernizeSyntax --self-test
//
// Every site of the chosen forms in the given files is listed, rewritten or
// with the reason it was left. Before anything is written, each changed file
// must compile with the rest of its assembly without errors, each lambda must
// convert to the delegate type its anonymous method did, and each call taking
// a rewritten lambda or interpolated string must bind to the same overload.
// The rewrites are the ones that compiled to the same IL in compare_il.py
// (.agents/notes/implemented/process/2026-12-09-syntax-modernization-ratchet.md);
// compare_il.py is still the proof of each batch.
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
		{
			Console.Error.WriteLine($"modernizesyntax: {e.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		string? root = null, unityProject = null, inputs = null;
		var rsps = new List<string>();
		var files = new HashSet<string>(StringComparer.Ordinal);
		var forms = Enum.GetValues<Form>().ToHashSet();
		var write = false;
		for (var i = 0; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new InvalidDataException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--unity-project": unityProject = Path.GetFullPath(Next()); break;
				case "--rsp": rsps.Add(Next()); break;
				case "--inputs": inputs = Next(); break;
				case "--forms": forms = ParseForms(Next()); break;
				case "--write": write = true; break;
				case "--files-from": files.UnionWith(File.ReadAllLines(Next()).Where(l => l.Length > 0)); break;
				default: files.Add(args[i]); break;
			}
		}
		if (rsps.Count == 0)
		{
			unityProject = CompileInputs.Resolve(inputs)
				?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one (tools/format/snapshot_inputs.py) or pass --unity-project and --rsp");
			rsps.AddRange(CompileInputs.Rsps(unityProject));
		}
		if (root == null || unityProject == null || files.Count == 0)
		{
			Console.Error.WriteLine("usage: ModernizeSyntax --root REPO [--inputs SNAPSHOT | --unity-project DIR --rsp FILE ...] [--forms LIST] [--write] [--files-from LIST] FILE...");
			Console.Error.WriteLine("       ModernizeSyntax --self-test");
			return 2;
		}
		var sites = new List<Site>();
		var problems = new List<string>();
		var outputs = new Dictionary<string, string>(StringComparer.Ordinal);
		var unplaced = new HashSet<string>(files, StringComparer.Ordinal);
		foreach (var rsp in rsps)
		{
			var wanted = UnityCompilation.Sources(rsp).Where(files.Contains).ToList();
			if (wanted.Count == 0)
				continue;
			unplaced.ExceptWith(wanted);
			var (compilation, trees) = UnityCompilation.Build(rsp, root, unityProject);
			var result = Rewrite(compilation, wanted.Select(file => (file, trees[file])).ToList(), forms);
			sites.AddRange(result.Sites);
			problems.AddRange(result.Problems);
			foreach (var (file, text) in result.Texts)
				outputs[file] = text;
		}
		problems.AddRange(unplaced.Select(file => $"{file}: no response file compiles this file"));
		foreach (var site in sites.OrderBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Line))
			Console.WriteLine($"{site.File}:{site.Line}\t{Rewriter.CategoryName(site.Form)}\t{(site.Skipped == null ? "rewritten" : "left: " + site.Skipped)}\t{site.Text}");
		foreach (var form in forms.Order())
			Console.WriteLine($"{Rewriter.CategoryName(form)}: {sites.Count(s => s.Form == form && s.Skipped == null)} rewritten, {sites.Count(s => s.Form == form && s.Skipped != null)} left.");
		foreach (var problem in problems)
			Console.WriteLine("refused: " + problem);
		if (problems.Count > 0)
		{
			Console.WriteLine("Nothing was written.");
			return 1;
		}
		if (write)
		{
			foreach (var (file, text) in outputs)
			{
				var path = Path.Combine(root, file);
				var original = File.ReadAllBytes(path);
				var bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
				var bytes = Encoding.UTF8.GetBytes(text);
				File.WriteAllBytes(path, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
			}
			Console.WriteLine($"Wrote {outputs.Count} files.");
		}
		return 0;
	}

	private static HashSet<Form> ParseForms(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries)
		.Select(name => Enum.GetValues<Form>().Where(form => Rewriter.CategoryName(form) == name).Cast<Form?>().FirstOrDefault()
			?? throw new InvalidDataException($"--forms: no form {name}; the forms are block-getter, anonymous-delegate and string-format"))
		.ToHashSet();

	public sealed record Result(List<Site> Sites, Dictionary<string, string> Texts, List<string> Problems);

	// Plans every file, then checks the rewritten assembly as a whole.
	public static Result Rewrite(CSharpCompilation compilation, List<(string File, SyntaxTree Tree)> files, ISet<Form> forms)
	{
		var sites = new List<Site>();
		var texts = new Dictionary<string, string>(StringComparer.Ordinal);
		var problems = new List<string>();
		var changed = new List<(string File, SyntaxTree Old, SyntaxTree New, List<TextChange> Edits, List<SyntaxNode> Rewritten)>();
		foreach (var (file, tree) in files)
		{
			var (fileSites, edits, nodes) = Rewriter.Plan(compilation.GetSemanticModel(tree), file, forms);
			sites.AddRange(fileSites);
			if (edits.Count == 0)
				continue;
			var text = Rewriter.Apply(tree.GetText(), edits);
			texts[file] = text;
			changed.Add((file, tree, tree.WithChangedText(SourceText.From(text, Encoding.UTF8)), edits, nodes));
		}
		if (changed.Count == 0)
			return new(sites, texts, problems);
		var rewritten = compilation;
		foreach (var (_, old, @new, _, _) in changed)
			rewritten = rewritten.ReplaceSyntaxTree(old, @new);
		problems.AddRange(rewritten.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)
			.Select(d => $"{d.Location.GetLineSpan().Path}:{d.Location.GetLineSpan().StartLinePosition.Line + 1}: the rewrite does not compile: {d.GetMessage()}"));
		foreach (var (file, old, @new, edits, nodes) in changed)
		{
			var before = compilation.GetSemanticModel(old);
			var after = rewritten.GetSemanticModel(@new);
			var newRoot = @new.GetRoot();
			foreach (var node in nodes)
			{
				// The lambda keeps the anonymous method's block; the
				// interpolated string starts where the call did. A getter
				// has no conversion or overload to check.
				var (anchor, kind) = node switch
				{
					AnonymousMethodExpressionSyntax anonymous => (anonymous.Block.SpanStart, "lambda"),
					InvocationExpressionSyntax invocation => (invocation.SpanStart, "interpolated string"),
					_ => (-1, ""),
				};
				if (anchor < 0)
					continue;
				var mapped = newRoot.FindToken(Rewriter.Map(anchor, edits)).Parent;
				ExpressionSyntax? replacement = kind == "lambda" ? mapped?.Parent as LambdaExpressionSyntax : mapped as InterpolatedStringExpressionSyntax;
				if (replacement == null)
				{
					problems.Add($"{file}:{Line(node)}: cannot find the {kind} in the rewritten file");
					continue;
				}
				var line = Line(node);
				var oldType = before.GetTypeInfo(node).ConvertedType?.ToDisplayString();
				var newType = after.GetTypeInfo(replacement).ConvertedType?.ToDisplayString();
				if (oldType != newType)
					problems.Add($"{file}:{line}: the {kind} converts to {newType}, the old form to {oldType}");
				var oldCall = CallTaking(node, before);
				var newCall = CallTaking(replacement, after);
				if (oldCall != newCall)
					problems.Add($"{file}:{line}: the call taking the {kind} binds to {newCall ?? "nothing"}, the old form's to {oldCall ?? "nothing"}");
			}
		}
		return new(sites, texts, problems);
	}

	// The method, constructor or indexer a node is an argument of, if any.
	private static string? CallTaking(SyntaxNode node, SemanticModel model)
	{
		while (node.Parent is ParenthesizedExpressionSyntax or CastExpressionSyntax)
			node = node.Parent;
		if (node.Parent is not ArgumentSyntax { Parent: BaseArgumentListSyntax { Parent: { } call } })
			return null;
		return model.GetSymbolInfo(call).Symbol?.ToDisplayString() ?? "an unbound call";
	}

	private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
}
