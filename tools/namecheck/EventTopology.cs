using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace NameCheck;

/// <summary>
/// docs/events.md: for every event type of the game's EventManager, the code
/// that sends it and the handlers connected to it. "Go to definition" stops at
/// the bus, so the page is the way to follow control flow through it; the
/// check fails when the page no longer matches the code.
///
/// Calls are bound with Roslyn (the scripts, corlib and the Unity stand-ins of
/// StyleUnityApi), so type arguments are inferred and method groups, lambdas
/// and `new OnEvent&lt;T&gt;(...)` resolve as the compiler resolves them. A
/// generic method that passes its own type parameter on to Send, Connect or
/// Disconnect (EventManager.SendOnNextUpdate, a test helper) is a wrapper:
/// its call sites are listed with the type argument they give it, and the
/// calls inside it are not. Every #if branch is read, for the calls and
/// for the event types it declares.
/// </summary>
internal static class EventTopology
{
	internal const string DocPath = "docs/events.md";
	internal const string Regenerate = "python3 -I tools/check.py --write-events-doc";

	internal enum Kind { Send, Connect, Disconnect }

	internal sealed record Place(string File, int Line);

	/// <summary>A connected handler: what to call it, where it is defined, and
	/// what a Disconnect must name to remove it (the method of a method group,
	/// else the variable or the lambda itself).</summary>
	internal sealed record Handler(string Text, Place? Definition, string Identity);

	/// <summary>A call that sends, connects or disconnects one event type.
	/// Owner is the type and member the call is in; Member that member's name.
	/// Ordinal numbers the calls of one kind and event type in one member of
	/// one file, in source order, from 1; it is 0 when there is only one. The
	/// page names a call by file, owner and ordinal, never by line, so it only
	/// changes when the topology does. OwnerType is, for a Connect with an
	/// owner (`Connect(owner, handler)`, which ends when the owner is
	/// destroyed), the type of the owner it passes; null for one without.</summary>
	internal sealed record Site(Kind Kind, string Event, string Owner, string Member, Place Place, int Column, string? Via, Handler? Handler, string? OwnerType = null, int Ordinal = 0)
	{
		/// <summary>In a TestSupport folder: Editor test helpers, which the
		/// game never runs.</summary>
		public bool Test => Place.File.Split('/').Contains("TestSupport");
	}

	internal sealed record EventType(string Key, string Name, string Namespace, Place? Declaration)
	{
		public string Subsystem => Namespace.StartsWith("RiseAndSwine.", StringComparison.Ordinal)
			? Namespace["RiseAndSwine.".Length..].Split('.')[0]
			: Namespace.Length == 0 ? "Global namespace" : Namespace;
	}

	/// <summary>Wrappers: each helper's name, and whether code calls it (a
	/// helper may also be called through reflection).</summary>
	internal sealed record Topology(List<EventType> Events, List<Site> Sites, List<(string Name, bool Called)> Wrappers);

	private static readonly SymbolDisplayFormat s_nameFormat = new(
		typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
		genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters);

	/// <summary>Fails when docs/events.md is not what the code generates.</summary>
	public static void Check(string root, List<string> problems)
	{
		var text = Generate(root, problems);
		if (text == null)
		{
			return;
		}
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

	/// <summary>Which event sections differ between two versions of the page,
	/// or "the summary" when only the rest does.</summary>
	internal static string Changes(string before, string after)
	{
		var old = Sections(before);
		var now = Sections(after);
		var changes = new List<string>();
		var changed = now.Keys.Where(key => key.Length > 0 && old.TryGetValue(key, out var body) && body != now[key]).ToList();
		var added = now.Keys.Where(key => key.Length > 0 && !old.ContainsKey(key)).ToList();
		var removed = old.Keys.Where(key => key.Length > 0 && !now.ContainsKey(key)).ToList();
		if (changed.Count > 0)
		{
			changes.Add("changed: " + string.Join(", ", changed));
		}
		if (added.Count > 0)
		{
			changes.Add("new: " + string.Join(", ", added));
		}
		if (removed.Count > 0)
		{
			changes.Add("gone: " + string.Join(", ", removed));
		}
		return changes.Count > 0 ? "events " + string.Join("; ", changes) : "the summary";
	}

	/// <summary>The page's event sections by event name; "" holds the rest.</summary>
	private static Dictionary<string, string> Sections(string page)
	{
		var sections = new Dictionary<string, string>(StringComparer.Ordinal) { [""] = "" };
		var current = "";
		foreach (var line in page.Split('\n'))
		{
			if (line.StartsWith("### `", StringComparison.Ordinal))
			{
				current = line["### ".Length..].Trim('`');
			}
			else if (line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("### ", StringComparison.Ordinal))
			{
				current = "";
			}
			sections[current] = sections.GetValueOrDefault(current, "") + line + "\n";
		}
		return sections;
	}

	/// <summary>Writes docs/events.md; false with the problems when the code cannot be read.</summary>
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
		var topology = Read(root, problems);
		return topology == null ? null : Render(topology);
	}

