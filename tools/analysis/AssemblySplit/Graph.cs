using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NamespacePass;

namespace AssemblySplit;

// The type-level dependency graph between the planned assemblies, from the
// semantic model of Assembly-CSharp in every configuration.
//
// A name in a file of group A that binds to a type, or to a member of a type,
// declared in group B is a direct use of B. The types in that member's
// signature, and the type of every expression, are uses too (the compiler
// needs their assembly to bind the call, CS0012), marked as signature uses.
// Inactive #if branches of all three configurations are not seen; the
// namespace pass already refuses any mention of a first-party type there.
internal static class Graph
{
	public sealed record Use(string From, string To, string File, int Line, string FromType, string ToType, string Symbol, bool Direct, bool Internal);

	public static int Run(Workspace workspace, Groups groups, IReadOnlyDictionary<string, string> texts, bool detail)
	{
		var uses = new Dictionary<(string File, int Line, string ToType, string Symbol), (Use Use, SortedSet<string> Configurations)>();
		var packages = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
		var spans = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
		var files = new Dictionary<string, string>(StringComparer.Ordinal);
		var referencePaths = new Dictionary<string, string>(StringComparer.Ordinal);
		if (workspace.Projects.All(p => p.Name != "Assembly-CSharp"))
			throw new InvalidDataException("Unity compiles no Assembly-CSharp: the split is done, and the compiler now enforces the graph");
		foreach (var configuration in workspace.Configurations)
		{
			var compilations = workspace.Compile(configuration, texts);
			if (!compilations.TryGetValue("Assembly-CSharp", out var compilation))
				continue;
			foreach (var reference in compilation.References.OfType<PortableExecutableReference>())
			{
				if (reference.FilePath is { } path)
					referencePaths.TryAdd(AssemblyName(path), path);
			}
			foreach (var tree in compilation.SyntaxTrees)
			{
				var path = Relative(workspace.Root, tree.FilePath);
				var from = groups.Of(path);
				files[path] = from;
				var model = compilation.GetSemanticModel(tree);
				foreach (var node in tree.GetRoot().DescendantNodes())
				{
					if (node is not (ExpressionSyntax or ConstructorInitializerSyntax))
						continue;
					var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
					var fromType = TopType(node);
					void Add(ITypeSymbol? type, ISymbol via, bool direct)
					{
						foreach (var target in Expand(type))
						{
							var to = GroupOf(target, workspace.Root, groups, spans);
							if (to == null)
							{
								if (!packages.TryGetValue(from, out var set))
									packages[from] = set = new SortedSet<string>(StringComparer.Ordinal);
								// The compiler also needs the assemblies of its base
								// types and interfaces (TMP_Text derives from
								// UnityEngine.UI's MaskableGraphic; CS0012).
								for (var t = (ITypeSymbol?)target; t != null; t = t.BaseType)
									set.Add(t.ContainingAssembly?.Name ?? "?");
								foreach (var face in target.AllInterfaces)
									set.Add(face.ContainingAssembly?.Name ?? "?");
								continue;
							}
							if (to == from)
								continue;
							var symbol = via is ITypeSymbol ? "" : via.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
							var key = (path, line, target.ToDisplayString(), symbol);
							var use = new Use(from, to, path, line, fromType, target.ToDisplayString(), symbol, direct,
								direct && IsInternal(via is ITypeSymbol ? target : via));
							if (uses.TryGetValue(key, out var found))
							{
								found.Configurations.Add(configuration.Name);
								if (use.Direct && !found.Use.Direct)
									uses[key] = (use, found.Configurations);
							}
							else
								uses[key] = (use, new SortedSet<string>(StringComparer.Ordinal) { configuration.Name });
						}
					}
					var info = model.GetSymbolInfo(node);
					var symbols = info.Symbol != null ? new[] { info.Symbol } : info.CandidateSymbols.ToArray();
					foreach (var bound in symbols)
					{
						var symbol = bound is IAliasSymbol alias ? alias.Target : bound;
						switch (symbol)
						{
							case ITypeSymbol type:
								Add(type, type, true);
								break;
							case IMethodSymbol method:
								method = method.ReducedFrom ?? method;
								Add(method.ContainingType, method, true);
								Add(method.ReturnType, method, false);
								foreach (var parameter in method.Parameters)
									Add(parameter.Type, method, false);
								foreach (var argument in method.TypeArguments)
									Add(argument, method, false);
								break;
							case IPropertySymbol property:
								Add(property.ContainingType, property, true);
								Add(property.Type, property, false);
								foreach (var parameter in property.Parameters)
									Add(parameter.Type, property, false);
								break;
							case IFieldSymbol field:
								Add(field.ContainingType, field, true);
								Add(field.Type, field, false);
								break;
							case IEventSymbol @event:
								Add(@event.ContainingType, @event, true);
								Add(@event.Type, @event, false);
								break;
						}
					}
					if (node is ExpressionSyntax expression)
					{
						var typeInfo = model.GetTypeInfo(expression);
						if (typeInfo.Type != null)
							Add(typeInfo.Type, typeInfo.Type, false);
						if (typeInfo.ConvertedType != null)
							Add(typeInfo.ConvertedType, typeInfo.ConvertedType, false);
					}
				}
			}
		}

		Print(workspace, groups, uses.Values.ToList(), files, packages, spans, referencePaths, detail);
		return 0;
	}

