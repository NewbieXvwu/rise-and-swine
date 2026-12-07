using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Static state survives Play mode when Unity does not reload the script
/// domain (the only option from Unity 6.8). Every mutable static member of
/// first-party runtime code (Assets/Scripts outside Editor folders, vendored
/// code excluded) must either be reset in a
/// [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
/// method of its type or an enclosing type, or be listed in
/// tools/namecheck/static-state.txt with a kind and a reason.
///
/// A mutable static member is a static field that is not const, a static
/// auto-property, or a static field-like event, except a readonly field (or a
/// getter-only auto-property) whose type is a value type, a string or a
/// delegate: nothing can change those after the type initializer.
///
/// A reset must be a no-op when the domain was just reloaded (the player, and
/// the Editor while it reloads): each reset statement is a top-level
/// `member = value;` whose value is written exactly like the member's
/// initializer (or a default value when it has none), or `member.Clear();`
/// when the initializer creates an empty collection. The reset runs the type
/// initializer earlier than the game would, so a type with a reset, and the
/// type of every member it resets, may have no static constructor, and its
/// static initializers may only build values (literals, constants, `new`,
/// lambdas), never call into the engine or game code.
///
/// Only the Editor's compilation matters: the player always starts with a
/// fresh domain. The files are parsed with the Editor's symbols.
/// </summary>
internal static class StaticStateChecks
{
	internal const string ListPath = "tools/namecheck/static-state.txt";

	private const string ResetAttribute = "RuntimeInitializeOnLoadMethod";
	private const string ResetLoadType = "SubsystemRegistration";
	private const string RegistryType = "StaticState";
	private const string RegisterMethod = "ResetOnPlay";

	internal static readonly string[] EditorSymbols = { "UNITY_EDITOR", "UNITY_EDITOR_OSX", "UNITY_STANDALONE_OSX", "UNITY_STANDALONE" };

	// The package types static initializers build, so they bind (StyleUnityApi
	// has the rest of the engine names the checks need).
	private const string Stub = """
		namespace Newtonsoft.Json.Linq
		{
			public enum CommentHandling { Ignore, Load }
			public enum LineInfoHandling { Ignore, Load }
			public enum DuplicatePropertyNameHandling { Replace, Ignore, Error }
			public class JsonLoadSettings
			{
				public CommentHandling CommentHandling { get; set; }
				public LineInfoHandling LineInfoHandling { get; set; }
				public DuplicatePropertyNameHandling DuplicatePropertyNameHandling { get; set; }
			}
		}
		""";

	// const: never written after its initializer (checked); cache: computed
	// only from what does not change between Play sessions, so a stale value
	// is the value a fresh one would compute; cleared: game code already
	// restores it before any read in a session; domain: must outlive Play
	// mode, like the domain it describes.
	internal static readonly string[] Kinds = { "const", "cache", "cleared", "domain" };

	private sealed class Member
	{
		public required ISymbol Symbol { get; init; }
		public required string File { get; init; }
		public required string Key { get; init; }
		public required int Line { get; init; }
		public required string Kind { get; init; }
		public required SyntaxNode Declaration { get; init; }
		public required ExpressionSyntax? Initializer { get; init; }
		public required SemanticModel Semantic { get; init; }
		public List<(string File, int Line)> Writes { get; } = new();
		// Writes that run before the resets when Play mode starts with a
		// domain reload, or in an order with them that nothing fixes.
		public List<(string File, int Line, string Context)> EarlyWrites { get; } = new();
		// Each reset: the method that holds it (a [RuntimeInitializeOnLoadMethod]
		// method, or the static constructor that registers it with
		// StaticState.ResetOnPlay) and the assignment or Clear() call.
		public List<(BaseMethodDeclarationSyntax Method, ExpressionSyntax Reset)> Resets { get; } = new();
	}

	private sealed record Entry(string File, string Key, string Kind, string Reason, string Source, int Line);

	// The repository root of the current run, for relative paths in messages.
	private static string Root { get; set; } = "";