	internal static Topology? Read(string root, List<string> problems)
	{
		// Parsed as CodeModel parses them, so the trees it made are reused.
		var scripts = Path.Combine(root, "Assets", "Scripts");
		var options = new CSharpParseOptions(LanguageVersion.Latest);
		var trees = Directory.Exists(scripts)
			? Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
				.Select(file => Sources.Parse(Sources.Read(file), options, file)).ToList()
			: [];
		if (trees.Count == 0)
		{
			problems.Add($"{DocPath}: no C# code found under Assets/Scripts");
			return null;
		}
		var compilation = CSharpCompilation.Create("EventTopology",
			trees.Append(CSharpSyntaxTree.ParseText(StyleUnityApi.Source, options, "<StyleUnityApi>")),
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		var managers = compilation.GetSymbolsWithName("EventManager", SymbolFilter.Type).OfType<INamedTypeSymbol>()
			.Where(type => type.GetTypeMembers("Event").Length == 1 && type.GetTypeMembers("OnEvent").Length == 1)
			.ToList();
		if (managers.Count != 1)
		{
			problems.Add($"{DocPath}: expected one EventManager class with nested Event and OnEvent types, found {managers.Count}");
			return null;
		}
		var manager = managers[0];
		var eventInterface = manager.GetTypeMembers("Event")[0];
		var onEventKey = Key(manager.GetTypeMembers("OnEvent")[0]);

		// Method → what it does with which of its type arguments, and for a
		// wrapper that connects with an owner, the owner's type. Wrappers are
		// added below; the three bus methods are not listed as wrappers.
		var bus = new Dictionary<string, List<(Kind Kind, int Ordinal, string? OwnerType)>>(StringComparer.Ordinal);
		var busNames = new HashSet<string>(StringComparer.Ordinal);
		var busMethods = new HashSet<string>(StringComparer.Ordinal);
		foreach (var kind in Enum.GetValues<Kind>())
		{
			// Every overload: Connect also takes an owner.
			var methods = manager.GetMembers(kind.ToString()).OfType<IMethodSymbol>().Where(m => m.TypeParameters.Length == 1).ToList();
			if (methods.Count == 0)
			{
				problems.Add($"{DocPath}: EventManager has no generic {kind} method");
				return null;
			}
			foreach (var method in methods)
			{
				bus[Key(method)] = [(kind, 0, null)];
				busNames.Add(method.Name);
				busMethods.Add(Key(method));
			}
		}
		var wrappers = new Dictionary<string, string>(StringComparer.Ordinal);

		// Every call in every #if branch; the trees of a branch other than the
		// default one are bound in a compilation that has them instead.
		var calls = new List<(Func<SemanticModel> Semantic, InvocationExpressionSyntax Call, string Name)>();
		// Types that only another branch declares (an editor-only test event):
		// their calls are read, so their declarations are too.
		var branchTypes = new List<(Func<SemanticModel> Semantic, BaseTypeDeclarationSyntax Declaration)>();
		foreach (var tree in trees)
		{
			var text = tree.GetText().ToString();
			foreach (var symbols in PhysicsQueryChecks.SymbolSets(text))
			{
				var variant = symbols.Length == 0 ? tree
					: Sources.Parse(text, options.WithPreprocessorSymbols(symbols), tree.FilePath);
				SemanticModel? semantic = null;
				SemanticModel Semantic() => semantic ??= (variant == tree ? compilation : compilation.ReplaceSyntaxTree(tree, variant)).GetSemanticModel(variant);
				foreach (var call in variant.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
				{
					if (CalledName(call.Expression) is { } name)
					{
						calls.Add((Semantic, call, name));
					}
				}
				if (variant != tree)
				{
					// Only a base list can make a type an event.
					branchTypes.AddRange(variant.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
						.Where(declaration => declaration.BaseList != null)
						.Select(declaration => (Semantic: (Func<SemanticModel>)Semantic, Declaration: declaration)));
				}
			}
		}

		var bound = new Dictionary<InvocationExpressionSyntax, IMethodSymbol?>();
		IMethodSymbol? Bind((Func<SemanticModel> Semantic, InvocationExpressionSyntax Call, string Name) call)
		{
			if (!bound.TryGetValue(call.Call, out var method))
			{
				var info = call.Semantic().GetSymbolInfo(call.Call);
				method = info.Symbol as IMethodSymbol;
				// Without the whole engine a lambda argument can fail to bind
				// (a Unity operator the stand-ins lack) while the type
				// arguments are already inferred: the one candidate is the call.
				var candidates = info.CandidateSymbols.OfType<IMethodSymbol>().Select(m => m.GetConstructedReducedFrom() ?? m)
					.Where(m => bus.ContainsKey(Key(m))).ToList();
				// The same for overloads of one bus method (Connect with and
				// without an owner), told apart by how many arguments they
				// take: an editor-only owner type declared in another file is
				// an error type in an #if branch's compilation.
				var arity = call.Call.ArgumentList.Arguments.Count;
				var matching = candidates.Count == 1 ? candidates : candidates.Where(m => m.Parameters.Length == arity).ToList();
				if (method == null && matching.Count == 1 && !matching[0].TypeArguments.Any(type =>
					type.TypeKind == TypeKind.Error || type is ITypeParameterSymbol parameter && SymbolEqualityComparer.Default.Equals(parameter.DeclaringMethod, matching[0].OriginalDefinition)))
				{
					method = matching[0];
				}
				method = method?.GetConstructedReducedFrom() ?? method;
				if (method == null && candidates.Count > 0)
				{
					problems.Add($"{Describe(root, call.Call)}: cannot bind this call to {call.Name}; the event topology does not know its event type");
				}
				bound[call.Call] = method;
			}
			return method;
		}

		// A generic method that hands its own type parameter to a bus method
		// or a wrapper is a wrapper too, until no new one turns up.
		for (var changed = true; changed;)
		{
			changed = false;
			foreach (var call in calls.Where(call => busNames.Contains(call.Name)))
			{
				if (Bind(call) is not { } method || !bus.TryGetValue(Key(method), out var uses))
				{
					continue;
				}
				foreach (var (kind, ordinal, ownerType) in uses.ToList())
				{
					if (method.TypeArguments[ordinal] is ITypeParameterSymbol { DeclaringMethod: { } declaring } parameter)
					{
						var use = (kind, parameter.Ordinal, kind == Kind.Connect && busMethods.Contains(Key(method.OriginalDefinition))
							? OwnerType(call.Call, method, onEventKey, call.Semantic())
							: ownerType);
						var wrapper = declaring.OriginalDefinition;
						var wrapperKey = Key(wrapper);
						if (!bus.TryGetValue(wrapperKey, out var wrapped))
						{
							bus[wrapperKey] = wrapped = [];
							busNames.Add(wrapper.Name);
							wrappers[wrapperKey] = $"{TypeName(wrapper.ContainingType)}.{wrapper.Name}";
						}
						if (!wrapped.Contains(use))
						{
							wrapped.Add(use);
							changed = true;
						}
					}
				}
			}
		}

		var sites = new Dictionary<string, Site>(StringComparer.Ordinal);
		var calledWrappers = new HashSet<string>(StringComparer.Ordinal);
		foreach (var call in calls.Where(call => busNames.Contains(call.Name)))
		{
			if (Bind(call) is not { } method || !bus.TryGetValue(Key(method), out var uses))
			{
				continue;
			}
			var semantic = call.Semantic();
			var definition = method.OriginalDefinition;
			var via = busMethods.Contains(Key(definition)) ? null : $"{TypeName(definition.ContainingType)}.{definition.Name}";
			var (owner, member) = Owner(semantic.GetEnclosingSymbol(call.Call.SpanStart));
			var place = PlaceOf(root, call.Call.GetLocation());
			var column = call.Call.GetLocation().GetLineSpan().StartLinePosition.Character + 1;
			foreach (var (kind, ordinal, wrappedOwnerType) in uses)
			{
				var type = method.TypeArguments[ordinal];
				if (type is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method })
				{
					// Inside a wrapper: listed where the wrapper is called.
					continue;
				}
				if (type is ITypeParameterSymbol || type.TypeKind == TypeKind.Error)
				{
					problems.Add($"{place.File}:{place.Line}: cannot tell which event type this {call.Name} call uses ({type.ToDisplayString()})");
					continue;
				}
				Handler? handler = null;
				if (kind != Kind.Send)
				{
					var argument = (semantic.GetOperation(call.Call) as IInvocationOperation)?.Arguments
						.FirstOrDefault(argument => argument.Parameter?.Type is INamedTypeSymbol parameterType && Key(parameterType.OriginalDefinition) == onEventKey)?.Value
						?? HandlerArgument(call.Call, method, onEventKey, semantic);
					handler = argument != null
						? DescribeHandler(root, argument, semantic, nested: false)
						: new Handler($"handler inside {via}", SourcePlace(root, definition.Locations.FirstOrDefault()),
							$"{Key(definition)}@{place.File}:{place.Line}:{column}");
				}
				var ownerType = kind != Kind.Connect ? null
					: via == null ? OwnerType(call.Call, method, onEventKey, semantic)
					: wrappedOwnerType;
				var site = new Site(kind, Key(type), owner, member, place, column, via, handler, ownerType);
				sites.TryAdd($"{kind}|{site.Event}|{place.File}:{place.Line}:{column}|{via}|{handler?.Identity}", site);
			}
			if (via != null)
			{
				calledWrappers.Add(Key(definition));
			}
		}

		var events = new Dictionary<string, EventType>(StringComparer.Ordinal);
		foreach (var type in compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type).OfType<INamedTypeSymbol>()
			.Where(type => type.AllInterfaces.Contains(eventInterface, SymbolEqualityComparer.Default)))
		{
			events[Key(type)] = new EventType(Key(type), TypeName(type), Namespace(type), SourcePlace(root, type.Locations.FirstOrDefault()));
		}
		var eventKey = Key(eventInterface);
		foreach (var (semantic, declaration) in branchTypes)
		{
			// Bound in the branch's own compilation, whose symbols are not the
			// default one's: compared by name.
			if (semantic().GetDeclaredSymbol(declaration) is INamedTypeSymbol type && !events.ContainsKey(Key(type))
				&& type.AllInterfaces.Any(candidate => Key(candidate) == eventKey))
			{
				events[Key(type)] = new EventType(Key(type), TypeName(type), Namespace(type), SourcePlace(root, type.Locations.FirstOrDefault()));
			}
		}
		foreach (var site in sites.Values.Where(site => !events.ContainsKey(site.Event)))
		{
			// Sent or connected with a type the code does not declare as an
			// event (the Event interface itself); listed anyway.
			var type = compilation.GetTypeByMetadataName(site.Event.Replace("global::", "", StringComparison.Ordinal));
			events[site.Event] = new EventType(site.Event, type != null ? TypeName(type) : site.Event, type != null ? Namespace(type) : "", null);
		}
		var numbered = sites.Values
			.GroupBy(site => (site.Kind, site.Event, site.Owner, site.Place.File))
			.SelectMany(group =>
			{
				var ordered = group.OrderBy(site => site.Place.Line).ThenBy(site => site.Column).ThenBy(site => site.Handler?.Text, StringComparer.Ordinal).ToList();
				return ordered.Count == 1 ? ordered : ordered.Select((site, index) => site with { Ordinal = index + 1 });
			})
			.ToList();
		return new Topology(events.Values.ToList(), numbered,
			wrappers.Select(wrapper => (wrapper.Value, calledWrappers.Contains(wrapper.Key))).OrderBy(wrapper => wrapper.Value, StringComparer.Ordinal).ToList());
	}

