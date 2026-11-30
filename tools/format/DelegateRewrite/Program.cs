using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DelegateRewrite;

// Rewrites `x = (T)Delegate.Combine(x, h);` as `x += h;` and the same for
// Remove as `-=`, where the decompiler wrote the delegate operators out.
//
//   DelegateRewrite --root REPO --unity-project DIR --rsp FILE [--rsp FILE ...] [--write] FILE...
//   DelegateRewrite --self-test
//
// Each response file is a Bee compiler response file from the Unity checkout
// DIR. Its sources (from REPO), references and defines make one compilation,
// so every site is checked with the semantic model. A site is rewritten only
// when the compiler emits the same IL for both forms:
//
// - the statement is exactly `x = (T)Delegate.Combine(x, h);` (or Remove), the
//   two-argument System.Delegate overload, and the result is not used;
// - x is the same local or field on both sides, and T is its type;
// - a field is static, on `this`, or on a local (a parameter receiver is
//   loaded with `dup` by `+=`); not a property (get/set accessor calls) and not
//   a field-like event (`+=` calls its add accessor, a CompareExchange loop);
// - h has type T itself, so `+=` binds to the same operator.
//
// Every other site is listed with the reason it was left. FILE lists limit the
// sites to those files (the first-party ones). Without --write nothing is written.
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e)
		{
			Console.Error.WriteLine($"delegaterewrite: internal error: {e}");
			return 2;
		}
	}

	private static int Run(string[] args)
	{
		string? root = null, unityProject = null;
		var rsps = new List<string>();
		var files = new HashSet<string>(StringComparer.Ordinal);
		var write = false;
		for (var i = 0; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--unity-project": unityProject = Path.GetFullPath(Next()); break;
				case "--rsp": rsps.Add(Next()); break;
				case "--write": write = true; break;
				case "--files-from": files.UnionWith(File.ReadAllLines(Next()).Where(l => l.Length > 0)); break;
				default: files.Add(args[i]); break;
			}
		}
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		if (root == null || unityProject == null || rsps.Count == 0)
		{
			Console.Error.WriteLine("usage: DelegateRewrite --root REPO --unity-project DIR --rsp FILE [--rsp FILE ...] [--write] [--files-from LIST] FILE...");
			return 2;
		}
		var sites = new List<Site>();
		foreach (var rsp in rsps)
			sites.AddRange(Rewrite(rsp, root, unityProject, files, write));
		foreach (var site in sites.OrderBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Line))
			Console.WriteLine($"{site.File}:{site.Line}\t{(site.Reason == null ? "rewritten" : "skipped: " + site.Reason)}\t{site.Text}");
		Console.WriteLine($"{sites.Count(s => s.Reason == null)} sites rewritten, {sites.Count(s => s.Reason != null)} skipped.");
		return 0;
	}

	public sealed record Site(string File, int Line, string? Reason, string Text);

	private static List<Site> Rewrite(string rsp, string root, string unityProject, HashSet<string> files, bool write)
	{
		var (sources, references, defines, langVersion, unsafeCode) = ReadRsp(rsp, unityProject);
		var wanted = sources.Where(files.Contains).ToList();
		if (wanted.Count == 0)
			return new List<Site>();
		var options = new CSharpParseOptions(
			LanguageVersionFacts.TryParse(langVersion ?? "default", out var version) ? version : LanguageVersion.Default,
			DocumentationMode.Parse, SourceCodeKind.Regular, defines);
		var trees = sources.ToDictionary(s => s, s => CSharpSyntaxTree.ParseText(
			File.ReadAllText(Path.Combine(root, s)), options, Path.Combine(root, s), Encoding.UTF8));
		var compilation = CSharpCompilation.Create(Path.GetFileNameWithoutExtension(rsp), trees.Values,
			references.Select(r => MetadataReference.CreateFromFile(r)),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: unsafeCode));
		var errors = compilation.GetDiagnostics().Count(d => d.Severity == DiagnosticSeverity.Error);
		if (errors > 0)
			throw new InvalidOperationException($"{Path.GetFileName(rsp)} does not compile here ({errors} errors); the semantic model cannot be trusted");
		var sites = new List<Site>();
		foreach (var file in wanted)
		{
			var (fileSites, text) = RewriteTree(compilation, trees[file], file);
			sites.AddRange(fileSites);
			if (write && fileSites.Any(site => site.Reason == null))
			{
				var path = Path.Combine(root, file);
				var original = File.ReadAllBytes(path);
				var bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
				var bytes = Encoding.UTF8.GetBytes(text);
				File.WriteAllBytes(path, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
			}
		}
		return sites;
	}

	// The sites in one tree and its text with the eligible ones rewritten.
	public static (List<Site> Sites, string Text) RewriteTree(CSharpCompilation compilation, SyntaxTree tree, string file)
	{
		var delegateType = compilation.GetSpecialType(SpecialType.System_Delegate);
		var model = compilation.GetSemanticModel(tree);
		var sites = new List<Site>();
		// Combine or Remove for each assignment to rewrite.
		var rewrites = new Dictionary<SyntaxNode, bool>();
		foreach (var invocation in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
		{
			if (model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol { Name: "Combine" or "Remove" } method
				|| !SymbolEqualityComparer.Default.Equals(method.ContainingType, delegateType))
				continue;
			var line = invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
			var statement = invocation.FirstAncestorOrSelf<StatementSyntax>();
			var (reason, assignment) = Check(invocation, method, model);
			sites.Add(new Site(file, line, reason, Summary(statement ?? (SyntaxNode)invocation)));
			if (reason == null)
				rewrites[assignment!] = method.Name == "Combine";
		}
		// A handler can hold another rewritten site (a lambda that subscribes in
		// turn), so each replacement is built from the node with its inner
		// sites already rewritten.
		var text = tree.GetRoot().ReplaceNodes(rewrites.Keys, (original, rewritten) =>
		{
			var assignment = (AssignmentExpressionSyntax)rewritten;
			var invocation = (InvocationExpressionSyntax)((CastExpressionSyntax)assignment.Right).Expression;
			var handler = invocation.ArgumentList.Arguments[1].Expression;
			var combine = rewrites[original];
			var right = handler.WithLeadingTrivia(assignment.Right.GetLeadingTrivia()).WithTrailingTrivia(assignment.Right.GetTrailingTrivia());
			var op = SyntaxFactory.Token(assignment.OperatorToken.LeadingTrivia,
				combine ? SyntaxKind.PlusEqualsToken : SyntaxKind.MinusEqualsToken, assignment.OperatorToken.TrailingTrivia);
			return SyntaxFactory.AssignmentExpression(combine ? SyntaxKind.AddAssignmentExpression : SyntaxKind.SubtractAssignmentExpression,
				assignment.Left, op, right);
		}).ToFullString();
		return (sites, text);
	}

	// Null when the site may be rewritten, else why not; with the assignment.
	private static (string? Reason, AssignmentExpressionSyntax? Assignment) Check(
		InvocationExpressionSyntax invocation, IMethodSymbol method, SemanticModel model)
	{
		if (method.Parameters.Length != 2 || method.Parameters.Any(p => p.IsParams))
			return ("not the two-argument overload", null);
		if (invocation.Parent is not CastExpressionSyntax cast)
			return ("result is not cast", null);
		ExpressionSyntax outer = cast;
		while (outer.Parent is ParenthesizedExpressionSyntax parenthesized)
			outer = parenthesized;
		if (outer.Parent is not AssignmentExpressionSyntax assignment || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) || assignment.Right != outer)
			return ("result is not assigned", null);
		if (assignment.Parent is not ExpressionStatementSyntax)
			return ("assignment is used as a value", null);
		var arguments = invocation.ArgumentList.Arguments;
		var target = assignment.Left;
		var first = arguments[0].Expression;
		var handler = arguments[1].Expression;
		if (!SyntaxFactory.AreEquivalent(first, target, topLevel: false))
			return ("first argument is not the assigned variable (saved delegate)", null);
		var targetType = model.GetTypeInfo(target).Type;
		var castType = model.GetTypeInfo(cast.Type).Type;
		if (targetType == null || !SymbolEqualityComparer.Default.Equals(targetType, castType))
			return ("cast type is not the variable's type", null);
		if (!SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(handler).Type, targetType))
			return ("handler is not of the variable's delegate type", null);
		var symbol = model.GetSymbolInfo(target).Symbol;
		if (!SymbolEqualityComparer.Default.Equals(symbol, model.GetSymbolInfo(first).Symbol))
			return ("first argument binds to another symbol", null);
		switch (symbol)
		{
			case ILocalSymbol:
				return (null, assignment);
			case IEventSymbol:
				return ("field-like event: `+=` calls its add accessor (CompareExchange loop)", null);
			case IPropertySymbol:
				return ("property: accessor calls", null);
			case IParameterSymbol:
				return ("parameter", null);
			case IFieldSymbol field:
				if (field.IsStatic)
					return (null, assignment);
				var receiver = target switch
				{
					IdentifierNameSyntax => null,
					MemberAccessExpressionSyntax access => access.Expression,
					_ => (ExpressionSyntax?)target,
				};
				if (receiver == null || receiver is ThisExpressionSyntax)
					return (null, assignment);
				if (receiver is IdentifierNameSyntax && model.GetSymbolInfo(receiver).Symbol is ILocalSymbol)
					return (null, assignment);
				if (receiver is IdentifierNameSyntax && model.GetSymbolInfo(receiver).Symbol is IParameterSymbol)
					return ("field on a parameter: `+=` loads the receiver with dup", null);
				return ("field receiver is not this or a local", null);
			default:
				return ($"assigned {symbol?.Kind.ToString() ?? "expression"} is not a local or field", null);
		}
	}

	private static string Summary(SyntaxNode node)
	{
		var text = string.Join(" ", node.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
		return text.Length > 140 ? text[..140] + "…" : text;
	}

	private static (List<string> Sources, List<string> References, List<string> Defines, string? LangVersion, bool Unsafe) ReadRsp(string path, string unityProject)
	{
		var sources = new List<string>();
		var references = new List<string>();
		var defines = new List<string>();
		string? langVersion = null;
		var unsafeCode = false;
		foreach (var raw in File.ReadAllLines(path))
		{
			var line = raw.Trim();
			var colon = line.IndexOf(':');
			var key = colon > 0 ? line[..colon].TrimStart('-', '/').ToLowerInvariant() : "";
			var value = colon > 0 ? line[(colon + 1)..].Trim('"') : "";
			if (key is "r" or "reference")
				references.Add(Path.IsPathRooted(value) ? value : Path.Combine(unityProject, value));
			else if (key is "define" or "d")
				defines.AddRange(value.Split(';', StringSplitOptions.RemoveEmptyEntries));
			else if (key == "langversion")
				langVersion = value;
			else if (line is "/unsafe+" or "-unsafe+" or "/unsafe" or "-unsafe")
				unsafeCode = true;
			else if (!line.StartsWith('-') && !line.StartsWith('/') && line.Trim('"').EndsWith(".cs", StringComparison.Ordinal))
				sources.Add(line.Trim('"'));
		}
		return (sources, references, defines, langVersion, unsafeCode);
	}
}