	private static void Print(Workspace workspace, Groups groups, List<(Use Use, SortedSet<string> Configurations)> all,
		Dictionary<string, string> files, Dictionary<string, SortedSet<string>> packages, Dictionary<string, SortedSet<string>> spans,
		Dictionary<string, string> referencePaths, bool detail)
	{
		Console.WriteLine($"Configurations: {string.Join(", ", workspace.Configurations.Select(c => c.Name))}");
		Console.WriteLine("Files per planned assembly: " + string.Join(", ", files.GroupBy(f => f.Value).OrderBy(g => g.Key, StringComparer.Ordinal)
			.Select(g => $"{g.Key} {g.Count()}")));
		foreach (var file in files.Where(f => f.Value == Groups.Unplaced).Select(f => f.Key).OrderBy(f => f, StringComparer.Ordinal))
			Console.WriteLine($"unplaced: {file}");

		Console.WriteLine();
		Console.WriteLine("Edges (lines that use the other assembly; direct = a name bound to its type or member):");
		foreach (var edge in all.GroupBy(u => (u.Use.From, u.Use.To)).OrderBy(g => g.Key.From, StringComparer.Ordinal).ThenBy(g => g.Key.To, StringComparer.Ordinal))
		{
			var direct = edge.Where(u => u.Use.Direct).ToList();
			var allowed = groups.Allowed(edge.Key.From, edge.Key.To);
			Console.WriteLine($"  {edge.Key.From} -> {edge.Key.To}: {direct.Count} direct, {edge.Count() - direct.Count} signature only, "
				+ $"{edge.Select(u => u.Use.File).Distinct().Count()} files, {edge.Select(u => u.Use.ToType).Distinct().Count()} types"
				+ (allowed ? "" : "  << NOT ALLOWED: cut before the asmdefs"));
		}

		foreach (var edge in all.Where(u => !groups.Allowed(u.Use.From, u.Use.To)).GroupBy(u => (u.Use.From, u.Use.To))
			.OrderBy(g => g.Key.From, StringComparer.Ordinal).ThenBy(g => g.Key.To, StringComparer.Ordinal))
		{
			Console.WriteLine();
			Console.WriteLine($"Cycle edge {edge.Key.From} -> {edge.Key.To}, by type pair (lines; configurations where not all):");
			foreach (var pair in edge.GroupBy(u => (u.Use.FromType, u.Use.ToType)).OrderBy(g => g.Key.FromType, StringComparer.Ordinal).ThenBy(g => g.Key.ToType, StringComparer.Ordinal))
			{
				var list = pair.OrderBy(u => u.Use.File, StringComparer.Ordinal).ThenBy(u => u.Use.Line).ToList();
				var members = list.Where(u => u.Use.Direct && u.Use.Symbol.Length > 0).Select(u => Short(u.Use.Symbol)).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
				Console.WriteLine($"  {pair.Key.FromType} -> {pair.Key.ToType}: {list.Count} ({list.Count(u => u.Use.Direct)} direct)"
					+ (members.Count > 0 ? $"; members: {string.Join(", ", members)}" : ""));
				var lines = list.Where(u => detail || u.Use.Direct).Select(u => $"{u.Use.File}:{u.Use.Line}"
					+ (u.Configurations.Count < 3 ? $" [{string.Join("+", u.Configurations)}]" : "")).Distinct().ToList();
				Console.WriteLine("    " + string.Join(", ", detail ? lines : lines.Take(12)) + (!detail && lines.Count > 12 ? $", ... {lines.Count - 12} more" : ""));
			}
		}

		var internals = all.Where(u => u.Use.Internal && groups.Allowed(u.Use.From, u.Use.To)).ToList();
		Console.WriteLine();
		Console.WriteLine($"Internal members used across an allowed edge (need public, or InternalsVisibleTo): {internals.Count}");
		foreach (var use in internals.OrderBy(u => u.Use.File, StringComparer.Ordinal).ThenBy(u => u.Use.Line))
			Console.WriteLine($"  {use.Use.From} -> {use.Use.To}: {use.Use.File}:{use.Use.Line} {(use.Use.Symbol.Length > 0 ? use.Use.Symbol : use.Use.ToType)}");

		Console.WriteLine();
		var split = spans.Where(s => s.Value.Count > 1).ToList();
		Console.WriteLine($"Partial types declared in two planned assemblies: {split.Count}");
		foreach (var (type, groupsOfType) in split.OrderBy(s => s.Key, StringComparer.Ordinal))
			Console.WriteLine($"  {type}: {string.Join(", ", groupsOfType)}");

		Console.WriteLine();
		Console.WriteLine("Assemblies Unity compiles from asmdefs that each planned assembly uses (its asmdef references):");
		foreach (var (group, names) in packages.OrderBy(p => p.Key, StringComparer.Ordinal))
		{
			var asmdefs = names.Where(n => referencePaths.TryGetValue(n, out var path) && path.EndsWith(".ref.dll", StringComparison.Ordinal)).ToList();
			var precompiled = names.Where(n => referencePaths.TryGetValue(n, out var path) && !path.EndsWith(".ref.dll", StringComparison.Ordinal)
				&& path.Contains("/Library/PackageCache/", StringComparison.Ordinal)).ToList();
			Console.WriteLine($"  {group}: {(asmdefs.Count > 0 ? string.Join(", ", asmdefs) : "none")}"
				+ (precompiled.Count > 0 ? $"; precompiled (auto-referenced): {string.Join(", ", precompiled)}" : ""));
		}
	}

