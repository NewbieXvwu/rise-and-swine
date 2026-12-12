using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NamespacePass;

namespace AssemblySplit;

// The code that finds a type or an assembly at run time, in every assembly
// Unity compiles (Editor configuration): a split changes what these return
// without a compile error.
//
// - Type.GetType / Assembly.GetType with a constant name: the planned assembly
//   the named type is in, and whether the string names the right assembly
//   after the split (an unqualified name only searches the calling assembly
//   and the core library).
// - Type.Assembly, Assembly.GetExecutingAssembly/GetCallingAssembly,
//   AppDomain.GetAssemblies: code that treats "the game's assembly" as one.
// - Every string literal or interpolated text that contains "Assembly-CSharp".
internal static class Runtime
{
	public static int Run(Workspace workspace, Groups groups, IReadOnlyDictionary<string, string> texts)
	{
		var configuration = workspace.Configurations[0];
		var compilations = workspace.Compile(configuration, texts);
		var game = compilations.TryGetValue("Assembly-CSharp", out var found) ? found
			: throw new InvalidDataException("Unity compiles no Assembly-CSharp: run this on a revision before the split");
		var sites = new List<string>();
		var literals = new List<string>();
		foreach (var (project, compilation) in compilations.OrderBy(c => c.Key, StringComparer.Ordinal))
		{
			foreach (var tree in compilation.SyntaxTrees)
			{
				var path = Graph.Relative(workspace.Root, tree.FilePath);
				var caller = project == "Assembly-CSharp" ? groups.Of(path) : project;
				var model = compilation.GetSemanticModel(tree);
				foreach (var node in tree.GetRoot().DescendantNodes())
				{
					var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
					if (node is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal
						&& literal.Token.ValueText.Contains("Assembly-CSharp", StringComparison.Ordinal))
						literals.Add($"{path}:{line}: {literal.Token.Text}");
					else if (node is InterpolatedStringTextSyntax text && text.TextToken.ValueText.Contains("Assembly-CSharp", StringComparison.Ordinal))
						literals.Add($"{path}:{line}: $\"...{text.TextToken.Text}...\"");
					if (node is InvocationExpressionSyntax invocation && model.GetSymbolInfo(invocation).Symbol is IMethodSymbol method)
					{
						var owner = method.ContainingType.ToDisplayString();
						if (method.Name == "GetType" && owner is "System.Type" or "System.Reflection.Assembly" && method.Parameters.Length > 0
							&& method.Parameters[0].Type.SpecialType == SpecialType.System_String)
						{
							var argument = invocation.ArgumentList.Arguments[0].Expression;
							var constant = model.GetConstantValue(argument);
							var receiver = owner == "System.Reflection.Assembly" ? " on " + (invocation.Expression as MemberAccessExpressionSyntax)?.Expression : "";
							sites.Add($"{path}:{line}: {caller}: {owner}.GetType{receiver}: "
								+ (constant.HasValue && constant.Value is string name ? Describe(name, caller, owner, game, workspace.Root, groups) : "name not constant: " + argument));
						}
						else if (method.Name is "GetAssemblies" or "GetExecutingAssembly" or "GetCallingAssembly" or "Load"
							&& owner is "System.AppDomain" or "System.Reflection.Assembly")
							sites.Add($"{path}:{line}: {caller}: {owner}.{method.Name}");
					}
					else if (node is MemberAccessExpressionSyntax access && access.Name.Identifier.Text == "Assembly"
						&& model.GetSymbolInfo(access).Symbol is IPropertySymbol { ContainingType: var type } && type.ToDisplayString() == "System.Type")
						sites.Add($"{path}:{line}: {caller}: Type.Assembly of {access.Expression}");
				}
			}
		}
		Console.WriteLine($"Run-time type and assembly lookups: {sites.Count}");
		foreach (var site in sites)
			Console.WriteLine("  " + site);
		Console.WriteLine($"String text naming Assembly-CSharp: {literals.Count}");
		foreach (var literal in literals)
			Console.WriteLine("  " + literal);
		Collisions(game, workspace.Root, groups);
		return 0;
	}

	// ComponentHelper mapped a component's short name to the first type of that
	// name in AppDomain.GetAssemblies() order, so the split's assembly order
	// would have decided which type it found. It went with ObjectDeserializer in
	// I3 step (d); the list is kept as the record of that check. Lists every
	// short name that a planned assembly's component shares with a component of
	// another assembly.
	private static void Collisions(CSharpCompilation game, string root, Groups groups)
	{
		var component = game.GetTypeByMetadataName("UnityEngine.Component");
		var owners = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
		void Visit(INamespaceOrTypeSymbol container, Func<INamedTypeSymbol, string> owner)
		{
			foreach (var member in container.GetMembers())
			{
				if (member is INamespaceSymbol ns)
					Visit(ns, owner);
				else if (member is INamedTypeSymbol type)
				{
					for (var b = type.BaseType; b != null; b = b.BaseType)
					{
						if (SymbolEqualityComparer.Default.Equals(b, component))
						{
							if (!owners.TryGetValue(type.Name, out var set))
								owners[type.Name] = set = new SortedSet<string>(StringComparer.Ordinal);
							set.Add($"{owner(type)}: {type.ToDisplayString()}");
							break;
						}
					}
					Visit(type, owner);
				}
			}
		}
		Visit(game.Assembly.GlobalNamespace, type => Graph.GroupOf(type, root, groups, null) ?? "?");
		foreach (var reference in game.References)
		{
			if (game.GetAssemblyOrModuleSymbol(reference) is IAssemblySymbol assembly)
				Visit(assembly.GlobalNamespace, _ => assembly.Name);
		}
		var planned = groups.Plan.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
		var shared = owners.Where(o => o.Value.Count > 1 && o.Value.Any(v => planned.Contains(v[..v.IndexOf(':')]))).OrderBy(o => o.Key, StringComparer.Ordinal).ToList();
		Console.WriteLine($"Component short names a planned assembly shares with another type (ComponentHelper used to take the first): {shared.Count}");
		foreach (var (name, set) in shared)
			Console.WriteLine($"  {name}: {string.Join("; ", set)}");
	}

	private static string Describe(string name, string caller, string owner, CSharpCompilation game, string root, Groups groups)
	{
		var comma = name.IndexOf(',');
		var typeName = (comma >= 0 ? name[..comma] : name).Trim();
		var assembly = comma >= 0 ? name[(comma + 1)..].Trim() : null;
		var type = game.GetTypeByMetadataName(typeName);
		if (type == null)
			return $"\"{name}\": not an Assembly-CSharp type";
		var planned = Graph.GroupOf(type, root, groups, null) ?? "?";
		if (assembly != null)
			return $"\"{name}\": in {planned}" + (assembly == planned ? "" : $" << names {assembly}");
		return $"\"{name}\": in {planned}" + (owner == "System.Type" && caller != planned ? $" << unqualified, called from {caller}" : "");
	}
}