	// The handler argument of a call that only bound by its candidate (an
	// owner of an error type): no invocation operation, so found by its
	// parameter's name or position.
	private static IOperation? HandlerArgument(InvocationExpressionSyntax call, IMethodSymbol method, string onEventKey, SemanticModel semantic)
	{
		var parameter = method.Parameters.FirstOrDefault(parameter => IsHandler(parameter, onEventKey));
		return parameter != null && Argument(call, parameter) is { } argument ? semantic.GetOperation(argument) : null;
	}

	/// <summary>The type of the owner a call to a bus Connect passes: the
	/// argument of its parameter that is not the handler, typed as written
	/// (`this` is the type it is in), before its conversion to the parameter's
	/// type. Null for the Connect that takes no owner. An owner of a type only
	/// another file's #if branch declares is an error type that still has
	/// its name; one with no type at all (`null`) is shown as written.</summary>
	private static string? OwnerType(InvocationExpressionSyntax call, IMethodSymbol method, string onEventKey, SemanticModel semantic)
	{
		var parameter = method.Parameters.FirstOrDefault(parameter => !IsHandler(parameter, onEventKey));
		if (parameter == null)
		{
			return null;
		}
		var argument = Argument(call, parameter);
		return argument == null ? "?" : semantic.GetTypeInfo(argument).Type is { } type ? TypeName(type) : argument.ToString();
	}