	private static string Short(string symbol)
	{
		var paren = symbol.IndexOf('(');
		return paren > 0 ? symbol[..paren] : symbol;
	}

	private static string AssemblyName(string path)
	{
		var name = Path.GetFileName(path);
		return name.EndsWith(".ref.dll", StringComparison.Ordinal) ? name[..^8] : Path.GetFileNameWithoutExtension(name);
	}

	public static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

	// Every named type definition a type is made of: itself, its type
	// arguments, array elements and pointed-at types.
	public static IEnumerable<INamedTypeSymbol> Expand(ITypeSymbol? type)
	{
		switch (type)
		{
			case INamedTypeSymbol named:
				yield return named.OriginalDefinition;
				foreach (var argument in named.TypeArguments)
				{
					foreach (var inner in Expand(argument))
						yield return inner;
				}
				break;
			case IArrayTypeSymbol array:
				foreach (var inner in Expand(array.ElementType))
					yield return inner;
				break;
			case IPointerTypeSymbol pointer:
				foreach (var inner in Expand(pointer.PointedAtType))
					yield return inner;
				break;
		}
	}

	// The planned assembly a type is declared in, or null for a type outside
	// the first-party assemblies.
	public static string? GroupOf(INamedTypeSymbol type, string root, Groups groups, Dictionary<string, SortedSet<string>>? spans)
	{
		if (type.ContainingAssembly?.Name is Groups.Messages or Groups.Modding or Groups.ModLoader && type.DeclaringSyntaxReferences.Length == 0)
			return type.ContainingAssembly.Name;
		if (type.DeclaringSyntaxReferences.Length == 0)
			return null;
		var found = type.DeclaringSyntaxReferences.Select(r => groups.Of(Relative(root, r.SyntaxTree.FilePath))).Distinct().ToList();
		if (found.Count > 1 && spans != null)
			spans[type.ToDisplayString()] = new SortedSet<string>(found, StringComparer.Ordinal);
		return found[0];
	}

	private static bool IsInternal(ISymbol symbol)
	{
		for (var s = symbol; s != null; s = s.ContainingType)
		{
			if (s.DeclaredAccessibility is Accessibility.Internal or Accessibility.ProtectedAndInternal or Accessibility.ProtectedOrInternal)
				return true;
		}
		return false;
	}

	private static string TopType(SyntaxNode node)
	{
		string? name = null;
		for (var n = node.Parent; n != null; n = n.Parent)
		{
			if (n is BaseTypeDeclarationSyntax type)
				name = type.Identifier.Text;
			else if (n is DelegateDeclarationSyntax @delegate)
				name = @delegate.Identifier.Text;
		}
		return name ?? "(file)";
	}
}
