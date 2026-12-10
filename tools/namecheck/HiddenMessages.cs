using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// A Unity message method (Awake, OnDestroy, Update, ...) that hides a base
/// class's method of the same name. Unity finds a message by its name on the
/// object's class, walking up to the first class that declares it, and calls
/// that one method: a derived `void OnDestroy()` silently replaces a base
/// class's `OnDestroy`, whatever their access, so the base's cleanup (an
/// unsubscribe) never runs. ScrapButton hid SoftCurrencyButton's this way and
/// leaked its PlayerChangedEvent handler. Declare the base method
/// `protected virtual` and the derived one `protected override`, calling the
/// base, instead.
///
/// Read with Roslyn over a compilation of everything under Assets/Scripts
/// with corlib and the Unity stubs of StyleUnityApi (game classes and the
/// Unity classes the stubs declare bind; others are error types), once as the
/// player build sees it and once with UNITY_EDITOR. Covered: the classes
/// declared in the first-party scripts of the game's assemblies and of
/// GameCode.OtherAssemblies (the modding API, the mod loader, the messages)
/// that derive, through any number of first-party or stubbed Unity classes,
/// from UnityEngine.Object; the method names are UnityMessages.Names. A base
/// class Unity declares is not searched for the hidden method: the stubs only
/// model what the game calls. A class whose base chain reaches a type neither
/// declares is a problem when it would hide a method, since the check cannot
/// tell whether Unity sends it messages; add the type to StyleUnityApi.
///
/// Not reported: a method declared `override`, which is the base's own; one
/// that calls the base's (`base.LateUpdate()`), as decompiled parts do with
/// `new`. That test is syntactic: a call anywhere in the body counts, even
/// one that only some paths reach, and a call in code the build's defines
/// leave out (`#if`) does not, so a method that calls the base only with
/// UNITY_EDITOR is reported as the player sees it. The cases left on purpose
/// are in known-hidden-messages.txt, one `Namespace.Type.Method<TAB>reason`
/// per line; an entry that is no longer found is a problem too, so the list
/// only shrinks.
/// </summary>
internal static class HiddenMessages
{
	public const string KnownPath = "tools/namecheck/known-hidden-messages.txt";

	private const string StubPath = "<StyleUnityApi>";

	public static void Run(string root, List<string> problems)
	{
		var known = LoadKnown(root, problems);
		var firstParty = GameCode.Files(root, problems, includeOtherAssemblies: true)
			.Select(file => CodeModel.Relative(root, file))
			.ToHashSet(StringComparer.Ordinal);
		var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
		foreach (var symbols in new[] { Array.Empty<string>(), new[] { "UNITY_EDITOR" } })
		{
			Collect(root, symbols, firstParty, found);
		}
		foreach (var (key, message) in found)
		{
			if (!known.Remove(key))
			{
				problems.Add(message);
			}
		}
		// Without the game code in scope nothing is found; GameCode.CheckScope
		// says why, and every entry would only repeat it as stale.
		if (!firstParty.Any(path => Path.GetFileName(path) == GameCode.AnchorFile))
		{
			return;
		}
		foreach (var key in known.Keys)
		{
			problems.Add($"{KnownPath}: {key} no longer hides a base class's message method; remove it from the list");
		}
	}

	/// <summary>The listed methods by key. A line is a key
	/// (`Namespace.Type.Method`, nested types joined by +), a tab and a
	/// reason; anything else is a problem and lists nothing.</summary>
	private static Dictionary<string, string> LoadKnown(string root, List<string> problems)
	{
		var known = new Dictionary<string, string>(StringComparer.Ordinal);
		var path = Path.Combine(root, KnownPath);
		if (!File.Exists(path))
		{
			problems.Add($"{KnownPath}: missing");
			return known;
		}
		var number = 0;
		foreach (var line in File.ReadLines(path))
		{
			number++;
			if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
			{
				continue;
			}
			var fields = line.Split('\t');
			var key = fields[0];
			var dot = key.LastIndexOf('.');
			if (fields.Length != 2 || fields[1].Trim().Length == 0 || dot <= 0 || key.Any(char.IsWhiteSpace)
				|| !UnityMessages.Names.Contains(key[(dot + 1)..]))
			{
				problems.Add($"{KnownPath}:{number}: expected `Namespace.Type.Method<TAB>reason` with a Unity message method and a reason, got '{line}'");
				continue;
			}
			if (!known.TryAdd(key, fields[1]))
			{
				problems.Add($"{KnownPath}:{number}: {key} is listed twice");
			}
		}
		return known;
	}