	private static bool IsHandler(IParameterSymbol parameter, string onEventKey) =>
		parameter.Type is INamedTypeSymbol type && Key(type.OriginalDefinition) == onEventKey;

	/// <summary>The argument a call gives a parameter, by its name or position.</summary>
	private static ExpressionSyntax? Argument(InvocationExpressionSyntax call, IParameterSymbol parameter)
	{
		var arguments = call.ArgumentList.Arguments;
		var argument = arguments.FirstOrDefault(argument => argument.NameColon?.Name.Identifier.ValueText == parameter.Name)
			?? (parameter.Ordinal < arguments.Count && arguments[parameter.Ordinal].NameColon == null ? arguments[parameter.Ordinal] : null);
		return argument?.Expression;
	}

	private static Handler DescribeHandler(string root, IOperation value, SemanticModel semantic, bool nested)
	{
		switch (value)
		{
			case IConversionOperation conversion:
				return DescribeHandler(root, conversion.Operand, semantic, nested);
			case IDelegateCreationOperation creation:
				return DescribeHandler(root, creation.Target, semantic, nested);
			case IMethodReferenceOperation reference:
				var method = reference.Method.OriginalDefinition;
				return new Handler($"{TypeName(method.ContainingType)}.{method.Name}", SourcePlace(root, method.Locations.FirstOrDefault()), Key(method));
			case IAnonymousFunctionOperation lambda:
				var place = PlaceOf(root, lambda.Syntax.GetLocation());
				return new Handler("lambda", place, $"lambda@{place.File}:{place.Line}:{lambda.Syntax.SpanStart}");
		}
		var variable = value switch
		{
			IFieldReferenceOperation field => (ISymbol)field.Field,
			ILocalReferenceOperation local => local.Local,
			IPropertyReferenceOperation property => property.Property,
			IParameterReferenceOperation parameter => parameter.Parameter,
			_ => null,
		};
		if (variable == null)
		{
			var place = PlaceOf(root, value.Syntax.GetLocation());
			return new Handler(value.Syntax.ToString(), place, $"expression@{place.File}:{place.Line}:{value.Syntax.SpanStart}");
		}
		var declaration = SourcePlace(root, variable.Locations.FirstOrDefault());
		var identity = $"{variable.Kind}:{variable.Name}@{declaration?.File}:{declaration?.Line}";
		// A variable that holds a method group is that method's handler: a
		// Disconnect with the method group removes it, and the other way round.
		var initializer = nested ? null : variable.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax()).Select(syntax => syntax switch
		{
			VariableDeclaratorSyntax declarator => (SyntaxNode?)declarator.Initializer,
			PropertyDeclarationSyntax property => property.Initializer,
			_ => null,
		}).FirstOrDefault(syntax => syntax != null);
		if (initializer != null && semantic.Compilation.GetSemanticModel(initializer.SyntaxTree).GetOperation(initializer) is ISymbolInitializerOperation held)
		{
			var inner = DescribeHandler(root, held.Value, semantic, nested: true);
			return new Handler($"{variable.Name} = {inner.Text}", inner.Definition, inner.Identity.StartsWith("M:", StringComparison.Ordinal) ? inner.Identity : identity);
		}
		return new Handler(variable.Name, declaration, identity);
	}

	private static string? CalledName(ExpressionSyntax expression) => expression switch
	{
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		SimpleNameSyntax name => name.Identifier.ValueText,
		MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
		_ => null,
	};

	/// <summary>The type and member a call is in, outside any lambda or local function.</summary>
	private static (string Owner, string Member) Owner(ISymbol? symbol)
	{
		while (symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction })
		{
			symbol = symbol.ContainingSymbol;
		}
		if (symbol == null)
		{
			return ("?", "?");
		}
		if (symbol is INamedTypeSymbol type)
		{
			return (TypeName(type), "");
		}
		var member = symbol switch
		{
			IMethodSymbol { MethodKind: MethodKind.Constructor } => "constructor",
			IMethodSymbol { MethodKind: MethodKind.StaticConstructor } => "static constructor",
			IMethodSymbol { AssociatedSymbol: { } property } => property.Name,
			_ => symbol.Name,
		};
		return (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor }
			? $"{TypeName(symbol.ContainingType)} {member}"
			: $"{TypeName(symbol.ContainingType)}.{member}", member);
	}

	private static string Key(ISymbol symbol) => symbol switch
	{
		ITypeSymbol type => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
		_ => symbol.OriginalDefinition.GetDocumentationCommentId() ?? symbol.ToDisplayString(),
	};

	private static string TypeName(ITypeSymbol type) => type.ToDisplayString(s_nameFormat);

	private static string Namespace(ITypeSymbol type) =>
		type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : "";

	private static Place? SourcePlace(string root, Location? location) =>
		location is { IsInSource: true } ? PlaceOf(root, location) : null;

	private static Place PlaceOf(string root, Location location)
	{
		var span = location.GetLineSpan();
		return new Place(CodeModel.Relative(root, span.Path), span.StartLinePosition.Line + 1);
	}

	private static string Describe(string root, SyntaxNode node)
	{
		var place = PlaceOf(root, node.GetLocation());
		return $"{place.File}:{place.Line}";
	}

	// Markdown.

	private static string Link(Place place) => $"[{Path.GetFileName(place.File)}](../{place.File})";

	/// <summary>The owner of a call, with its ordinal when its member has several.</summary>
	private static string Caller(Site site) => Code(site.Owner) + (site.Ordinal == 0 ? "" : $" ({Nth(site.Ordinal)})");

	private static string Nth(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

	private static string Code(string text) => $"`{text}`";

	/// <summary>The anchor GitHub gives a heading.</summary>
	private static string Anchor(string heading) =>
		new string(heading.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_').ToArray()).Replace(' ', '-');

	private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

	private static string ConnectedIn(string member) => member is "Awake" or "OnEnable" or "Start" ? member : "elsewhere";

	internal static string Render(Topology topology)
	{
		var events = topology.Events
			.OrderBy(e => e.Subsystem, StringComparer.Ordinal)
			.ThenBy(e => e.Name, StringComparer.Ordinal)
			.ThenBy(e => e.Key, StringComparer.Ordinal)
			.ToList();
		// Two event types of the same name in different namespaces get their
		// namespace in the heading, so every heading (and anchor) is unique.
		var ambiguous = events.GroupBy(e => e.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
		string Heading(EventType e) => ambiguous.Contains(e.Name) && e.Namespace.Length > 0 ? $"{e.Namespace}.{e.Name}" : e.Name;
		string EventLink(EventType e) => $"[{Code(Heading(e))}](#{Anchor(Heading(e))})";

		var byEvent = topology.Sites.ToLookup(site => site.Event);
		static IEnumerable<Site> Ordered(IEnumerable<Site> sites) => sites
			.OrderBy(site => site.Place.File, StringComparer.Ordinal)
			.ThenBy(site => site.Owner, StringComparer.Ordinal)
			.ThenBy(site => site.Ordinal)
			.ThenBy(site => site.Via, StringComparer.Ordinal)
			.ThenBy(site => site.Handler?.Text, StringComparer.Ordinal);
		List<Site> Disconnects(Site connect) => byEvent[connect.Event]
			.Where(site => site.Kind == Kind.Disconnect && site.Handler!.Identity == connect.Handler!.Identity)
			.ToList();

		var sends = topology.Sites.Count(site => site.Kind == Kind.Send);
		var connects = topology.Sites.Where(site => site.Kind == Kind.Connect).ToList();
		var disconnects = topology.Sites.Where(site => site.Kind == Kind.Disconnect).ToList();
		// TestSupport probes connect and disconnect on purpose in odd ways
		// (some the bus rejects at run time); the summary is about the game.
		var unmatched = events.SelectMany(e => Ordered(byEvent[e.Key].Where(site => site.Kind == Kind.Connect && !site.Test && Disconnects(site).Count == 0)).Select(site => (e, site))).ToList();
		var leaks = unmatched.Where(leak => leak.site.OwnerType == null).ToList();
		var owned = unmatched.Where(leak => leak.site.OwnerType != null).ToList();
		var orphans = events.SelectMany(e => Ordered(byEvent[e.Key].Where(site => site.Kind == Kind.Disconnect && !site.Test
			&& !byEvent[e.Key].Any(other => other.Kind == Kind.Connect && other.Handler!.Identity == site.Handler!.Identity))).Select(site => (e, site))).ToList();
		var unsent = events.Where(e => !byEvent[e.Key].Any(site => site.Kind == Kind.Send && !site.Test)).ToList();
		var unheard = events.Where(e => !byEvent[e.Key].Any(site => site.Kind == Kind.Connect && !site.Test)).ToList();

		var text = new StringBuilder();
		void Line(string line = "") => text.Append(line).Append('\n');

		Line("# Event topology");
		Line();
		Line("<!-- Generated by tools/namecheck/EventTopology.cs. Do not edit: python3 -I tools/check.py fails when this page is stale. -->");
		Line();
		Line("`EventManager` (`Assets/Scripts/Game/Core/EventManager.cs`) is the game's typed event bus: `EventManager.Send(data)` calls, "
			+ "in connection order, every handler that `EventManager.Connect` added for the type of `data`. \"Go to definition\" stops at the bus, "
			+ "so this page lists, for each event type, the code that sends it and the handlers connected to it.");
		Line();
		Line($"It is generated from the code under `Assets/Scripts` (every `#if` branch; tests under `Assets/Tests` are left out). "
			+ $"Regenerate it with `{Regenerate}`; `python3 -I tools/check.py` fails when it is stale.");
		Line();
		Line("A call through a generic helper that hands its type argument on to the bus is listed where the helper is called, "
			+ "with the helper's name. A receiver's matching `Disconnect` is one for the same event type that names the same method "
			+ "(directly or through a variable that holds it), or the same variable when that holds a lambda. "
			+ "\"Owner\" is the type of the owner a `Connect(owner, handler)` passes (`this` is the type the call is in): "
			+ "that subscription ends when the owner is destroyed. "
			+ "\"Connected in\" is `Awake`, `OnEnable` or `Start` when the `Connect` call is in one of those methods, else `elsewhere`. "
			+ "A call is named by its file and the member it is in, with \"(2nd)\" and so on when that member makes several such calls "
			+ "for the same event type, and never by line, so the page only changes when the topology does.");
		Line();
		Line("## Summary");
		Line();
		Line($"- {Count(events.Count, "event type")}, {Count(sends, "send site")}, {Count(connects.Count, "connect site")} "
			+ $"({connects.Count(site => site.OwnerType != null)} with an owner), {Count(disconnects.Count, "disconnect site")}.");
		Line($"- Helpers that pass their type argument on to the bus: {(topology.Wrappers.Count == 0 ? "none" : string.Join(", ", topology.Wrappers.Select(wrapper => Code(wrapper.Name))))}.");
		var uncalled = topology.Wrappers.Where(wrapper => !wrapper.Called).ToList();
		if (uncalled.Count > 0)
		{
			Line($"- Helpers no code calls, so their events are not listed below (they may be called through reflection): {string.Join(", ", uncalled.Select(wrapper => Code(wrapper.Name)))}.");
		}
		Line($"- Event types nothing outside `TestSupport` sends ({unsent.Count}): {(unsent.Count == 0 ? "none" : string.Join(", ", unsent.Select(EventLink)))}.");
		Line($"- Event types nothing outside `TestSupport` receives ({unheard.Count}): {(unheard.Count == 0 ? "none" : string.Join(", ", unheard.Select(EventLink)))}.");
		Line();
		Line("An event type with no sender or no receiver may be dead code. A receiver connected without an owner and with no matching "
			+ "`Disconnect` stays connected after its object is destroyed, unless it lives as long as the game does; check each one before "
			+ "you rely on it. One connected with an owner ends when the owner is destroyed, so it is listed apart. "
			+ "Calls in `TestSupport` are left out of these lists; they are in the event sections below.");
		Line();
		Line($"### Receivers with no owner and no matching Disconnect ({leaks.Count})");
		Line();
		if (leaks.Count == 0)
		{
			Line("None.");
		}
		else
		{
			Line("| Event | Handler | Connected by |");
			Line("|---|---|---|");
			foreach (var (e, site) in leaks)
			{
				Line($"| {EventLink(e)} | {HandlerCell(site.Handler!)} | {Caller(site)} ({Link(site.Place)}) |");
			}
		}
		Line();
		Line($"### Receivers that end with their owner and have no matching Disconnect ({owned.Count})");
		Line();
		if (owned.Count == 0)
		{
			Line("None.");
		}
		else
		{
			Line("| Event | Handler | Owner | Connected by |");
			Line("|---|---|---|---|");
			foreach (var (e, site) in owned)
			{
				Line($"| {EventLink(e)} | {HandlerCell(site.Handler!)} | {Code(site.OwnerType!)} | {Caller(site)} ({Link(site.Place)}) |");
			}
		}
		if (orphans.Count > 0)
		{
			Line();
			Line($"### Disconnects with no matching Connect ({orphans.Count})");
			Line();
			Line("| Event | Handler | Disconnected by |");
			Line("|---|---|---|");
			foreach (var (e, site) in orphans)
			{
				Line($"| {EventLink(e)} | {HandlerCell(site.Handler!)} | {Caller(site)} ({Link(site.Place)}) |");
			}
		}

		foreach (var subsystem in events.GroupBy(e => e.Subsystem))
		{
			Line();
			Line($"## {subsystem.Key}");
			foreach (var e in subsystem)
			{
				Line();
				Line($"### {Code(Heading(e))}");
				Line();
				Line(e.Declaration != null
					? $"Declared in {Link(e.Declaration)}{(e.Namespace.Length > 0 ? $" (`{e.Namespace}`)" : "")}."
					: "Not declared as an `EventManager.Event` type in `Assets/Scripts`.");
				Line();
				var senders = Ordered(byEvent[e.Key].Where(site => site.Kind == Kind.Send)).ToList();
				if (senders.Count == 0)
				{
					Line("Sent by: nothing.");
				}
				else
				{
					Line("Sent by:");
					Line();
					Line("| Sender | File |");
					Line("|---|---|");
					foreach (var site in senders)
					{
						Line($"| {Caller(site)}{(site.Via != null ? $" via {Code(site.Via)}" : "")} | {Link(site.Place)} |");
					}
				}
				Line();
				var receivers = Ordered(byEvent[e.Key].Where(site => site.Kind == Kind.Connect)).ToList();
				if (receivers.Count == 0)
				{
					Line("Received by: nothing.");
					continue;
				}
				Line("Received by:");
				Line();
				Line("| Handler | Connected by | Owner | Connected in | Disconnected by |");
				Line("|---|---|---|---|---|");
				foreach (var site in receivers)
				{
					var matched = Ordered(Disconnects(site)).Select(d => $"{Caller(d)} ({Link(d.Place)})").Distinct().ToList();
					var disconnected = matched.Count > 0 ? string.Join(", ", matched)
						: site.OwnerType != null ? "none; ends with its owner"
						: "**no Disconnect**";
					Line($"| {HandlerCell(site.Handler!)} | {Caller(site)}{(site.Via != null ? $" via {Code(site.Via)}" : "")} ({Link(site.Place)}) "
						+ $"| {(site.OwnerType != null ? Code(site.OwnerType) : "none")} | {ConnectedIn(site.Member)} | {disconnected} |");
				}
			}
		}
		return text.ToString();
	}

	private static string HandlerCell(Handler handler) =>
		handler.Definition != null ? $"{Code(handler.Text)} ({Link(handler.Definition)})" : Code(handler.Text);
}
