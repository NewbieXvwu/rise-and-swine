using System.Numerics;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// docs/architecture/game-states.md: the level state machine of
/// LevelManager.GameState as the code implements it, for H5 step 5. Every
/// call of LevelManager.SetGameState is a request; the game mode's
/// SetGameState(current, requested) runs the requested state's side effects
/// and returns the state LevelManager stores. The page lists each request
/// with the conditions it runs under and the source states those conditions
/// allow, each mode's work per requested state, the GameStateChanged
/// receivers and the code that reads the state, and the (source, stored)
/// pairs that follow. The check fails when the page no longer matches the
/// code.
///
/// It is a static upper bound, not a record of play: a condition the tool
/// cannot evaluate (anything but comparisons of the current state with
/// constants) allows every source state, and a request whose state is not a
/// constant expression is listed as dynamic. What play actually reaches is
/// the PlayMode recorder's job (step 5 of docs/plans/phase-h5.md).
/// </summary>
internal static class GameStateTable
{
	internal const string DocPath = "docs/architecture/game-states.md";
	internal const string Regenerate = "python3 -I tools/check.py --write-game-states-doc";

	// The files whose requests are tooling (the Editor test drivers, the
	// replay harness, the desktop screenshot tool) are listed apart, because
	// play never runs them. The list is the PlayMode recorder's
	// s_toolingFiles, read from its source: the recorder marks the requests
	// whose caller is in those files "tool", so it and check 28 cannot
	// disagree about which request is play.
	internal const string RecorderPath = "Assets/Scripts/Game/TestSupport/GameStateRecorder.cs";
	private const string RecorderClass = "GameStateRecorder";
	private const string ToolingField = "s_toolingFiles";

	// Unity calls these by name; a method of a MonoBehaviour named so may run
	// in any state whatever calls it from code.
	private static readonly HashSet<string> s_unityMessages = new(StringComparer.Ordinal)
	{
		"Awake", "Start", "Update", "FixedUpdate", "LateUpdate", "Reset",
	};

	private static readonly HashSet<string> s_rigidbodyFlags = new(StringComparer.Ordinal)
	{
		"isKinematic", "useGravity", "detectCollisions",
	};

	internal enum Tri { False, True, Unknown }

	internal sealed record State(string Name, int Value);

	/// <summary>A call of LevelManager.SetGameState. From holds the source
	/// states the call can run in; Requested[s] the states it asks for from
	/// source s, unless Dynamic holds the argument it cannot evaluate. Mode is
	/// the game mode it is restricted to (a call in that mode's own code).</summary>
	internal sealed record Request(string File, string Owner, string Argument, IReadOnlyList<string> Guards, string? Basis,
		ulong From, ulong[] Requested, string? Dynamic, string? Mode, bool Tooling, int Ordinal = 0);

	/// <summary>A statement a mode runs for a requested state, in order, with
	/// the conditions inside the case and what it may reach.</summary>
	internal sealed record Effect(string Statement, IReadOnlyList<string> Guards, IReadOnlyList<string> Reaches);

	/// <summary>A game mode: its work per requested state (by enum value), and
	/// Stored[requested][source], the states SetGameState returns.</summary>
	internal sealed record Mode(string Name, string File, IReadOnlyDictionary<int, IReadOnlyList<Effect>> Cases, ulong[][] Stored);

	internal sealed record Receiver(string Handler, string File, ulong States, IReadOnlyList<string> Reaches);

	internal sealed record Reader(string Owner, string File, ulong States, bool ReadsState);

	internal sealed record Table(IReadOnlyList<State> States, IReadOnlyList<Request> Requests, IReadOnlyList<Mode> Modes,
		IReadOnlyList<Receiver> Receivers, IReadOnlyList<Reader> Readers);

	// The transitions the PlayMode tests saw (GameStateTransitionLog in
	// Assets/Tests/PlayModeSmoke), and the smoke test's sequence of requests.
	internal static readonly string[] ObservedPaths =
	[
		"Assets/Tests/Samples/Expected/GameStateTransitions.txt",
		"Assets/Tests/Samples/Expected/GameStateSequence.txt",
	];

	// GameStateRecorder's mark on a request from tooling.
	private const string ToolPrefix = "tool ";

	/// <summary>Fails when the page is not what the code generates, or when
	/// the PlayMode tests saw a transition outside the page's upper bound.</summary>
	public static void Check(string root, List<string> problems)
	{
		var table = Read(root, problems);
		if (table == null)
		{
			return;
		}
		CheckObserved(root, table, problems);
		var text = Render(table);
		var path = Path.Combine(root, DocPath);
		if (!File.Exists(path))
		{
			problems.Add($"{DocPath}: missing; generate it with {Regenerate}");
		}
		else if (File.ReadAllText(path) is var committed && committed != text)
		{
			problems.Add($"{DocPath}: stale ({Changes(committed, text)}); regenerate it with {Regenerate}");
		}
	}

	/// <summary>
	/// GameStateRecorder.s_toolingFiles, read from the recorder's source with
	/// UNITY_EDITOR defined (the recorder is Editor-only): paths from the
	/// project folder, a folder ending with '/'. Null, with a problem, when
	/// the field is missing or is not a list of string literals.
	/// </summary>
	internal static IReadOnlyList<string>? ToolingFiles(string root, List<string> problems)
	{
		var path = Path.Combine(root, RecorderPath);
		var where = $"{RecorderPath}: {RecorderClass}.{ToolingField}";
		if (!File.Exists(path))
		{
			problems.Add($"{RecorderPath}: missing; {DocPath} reads the files whose requests are tooling from its {ToolingField}");
			return null;
		}
		var options = new CSharpParseOptions(LanguageVersion.Latest).WithPreprocessorSymbols("UNITY_EDITOR");
		var tree = Sources.Parse(Sources.Read(path), options, path);
		var fields = tree.GetRoot().DescendantNodes().OfType<VariableDeclaratorSyntax>()
			.Where(variable => variable.Identifier.ValueText == ToolingField
				&& variable.Parent?.Parent is FieldDeclarationSyntax { Parent: ClassDeclarationSyntax { Identifier.ValueText: RecorderClass } })
			.ToList();
		if (fields.Count != 1)
		{
			problems.Add($"{where}: expected one such field, found {fields.Count}");
			return null;
		}
		IEnumerable<CSharpSyntaxNode>? elements = fields[0].Initializer?.Value switch
		{
			InitializerExpressionSyntax list => list.Expressions,
			ArrayCreationExpressionSyntax { Initializer: { } list } => list.Expressions,
			ImplicitArrayCreationExpressionSyntax creation => creation.Initializer.Expressions,
			CollectionExpressionSyntax collection => collection.Elements.Select(element => element is ExpressionElementSyntax item ? (CSharpSyntaxNode)item.Expression : element),
			_ => null,
		};
		var files = new List<string>();
		foreach (var element in elements ?? [])
		{
			if (element is not LiteralExpressionSyntax literal || !literal.IsKind(SyntaxKind.StringLiteralExpression)
				|| literal.Token.ValueText is not { } file || !file.StartsWith("Assets/", StringComparison.Ordinal) || file.Contains('\\'))
			{
				problems.Add($"{where}: \"{element}\" is not a string literal path from the project folder (Assets/...)");
				return null;
			}
			files.Add(file);
		}
		if (files.Count == 0)
		{
			problems.Add($"{where}: expected an initializer listing at least one file or folder");
			return null;
		}
		return files;
	}

	/// <summary>Whether a file (a path from the project folder) is one of the
	/// tooling files: the rule GameStateRecorder.IsTooling applies to its
	/// callers' files.</summary>
	internal static bool IsTooling(IReadOnlyList<string> tooling, string file)
	{
		return tooling.Any(entry => entry.EndsWith('/') ? file.StartsWith(entry, StringComparison.Ordinal) : file == entry);
	}