	/// <summary>Runs the check; lists replaces tools/namecheck/static-state.txt (a
	/// worker that classifies part of the members keeps its own list).</summary>
	public static void Run(string root, List<string> problems, TextWriter? report = null, IReadOnlyList<string>? lists = null)
	{
		Root = root;
		var options = CSharpParseOptions.Default.WithPreprocessorSymbols(EditorSymbols);
		List<string> files;
		List<(string Glob, System.Text.RegularExpressions.Regex Regex)> vendored;
		try
		{
			files = GameCode.ProjectFiles(root);
			vendored = GameCode.VendoredGlobs(root).Select(glob => (glob, GameCode.Glob(glob))).ToList();
		}
		catch (InvalidDataException e)
		{
			problems.Add(e.Message);
			return;
		}
		var sources = files
			.Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal))
			.Select(relative => (Relative: relative, Path: Path.Combine(root, relative)))
			.Where(file => File.Exists(file.Path))
			.ToArray();
		var trees = sources.Select(file => Sources.Parse(Sources.Read(file.Path), options, file.Path)).ToArray();
		// The self-test runs every check once per case, and most cases change
		// no C#: Sources.Parse returns the same trees for the same text, so the
		// last result stands when the trees and the lists are the same.
		var listPaths = lists ?? new[] { Path.Combine(root, ListPath) };
		var listTexts = listPaths.Select(path => File.Exists(path) ? File.ReadAllText(path) : null).ToArray();
		var vendoredKey = string.Join("\n", vendored.Select(v => v.Glob));
		if (report == null && s_last is { } last && last.Root == root && last.Vendored == vendoredKey && last.Trees.SequenceEqual(trees)
			&& last.Lists.SequenceEqual(listPaths) && last.ListTexts.SequenceEqual(listTexts))
		{
			problems.AddRange(last.Problems);
			return;
		}
		var found = new List<string>();
		var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
		var references = new[] { "System.Private.CoreLib.dll", "System.Runtime.dll", "System.Linq.dll", "System.Collections.dll",
			"System.Collections.Concurrent.dll", "System.Text.RegularExpressions.dll", "System.Xml.XDocument.dll",
			"System.Private.Xml.Linq.dll", "System.Private.Xml.dll", "System.Net.Primitives.dll", "System.Net.Sockets.dll" }
			.Select(file => MetadataReference.CreateFromFile(Path.Combine(runtime, file)));
		var stubs = new[] { CSharpSyntaxTree.ParseText(StyleUnityApi.Source, options, "<StyleUnityApi>"), CSharpSyntaxTree.ParseText(Stub, options, "<StaticStateStub>") };
		var compilation = CSharpCompilation.Create("StaticStateCheck", trees.Concat(stubs),
			references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		var scope = sources.Zip(trees)
			.Where(pair => InScope(root, pair.First.Relative, vendored))
			.Select(pair => (pair.First.Relative, Tree: pair.Second))
			.ToList();

		var members = new Dictionary<ISymbol, Member>(SymbolEqualityComparer.Default);
		foreach (var (relative, tree) in scope)
		{
			var semantic = compilation.GetSemanticModel(tree);
			foreach (var member in Collect(relative, semantic))
			{
				// A partial type's member is declared once; the first declaration wins.
				members.TryAdd(member.Symbol, member);
			}
		}

		var resetMethods = FindResets(compilation, scope, members);
		var resetStatements = members.Values.SelectMany(member => member.Resets.Select(reset => reset.Reset)).ToHashSet();
		FindWrites(root, compilation, trees, members, resetStatements);

		if (report != null)
		{
			Report(report, members.Values, compilation);
			return;
		}

		var entries = Load(root, listPaths, found);
		Validate(members.Values, entries, compilation, found);
		CheckResetMethods(resetMethods, compilation, found);
		CheckSubscriptions(compilation, scope, found);
		s_last = (root, vendoredKey, trees, listPaths.ToArray(), listTexts, found);
		problems.AddRange(found);
	}

	private static (string Root, string Vendored, SyntaxTree[] Trees, string[] Lists, string?[] ListTexts, List<string> Problems)? s_last;

	private static bool InScope(string root, string relative, List<(string Glob, System.Text.RegularExpressions.Regex Regex)> vendored) =>
		relative.StartsWith("Assets/Scripts/", StringComparison.Ordinal)
		&& !relative.Split('/').Contains("Editor")
		&& GameCode.ExclusionReason(root, relative, vendored) == null;

	private static IEnumerable<Member> Collect(string relative, SemanticModel semantic)
	{
		foreach (var node in semantic.SyntaxTree.GetRoot().DescendantNodes())
		{
			switch (node)
			{
				case FieldDeclarationSyntax field when Has(field.Modifiers, SyntaxKind.StaticKeyword) && !Has(field.Modifiers, SyntaxKind.ConstKeyword):
					foreach (var variable in field.Declaration.Variables)
					{
						if (semantic.GetDeclaredSymbol(variable) is IFieldSymbol symbol
							&& !(symbol.IsReadOnly && Immutable(symbol.Type)))
						{
							yield return New(relative, semantic, symbol, variable, variable.Initializer?.Value, "field");
						}
					}
					break;
				case EventFieldDeclarationSyntax eventField when Has(eventField.Modifiers, SyntaxKind.StaticKeyword):
					foreach (var variable in eventField.Declaration.Variables)
					{
						if (semantic.GetDeclaredSymbol(variable) is IEventSymbol symbol)
						{
							yield return New(relative, semantic, symbol, variable, variable.Initializer?.Value, "event");
						}
					}
					break;
				case PropertyDeclarationSyntax property when Has(property.Modifiers, SyntaxKind.StaticKeyword) && IsAuto(property):
					if (semantic.GetDeclaredSymbol(property) is IPropertySymbol propertySymbol
						&& !(propertySymbol.SetMethod == null && Immutable(propertySymbol.Type)))
					{
						yield return New(relative, semantic, propertySymbol, property, property.Initializer?.Value, "property");
					}
					break;
			}
		}
	}

	private static Member New(string relative, SemanticModel semantic, ISymbol symbol, SyntaxNode declaration, ExpressionSyntax? initializer, string kind) => new()
	{
		Symbol = symbol,
		File = relative,
		Key = Key(symbol),
		Line = Line(declaration),
		Kind = kind,
		Declaration = declaration,
		Initializer = initializer,
		Semantic = semantic,
	};

	private static bool IsAuto(PropertyDeclarationSyntax property) =>
		property.ExpressionBody == null && property.AccessorList != null
		&& property.AccessorList.Accessors.All(accessor => accessor.Body == null && accessor.ExpressionBody == null);

	private static bool Immutable(ITypeSymbol type) =>
		type.IsValueType || type.SpecialType == SpecialType.System_String || type.TypeKind == TypeKind.Delegate;

	private static bool Has(SyntaxTokenList modifiers, SyntaxKind kind) => modifiers.Any(modifier => modifier.IsKind(kind));

	/// <summary>The member's type without namespace, nested types joined by +, and its name.</summary>
	internal static string Key(ISymbol symbol) => TypeKey(symbol.ContainingType) + "." + symbol.Name;

	private static string TypeKey(INamedTypeSymbol type)
	{
		var name = type.Name + (type.TypeParameters.Length > 0 ? "<" + string.Join(",", type.TypeParameters.Select(p => p.Name)) + ">" : "");
		return type.ContainingType == null ? name : TypeKey(type.ContainingType) + "+" + name;
	}

	private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

	// Every assignment, compound assignment, increment, ref or out argument and
	// event subscription whose target is one of the members, except in the
	// member's own initializer, its type's static constructor and the resets.
	private static void FindWrites(string root, Compilation compilation, SyntaxTree[] trees, Dictionary<ISymbol, Member> members,
		HashSet<ExpressionSyntax> resets)
	{
		var names = members.Keys.Select(symbol => symbol.Name).ToHashSet(StringComparer.Ordinal);
		foreach (var tree in trees)
		{
			SemanticModel? semantic = null;
			foreach (var target in WriteTargets(tree.GetRoot()))
			{
				if (RightmostName(target) is not { } name || !names.Contains(name))
				{
					continue;
				}
				semantic ??= compilation.GetSemanticModel(tree);
				var symbol = semantic.GetSymbolInfo(target).Symbol?.OriginalDefinition;
				if (symbol == null || !members.TryGetValue(symbol, out var member) || Initializing(target, symbol)
					|| target.Parent is ExpressionSyntax reset && resets.Contains(reset))
				{
					continue;
				}
				member.Writes.Add((CodeModel.Relative(root, tree.FilePath), Line(target)));
				if (EarlyContext(target) is { } context)
				{
					member.EarlyWrites.Add((CodeModel.Relative(root, tree.FilePath), Line(target), context));
				}
			}
		}
	}

	private static IEnumerable<ExpressionSyntax> WriteTargets(SyntaxNode root)
	{
		foreach (var node in root.DescendantNodes())
		{
			switch (node)
			{
				case AssignmentExpressionSyntax assignment:
					foreach (var target in Targets(assignment.Left))
					{
						yield return target;
					}
					break;
				case PrefixUnaryExpressionSyntax prefix when prefix.IsKind(SyntaxKind.PreIncrementExpression) || prefix.IsKind(SyntaxKind.PreDecrementExpression):
					yield return prefix.Operand;
					break;
				case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.PostIncrementExpression) || postfix.IsKind(SyntaxKind.PostDecrementExpression):
					yield return postfix.Operand;
					break;
				case ArgumentSyntax argument when argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword) || argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword):
					yield return argument.Expression;
					break;
				case RefExpressionSyntax reference:
					yield return reference.Expression;
					break;
			}
		}
	}

	private static IEnumerable<ExpressionSyntax> Targets(ExpressionSyntax target) => target switch
	{
		TupleExpressionSyntax tuple => tuple.Arguments.SelectMany(argument => Targets(argument.Expression)),
		ParenthesizedExpressionSyntax parenthesized => Targets(parenthesized.Expression),
		_ => new[] { target },
	};

	private static string? RightmostName(ExpressionSyntax expression) => expression switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
		ParenthesizedExpressionSyntax parenthesized => RightmostName(parenthesized.Expression),
		_ => null,
	};

	// Code that runs after a domain reload but before the resets, or in no fixed
	// order with them: an Editor load hook, the static constructor of an
	// [InitializeOnLoad] class, or another subsystem registration method.
	private static string? EarlyContext(SyntaxNode node)
	{
		foreach (var ancestor in node.Ancestors())
		{
			switch (ancestor)
			{
				case MethodDeclarationSyntax method when method.AttributeLists.SelectMany(list => list.Attributes)
					.Any(attribute => CodeModel.IsAttribute(attribute, "InitializeOnLoadMethod") || CodeModel.IsAttribute(attribute, "DidReloadScripts")):
					return $"the Editor load hook {method.Identifier.ValueText}";
				case MethodDeclarationSyntax method when IsReset(method):
					return $"the subsystem registration method {method.Identifier.ValueText}";
				case ConstructorDeclarationSyntax constructor when Has(constructor.Modifiers, SyntaxKind.StaticKeyword)
					&& constructor.Parent is TypeDeclarationSyntax type && type.AttributeLists.SelectMany(list => list.Attributes)
						.Any(attribute => CodeModel.IsAttribute(attribute, "InitializeOnLoad")):
					return $"the [InitializeOnLoad] static constructor of {type.Identifier.ValueText}";
			}
		}
		return null;
	}

	// Inside the member's own initializer or its type's static constructor.
	private static bool Initializing(SyntaxNode node, ISymbol symbol) => node.Ancestors().Any(ancestor => ancestor switch
	{
		ConstructorDeclarationSyntax constructor => Has(constructor.Modifiers, SyntaxKind.StaticKeyword)
			&& constructor.Parent is TypeDeclarationSyntax type && type.Identifier.ValueText == symbol.ContainingType.Name,
		_ => false,
	});

	private static bool IsReset(MethodDeclarationSyntax method) =>
		Has(method.Modifiers, SyntaxKind.StaticKeyword) && method.ParameterList.Parameters.Count == 0
		&& method.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => CodeModel.IsAttribute(attribute, ResetAttribute)
			&& attribute.ArgumentList?.Arguments.FirstOrDefault()?.Expression is { } argument
			&& RightmostName(argument) == ResetLoadType);

	private static bool RunsOnPlay(MethodDeclarationSyntax method) =>
		method.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => CodeModel.IsAttribute(attribute, ResetAttribute));

	// Returns each [RuntimeInitializeOnLoadMethod(SubsystemRegistration)] method
	// that resets a member and each static constructor that registers a reset,
	// with the expressions recognized as resets.
	private static List<(BaseMethodDeclarationSyntax Method, HashSet<ExpressionSyntax> Resets)> FindResets(Compilation compilation,
		List<(string Relative, SyntaxTree Tree)> scope, Dictionary<ISymbol, Member> members)
	{
		var found = new List<(BaseMethodDeclarationSyntax, HashSet<ExpressionSyntax>)>();
		foreach (var (_, tree) in scope)
		{
			SemanticModel? semantic = null;
			foreach (var method in tree.GetRoot().DescendantNodes().OfType<BaseMethodDeclarationSyntax>())
			{
				var resets = method switch
				{
					MethodDeclarationSyntax declaration when IsReset(declaration) => declaration.Body?.Statements.OfType<ExpressionStatementSyntax>().Select(statement => statement.Expression),
					ConstructorDeclarationSyntax constructor when Has(constructor.Modifiers, SyntaxKind.StaticKeyword) => Registered(constructor),
					_ => null,
				};
				var recognized = new HashSet<ExpressionSyntax>();
				foreach (var reset in resets ?? Enumerable.Empty<ExpressionSyntax>())
				{
					semantic ??= compilation.GetSemanticModel(tree);
					if (ResetTarget(reset) is { } target && semantic.GetSymbolInfo(target).Symbol?.OriginalDefinition is { } symbol
						&& members.TryGetValue(symbol, out var member))
					{
						member.Resets.Add((method, reset));
						recognized.Add(reset);
					}
				}
				if (recognized.Count > 0)
				{
					found.Add((method, recognized));
				}
			}
		}
		return found;
	}

	/// <summary>
	/// A reset method runs in every fresh player and every Editor Play session,
	/// so anything in it besides putting members back would change a startup
	/// that a domain reload leaves alone. A [RuntimeInitializeOnLoadMethod] reset
	/// method may hold only resets and `event -= Handler; event += Handler;`
	/// pairs (a subscription that must exist once per session). A static
	/// constructor that registers a reset holds only the registrations: it is
	/// new, so anything else would be new work at type initialization. A
	/// registered lambda runs only after an earlier Play session in the same
	/// domain, never in a fresh one, so it may also call methods.
	/// </summary>
	private static void CheckResetMethods(List<(BaseMethodDeclarationSyntax Method, HashSet<ExpressionSyntax> Resets)> methods,
		Compilation compilation, List<string> problems)
	{
		foreach (var (method, resets) in methods)
		{
			var semantic = compilation.GetSemanticModel(method.SyntaxTree);
			var file = CodeModel.Relative(Root, method.SyntaxTree.FilePath);
			var statements = method.Body?.Statements.ToList() ?? new List<StatementSyntax>();
			for (var i = 0; i < statements.Count; i++)
			{
				var statement = statements[i];
				bool allowed;
				if (method is ConstructorDeclarationSyntax)
				{
					// The argument is evaluated when the type initializes: only a
					// lambda written in place, which runs nothing until a later
					// Play session calls it.
					allowed = statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax invocation } && IsRegistration(invocation)
						&& invocation.ArgumentList.Arguments[0].Expression is ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 0 };
				}
				else if (statement is ExpressionStatementSyntax expression && resets.Contains(expression.Expression))
				{
					allowed = true;
				}
				else
				{
					allowed = SubscriptionPair(statements, i, semantic);
				}
				if (!allowed)
				{
					problems.Add($"{file}:{Line(statement)}: {MethodName(method)} resets static state, so it may only "
						+ (method is ConstructorDeclarationSyntax
							? "register resets with StaticState.ResetOnPlay(() => ...)"
							: "put members back (member = initializer; member.Clear();) and remove-then-add a method as an event handler")
						+ $"; {Flat(statement)} would change a startup that a domain reload leaves alone");
				}
			}
		}
	}

	// `a -= M;` followed by `a += M;`, or the `+=` of such a pair, where M names
	// a method: a call or a lambda there would run code, or make a new
	// delegate each time that the `-=` cannot remove.
	private static bool SubscriptionPair(List<StatementSyntax> statements, int index, SemanticModel semantic)
	{
		static AssignmentExpressionSyntax? Assignment(StatementSyntax statement, SyntaxKind kind) =>
			statement is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment } && assignment.IsKind(kind) ? assignment : null;
		bool Pair(StatementSyntax remove, StatementSyntax add) =>
			Assignment(remove, SyntaxKind.SubtractAssignmentExpression) is { } r && Assignment(add, SyntaxKind.AddAssignmentExpression) is { } a
			&& SyntaxFactory.AreEquivalent(r.Left, a.Left) && SyntaxFactory.AreEquivalent(r.Right, a.Right) && IsMethodGroup(a.Right, semantic);
		return index + 1 < statements.Count && Pair(statements[index], statements[index + 1])
			|| index > 0 && Pair(statements[index - 1], statements[index]);
	}

	// A name that binds to a method (a method group), not a call, a lambda, or
	// a field or property that holds a delegate.
	private static bool IsMethodGroup(ExpressionSyntax expression, SemanticModel semantic)
	{
		// A simple name, or a member of a type or of this: evaluating it runs
		// no code (a property getter on the way could).
		if (expression is MemberAccessExpressionSyntax access && access.Expression is not ThisExpressionSyntax
			&& semantic.GetSymbolInfo(access.Expression).Symbol is not (INamedTypeSymbol or INamespaceSymbol))
		{
			return false;
		}
		if (expression is not (SimpleNameSyntax or MemberAccessExpressionSyntax))
		{
			return false;
		}
		var info = semantic.GetSymbolInfo(expression);
		return info.Symbol is IMethodSymbol
			|| info.Symbol == null && info.CandidateSymbols.Length > 0 && info.CandidateSymbols.All(symbol => symbol is IMethodSymbol);
	}

	private static bool IsRegistration(InvocationExpressionSyntax invocation) =>
		invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: RegisterMethod, Expression: var owner }
		&& RightmostName(owner) == RegistryType && invocation.ArgumentList.Arguments.Count == 1;

	// The top-level statements of the lambdas a static constructor passes to
	// StaticState.ResetOnPlay: a generic type cannot hold a
	// [RuntimeInitializeOnLoadMethod] method, and a type that has been
	// initialized registers its reset without running its initializer early.
	private static IEnumerable<ExpressionSyntax> Registered(ConstructorDeclarationSyntax constructor) =>
		(constructor.Body?.Statements ?? default).OfType<ExpressionStatementSyntax>()
			.Select(statement => statement.Expression)
			.OfType<InvocationExpressionSyntax>()
			.Where(IsRegistration)
			.Select(invocation => invocation.ArgumentList.Arguments[0].Expression)
			.SelectMany(argument => argument switch
			{
				ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 0, Block: { } block } => block.Statements.OfType<ExpressionStatementSyntax>().Select(statement => statement.Expression),
				ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 0, ExpressionBody: { } body } => new[] { body },
				_ => Enumerable.Empty<ExpressionSyntax>(),
			});

	private static ExpressionSyntax? ResetTarget(ExpressionSyntax reset) => reset switch
	{
		AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) => assignment.Left,
		InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Clear" } access, ArgumentList.Arguments.Count: 0 } => access.Expression,
		_ => null,
	};

	// A reset sets what the type initializer set: the initializer written the
	// same way, a default value when there is none, or Clear() on a collection
	// the initializer created empty and nothing replaces.
	private static string? ResetProblem(Member member, ExpressionSyntax reset, SemanticModel semantic)
	{
		if (reset is InvocationExpressionSyntax)
		{
			if (member.Writes.Count > 0)
			{
				return "Clear() empties whatever collection the member holds, and other code replaces it; assign the initializer instead";
			}
			return member.Initializer is BaseObjectCreationExpressionSyntax { Initializer: null or { Expressions.Count: 0 } } creation
				&& EmptyCollection(creation, member.Semantic)
				? null
				: "Clear() restores only a base class library collection the initializer creates empty with new (no items, no collection argument)";
		}
		var value = ((AssignmentExpressionSyntax)reset).Right;
		if (member.Initializer != null)
		{
			return SyntaxFactory.AreEquivalent(value, member.Initializer, topLevel: false)
				? null
				: $"assigns {Flat(value)}, but the initializer is {Flat(member.Initializer)}; write the initializer's expression";
		}
		if (value is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.DefaultLiteralExpression) || value is DefaultExpressionSyntax)
		{
			return null;
		}
		var constant = semantic.GetConstantValue(value);
		return constant.HasValue && IsDefault(constant.Value)
			? null
			: $"assigns {Flat(value)}, but the member has no initializer; assign its default value";
	}

	// A base class library collection built by a constructor that cannot fill
	// it: no parameters, or only a capacity and comparers.
	private static bool EmptyCollection(BaseObjectCreationExpressionSyntax creation, SemanticModel semantic)
	{
		if (semantic.GetSymbolInfo(creation).Symbol is not IMethodSymbol constructor)
		{
			return false;
		}
		var type = constructor.ContainingType.OriginalDefinition.ToDisplayString();
		if (!type.StartsWith("System.Collections.", StringComparison.Ordinal)
			&& type != "System.Runtime.CompilerServices.ConditionalWeakTable<TKey, TValue>")
		{
			return false;
		}
		return constructor.Parameters.All(parameter => parameter.Type.SpecialType == SpecialType.System_Int32
			|| parameter.Type.Name is "IEqualityComparer" or "IComparer" && parameter.Type.ContainingNamespace.ToDisplayString().StartsWith("System.Collections", StringComparison.Ordinal));
	}

	private static bool IsDefault(object? value) => value switch
	{
		null => true,
		bool flag => !flag,
		char character => character == '\0',
		string => false,
		IConvertible number => number.ToDouble(System.Globalization.CultureInfo.InvariantCulture) == 0,
		_ => false,
	};

	// The value types an unresolved engine name may be: building one calls no engine code.
	private static readonly HashSet<string> s_engineStructs = new(StringComparer.Ordinal)
	{
		"Vector2", "Vector3", "Vector4", "Vector2Int", "Vector3Int", "Color", "Color32", "Rect", "RectInt",
		"Quaternion", "Bounds", "Matrix4x4", "LayerMask", "KeyValuePair",
	};

	/// <summary>
	/// Whether running the type initializer at subsystem registration instead
	/// of at the type's first use can change anything: a static constructor,
	/// or a static initializer that does more than build a value. Returns the
	/// first such initializer or constructor, or null.
	/// </summary>
	private static SyntaxNode? Impure(INamedTypeSymbol type, Compilation compilation)
	{
		foreach (var reference in type.DeclaringSyntaxReferences)
		{
			if (reference.GetSyntax() is not TypeDeclarationSyntax declaration)
			{
				continue;
			}
			var semantic = compilation.GetSemanticModel(declaration.SyntaxTree);
			foreach (var member in declaration.Members)
			{
				switch (member)
				{
					case ConstructorDeclarationSyntax constructor when Has(constructor.Modifiers, SyntaxKind.StaticKeyword):
						return constructor;
					case FieldDeclarationSyntax field when Has(field.Modifiers, SyntaxKind.StaticKeyword) && !Has(field.Modifiers, SyntaxKind.ConstKeyword):
						foreach (var variable in field.Declaration.Variables)
						{
							if (variable.Initializer?.Value is { } value && FirstImpure(value, semantic, type) is { } impure)
							{
								return impure;
							}
						}
						break;
					case PropertyDeclarationSyntax property when Has(property.Modifiers, SyntaxKind.StaticKeyword) && property.Initializer != null:
						if (FirstImpure(property.Initializer.Value, semantic, type) is { } impureProperty)
						{
							return impureProperty;
						}
						break;
					case EventFieldDeclarationSyntax eventField when Has(eventField.Modifiers, SyntaxKind.StaticKeyword):
						foreach (var variable in eventField.Declaration.Variables)
						{
							if (variable.Initializer?.Value is { } value && FirstImpure(value, semantic, type) is { } impure)
							{
								return impure;
							}
						}
						break;
				}
			}
		}
		return null;
	}

	private static SyntaxNode? FirstImpure(ExpressionSyntax expression, SemanticModel semantic, INamedTypeSymbol type)
	{
		if (semantic.GetConstantValue(expression).HasValue)
		{
			return null;
		}
		switch (expression)
		{
			case LiteralExpressionSyntax or DefaultExpressionSyntax or TypeOfExpressionSyntax or SizeOfExpressionSyntax or OmittedArraySizeExpressionSyntax
				or AnonymousFunctionExpressionSyntax:
				return null;
			case ParenthesizedExpressionSyntax parenthesized:
				return FirstImpure(parenthesized.Expression, semantic, type);
			case CastExpressionSyntax cast:
				return FirstImpure(cast.Expression, semantic, type);
			case PrefixUnaryExpressionSyntax unary:
				return FirstImpure(unary.Operand, semantic, type);
			case BinaryExpressionSyntax binary:
				return FirstImpure(binary.Left, semantic, type) ?? FirstImpure(binary.Right, semantic, type);
			case ConditionalExpressionSyntax conditional:
				return FirstImpure(conditional.Condition, semantic, type) ?? FirstImpure(conditional.WhenTrue, semantic, type)
					?? FirstImpure(conditional.WhenFalse, semantic, type);
			case TupleExpressionSyntax tuple:
				return tuple.Arguments.Select(argument => FirstImpure(argument.Expression, semantic, type)).FirstOrDefault(node => node != null);
			case InitializerExpressionSyntax initializer:
				return initializer.Expressions.Select(element => FirstImpure(element, semantic, type)).FirstOrDefault(node => node != null);
			case AssignmentExpressionSyntax assignment when assignment.Parent is InitializerExpressionSyntax:
				// A property or index set in an object or collection initializer.
				return (assignment.Left is ImplicitElementAccessSyntax index
						? index.ArgumentList.Arguments.Select(argument => FirstImpure(argument.Expression, semantic, type)).FirstOrDefault(node => node != null)
						: null)
					?? FirstImpure(assignment.Right, semantic, type);
			case ArrayCreationExpressionSyntax array:
				return array.Type.RankSpecifiers.SelectMany(rank => rank.Sizes).Select(size => FirstImpure(size, semantic, type)).FirstOrDefault(node => node != null)
					?? (array.Initializer == null ? null : FirstImpure(array.Initializer, semantic, type));
			case ImplicitArrayCreationExpressionSyntax implicitArray:
				return FirstImpure(implicitArray.Initializer, semantic, type);
			case CollectionExpressionSyntax collection:
				return collection.Elements.OfType<ExpressionElementSyntax>().Select(element => FirstImpure(element.Expression, semantic, type)).FirstOrDefault(node => node != null);
			case BaseObjectCreationExpressionSyntax creation:
				var created = semantic.GetTypeInfo(creation).Type;
				if (!BuildsOnly(created))
				{
					return creation;
				}
				return (creation.ArgumentList?.Arguments.Select(argument => FirstImpure(argument.Expression, semantic, type)).FirstOrDefault(node => node != null))
					?? (creation.Initializer == null ? null : FirstImpure(creation.Initializer, semantic, type));
			case IdentifierNameSyntax or MemberAccessExpressionSyntax:
				var symbol = semantic.GetSymbolInfo(expression).Symbol;
				// A method group, or a static member of the same type: its
				// initializer runs in the same type initializer.
				if (symbol is IMethodSymbol || symbol is IFieldSymbol { IsStatic: true } or IPropertySymbol { IsStatic: true } && SymbolEqualityComparer.Default.Equals(symbol.ContainingType, type))
				{
					return null;
				}
				if (symbol is IPropertySymbol { IsStatic: false } property && Reflection(property) && expression is MemberAccessExpressionSyntax access)
				{
					return FirstImpure(access.Expression, semantic, type);
				}
				// The BCL's comparers and empty values.
				if (symbol is IPropertySymbol or IFieldSymbol && symbol.ContainingType is { } owner
					&& (owner.ToDisplayString() is "System.StringComparer" or "string" or "System.String"))
				{
					return null;
				}
				return expression;
			case InvocationExpressionSyntax invocation when semantic.GetSymbolInfo(invocation).Symbol is IMethodSymbol { Name: "Empty", ContainingType: { } array }
				&& array.ToDisplayString() == "System.Array":
				return null;
			case InvocationExpressionSyntax reflection when semantic.GetSymbolInfo(reflection).Symbol is IMethodSymbol { IsStatic: false } method && Reflection(method):
				// Looking up a member through reflection runs no initializer.
				return (reflection.Expression is MemberAccessExpressionSyntax receiver ? FirstImpure(receiver.Expression, semantic, type) : null)
					?? reflection.ArgumentList.Arguments.Select(argument => FirstImpure(argument.Expression, semantic, type)).FirstOrDefault(node => node != null);
			case InvocationExpressionSyntax nameOf when nameOf.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }:
				return null;
			default:
				return expression;
		}
	}

	private static bool Reflection(ISymbol member) =>
		member.ContainingType.ToDisplayString() == "System.Type"
		|| member.ContainingNamespace.ToDisplayString().StartsWith("System.Reflection", StringComparison.Ordinal);

	// Creating these runs no engine or game code: arrays, value types, and
	// classes of the base class library that only hold data.
	private static bool BuildsOnly(ITypeSymbol? type)
	{
		if (type == null)
		{
			return false;
		}
		if (type.TypeKind == TypeKind.Error)
		{
			return s_engineStructs.Contains(type.Name);
		}
		if (type.IsValueType || type is IArrayTypeSymbol || type.TypeKind == TypeKind.Delegate)
		{
			return true;
		}
		var name = type.OriginalDefinition.ToDisplayString();
		return name.StartsWith("System.Collections.", StringComparison.Ordinal)
			|| name is "System.Text.StringBuilder" or "System.Text.UTF8Encoding" or "object" or "System.Object" or "System.WeakReference<T>"
				or "Newtonsoft.Json.Linq.JsonLoadSettings"
				or "System.Runtime.CompilerServices.ConditionalWeakTable<TKey, TValue>";
	}

	private static void Report(TextWriter report, IEnumerable<Member> members, Compilation compilation)
	{
		var impure = new Dictionary<INamedTypeSymbol, SyntaxNode?>(SymbolEqualityComparer.Default);
		foreach (var member in members.OrderBy(m => m.File, StringComparer.Ordinal).ThenBy(m => m.Line))
		{
			var symbolType = member.Symbol switch
			{
				IFieldSymbol field => (field.IsReadOnly ? "readonly " : "") + field.Type.ToDisplayString(),
				IPropertySymbol property => (property.SetMethod == null ? "get-only " : "") + property.Type.ToDisplayString(),
				IEventSymbol eventSymbol => eventSymbol.Type.ToDisplayString(),
				_ => "?",
			};
			if (!impure.TryGetValue(member.Symbol.ContainingType, out var node))
			{
				impure[member.Symbol.ContainingType] = node = Impure(member.Symbol.ContainingType, compilation);
			}
			var writes = string.Join(" ", member.Writes.Select(w => (w.File == member.File ? "" : Path.GetFileName(w.File)) + ":" + w.Line).Distinct());
			report.WriteLine($"{member.File}:{member.Line}\t{member.Key}\t{member.Kind}\t{symbolType}\t= {Flat(member.Initializer)}\treset:{member.Resets.Count}"
				+ $"\timpure:{(node == null ? "-" : Line(node) + " " + (node is ExpressionSyntax expression ? Flat(expression) : "static constructor"))}\twrites({member.Writes.Count}): {writes}");
		}
	}

	private static string Flat(SyntaxNode? expression)
	{
		if (expression == null)
		{
			return "-";
		}
		var text = string.Join(" ", expression.ToString().Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(part => part.Trim()));
		return text.Length > 80 ? text[..77] + "..." : text;
	}

	private static Dictionary<(string File, string Key), Entry> Load(string root, IEnumerable<string> paths, List<string> problems)
	{
		var entries = new Dictionary<(string File, string Key), Entry>();
		foreach (var path in paths)
		{
			var source = CodeModel.Relative(root, Path.GetFullPath(path));
			if (!File.Exists(path))
			{
				problems.Add($"{source}: missing");
				continue;
			}
			string? file = null;
			var number = 0;
			foreach (var raw in File.ReadLines(path))
			{
				number++;
				var line = raw.TrimEnd();
				if (line.Length == 0 || line.StartsWith('#'))
				{
					continue;
				}
				if (line.StartsWith('[') && line.EndsWith(']'))
				{
					file = line[1..^1];
					continue;
				}
				var columns = line.Split('\t');
				if (file == null || columns.Length != 3 || columns.Any(column => column.Trim().Length == 0 || column != column.Trim()))
				{
					problems.Add($"{source}:{number}: expected a [file] section, then member<TAB>kind<TAB>reason");
					continue;
				}
				if (!Kinds.Contains(columns[1]))
				{
					problems.Add($"{source}:{number}: unknown kind {columns[1]} (expected {string.Join(", ", Kinds)})");
					continue;
				}
				if (!entries.TryAdd((file, columns[0]), new Entry(file, columns[0], columns[1], columns[2], source, number)))
				{
					problems.Add($"{source}:{number}: {columns[0]} is listed twice");
				}
			}
		}
		return entries;
	}

	private static void Validate(IEnumerable<Member> members, Dictionary<(string File, string Key), Entry> entries, Compilation compilation, List<string> problems)
	{
		var resetTypes = new Dictionary<INamedTypeSymbol, (string File, int Line, string Why)>(SymbolEqualityComparer.Default);
		foreach (var member in members.OrderBy(m => m.File, StringComparer.Ordinal).ThenBy(m => m.Line))
		{
			entries.Remove((member.File, member.Key), out var entry);
			if (member.Resets.Count > 0)
			{
				if (entry != null)
				{
					problems.Add($"{entry.Source}:{entry.Line}: {member.Key} is reset in {MethodName(member.Resets[0].Method)}; remove it from the list");
				}
				foreach (var (method, reset) in member.Resets)
				{
					var file = CodeModel.Relative(Root, reset.SyntaxTree.FilePath);
					var where = $"{file}:{Line(reset)}";
					if (member.Resets.Count > 1)
					{
						problems.Add($"{where}: {member.Key} is reset {member.Resets.Count} times; reset it once");
					}
					var semantic = compilation.GetSemanticModel(reset.SyntaxTree);
					if (semantic.GetDeclaredSymbol(method) is not IMethodSymbol { ContainingType: { } owner })
					{
						continue;
					}
					var registered = method is ConstructorDeclarationSyntax;
					if (registered ? !SymbolEqualityComparer.Default.Equals(owner.OriginalDefinition, member.Symbol.ContainingType.OriginalDefinition)
						: !Encloses(owner, member.Symbol.ContainingType))
					{
						problems.Add($"{where}: {member.Key} is reset in {TypeKey(owner)}; reset it in " + (registered ? "its own type's static constructor" : "its own type or a type that contains it"));
					}
					if (ResetProblem(member, reset, semantic) is { } problem)
					{
						problems.Add($"{where}: the reset of {member.Key} {problem}");
					}
					// A registered reset runs only for a type that has been
					// initialized, so it runs no initializer early.
					if (!registered)
					{
						resetTypes.TryAdd(owner, (file, Line(method), "has a reset"));
						resetTypes.TryAdd(member.Symbol.ContainingType, (file, Line(reset), $"has {member.Key} reset"));
					}
				}
				foreach (var (file, line, context) in member.EarlyWrites)
				{
					problems.Add($"{file}:{line}: {context} writes {member.Key}, which is reset when Play mode starts; "
						+ "with a domain reload the reset would undo the write, so the reset is not a no-op");
				}
				continue;
			}
			if (entry == null)
			{
				problems.Add($"{member.File}:{member.Line}: {member.Key} is mutable static state that survives Play mode without a domain reload: "
					+ $"reset it in a [{ResetAttribute}(RuntimeInitializeLoadType.{ResetLoadType})] method of its type, or list it in {ListPath} with a reason");
				continue;
			}
			if (entry.Kind == "const" && member.Writes.Count > 0)
			{
				var (file, line) = member.Writes[0];
				problems.Add($"{file}:{line}: writes {member.Key}, which {entry.Source}:{entry.Line} lists as const");
			}
		}
		foreach (var entry in entries.Values.OrderBy(e => e.Line))
		{
			problems.Add($"{entry.Source}:{entry.Line}: {entry.File} declares no mutable static member {entry.Key}");
		}
		foreach (var (type, (file, line, why)) in resetTypes.OrderBy(pair => pair.Value.File, StringComparer.Ordinal).ThenBy(pair => pair.Value.Line))
		{
			if (Impure(type, compilation) is { } impure)
			{
				var at = CodeModel.Relative(Root, impure.SyntaxTree.FilePath) + ":" + Line(impure);
				problems.Add($"{at}: {TypeKey(type)} {why} ({file}:{line}), which runs its type initializer at subsystem registration, "
					+ (impure is ExpressionSyntax expression ? $"but its static initializer {Flat(expression)} does more than build a value" : "but it has a static constructor"));
			}
		}
	}

	private static string MethodName(BaseMethodDeclarationSyntax method) => method switch
	{
		MethodDeclarationSyntax declaration => declaration.Identifier.ValueText,
		ConstructorDeclarationSyntax constructor => "the static constructor of " + constructor.Identifier.ValueText,
		_ => "?",
	};

	private static bool Encloses(INamedTypeSymbol owner, INamedTypeSymbol type)
	{
		for (INamedTypeSymbol? current = type; current != null; current = current.ContainingType)
		{
			if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, owner.OriginalDefinition))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// A [RuntimeInitializeOnLoadMethod] method runs on every entry to Play
	/// mode, and without a domain reload the engine's static events still hold
	/// what the last entry subscribed. Every `event += handler` there removes
	/// the same handler first (`event -= handler` earlier in the method), and
	/// the handler is a method, not a lambda, which could not be removed.
	/// </summary>
	private static void CheckSubscriptions(Compilation compilation, List<(string Relative, SyntaxTree Tree)> scope, List<string> problems)
	{
		foreach (var (relative, tree) in scope)
		{
			foreach (var method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Where(RunsOnPlay))
			{
				var statements = method.Body?.Statements.ToList() ?? new List<StatementSyntax>();
				SemanticModel? semantic = null;
				foreach (var add in method.DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(a => a.IsKind(SyntaxKind.AddAssignmentExpression)))
				{
					semantic ??= compilation.GetSemanticModel(tree);
					var target = semantic.GetSymbolInfo(add.Left).Symbol;
					var type = semantic.GetTypeInfo(add.Left).Type;
					if (target is not IEventSymbol && type?.TypeKind != TypeKind.Delegate && !(target == null && (type == null || type.TypeKind == TypeKind.Error)))
					{
						continue;
					}
					if (add.Right is AnonymousFunctionExpressionSyntax || !IsMethodGroup(add.Right, semantic))
					{
						problems.Add($"{relative}:{Line(add)}: {method.Identifier.ValueText} subscribes "
							+ (add.Right is AnonymousFunctionExpressionSyntax ? "a lambda" : $"{add.Right}, which is not a method,")
							+ $" to {add.Left}, which every Play mode entry adds again when the domain is not reloaded; subscribe a method and remove it first");
						continue;
					}
					var removed = add.Parent is ExpressionStatementSyntax statement && statements.IndexOf(statement) is var index && index > 0
						&& statements.Take(index).OfType<ExpressionStatementSyntax>().Any(earlier => earlier.Expression is AssignmentExpressionSyntax remove
							&& remove.IsKind(SyntaxKind.SubtractAssignmentExpression)
							&& SyntaxFactory.AreEquivalent(remove.Left, add.Left) && SyntaxFactory.AreEquivalent(remove.Right, add.Right));
					if (!removed)
					{
						problems.Add($"{relative}:{Line(add)}: {method.Identifier.ValueText} adds {add.Right} to {add.Left} on every Play mode entry; "
							+ $"remove it first ({add.Left} -= {add.Right};) so a session without a domain reload does not subscribe it twice");
					}
				}
			}
		}
	}
}