	private static void Collect(string root, string[] symbols, HashSet<string> firstParty, SortedDictionary<string, string> found)
	{
		var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);
		var scripts = Path.Combine(root, "Assets", "Scripts");
		if (!Directory.Exists(scripts))
		{
			return;
		}
		var trees = Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
			.OrderBy(path => path, StringComparer.Ordinal)
			.Select(path => Sources.Parse(Sources.Read(path), options, path))
			.ToList();
		var compilation = CSharpCompilation.Create("HiddenMessagesCheck",
			trees.Append(CSharpSyntaxTree.ParseText(StyleUnityApi.Source, options, StubPath)),
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		var unityObject = compilation.GetTypeByMetadataName("UnityEngine.Object")!;
		foreach (var tree in trees)
		{
			var relative = CodeModel.Relative(root, tree.FilePath);
			if (!firstParty.Contains(relative))
			{
				continue;
			}
			var semantic = compilation.GetSemanticModel(tree);
			foreach (var method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
			{
				var name = method.Identifier.ValueText;
				if (!UnityMessages.Names.Contains(name) || method.Modifiers.Any(SyntaxKind.OverrideKeyword) || method.Modifiers.Any(SyntaxKind.StaticKeyword)
					|| method.Parent is not ClassDeclarationSyntax declaration
					|| semantic.GetDeclaredSymbol(declaration) is not INamedTypeSymbol type)
				{
					continue;
				}
				var hidden = HiddenBase(type, name);
				if (hidden == null || CallsBase(method, name))
				{
					continue;
				}
				var key = $"{ModelName(type)}.{name}";
				var line = method.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
				switch (UnityObject(type, unityObject, out var unresolved))
				{
					case true:
						found.TryAdd(key, $"{relative}:{line}: {key} hides {ModelName(hidden.ContainingType)}.{name}, and Unity calls only the most derived "
							+ $"message method, so the base's never runs; make the base method protected virtual and this one protected override calling it "
							+ $"(or list it in {KnownPath} with the reason)");
						break;
					case null:
						found.TryAdd(key, $"{relative}:{line}: {key} hides {ModelName(hidden.ContainingType)}.{name}, but whether Unity sends it messages is "
							+ $"unknown: its base {unresolved} is not a first-party class nor one StyleUnityApi.cs declares; add the type there");
						break;
				}
			}
		}
	}

	/// <summary>Whether the class derives from UnityEngine.Object through
	/// first-party classes and the Unity classes StyleUnityApi declares; null,
	/// with the first base neither declares, when that cannot be told.</summary>
	private static bool? UnityObject(INamedTypeSymbol type, INamedTypeSymbol unityObject, out string? unresolved)
	{
		unresolved = null;
		for (var current = type.BaseType; current != null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, unityObject))
			{
				return true;
			}
			if (current.TypeKind == TypeKind.Error)
			{
				unresolved = current.ToDisplayString();
				return null;
			}
		}
		return false;
	}

	/// <summary>The nearest method of that name on a base class declared
	/// under Assets/Scripts, or null: any access and any parameters, because
	/// Unity looks a message up by its name.</summary>
	private static IMethodSymbol? HiddenBase(INamedTypeSymbol type, string name)
	{
		for (var current = type.BaseType; current != null && current.Locations.Any(IsScript); current = current.BaseType)
		{
			var method = current.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(m => !m.IsStatic && m.MethodKind == MethodKind.Ordinary);
			if (method != null)
			{
				return method;
			}
		}
		return null;
	}

	private static bool IsScript(Location location) => location.IsInSource && location.SourceTree?.FilePath != StubPath;

	/// <summary>Whether the method calls the base's method of its name
	/// (`base.LateUpdate()`): the base's work still runs, as in FanPropeller.
	/// Syntactic, as the class summary says: inactive `#if` code is trivia and
	/// not searched.</summary>
	private static bool CallsBase(MethodDeclarationSyntax method, string name) =>
		method.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call =>
			call.Expression is MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax } access && access.Name.Identifier.ValueText == name);

	/// <summary>namecheck's type naming: Namespace.Outer+Inner.</summary>
	private static string ModelName(INamedTypeSymbol type) =>
		type.ContainingType != null ? ModelName(type.ContainingType) + "+" + type.Name
		: type.ContainingNamespace.IsGlobalNamespace ? type.Name : type.ContainingNamespace.ToDisplayString() + "." + type.Name;
}
