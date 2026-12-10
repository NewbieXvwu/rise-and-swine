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
/// with corlib only (game classes bind, Unity's are error types), once as the
/// player build sees it and once with UNITY_EDITOR. Reported for the classes
/// declared in first-party game code (GameCode) that derive from
/// MonoBehaviour or ScriptableObject; a method declared `override` is the
/// base's own method and is not reported, nor is one that calls the base's
/// (`base.LateUpdate()`), as decompiled parts do with `new`. The cases left on purpose are in
/// known-hidden-messages.txt, by `Type.Method` without the namespace; an
/// entry that is no longer found is a problem too, so the list only shrinks.
/// </summary>
internal static class HiddenMessages
{
	public const string KnownPath = "tools/namecheck/known-hidden-messages.txt";

	private static readonly HashSet<string> UnityRoots = new(StringComparer.Ordinal) { "MonoBehaviour", "ScriptableObject" };

	// The messages Unity sends to a MonoBehaviour or a ScriptableObject by name.
	private static readonly HashSet<string> Messages = new(StringComparer.Ordinal)
	{
		"Awake", "Start", "Update", "FixedUpdate", "LateUpdate", "OnEnable", "OnDisable", "OnDestroy",
		"OnValidate", "Reset", "OnGUI", "OnApplicationFocus", "OnApplicationPause", "OnApplicationQuit",
		"OnBecameVisible", "OnBecameInvisible", "OnWillRenderObject", "OnRenderObject", "OnPreCull",
		"OnPreRender", "OnPostRender", "OnRenderImage", "OnDrawGizmos", "OnDrawGizmosSelected",
		"OnCollisionEnter", "OnCollisionStay", "OnCollisionExit", "OnCollisionEnter2D", "OnCollisionStay2D", "OnCollisionExit2D",
		"OnTriggerEnter", "OnTriggerStay", "OnTriggerExit", "OnTriggerEnter2D", "OnTriggerStay2D", "OnTriggerExit2D",
		"OnControllerColliderHit", "OnJointBreak", "OnJointBreak2D", "OnParticleCollision", "OnParticleTrigger",
		"OnParticleSystemStopped", "OnMouseDown", "OnMouseDrag", "OnMouseEnter", "OnMouseExit", "OnMouseOver",
		"OnMouseUp", "OnMouseUpAsButton", "OnTransformChildrenChanged", "OnTransformParentChanged",
		"OnBeforeTransformParentChanged", "OnRectTransformDimensionsChange", "OnCanvasGroupChanged",
		"OnDidApplyAnimationProperties", "OnAnimatorIK", "OnAnimatorMove", "OnAudioFilterRead",
	};

	public static void Run(string root, List<string> problems)
	{
		var known = LoadKnown(root, problems);
		var firstParty = GameCode.Files(root, problems)
			.Select(file => CodeModel.Relative(root, file))
			.ToHashSet(StringComparer.Ordinal);
		var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
		foreach (var symbols in new[] { Array.Empty<string>(), new[] { "UNITY_EDITOR" } })
		{
			Collect(root, symbols, firstParty, found, problems);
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

	private static Dictionary<string, string> LoadKnown(string root, List<string> problems)
	{
		var known = new Dictionary<string, string>(StringComparer.Ordinal);
		var path = Path.Combine(root, KnownPath);
		if (!File.Exists(path))
		{
			problems.Add($"{KnownPath}: missing");
			return known;
		}
		foreach (var raw in File.ReadLines(path))
		{
			var line = raw.Trim();
			if (line.Length == 0 || line.StartsWith('#'))
			{
				continue;
			}
			var key = line.Split('\t')[0];
			if (!known.TryAdd(key, line))
			{
				problems.Add($"{KnownPath}: {key} is listed twice");
			}
		}
		return known;
	}

	private static void Collect(string root, string[] symbols, HashSet<string> firstParty,
		SortedDictionary<string, string> found, List<string> problems)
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
		var compilation = CSharpCompilation.Create("HiddenMessagesCheck", trees,
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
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
				if (!Messages.Contains(name) || method.Modifiers.Any(SyntaxKind.OverrideKeyword) || method.Modifiers.Any(SyntaxKind.StaticKeyword)
					|| method.Parent is not ClassDeclarationSyntax declaration
					|| semantic.GetDeclaredSymbol(declaration) is not INamedTypeSymbol type || !IsUnityObject(type))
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
				found.TryAdd(key, $"{relative}:{line}: {key} hides {ModelName(hidden.ContainingType)}.{name}, and Unity calls only the most derived "
					+ $"message method, so the base's never runs; make the base method protected virtual and this one protected override calling it "
					+ $"(or list it in {KnownPath} with the reason)");
			}
		}
	}

	/// <summary>Whether the class derives from MonoBehaviour or ScriptableObject,
	/// which bind as error types without Unity's assemblies.</summary>
	private static bool IsUnityObject(INamedTypeSymbol type)
	{
		for (var current = type.BaseType; current != null; current = current.BaseType)
		{
			if (current.TypeKind == TypeKind.Error || current.Locations.All(location => !location.IsInSource))
			{
				return UnityRoots.Contains(current.Name);
			}
		}
		return false;
	}

	/// <summary>The nearest base class method of that name, or null: any access
	/// and any parameters, because Unity looks a message up by its name.</summary>
	private static IMethodSymbol? HiddenBase(INamedTypeSymbol type, string name)
	{
		for (var current = type.BaseType; current != null && current.TypeKind != TypeKind.Error; current = current.BaseType)
		{
			var method = current.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(m => !m.IsStatic && m.MethodKind == MethodKind.Ordinary);
			if (method != null)
			{
				return method;
			}
		}
		return null;
	}

	/// <summary>Whether the method calls the base's method of its name
	/// (`base.LateUpdate()`): the base's work still runs, as in FanPropeller.</summary>
	private static bool CallsBase(MethodDeclarationSyntax method, string name) =>
		method.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call =>
			call.Expression is MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax } access && access.Name.Identifier.ValueText == name);

	private static string ModelName(INamedTypeSymbol type) =>
		type.ContainingType != null ? ModelName(type.ContainingType) + "+" + type.Name : type.Name;
}