	/// <summary>
	/// Every row the PlayMode tests recorded (mode, source, requested,
	/// stored) must be one the static table allows: a game code request that
	/// can run in that mode from the source state and ask for the requested
	/// state (or one whose state is not a constant), and a mode that stores
	/// that state for that request. A row outside it means the generator
	/// missed a path. A row from tooling must be well formed too, but is not
	/// in the table, so its transition is not checked.
	/// </summary>
	internal static void CheckObserved(string root, Table table, List<string> problems)
	{
		var states = table.States.ToDictionary(state => state.Name, state => state.Value, StringComparer.Ordinal);
		var modes = table.Modes.ToDictionary(mode => mode.Name, StringComparer.Ordinal);
		foreach (var relative in ObservedPaths)
		{
			var path = Path.Combine(root, relative);
			if (!File.Exists(path))
			{
				problems.Add($"{relative}: missing; it lists the game state transitions the PlayMode tests saw (empty until they first run)");
				continue;
			}
			var lines = File.ReadAllLines(path);
			for (var i = 0; i < lines.Length; i++)
			{
				var line = lines[i];
				if (line.Length == 0 || line.StartsWith('#'))
				{
					continue;
				}
				var tool = line.StartsWith(ToolPrefix, StringComparison.Ordinal);
				var where = $"{relative}:{i + 1}: \"{line}\"";
				var fields = (tool ? line[ToolPrefix.Length..] : line).Split(' ');
				if (fields.Length != 4)
				{
					problems.Add($"{where}: expected a mode, a source state, a requested state and a stored state");
					continue;
				}
				if (!modes.TryGetValue(fields[0], out var mode))
				{
					problems.Add($"{where}: {fields[0]} is not a game mode (known: {string.Join(", ", modes.Keys)})");
					continue;
				}
				var unknown = fields.Skip(1).Where(name => !states.ContainsKey(name)).ToList();
				if (unknown.Count > 0)
				{
					problems.Add($"{where}: {string.Join(", ", unknown)} is not a LevelManager.GameState member");
					continue;
				}
				if (tool)
				{
					continue;
				}
				int source = states[fields[1]], requested = states[fields[2]], stored = states[fields[3]];
				var asks = table.Requests.Any(request => !request.Tooling
					&& (request.Mode == null || request.Mode == mode.Name)
					&& (request.From & Bit(source)) != 0
					&& (request.Dynamic != null || (request.Requested[source] & Bit(requested)) != 0));
				if (!asks)
				{
					problems.Add($"{where}: no game code request in {mode.Name} asks for {fields[2]} from {fields[1]} in {DocPath}; "
						+ "the generator (tools/namecheck/GameStateTable.cs) missed a path");
				}
				else if ((mode.Stored[requested][source] & Bit(stored)) == 0)
				{
					problems.Add($"{where}: {mode.Name} does not store {fields[3]} when {fields[2]} is requested from {fields[1]} in {DocPath}; "
						+ "the generator (tools/namecheck/GameStateTable.cs) missed a path");
				}
			}
		}
	}

	/// <summary>Which state sections differ, or "the tables" when only the rest does.</summary>
	internal static string Changes(string before, string after)
	{
		var old = Sections(before);
		var now = Sections(after);
		var changed = now.Keys.Where(key => key.Length > 0 && (!old.TryGetValue(key, out var body) || body != now[key]))
			.Concat(old.Keys.Where(key => key.Length > 0 && !now.ContainsKey(key))).Distinct().ToList();
		return changed.Count > 0 ? "states " + string.Join(", ", changed) : "the tables";
	}

	private static Dictionary<string, string> Sections(string page)
	{
		var sections = new Dictionary<string, string>(StringComparer.Ordinal) { [""] = "" };
		var current = "";
		foreach (var line in page.Split('\n'))
		{
			if (line.StartsWith("### `", StringComparison.Ordinal))
			{
				current = line["### `".Length..].Split('`')[0];
			}
			else if (line.StartsWith("## ", StringComparison.Ordinal))
			{
				current = "";
			}
			sections[current] = sections.GetValueOrDefault(current, "") + line + "\n";
		}
		return sections;
	}

	public static bool Write(string root, List<string> problems)
	{
		var text = Generate(root, problems);
		if (text == null || problems.Count > 0)
		{
			return false;
		}
		var path = Path.Combine(root, DocPath);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, text, new UTF8Encoding(false));
		return true;
	}

	internal static string? Generate(string root, List<string> problems)
	{
		var table = Read(root, problems);
		return table == null ? null : Render(table);
	}

	internal static Table? Read(string root, List<string> problems)
	{
		var tooling = ToolingFiles(root, problems);
		if (tooling == null)
		{
			return null;
		}
		var scripts = Path.Combine(root, "Assets", "Scripts");
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var texts = Directory.Exists(scripts)
			? Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
				.Select(file => (File: file, Text: Sources.Read(file))).ToList()
			: [];
		if (texts.Count == 0)
		{
			problems.Add($"{DocPath}: no C# code found under Assets/Scripts");
			return null;
		}
		var trees = texts.Select(file => Sources.Parse(file.Text, options, file.File)).ToList();
		var compilation = CSharpCompilation.Create("GameStateTable",
			trees.Append(CSharpSyntaxTree.ParseText(StyleUnityApi.Source, options, "<StyleUnityApi>")),
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		var analysis = Analysis.Create(root, compilation, trees, tooling, problems);
		if (analysis == null)
		{
			return null;
		}

		// The default compilation has no scripting defines. A request only in
		// another #if branch (the replay harness) is read from a compilation
		// with that branch, without following its callers.
		var requests = analysis.Requests(analysis.Compilation, trees, variant: false);
		var seen = requests.Select(request => request.Key).ToHashSet(StringComparer.Ordinal);
		for (var i = 0; i < trees.Count; i++)
		{
			foreach (var symbols in PhysicsQueryChecks.SymbolSets(texts[i].Text).Where(symbols => symbols.Length > 0))
			{
				var variant = Sources.Parse(texts[i].Text, options.WithPreprocessorSymbols(symbols), texts[i].File);
				var other = analysis.Compilation.ReplaceSyntaxTree(trees[i], variant);
				foreach (var request in analysis.Requests(other, [variant], variant: true).Where(request => seen.Add(request.Key)))
				{
					requests.Add(request);
				}
			}
		}
		var numbered = requests.Select(request => request.Request)
			.GroupBy(request => (request.File, request.Owner))
			.SelectMany(group =>
			{
				var ordered = group.ToList();
				return ordered.Count == 1 ? ordered : ordered.Select((request, index) => request with { Ordinal = index + 1 });
			})
			.OrderBy(request => request.File, StringComparer.Ordinal).ThenBy(request => request.Owner, StringComparer.Ordinal).ThenBy(request => request.Ordinal)
			.ToList();
		return new Table(analysis.StateList, numbered, analysis.Modes, analysis.Receivers(), analysis.Readers());
	}

	/// <summary>The semantic work: one instance per run.</summary>
	private sealed class Analysis
	{
		public required string Root;
		public required CSharpCompilation Compilation;
		public required IReadOnlyList<SyntaxTree> Trees;
		public required IReadOnlyList<string> Tooling;
		public required List<string> Problems;
		public required INamedTypeSymbol StateEnum;
		public required INamedTypeSymbol LevelManager;
		public required IMethodSymbol SetGameState;
		public required IMethodSymbol ModeSetGameState;
		public required INamedTypeSymbol? StateChangedEvent;
		public required INamedTypeSymbol? EventManager;
		public required IReadOnlyList<State> StateList;
		public required ulong All;
		public IReadOnlyList<Mode> Modes = [];
		// The override for each mode type, to tell which mode a request is in.
		private readonly Dictionary<string, Mode> m_modeTypes = new(StringComparer.Ordinal);
		private readonly Dictionary<SyntaxTree, SemanticModel> m_models = new();
		private readonly Dictionary<IMethodSymbol, ulong> m_entries = new(SymbolEqualityComparer.Default);
		private readonly HashSet<IMethodSymbol> m_entering = new(SymbolEqualityComparer.Default);
		private readonly Dictionary<IMethodSymbol, List<IMethodSymbol>> m_overrides = new(SymbolEqualityComparer.Default);
		private readonly Dictionary<IMethodSymbol, (List<IMethodSymbol> Callees, List<(string Effect, string Where)> Effects)> m_bodies = new(SymbolEqualityComparer.Default);
		private Dictionary<string, List<(SyntaxTree Tree, SimpleNameSyntax Name)>>? m_names;

		public static Analysis? Create(string root, CSharpCompilation compilation, IReadOnlyList<SyntaxTree> trees, IReadOnlyList<string> tooling,
			List<string> problems)
		{
			var managers = compilation.GetSymbolsWithName("LevelManager", SymbolFilter.Type).OfType<INamedTypeSymbol>()
				.Where(type => type.GetTypeMembers("GameState").Any(nested => nested.TypeKind == TypeKind.Enum)).ToList();
			if (managers.Count != 1)
			{
				problems.Add($"{DocPath}: expected one LevelManager class with a nested GameState enum, found {managers.Count}");
				return null;
			}
			var manager = managers[0];
			var stateEnum = manager.GetTypeMembers("GameState").Single(nested => nested.TypeKind == TypeKind.Enum);
			var request = manager.GetMembers("SetGameState").OfType<IMethodSymbol>()
				.SingleOrDefault(method => method.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, stateEnum));
			var modes = compilation.GetSymbolsWithName("SetGameState", SymbolFilter.Member).OfType<IMethodSymbol>()
				.Where(method => method.IsAbstract && method.Parameters.Length == 2
					&& method.Parameters.All(parameter => SymbolEqualityComparer.Default.Equals(parameter.Type, stateEnum))
					&& SymbolEqualityComparer.Default.Equals(method.ReturnType, stateEnum)).ToList();
			if (request == null || modes.Count != 1)
			{
				problems.Add($"{DocPath}: expected LevelManager.SetGameState(GameState) and one abstract SetGameState(GameState, GameState) returning GameState in the game mode base class");
				return null;
			}
			var states = stateEnum.GetMembers().OfType<IFieldSymbol>().Where(field => field.HasConstantValue)
				.Select(field => new State(field.Name, Convert.ToInt32(field.ConstantValue))).ToList();
			if (states.Count == 0 || states.Any(state => state.Value is < 0 or > 63) || states.Select(state => state.Value).Distinct().Count() != states.Count)
			{
				problems.Add($"{DocPath}: GameState must have distinct values from 0 to 63 for this table");
				return null;
			}
			var eventManager = compilation.GetSymbolsWithName("EventManager", SymbolFilter.Type).OfType<INamedTypeSymbol>()
				.FirstOrDefault(type => type.GetTypeMembers("OnEvent").Length == 1);
			var changed = compilation.GetSymbolsWithName("GameStateChanged", SymbolFilter.Type).OfType<INamedTypeSymbol>().FirstOrDefault();
			var analysis = new Analysis
			{
				Root = root,
				Compilation = compilation,
				Trees = trees,
				Tooling = tooling,
				Problems = problems,
				StateEnum = stateEnum,
				LevelManager = manager,
				SetGameState = request,
				ModeSetGameState = modes[0],
				StateChangedEvent = changed,
				EventManager = eventManager,
				StateList = states,
				All = states.Aggregate(0UL, (mask, state) => mask | Bit(state.Value)),
			};
			analysis.IndexOverrides();
			analysis.Modes = analysis.ReadModes();
			return analysis;
		}

		public SemanticModel Model(SyntaxTree tree)
		{
			if (!m_models.TryGetValue(tree, out var model))
			{
				m_models[tree] = model = Compilation.GetSemanticModel(tree);
			}
			return model;
		}

		private void IndexOverrides()
		{
			foreach (var type in Compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type).OfType<INamedTypeSymbol>())
			{
				foreach (var method in type.GetMembers().OfType<IMethodSymbol>().Where(method => method.IsOverride))
				{
					for (var overridden = method.OverriddenMethod; overridden != null; overridden = overridden.OverriddenMethod)
					{
						var key = overridden.OriginalDefinition;
						if (!m_overrides.TryGetValue(key, out var list))
						{
							m_overrides[key] = list = [];
						}
						list.Add(method);
					}
				}
			}
		}

		// Modes.

		private List<Mode> ReadModes()
		{
			var modes = new List<Mode>();
			foreach (var method in m_overrides.GetValueOrDefault(ModeSetGameState.OriginalDefinition, [])
				.OrderBy(method => method.ContainingType.Name, StringComparer.Ordinal))
			{
				if (method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not MethodDeclarationSyntax declaration || declaration.Body == null)
				{
					continue;
				}
				var model = Model(declaration.SyntaxTree);
				var requested = method.Parameters[1];
				var cases = new Dictionary<int, IReadOnlyList<Effect>>();
				var storedByValue = new ulong[64][];
				foreach (var state in StateList)
				{
					storedByValue[state.Value] = Enumerable.Repeat(Bit(state.Value), 64).ToArray();
				}
				foreach (var switchStatement in declaration.Body.DescendantNodes().OfType<SwitchStatementSyntax>()
					.Where(statement => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(Strip(statement.Expression)).Symbol, requested)))
				{
					foreach (var section in switchStatement.Sections)
					{
						var labels = section.Labels.OfType<CaseSwitchLabelSyntax>()
							.Select(label => model.GetConstantValue(label.Value)).Where(value => value.HasValue)
							.Select(value => Convert.ToInt32(value.Value)).ToList();
						var effects = section.Statements.SelectMany(statement => statement.DescendantNodesAndSelf().OfType<ExpressionStatementSyntax>())
							.Where(statement => !InLambda(statement, section) && !LocalOnly(statement, model))
							.Select(statement => new Effect(Text(statement.Expression),
								Guards(statement, section, model, out _, out _).Select(guard => guard.Text).Reverse().ToList(),
								Reach(statement, model)))
							.ToList();
						foreach (var label in labels)
						{
							cases[label] = effects;
							foreach (var source in StateList)
							{
								var result = Execute(section.Statements, Bit(label), source.Value, model, requested, out var dynamic);
								storedByValue[label][source.Value] = dynamic ? All : result;
							}
						}
					}
				}
				var mode = new Mode(method.ContainingType.Name, Relative(declaration.SyntaxTree.FilePath), cases,
					Enumerable.Range(0, 64).Select(value => storedByValue[value] ?? new ulong[64]).ToArray());
				m_modeTypes[Key(method.ContainingType)] = mode;
				modes.Add(mode);
			}
			if (modes.Count == 0)
			{
				Problems.Add($"{DocPath}: no game mode overrides SetGameState(GameState, GameState)");
			}
			return modes;
		}

		/// <summary>An assignment or increment of a local that calls nothing:
		/// bookkeeping inside the case, not an effect.</summary>
		private static bool LocalOnly(ExpressionStatementSyntax statement, SemanticModel model)
		{
			var target = statement.Expression switch
			{
				AssignmentExpressionSyntax assignment => assignment.Left,
				PostfixUnaryExpressionSyntax postfix => postfix.Operand,
				PrefixUnaryExpressionSyntax prefix => prefix.Operand,
				_ => null,
			};
			return target != null && model.GetSymbolInfo(target).Symbol is ILocalSymbol or IParameterSymbol
				&& !statement.DescendantNodes().Any(node => node is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax);
		}

		/// <summary>The states the requested-state parameter can hold after
		/// the statements run from source state `source`.</summary>
		private ulong Execute(IEnumerable<StatementSyntax> statements, ulong current, int source, SemanticModel model, IParameterSymbol requested, out bool dynamic)
		{
			dynamic = false;
			foreach (var statement in statements)
			{
				switch (statement)
				{
					case BreakStatementSyntax or ReturnStatementSyntax:
						return current;
					case BlockSyntax block:
						current = Execute(block.Statements, current, source, model, requested, out var blockDynamic);
						dynamic |= blockDynamic;
						break;
					case IfStatementSyntax ifStatement:
						var condition = Bool(ifStatement.Condition, source, model);
						ulong Branch(StatementSyntax? branch, out bool branchDynamic)
						{
							branchDynamic = false;
							return branch == null ? current : Execute([branch], current, source, model, requested, out branchDynamic);
						}
						var trueDynamic = false;
						var falseDynamic = false;
						var whenTrue = condition != Tri.False ? Branch(ifStatement.Statement, out trueDynamic) : 0;
						var whenFalse = condition != Tri.True ? Branch(ifStatement.Else?.Statement, out falseDynamic) : 0;
						dynamic |= trueDynamic || falseDynamic;
						current = whenTrue | whenFalse;
						break;
					case ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment }
						when assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
							&& SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(assignment.Left).Symbol, requested):
						var (states, unknown) = States(assignment.Right, source, model);
						current = states;
						dynamic |= unknown;
						break;
					default:
						if (statement.DescendantNodes().OfType<AssignmentExpressionSyntax>()
							.Any(assignment => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(assignment.Left).Symbol, requested)))
						{
							dynamic = true;
						}
						break;
				}
			}
			return current;
		}

		// Requests.

		public List<(string Key, Request Request)> Requests(Compilation compilation, IEnumerable<SyntaxTree> trees, bool variant)
		{
			var found = new List<(string, Request)>();
			foreach (var tree in trees)
			{
				SemanticModel? model = null;
				foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()
					.Where(call => CalledName(call.Expression) == SetGameState.Name && call.ArgumentList.Arguments.Count == 1))
				{
					model ??= variant ? compilation.GetSemanticModel(tree) : Model(tree);
					if (!IsRequest(call, model))
					{
						continue;
					}
					var file = Relative(tree.FilePath);
					var owner = Owner(model.GetEnclosingSymbol(call.SpanStart));
					var argument = call.ArgumentList.Arguments[0].Expression;
					var site = From(call, model, followCallers: !variant);
					var requested = new ulong[64];
					string? dynamic = null;
					foreach (var source in StateList.Where(source => (site.From & Bit(source.Value)) != 0))
					{
						var (states, unknown) = States(argument, source.Value, model);
						if (unknown)
						{
							dynamic = Text(argument);
							break;
						}
						requested[source.Value] = states;
					}
					var mode = ModeOf(model.GetEnclosingSymbol(call.SpanStart)?.ContainingType);
					var line = call.GetLocation().GetLineSpan().StartLinePosition;
					found.Add(($"{file}:{line.Line}:{line.Character}", new Request(file, owner, Text(argument), site.Guards, site.Basis, site.From,
						requested, dynamic, mode, IsTooling(Tooling, file))));
				}
			}
			return found;
		}

		private bool IsRequest(InvocationExpressionSyntax call, SemanticModel model)
		{
			var info = model.GetSymbolInfo(call);
			var method = info.Symbol as IMethodSymbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] as IMethodSymbol : null);
			return method != null && Same(method.OriginalDefinition, SetGameState);
		}

		private string? ModeOf(INamedTypeSymbol? type)
		{
			for (; type != null; type = type.BaseType)
			{
				if (m_modeTypes.TryGetValue(Key(type), out var mode))
				{
					return mode.Name;
				}
			}
			return null;
		}

		private sealed record Site(ulong From, IReadOnlyList<string> Guards, string? Basis);

		/// <summary>The source states a node can run in: the states its
		/// conditions allow, met with its method's entry states; or, after an
		/// earlier request in the same method, what that request stores.</summary>
		private Site From(SyntaxNode node, SemanticModel model, bool followCallers)
		{
			var guards = Guards(node, null, model, out var callback, out var preceding);
			ulong Allowed(IEnumerable<Guard> some) => some.Aggregate(All, (from, guard) =>
				from & StateList.Where(source => guard.Evaluate(source.Value) != Tri.False).Aggregate(0UL, (mask, source) => mask | Bit(source.Value)));
			var entry = callback || !followCallers ? All : Entry(model.GetEnclosingSymbol(node.SpanStart));
			string? basis = callback ? "in a lambda or local function, which may run later" : null;
			ulong from;
			if (preceding == null)
			{
				from = entry & Allowed(guards);
			}
			else
			{
				// The conditions met after the earlier statement still hold;
				// those met before it describe the state it may have changed.
				var after = guards.Take(preceding.After).ToList();
				var before = guards.Skip(preceding.After).ToList();
				var earlier = preceding.Node as InvocationExpressionSyntax;
				ulong stored = All;
				if (earlier != null)
				{
					var site = From(earlier, model, followCallers);
					stored = 0;
					foreach (var source in StateList.Where(source => (site.From & Bit(source.Value)) != 0))
					{
						var (states, dynamic) = States(earlier.ArgumentList.Arguments[0].Expression, source.Value, model);
						if (dynamic)
						{
							stored = All;
							break;
						}
						foreach (var requested in StateList.Where(state => (states & Bit(state.Value)) != 0))
						{
							stored |= Modes.Aggregate(0UL, (mask, mode) => mask | mode.Stored[requested.Value][source.Value]);
						}
					}
				}
				from = (preceding.Always ? stored : stored | (entry & Allowed(before))) & Allowed(after);
				basis = earlier == null ? "after a `yield`, which may let any state in"
					: preceding.Always ? $"after `{Text(earlier)}` above"
					: $"after a conditional `{Text(earlier)}` above";
			}
			return new Site(from, guards.Select(guard => guard.Text).Reverse().ToList(), basis);
		}

		/// <summary>The states a method can be entered in: those its callers
		/// call it in when code calls it only directly, else every state.</summary>
		private ulong Entry(ISymbol? symbol)
		{
			if (symbol is not IMethodSymbol method || method.MethodKind is MethodKind.AnonymousFunction or MethodKind.LocalFunction)
			{
				return All;
			}
			method = method.OriginalDefinition;
			if (m_entries.TryGetValue(method, out var known))
			{
				return known;
			}
			if (!m_entering.Add(method))
			{
				return All;
			}
			var entry = All;
			if (!method.IsVirtual && !method.IsAbstract && !method.IsOverride && !ImplementsInterface(method)
				&& !(s_unityMessages.Contains(method.Name) || method.Name.StartsWith("On", StringComparison.Ordinal)) && method.MethodKind == MethodKind.Ordinary)
			{
				var calls = new List<(InvocationExpressionSyntax Call, SemanticModel Model)>();
				var other = false;
				foreach (var (tree, name) in Names(method.Name))
				{
					var model = Model(tree);
					var bound = model.GetSymbolInfo(name).Symbol as IMethodSymbol;
					bound = bound?.ReducedFrom ?? bound;
					if (bound == null || !SymbolEqualityComparer.Default.Equals(bound.OriginalDefinition, method))
					{
						continue;
					}
					var callee = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : (ExpressionSyntax)name;
					if (callee.Parent is InvocationExpressionSyntax call && call.Expression == callee)
					{
						calls.Add((call, model));
					}
					else if (name.Parent is not MethodDeclarationSyntax)
					{
						other = true;
					}
				}
				if (calls.Count > 0 && !other)
				{
					entry = calls.Aggregate(0UL, (mask, call) => mask | From(call.Call, call.Model, followCallers: true).From);
				}
			}
			m_entering.Remove(method);
			m_entries[method] = entry;
			return entry;
		}

		private static bool ImplementsInterface(IMethodSymbol method) =>
			method.ContainingType.AllInterfaces.SelectMany(type => type.GetMembers()).Any(member =>
				SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(member), method));

		private IEnumerable<(SyntaxTree Tree, SimpleNameSyntax Name)> Names(string name)
		{
			if (m_names == null)
			{
				m_names = new Dictionary<string, List<(SyntaxTree, SimpleNameSyntax)>>(StringComparer.Ordinal);
				foreach (var tree in Trees)
				{
					foreach (var simple in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
					{
						var key = simple.Identifier.ValueText;
						if (!m_names.TryGetValue(key, out var list))
						{
							m_names[key] = list = [];
						}
						list.Add((tree, simple));
					}
				}
			}
			return m_names.GetValueOrDefault(name, []);
		}

		private sealed record Guard(string Text, Func<int, Tri> Evaluate);

		/// <summary>The conditions a node runs under, innermost first, up to
		/// `stop` or the enclosing member, a lambda or a local function.
		/// `preceding` is the nearest earlier statement in an enclosing block
		/// that yields or requests a state, if any.</summary>
		private sealed record Preceding(SyntaxNode Node, bool Always, int After);

		private List<Guard> Guards(SyntaxNode node, SyntaxNode? stop, SemanticModel model, out bool callback, out Preceding? preceding)
		{
			var guards = new List<Guard>();
			callback = false;
			Preceding? nearest = null;
			void Add(ExpressionSyntax condition, bool holds) => guards.Add(holds
				? new Guard($"`{Text(condition)}`", source => Bool(condition, source, model))
				: new Guard($"not `{Text(condition)}`", source => Not(Bool(condition, source, model))));
			void Scan(SyntaxList<StatementSyntax> statements, SyntaxNode current)
			{
				var index = statements.IndexOf(current as StatementSyntax ?? throw new InvalidOperationException());
				for (var i = index - 1; i >= 0; i--)
				{
					var statement = statements[i];
					if (statement is IfStatementSyntax { Else: null } exit && EndsInJump(exit.Statement))
					{
						// Its body did not run, or the node would not be reached.
						Add(exit.Condition, holds: false);
						continue;
					}
					if (nearest == null)
					{
						var last = statement.DescendantNodesAndSelf(descendIntoChildren: child => child is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
							.Where(child => child is YieldStatementSyntax
								|| child is InvocationExpressionSyntax call && CalledName(call.Expression) == SetGameState.Name && call.ArgumentList.Arguments.Count == 1 && IsRequest(call, model))
							.LastOrDefault();
						if (last != null)
						{
							var always = last is InvocationExpressionSyntax && statement is ExpressionStatementSyntax { Expression: var expression } && expression == last
								|| last is YieldStatementSyntax && statement == last;
							nearest = new Preceding(last, always, guards.Count);
						}
					}
				}
			}
			var current = node;
			for (var parent = node.Parent; parent != null && current != stop; current = parent, parent = parent.Parent)
			{
				if (parent == stop && parent is SwitchSectionSyntax own)
				{
					// The mode's own case: only its early exits.
					Scan(own.Statements, current);
					break;
				}
				if (parent is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
				{
					callback = true;
					break;
				}
				if (parent is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or PropertyDeclarationSyntax)
				{
					break;
				}
				switch (parent)
				{
					case IfStatementSyntax ifStatement when current == ifStatement.Statement:
						Add(ifStatement.Condition, holds: true);
						break;
					case IfStatementSyntax ifStatement when current == ifStatement.Else:
						Add(ifStatement.Condition, holds: false);
						break;
					case ConditionalExpressionSyntax conditional when current == conditional.WhenTrue:
						Add(conditional.Condition, holds: true);
						break;
					case ConditionalExpressionSyntax conditional when current == conditional.WhenFalse:
						Add(conditional.Condition, holds: false);
						break;
					case BinaryExpressionSyntax binary when current == binary.Right && binary.IsKind(SyntaxKind.LogicalAndExpression):
						Add(binary.Left, holds: true);
						break;
					case BinaryExpressionSyntax binary when current == binary.Right && binary.IsKind(SyntaxKind.LogicalOrExpression):
						Add(binary.Left, holds: false);
						break;
					case WhileStatementSyntax loop when current == loop.Statement:
						Add(loop.Condition, holds: true);
						break;
					case ForStatementSyntax { Condition: { } condition } loop when current == loop.Statement:
						Add(condition, holds: true);
						break;
					case CommonForEachStatementSyntax loop when current == loop.Statement:
						guards.Add(new Guard($"for each item of `{Text(loop.Expression)}`", _ => Tri.Unknown));
						break;
					case BlockSyntax block:
						Scan(block.Statements, current);
						break;
					case SwitchSectionSyntax section when section.Parent is SwitchStatementSyntax switchStatement:
						Scan(section.Statements, current);
						guards.Add(SwitchGuard(switchStatement, section, model));
						break;
				}
			}
			preceding = nearest;
			return guards;
		}

		private Guard SwitchGuard(SwitchStatementSyntax switchStatement, SwitchSectionSyntax section, SemanticModel model)
		{
			var values = section.Labels.OfType<CaseSwitchLabelSyntax>().Select(label => label.Value).ToList();
			var isDefault = section.Labels.Any(label => label is DefaultSwitchLabelSyntax);
			var others = switchStatement.Sections.Where(other => other != section)
				.SelectMany(other => other.Labels.OfType<CaseSwitchLabelSyntax>()).Select(label => label.Value).ToList();
			var subject = Text(switchStatement.Expression);
			var text = isDefault
				? $"`{subject}` is none of {string.Join(", ", others.Select(value => $"`{Text(value)}`"))}"
				: $"`{subject}` is {string.Join(" or ", values.Select(value => $"`{Text(value)}`"))}";
			return new Guard(text, source =>
			{
				var current = State(switchStatement.Expression, source, model);
				if (current == null)
				{
					return Tri.Unknown;
				}
				bool Matches(ExpressionSyntax value) => model.GetConstantValue(value) is { HasValue: true } constant && Convert.ToInt32(constant.Value) == current;
				return values.Any(Matches) || (isDefault && !others.Any(Matches)) ? Tri.True : Tri.False;
			});
		}

		private static bool EndsInJump(StatementSyntax statement) => statement switch
		{
			BlockSyntax block => block.Statements.Count > 0 && EndsInJump(block.Statements[^1]),
			ReturnStatementSyntax or BreakStatementSyntax or ContinueStatementSyntax or ThrowStatementSyntax => true,
			YieldStatementSyntax yield => yield.IsKind(SyntaxKind.YieldBreakStatement),
			_ => false,
		};

		// Evaluation, per source state, of conditions and of state-valued expressions.

		private Tri Bool(ExpressionSyntax expression, int source, SemanticModel model)
		{
			switch (expression)
			{
				case ParenthesizedExpressionSyntax parenthesized:
					return Bool(parenthesized.Expression, source, model);
				case PrefixUnaryExpressionSyntax prefix when prefix.IsKind(SyntaxKind.LogicalNotExpression):
					return Not(Bool(prefix.Operand, source, model));
				case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression):
					var left = Bool(binary.Left, source, model);
					return left == Tri.False ? Tri.False : And(left, Bool(binary.Right, source, model));
				case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalOrExpression):
					var first = Bool(binary.Left, source, model);
					return first == Tri.True ? Tri.True : Or(first, Bool(binary.Right, source, model));
				case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression):
					if (!IsState(binary.Left, model) || !IsState(binary.Right, model))
					{
						return Tri.Unknown;
					}
					var (a, aUnknown) = States(binary.Left, source, model);
					var (b, bUnknown) = States(binary.Right, source, model);
					var equal = aUnknown || bUnknown ? Tri.Unknown
						: (a & b) == 0 ? Tri.False
						: BitOperations.PopCount(a) == 1 && a == b ? Tri.True
						: Tri.Unknown;
					return binary.IsKind(SyntaxKind.EqualsExpression) ? equal : Not(equal);
				case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.TrueLiteralExpression):
					return Tri.True;
				case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.FalseLiteralExpression):
					return Tri.False;
				default:
					return Tri.Unknown;
			}
		}

		private bool IsState(ExpressionSyntax expression, SemanticModel model) => Same(model.GetTypeInfo(expression).Type, StateEnum);

		private int? State(ExpressionSyntax expression, int source, SemanticModel model)
		{
			var (states, unknown) = States(expression, source, model);
			return !unknown && BitOperations.PopCount(states) == 1 ? BitOperations.TrailingZeroCount(states) : null;
		}

		/// <summary>The states an expression can have in source state
		/// `source`; Unknown when it is not built from constants, the current
		/// state and locals assigned once from those.</summary>
		private (ulong States, bool Unknown) States(ExpressionSyntax expression, int source, SemanticModel model)
		{
			switch (expression)
			{
				case ParenthesizedExpressionSyntax parenthesized:
					return States(parenthesized.Expression, source, model);
				case CastExpressionSyntax cast:
					return States(cast.Expression, source, model);
				case ConditionalExpressionSyntax conditional:
					var condition = Bool(conditional.Condition, source, model);
					var whenTrue = condition != Tri.False ? States(conditional.WhenTrue, source, model) : (0UL, false);
					var whenFalse = condition != Tri.True ? States(conditional.WhenFalse, source, model) : (0UL, false);
					return (whenTrue.Item1 | whenFalse.Item1, whenTrue.Item2 || whenFalse.Item2);
			}
			if (!IsState(expression, model))
			{
				return (0, true);
			}
			if (model.GetConstantValue(expression) is { HasValue: true } constant)
			{
				return (Bit(Convert.ToInt32(constant.Value)), false);
			}
			var symbol = model.GetSymbolInfo(expression).Symbol;
			if (IsCurrent(symbol))
			{
				return (Bit(source), false);
			}
			if (symbol is ILocalSymbol local && SingleInitializer(local, expression, model) is { } initializer)
			{
				return States(initializer, source, model);
			}
			return (0, true);
		}

		/// <summary>LevelManager's state, or the current-state parameter of a
		/// mode's SetGameState.</summary>
		private bool IsCurrent(ISymbol? symbol) => symbol switch
		{
			IPropertySymbol property => Same(property.ContainingType, LevelManager) && Same(property.Type, StateEnum) && property.Name == "gameState",
			IFieldSymbol field => Same(field.ContainingType, LevelManager) && field.Name == "m_gameState",
			IParameterSymbol parameter => parameter.Ordinal == 0 && parameter.ContainingSymbol is IMethodSymbol method && IsModeOverride(method),
			_ => false,
		};

		private bool IsModeOverride(IMethodSymbol method) =>
			method.IsOverride && method.OverriddenMethod is { } overridden && Same(overridden.OriginalDefinition, ModeSetGameState);

		/// <summary>The initializer of a local that nothing else writes, when
		/// the use is in the same function and no request or yield lies
		/// between the two, so the initializer still sees the same state.</summary>
		private ExpressionSyntax? SingleInitializer(ILocalSymbol local, ExpressionSyntax use, SemanticModel model)
		{
			if (local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not VariableDeclaratorSyntax { Initializer: { } initializer } declarator)
			{
				return null;
			}
			static SyntaxNode? Function(SyntaxNode node) => node.Ancestors().FirstOrDefault(ancestor =>
				ancestor is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
			var body = Function(declarator);
			if (body == null || body != Function(use))
			{
				return null;
			}
			var written = body.DescendantNodes().Any(node => node switch
			{
				AssignmentExpressionSyntax assignment => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(assignment.Left).Symbol, local),
				ArgumentSyntax argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None) && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(argument.Expression).Symbol, local),
				_ => false,
			});
			var between = body.DescendantNodes().Any(node => node.SpanStart > declarator.Span.End && node.Span.End <= use.SpanStart
				&& (node is YieldStatementSyntax || node is InvocationExpressionSyntax call && CalledName(call.Expression) == SetGameState.Name && IsRequest(call, model)));
			return written || between ? null : initializer.Value;
		}

		// What code may reach: a static call graph over the game's source.

		/// <summary>Effects a statement may cause, through every method it can
		/// call (overrides included, calls inside lambdas included), each with
		/// the first method, by name, that causes it directly.</summary>
		private List<string> Reach(SyntaxNode node, SemanticModel model)
		{
			var (callees, effects) = Body(node, model);
			var found = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
			void Note((string Effect, string Where) effect)
			{
				if (!found.TryGetValue(effect.Effect, out var where))
				{
					found[effect.Effect] = where = new SortedSet<string>(StringComparer.Ordinal);
				}
				if (effect.Where.Length > 0)
				{
					where.Add(effect.Where);
				}
			}
			effects.ForEach(Note);
			var visited = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
			var queue = new Queue<IMethodSymbol>(callees);
			while (queue.Count > 0)
			{
				var method = queue.Dequeue();
				if (!visited.Add(method))
				{
					continue;
				}
				var body = Body(method);
				body.Effects.ForEach(Note);
				body.Callees.ForEach(queue.Enqueue);
			}
			return found.Select(pair => pair.Value.Count == 0 ? pair.Key
				: $"{pair.Key} ({string.Join(", ", pair.Value.Take(2).Select(where => $"`{where}`"))}{(pair.Value.Count > 2 ? ", …" : "")})").ToList();
		}

		private (List<IMethodSymbol> Callees, List<(string Effect, string Where)> Effects) Body(IMethodSymbol method)
		{
			method = method.OriginalDefinition;
			if (m_bodies.TryGetValue(method, out var known))
			{
				return known;
			}
			m_bodies[method] = ([], []);
			var callees = new List<IMethodSymbol>();
			var effects = new List<(string, string)>();
			foreach (var reference in method.DeclaringSyntaxReferences)
			{
				var syntax = reference.GetSyntax();
				if (!Compilation.ContainsSyntaxTree(syntax.SyntaxTree))
				{
					continue;
				}
				var (c, e) = Body(syntax, Model(syntax.SyntaxTree));
				callees.AddRange(c);
				var where = $"{method.ContainingType.Name}.{(method.AssociatedSymbol ?? method).Name}";
				effects.AddRange(e.Select(effect => (effect.Effect, where)));
			}
			return m_bodies[method] = (callees, effects);
		}

		private (List<IMethodSymbol> Callees, List<(string Effect, string Where)> Effects) Body(SyntaxNode node, SemanticModel model)
		{
			var callees = new List<IMethodSymbol>();
			var effects = new List<(string Effect, string Where)>();
			void Call(IMethodSymbol? method)
			{
				if (method == null)
				{
					return;
				}
				method = (method.ReducedFrom ?? method).OriginalDefinition;
				if (method.DeclaringSyntaxReferences.Length > 0)
				{
					callees.Add(method);
				}
				callees.AddRange(m_overrides.GetValueOrDefault(method, []));
			}
			foreach (var child in node.DescendantNodesAndSelf())
			{
				switch (child)
				{
					case InvocationExpressionSyntax call:
						var info = model.GetSymbolInfo(call);
						var target = info.Symbol as IMethodSymbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] as IMethodSymbol : null);
						if (target != null && SymbolEqualityComparer.Default.Equals(target.OriginalDefinition, SetGameState))
						{
							effects.Add(("requests a state", ""));
						}
						else if (target != null && EventManager != null && SymbolEqualityComparer.Default.Equals(target.ContainingType, EventManager)
							&& target.Name is "Send" or "SendOnNextUpdate" && target.TypeArguments.Length == 1 && target.TypeArguments[0] is INamedTypeSymbol sent)
						{
							effects.Add(($"sends `{sent.Name}`", ""));
						}
						else if (target is { IsStatic: true } && target.ContainingType.Name == "GameProgress"
							&& (target.Name.StartsWith("Set", StringComparison.Ordinal) || target.Name.StartsWith("Add", StringComparison.Ordinal)
								|| target.Name.StartsWith("Delete", StringComparison.Ordinal) || target.Name.StartsWith("Increase", StringComparison.Ordinal)
								|| target.Name == "Save"))
						{
							effects.Add(("writes `GameProgress`", ""));
						}
						else if (CalledName(call.Expression) == "StartCoroutine")
						{
							effects.Add(("starts a coroutine", ""));
						}
						Call(target);
						break;
					case BaseObjectCreationExpressionSyntax creation:
						Call(model.GetSymbolInfo(creation).Symbol as IMethodSymbol);
						break;
					case MemberAccessExpressionSyntax access when access.Expression is IdentifierNameSyntax { Identifier.ValueText: "Random" } or MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Random", Expression: IdentifierNameSyntax { Identifier.ValueText: "UnityEngine" } }:
						if (model.GetSymbolInfo(access.Expression).Symbol is not INamedTypeSymbol { DeclaringSyntaxReferences.Length: > 0 })
						{
							effects.Add(("calls `UnityEngine.Random`", ""));
						}
						break;
					case AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax left }:
						var name = left.Name.Identifier.ValueText;
						if (name == "timeScale" && left.Expression is IdentifierNameSyntax { Identifier.ValueText: "Time" })
						{
							effects.Add(("sets `Time.timeScale`", ""));
						}
						else if (s_rigidbodyFlags.Contains(name))
						{
							effects.Add(($"sets `{name}`", ""));
						}
						break;
				}
				if (child is (IdentifierNameSyntax or MemberAccessExpressionSyntax) and ExpressionSyntax expression
					&& !(expression.Parent is MemberAccessExpressionSyntax parentAccess && parentAccess.Name == expression)
					&& model.GetSymbolInfo(expression).Symbol is IPropertySymbol { DeclaringSyntaxReferences.Length: > 0 } property)
				{
					var assignment = expression.Parent as AssignmentExpressionSyntax;
					if (assignment == null || assignment.Left != expression)
					{
						Call(property.GetMethod);
					}
					else
					{
						Call(property.SetMethod);
						if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
						{
							Call(property.GetMethod);
						}
					}
				}
			}
			return (callees, effects);
		}

		// Receivers and readers.

		public List<Receiver> Receivers()
		{
			var receivers = new List<Receiver>();
			if (StateChangedEvent == null)
			{
				return receivers;
			}
			foreach (var tree in Trees)
			{
				var model = Model(tree);
				foreach (var method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
					.Where(method => method.Body != null || method.ExpressionBody != null))
				{
					if (model.GetDeclaredSymbol(method) is not { Parameters: [var parameter] } symbol
						|| !SymbolEqualityComparer.Default.Equals(parameter.Type, StateChangedEvent))
					{
						continue;
					}
					receivers.Add(new Receiver($"{symbol.ContainingType.Name}.{symbol.Name}", Relative(tree.FilePath), Mentions(method, model), Reach(method, model)));
				}
			}
			return receivers.OrderBy(receiver => receiver.File, StringComparer.Ordinal).ThenBy(receiver => receiver.Handler, StringComparer.Ordinal).ToList();
		}

		private ulong Mentions(SyntaxNode node, SemanticModel model) =>
			node.DescendantNodes().OfType<ExpressionSyntax>()
				.Where(expression => expression is IdentifierNameSyntax or MemberAccessExpressionSyntax)
				.Where(expression => !(expression.Parent is MemberAccessExpressionSyntax parent && parent.Name == expression))
				.Select(expression => model.GetSymbolInfo(expression).Symbol)
				.OfType<IFieldSymbol>()
				.Where(field => Same(field.ContainingType, StateEnum) && field.HasConstantValue)
				.Aggregate(0UL, (mask, field) => mask | Bit(Convert.ToInt32(field.ConstantValue)));

		/// <summary>Every member, outside the requests, the modes' SetGameState
		/// and the receivers, that names a state or reads LevelManager's.</summary>
		public List<Reader> Readers()
		{
			var readers = new Dictionary<(string Owner, string File), (ulong States, bool Reads)>();
			foreach (var tree in Trees)
			{
				var model = Model(tree);
				var file = Relative(tree.FilePath);
				foreach (var expression in tree.GetRoot().DescendantNodes().OfType<ExpressionSyntax>()
					.Where(expression => expression is IdentifierNameSyntax or MemberAccessExpressionSyntax))
				{
					if (expression.Parent is MemberAccessExpressionSyntax parent && parent.Name == expression)
					{
						continue;
					}
					var symbol = model.GetSymbolInfo(expression).Symbol;
					var named = symbol is IFieldSymbol { HasConstantValue: true } field && Same(field.ContainingType, StateEnum);
					var reads = symbol is IPropertySymbol or IFieldSymbol && IsCurrent(symbol)
						&& !(expression.Parent is AssignmentExpressionSyntax assignment && assignment.Left == expression);
					if (!named && !reads)
					{
						continue;
					}
					var enclosing = model.GetEnclosingSymbol(expression.SpanStart);
					if (enclosing == null || IsExcluded(expression, enclosing, model))
					{
						continue;
					}
					var key = (Owner(enclosing), file);
					var entry = readers.GetValueOrDefault(key);
					readers[key] = (entry.States | (named ? Bit(Convert.ToInt32(((IFieldSymbol)symbol!).ConstantValue)) : 0), entry.Reads || reads);
				}
			}
			return readers.Select(pair => new Reader(pair.Key.Owner, pair.Key.File, pair.Value.States, pair.Value.Reads))
				.OrderBy(reader => reader.File, StringComparer.Ordinal).ThenBy(reader => reader.Owner, StringComparer.Ordinal).ToList();
		}

		private bool IsExcluded(ExpressionSyntax expression, ISymbol enclosing, SemanticModel model)
		{
			for (var symbol = enclosing; symbol != null; symbol = symbol.ContainingSymbol)
			{
				if (symbol is IMethodSymbol method)
				{
					if (IsModeOverride(method) || Same(method.OriginalDefinition, SetGameState)
						|| StateChangedEvent != null && method.Parameters is [var parameter] && Same(parameter.Type, StateChangedEvent))
					{
						return true;
					}
				}
				if (symbol is INamedTypeSymbol type && Same(type, StateEnum))
				{
					return true;
				}
			}
			// The argument of a request is listed with the request.
			return expression.Ancestors().OfType<ArgumentSyntax>().Any(argument =>
				argument.Parent?.Parent is InvocationExpressionSyntax call && CalledName(call.Expression) == SetGameState.Name && IsRequest(call, model));
		}

		private string Relative(string path) => CodeModel.Relative(Root, path);
	}

	// Helpers.

	private static ulong Bit(int value) => 1UL << value;

	/// <summary>The same symbol, also across the compilations of #if branches.</summary>
	private static bool Same(ISymbol? a, ISymbol b) =>
		a != null && (SymbolEqualityComparer.Default.Equals(a, b) || Key(a) == Key(b));

	private static string Key(ISymbol symbol) => symbol.OriginalDefinition.GetDocumentationCommentId() ?? symbol.ToDisplayString();

	private static Tri Not(Tri value) => value switch { Tri.True => Tri.False, Tri.False => Tri.True, _ => Tri.Unknown };

	private static Tri And(Tri a, Tri b) => a == Tri.False || b == Tri.False ? Tri.False : a == Tri.True && b == Tri.True ? Tri.True : Tri.Unknown;

	private static Tri Or(Tri a, Tri b) => a == Tri.True || b == Tri.True ? Tri.True : a == Tri.False && b == Tri.False ? Tri.False : Tri.Unknown;

	private static ExpressionSyntax Strip(ExpressionSyntax expression) => expression is ParenthesizedExpressionSyntax parenthesized ? Strip(parenthesized.Expression) : expression;

	private static bool InLambda(SyntaxNode node, SyntaxNode stop) =>
		node.Ancestors().TakeWhile(ancestor => ancestor != stop).Any(ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);

	private static string? CalledName(ExpressionSyntax expression) => expression switch
	{
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		SimpleNameSyntax name => name.Identifier.ValueText,
		MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
		_ => null,
	};

	/// <summary>One line of code: comments dropped, spacing as Roslyn
	/// normalizes it.</summary>
	private static string Text(SyntaxNode node)
	{
		var bare = node.ReplaceTrivia(node.DescendantTrivia(descendIntoTrivia: true), (_, _) => default).NormalizeWhitespace(eol: "\n");
		return string.Join(" ", bare.ToString().Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0));
	}

	/// <summary>The type and member a node is in, outside any lambda or local function.</summary>
	private static string Owner(ISymbol? symbol)
	{
		while (symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction })
		{
			symbol = symbol.ContainingSymbol;
		}
		return symbol switch
		{
			null => "?",
			INamedTypeSymbol type => type.Name,
			IMethodSymbol { MethodKind: MethodKind.Constructor } method => $"{method.ContainingType.Name} constructor",
			IMethodSymbol { AssociatedSymbol: { } property } method => $"{method.ContainingType.Name}.{property.Name}",
			_ => $"{symbol.ContainingType.Name}.{symbol.Name}",
		};
	}

	// Markdown.

	private static string Link(string file) => $"[{Path.GetFileName(file)}](../../{file})";

	private static string Code(string text) => $"`{text}`";

	private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);

	private static string Nth(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

	private static string Name(Request request) => Code(request.Owner) + (request.Ordinal == 0 ? "" : $" ({Nth(request.Ordinal)})");

	private static IEnumerable<State> In(IReadOnlyList<State> states, ulong mask) => states.Where(state => (mask & Bit(state.Value)) != 0);

	/// <summary>A set of states: "any", "any but …" when few are missing, else the list.</summary>
	internal static string Set(IReadOnlyList<State> states, ulong mask, ulong all)
	{
		if (mask == all)
		{
			return "any";
		}
		var missing = In(states, all & ~mask).ToList();
		var present = In(states, mask).ToList();
		if (present.Count == 0)
		{
			return "none";
		}
		return missing.Count <= 4 && missing.Count < present.Count
			? "any but " + string.Join(", ", missing.Select(state => Code(state.Name)))
			: string.Join(", ", present.Select(state => Code(state.Name)));
	}

	/// <summary>The states a request asks for, as a function of the source state.</summary>
	internal static string Requested(IReadOnlyList<State> states, Request request, ulong all)
	{
		if (request.Dynamic != null)
		{
			return $"{Code(request.Dynamic)} (not a constant)";
		}
		var groups = In(states, request.From).GroupBy(source => request.Requested[source.Value]).ToList();
		string Names(ulong mask) => string.Join(" or ", In(states, mask).Select(state => Code(state.Name)));
		return groups.Count == 1
			? Names(groups[0].Key)
			: string.Join("; ", groups.Select(group => $"{Names(group.Key)} from {Set(states, group.Aggregate(0UL, (mask, source) => mask | Bit(source.Value)), all)}"));
	}

	private static string ModeLetter(Mode mode) => mode.Name[..1];

	internal static string Render(Table table)
	{
		var states = table.States;
		var all = states.Aggregate(0UL, (mask, state) => mask | Bit(state.Value));
		var game = table.Requests.Where(request => !request.Tooling).ToList();
		var tooling = table.Requests.Where(request => request.Tooling).ToList();
		IEnumerable<Mode> ModesOf(Request request) => table.Modes.Where(mode => request.Mode == null || request.Mode == mode.Name);

		// (source, stored) pairs of game code, by mode, and which requests give them.
		var pairs = new Dictionary<(int From, int To), SortedSet<string>>();
		var guardedPairs = new Dictionary<(int From, int To), SortedSet<string>>();
		var anywhere = new SortedDictionary<int, (ulong From, List<string> Requests)>();
		foreach (var request in game.Where(request => request.Dynamic == null))
		{
			foreach (var mode in ModesOf(request))
			{
				foreach (var source in In(states, request.From))
				{
					foreach (var requested in In(states, request.Requested[source.Value]))
					{
						foreach (var stored in In(states, mode.Stored[requested.Value][source.Value]))
						{
							var into = request.From == all ? pairs : guardedPairs;
							foreach (var map in new[] { pairs, into }.Distinct())
							{
								if (!map.TryGetValue((source.Value, stored.Value), out var letters))
								{
									map[(source.Value, stored.Value)] = letters = new SortedSet<string>(StringComparer.Ordinal);
								}
								letters.Add(ModeLetter(mode));
							}
							if (request.From == all)
							{
								var entry = anywhere.TryGetValue(stored.Value, out var found) ? found : (From: 0UL, Requests: new List<string>());
								if (!entry.Requests.Contains(Name(request)))
								{
									entry.Requests.Add(Name(request));
								}
								anywhere[stored.Value] = (entry.From | Bit(source.Value), entry.Requests);
							}
						}
					}
				}
			}
		}
		var requestedStates = game.Where(request => request.Dynamic == null)
			.Aggregate(0UL, (mask, request) => In(states, request.From).Aggregate(mask, (inner, source) => inner | request.Requested[source.Value]));
		var storedStates = pairs.Keys.Aggregate(0UL, (mask, pair) => mask | Bit(pair.To));
		var rewritten = states.Where(state => (requestedStates & Bit(state.Value)) != 0
			&& table.Modes.All(mode => states.All(source => (mode.Stored[state.Value][source.Value] & Bit(state.Value)) == 0))).ToList();
		var dynamic = game.Where(request => request.Dynamic != null).ToList();
		var testedStates = table.Receivers.Aggregate(0UL, (mask, receiver) => mask | receiver.States);
		var readStates = table.Readers.Aggregate(0UL, (mask, reader) => mask | reader.States);
		var unrequested = states.Where(state => (requestedStates & Bit(state.Value)) == 0).ToList();
		var unused = states.Where(state => ((requestedStates | testedStates | readStates) & Bit(state.Value)) == 0
			&& !table.Modes.Any(mode => mode.Cases.ContainsKey(state.Value))).ToList();
		var requesting = table.Receivers.Where(receiver => receiver.Reaches.Any(reach => reach.StartsWith("requests a state", StringComparison.Ordinal))).ToList();

		var text = new StringBuilder();
		void Line(string line = "") => text.Append(line).Append('\n');

		Line("# Level game states");
		Line();
		Line("<!-- Generated by tools/namecheck/GameStateTable.cs. Do not edit: python3 -I tools/check.py fails when this page is stale. -->");
		Line();
		Line("`LevelManager.GameState` is the state machine of a level. Every call of `LevelManager.SetGameState(state)` is a request: "
			+ "LevelManager passes its current state and the requested one to the game mode's `SetGameState(current, requested)`, which runs "
			+ "the requested state's side effects and returns the state to store; LevelManager stores it and only then sends "
			+ "`GameStateChanged(stored, previous)` to the receivers listed below (in connection order, see [events.md](../events.md#gamestatechanged)). "
			+ "No request is refused, and the event is sent even when the state does not change.");
		Line();
		Line($"This page is generated from the code under `Assets/Scripts` (tests under `Assets/Tests` are left out). Regenerate it with `{Regenerate}`; "
			+ "`python3 -I tools/check.py` fails when it is stale. It is a static upper bound, not a record of play:");
		Line();
		Line("- A request's source states are those its conditions allow. Only comparisons of the current state (`LevelManager.gameState`, "
			+ "a mode's current-state parameter, locals assigned once from those) with constants are evaluated; any other condition allows every state. "
			+ "A method that code only calls directly, and that is not virtual, an interface method or a Unity message, is entered in the states "
			+ "its callers call it in; any other method in every state. Methods called by name from data (animation events) are not seen.");
		Line("- After an earlier request in the same method, the source state is what that request stores; after a `yield`, any state.");
		Line("- A mode's stored state follows the assignments to its requested-state parameter; a condition it cannot evaluate keeps both outcomes.");
		Line("- \"May reach\" follows every call the compiler can bind against the Unity stand-ins of the name checker, through every override "
			+ "and into lambdas; calls it cannot bind are not followed, and neither are the Unity messages that `Instantiate`, `AddComponent`, `SetActive` "
			+ "or `Destroy` run (`Awake`, `OnEnable`, `OnDisable`, `OnDestroy`). It lists calls of `UnityEngine.Random`, writes of `Time.timeScale` and rigidbody "
			+ "flags, events sent, `GameProgress` writes, coroutines started and state requests, each with the first two methods, by name, that do it directly.");
		Line("- A request in an `#if` branch the default compilation leaves out is read in a compilation with that branch, without its callers.");
		Line();
		Line("## Summary");
		Line();
		Line($"- {states.Count} states; {game.Count} requests in game code in {game.Select(request => request.File).Distinct().Count()} files; "
			+ $"{tooling.Count} in Editor, replay and capture tooling in {tooling.Select(request => request.File).Distinct().Count()} files.");
		Line($"- Game modes: {string.Join(", ", table.Modes.Select(mode => $"{Code(mode.Name)} ({ModeLetter(mode)}, {Link(mode.File)})"))}.");
		Line($"- States no game code requests ({unrequested.Count}): {(unrequested.Count == 0 ? "none" : string.Join(", ", unrequested.Select(state => Code(state.Name))))}.");
		Line($"- Requested states no mode ever stores ({rewritten.Count}): {(rewritten.Count == 0 ? "none" : string.Join(", ", rewritten.Select(state => Code(state.Name))))}.");
		Line($"- States nothing requests, handles, tests or reads ({unused.Count}): {(unused.Count == 0 ? "none" : string.Join(", ", unused.Select(state => Code(state.Name))))}.");
		Line($"- Requests in game code whose state is not a constant ({dynamic.Count}): {(dynamic.Count == 0 ? "none" : string.Join(", ", dynamic.Select(request => $"{Name(request)} ({Code(request.Dynamic!)})")))}.");
		Line($"- `GameStateChanged` receivers that may request a state themselves ({requesting.Count}): {(requesting.Count == 0 ? "none" : string.Join(", ", requesting.Select(receiver => Code(receiver.Handler))))}.");
		Line();
		Line("## Transitions");
		Line();
		Line("What game code's requests with a constant state allow; requests whose state is not a constant are left out (see the summary).");
		Line();
		Line("Requests that no condition on the state restricts (UI events, the pig leaving the level, teardown) can store these states from any source state:");
		Line();
		Line("| Stored state | From | Requests |");
		Line("|---|---|---|");
		foreach (var (stored, entry) in anywhere)
		{
			Line($"| {Code(states.Single(state => state.Value == stored).Name)} | {Set(states, entry.From, all)} | {string.Join(", ", entry.Requests)} |");
		}
		Line();
		Line("The other requests, source state (rows) to stored state (columns, by value), "
			+ $"per mode ({string.Join(", ", table.Modes.Select(mode => $"{ModeLetter(mode)}: {Code(mode.Name)}"))}):");
		Line();
		Line("| From \\ to | " + string.Join(" | ", states.Select(state => state.Value.ToString())) + " |");
		Line("|---|" + string.Concat(states.Select(_ => ":-:|")));
		foreach (var source in states.Where(source => states.Any(target => guardedPairs.ContainsKey((source.Value, target.Value)))))
		{
			Line($"| {source.Value} {Code(source.Name)} | " + string.Join(" | ", states.Select(target =>
				guardedPairs.TryGetValue((source.Value, target.Value), out var letters) ? string.Concat(letters) : "")) + " |");
		}
		Line();
		Line("## States");
		foreach (var state in states)
		{
			Line();
			Line($"### {Code(state.Name)} ({state.Value})");
			Line();
			var asking = game.Where(request => request.Dynamic == null && In(states, request.From).Any(source => (request.Requested[source.Value] & Bit(state.Value)) != 0)).ToList();
			if (asking.Count == 0)
			{
				Line("Requested by: no game code with a constant state.");
			}
			else
			{
				Line("Requested by:");
				Line();
				Line("| Request | File | Mode | From | Conditions |");
				Line("|---|---|---|---|---|");
				foreach (var request in asking)
				{
					var from = In(states, request.From).Where(source => (request.Requested[source.Value] & Bit(state.Value)) != 0)
						.Aggregate(0UL, (mask, source) => mask | Bit(source.Value));
					var conditions = string.Join("; ", request.Guards.Append(request.Basis).OfType<string>());
					Line($"| {Name(request)} | {Link(request.File)} | {request.Mode ?? "any"} | {Set(states, from, all)} | {Cell(conditions.Length == 0 ? "none" : conditions)} |");
				}
			}
			foreach (var mode in table.Modes)
			{
				var stored = states.Select(source => (Source: source, Stored: mode.Stored[state.Value][source.Value])).ToList();
				if (stored.Any(entry => entry.Stored != Bit(state.Value)))
				{
					Line();
					Line($"{Code(mode.Name)} stores it as: " + string.Join("; ", stored.GroupBy(entry => entry.Stored)
						.Select(group => $"{string.Join(" or ", In(states, group.Key).Select(target => Code(target.Name)))} from {Set(states, group.Aggregate(0UL, (mask, entry) => mask | Bit(entry.Source.Value)), all)}")) + ".");
				}
			}
			foreach (var mode in table.Modes)
			{
				Line();
				if (!mode.Cases.TryGetValue(state.Value, out var effects))
				{
					Line($"{Code(mode.Name)} runs nothing for it.");
					continue;
				}
				Line($"{Code(mode.Name)} runs, in order:");
				Line();
				if (effects.Count == 0)
				{
					Line("- nothing");
				}
				foreach (var effect in effects)
				{
					var guards = effect.Guards.Count == 0 ? "" : $" — if {string.Join(", ", effect.Guards)}";
					var reaches = effect.Reaches.Count == 0 ? "" : $" — may reach: {string.Join("; ", effect.Reaches)}";
					Line($"- {Code(effect.Statement)}{guards}{reaches}");
				}
			}
			var receivers = table.Receivers.Where(receiver => (receiver.States & Bit(state.Value)) != 0).ToList();
			Line();
			Line($"`GameStateChanged` receivers that name it: {(receivers.Count == 0 ? "none" : string.Join(", ", receivers.Select(receiver => Code(receiver.Handler))))}.");
			var readers = table.Readers.Where(reader => (reader.States & Bit(state.Value)) != 0).ToList();
			Line();
			Line($"Other code that names it: {(readers.Count == 0 ? "none" : string.Join(", ", readers.Select(reader => Code(reader.Owner))))}.");
		}
		Line();
		Line("## Requests whose state is not a constant");
		Line();
		if (dynamic.Count == 0)
		{
			Line("None.");
		}
		else
		{
			Line("| Request | File | State | From | Conditions |");
			Line("|---|---|---|---|---|");
			foreach (var request in dynamic)
			{
				var conditions = string.Join("; ", request.Guards.Append(request.Basis).OfType<string>());
				Line($"| {Name(request)} | {Link(request.File)} | {Code(request.Dynamic!)} | {Set(states, request.From, all)} | {Cell(conditions.Length == 0 ? "none" : conditions)} |");
			}
		}
		Line();
		Line("## `GameStateChanged` receivers");
		Line();
		Line("| Receiver | File | States it names | May reach |");
		Line("|---|---|---|---|");
		foreach (var receiver in table.Receivers)
		{
			Line($"| {Code(receiver.Handler)} | {Link(receiver.File)} | {(receiver.States == 0 ? "none" : string.Join(", ", In(states, receiver.States).Select(state => Code(state.Name))))} "
				+ $"| {Cell(receiver.Reaches.Count == 0 ? "nothing listed" : string.Join("; ", receiver.Reaches))} |");
		}
		Line();
		Line("## Other code that reads the state or names a state");
		Line();
		Line("| Member | File | Reads `gameState` | States it names |");
		Line("|---|---|---|---|");
		foreach (var reader in table.Readers)
		{
			Line($"| {Code(reader.Owner)} | {Link(reader.File)} | {(reader.ReadsState ? "yes" : "")} | {(reader.States == 0 ? "" : string.Join(", ", In(states, reader.States).Select(state => Code(state.Name))))} |");
		}
		Line();
		Line("## Requests from tooling");
		Line();
		Line("Editor test drivers, the replay harness and the desktop screenshot tool. They are not in the transition table.");
		Line();
		Line("| Request | File | State | From | Conditions |");
		Line("|---|---|---|---|---|");
		foreach (var request in tooling)
		{
			var conditions = string.Join("; ", request.Guards.Append(request.Basis).OfType<string>());
			Line($"| {Name(request)} | {Link(request.File)} | {Cell(Requested(states, request, all))} | {Set(states, request.From, all)} | {Cell(conditions.Length == 0 ? "none" : conditions)} |");
		}
		return text.ToString();
	}
}
