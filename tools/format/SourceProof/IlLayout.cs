using Mono.Cecil;

namespace SourceProof;

// The IL comparison for a change of source layout (H3g): a class split into
// `partial` files (--partial-split), or members moved to another type
// (--member-moves, IlMoves).
//
// Splitting a class into partial files changes nothing the runtime executes,
// but the compiler emits a type's members in the order it reads their
// declarations, and Unity compiles the files sorted by path, so the methods,
// properties, events and nested types of a split type come out in another
// order. The compiler also numbers generated names (lambdas, iterators,
// display classes, a `<>c` class's lambda caches) with the method's position
// in its type. This comparison:
//
// - pairs generated names as --generated-names does (GeneratedNames), and the
//   lambda cache fields of `<>c` with their lambdas;
// - compares the methods, properties and events of each type as sets (each
//   with its signature, attributes and body) and nested types by name;
// - compares the fields of each type in order: their order is the type's
//   layout and the order Unity serializes them in, and a field moved between
//   parts (an auto-property's backing field included) changes it. Only a
//   compiler-generated type's fields are compared as a set;
// - compares top-level types in definition order, so a split file that sorts
//   before another type's file and moves the split type ahead of it fails;
// - sorts assembly and module references (the compiler lists them in the
//   order the code first uses them) and compares the TypeManagerV2 factory
//   registrations as a sorted list (IlNamespaces), and counts, without
//   comparing, the constants passed to [CallerFilePath] and
//   [CallerLineNumber] parameters (a moved call is in another file and line);
// - decodes both builds' MonoScript tables (Unity's table of each source
//   file and the types it declares): every base file must list exactly the
//   same types in the head, and a file only the head has may only list types
//   the base declares (a partial part of an existing type); with
//   --member-moves, also the types the moves add. Each type keeps its flags,
//   except that the generator sets 01000000 on a type declared in more than
//   one file (in the game's Editor build, every other type has 00000000), so
//   a type the head lists in several files has that bit set in every entry
//   and nothing else changed.
//
// Everything else, every instruction of every body included, must be
// identical.
internal static class IlLayout
{
	internal sealed class State
	{
		// Types only the head has (IlMoves), by Cecil full name.
		public HashSet<string> NewTypes { get; } = new(StringComparer.Ordinal);

		public List<(string File, List<(string Flags, string Name)> Types)> MonoScript { get; set; } = new();

		public List<string> Tail { get; set; } = new();

		// The MonoScript entries ("Namespace|Name") of the top-level types
		// Unity binds to a script file: MonoBehaviours and ScriptableObjects.
		public HashSet<string> UnityObjects { get; set; } = new(StringComparer.Ordinal);
	}

	public static int Run(string basePath, string headPath, string? dumpDir, List<string> search, bool localNames, List<IlMoves.Move>? moves)
	{
		var name = Path.GetFileName(basePath);
		var problems = new List<string>();
		var baseState = new State();
		var headState = new State();
		IlMoves.Plan? plan = null;
		if (moves != null)
		{
			plan = IlMoves.Prepare(basePath, headPath, search, moves, problems);
			baseState.NewTypes.UnionWith(plan.NewTypes);
			headState.NewTypes.UnionWith(plan.NewTypes);
		}
		// The base is read twice, for the pairing and for the dump, and moved
		// the same way each time; the moves' problems are reported once.
		var pairing = GeneratedNames.Pair(
			BuildNames(basePath, search, plan == null ? null : module => IlMoves.Apply(module, plan, problems)),
			GeneratedNames.Build(headPath, search));
		problems.AddRange(pairing.Problems);
		var baseOrder = new List<string>();
		var headOrder = new List<string>();
		Action<ModuleDefinition>? transform = plan == null ? null : module => IlMoves.Apply(module, plan, new List<string>());
		var a = IlProof.Dump(basePath, search, localNames, transform, generatedMap: pairing.Base, problems: problems, order: baseOrder, layout: baseState);
		var b = IlProof.Dump(headPath, search, localNames, generatedMap: pairing.Head, problems: problems, order: headOrder, layout: headState);
		CompareMonoScript(baseState.MonoScript, headState.MonoScript, baseState.NewTypes, problems, headState.UnityObjects);
		var place = baseOrder.Zip(headOrder).Select((p, i) => (p.First, p.Second, i)).FirstOrDefault(p => p.First != p.Second);
		if (place.First != null || baseOrder.Count != headOrder.Count)
			problems.Add($"the top-level types are defined in another order (from type {place.i + 1}: base {place.First ?? "-"}, head {place.Second ?? "-"}); "
				+ "a part's file sorts before another type's file");
		if (dumpDir != null)
		{
			Directory.CreateDirectory(dumpDir);
			var stem = Path.GetFileNameWithoutExtension(basePath);
			File.WriteAllLines(Path.Combine(dumpDir, stem + ".base.il.txt"), a);
			File.WriteAllLines(Path.Combine(dumpDir, stem + ".head.il.txt"), b);
		}
		foreach (var problem in problems.Distinct())
			Console.WriteLine($"{name}: {problem}");
		if (problems.Count > 0)
			return 1;
		var difference = IlProof.FirstDifference(a, b);
		if (difference != null)
		{
			Console.WriteLine($"{name}: {difference}");
			return 1;
		}
		var methods = a.Count(l => l.StartsWith("  method ", StringComparison.Ordinal));
		var instructions = a.Count(l => l.StartsWith("      IL_", StringComparison.Ordinal));
		var added = headState.MonoScript.Select(f => f.File).Except(baseState.MonoScript.Select(f => f.File)).Count();
		var detail = plan == null ? "" : $", {plan.Applied} members moved"
			+ (plan.NewTypes.Count == 0 ? "" : $", new types {string.Join(", ", plan.NewTypeDeclarations)}")
			+ (plan.AccessChanges.Count == 0 ? "" : $", accessibility changed as mapped: {string.Join(", ", plan.AccessChanges)}");
		Console.WriteLine($"{name}: identical as a layout change ({methods} methods, {instructions} instructions, {a.Count} dump lines, "
			+ $"members compared as sets, fields in order, {pairing.Base.Types.Count + pairing.Base.Methods.Count} generated names paired, "
			+ $"{added} new source files{detail})");
		return 0;
	}

	private static (List<GeneratedNames.Entry>, List<GeneratedNames.MethodEntry>) BuildNames(string path, List<string> search,
		Action<ModuleDefinition>? transform)
	{
		using var resolver = new DefaultAssemblyResolver();
		foreach (var directory in search)
			resolver.AddSearchDirectory(directory);
		var parameters = new ReaderParameters { ReadSymbols = false, ReadingMode = ReadingMode.Immediate, AssemblyResolver = resolver };
		using var assembly = AssemblyDefinition.ReadAssembly(path, parameters);
		transform?.Invoke(assembly.MainModule);
		return GeneratedNames.Build(assembly.MainModule);
	}

	// See the class comment. newTypes are the head's new types (Cecil full
	// names), which may appear in any file.
	internal static void CompareMonoScript(List<(string File, List<(string Flags, string Name)> Types)> baseTable,
		List<(string File, List<(string Flags, string Name)> Types)> headTable, IReadOnlySet<string> newTypes, List<string> problems,
		IReadOnlySet<string>? unityObjects = null)
	{
		// A MonoBehaviour or ScriptableObject in one file binds to it whatever
		// its name; one in several files binds only to the file named after
		// it, so without one the asset loses its component. Assets bind the
		// script by its file's GUID, so the file it binds to must stay the
		// same: a new Widget.cs beside the base's only Widget.Legacy.cs takes
		// the binding to a new GUID.
		static string? Binding(IEnumerable<string> files, string name)
		{
			var list = files.ToList();
			return list.Count == 1 ? list[0] : list.FirstOrDefault(f => Path.GetFileName(f) == name + ".cs");
		}
		var baseEntries = baseTable.SelectMany(f => f.Types.Select(t => (f.File, t.Name))).ToLookup(e => e.Name, e => e.File, StringComparer.Ordinal);
		foreach (var group in headTable.SelectMany(f => f.Types.Select(t => (f.File, t.Name))).GroupBy(e => e.Name, StringComparer.Ordinal))
		{
			if (unityObjects == null || !unityObjects.Contains(group.Key))
				continue;
			var name = group.Key[(group.Key.IndexOf('|') + 1)..];
			var headBinding = Binding(group.Select(e => e.File), name);
			var baseBinding = baseEntries.Contains(group.Key) ? Binding(baseEntries[group.Key], name) : null;
			if (headBinding == null)
				problems.Add($"MonoScript table: {group.Key} is a Unity object in {group.Count()} files ({string.Join(", ", group.Select(e => e.File))}) "
					+ $"and none is {name}.cs, the file Unity binds it to");
			else if (baseEntries.Contains(group.Key) && baseBinding != headBinding)
				problems.Add($"MonoScript table: {group.Key} is a Unity object bound to {baseBinding ?? "no file"} in the base, and the head binds it to another file, {headBinding}");
		}
		var baseFiles = baseTable.ToDictionary(f => f.File, f => f.Types, StringComparer.Ordinal);
		var headFiles = headTable.ToDictionary(f => f.File, f => f.Types, StringComparer.Ordinal);
		var flags = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var (flag, type) in baseTable.SelectMany(f => f.Types))
			flags.TryAdd(type, flag);
		var files = headTable.SelectMany(f => f.Types.Select(t => t.Name)).GroupBy(n => n, StringComparer.Ordinal)
			.ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
		// The flags the head must list a type the base has with.
		string Expected(string type, string flag) =>
			files.GetValueOrDefault(type) > 1 ? Convert.ToHexString(new[] { (byte)(Convert.FromHexString(flag)[0] | Partial) }) + flag[2..] : flag;
		bool IsNew(string entry)
		{
			var bar = entry.IndexOf('|');
			if (bar < 0)
				return false;
			var prefix = entry[..bar];
			var name = entry[(bar + 1)..];
			return newTypes.Contains(prefix.Length == 0 ? name : prefix + "." + name)
				|| prefix.Length > 0 && newTypes.Contains(prefix.Replace('+', '/') + "/" + name);
		}
		foreach (var (file, types) in baseFiles.OrderBy(f => f.Key, StringComparer.Ordinal))
		{
			if (!headFiles.TryGetValue(file, out var head))
			{
				problems.Add($"MonoScript table: {file} is gone from the head");
				continue;
			}
			var kept = head.Where(t => !IsNew(t.Name)).ToList();
			if (!kept.Select(t => t.Name).SequenceEqual(types.Select(t => t.Name)))
				problems.Add($"MonoScript table: {file} lists other types: base [{Format(types)}], head [{Format(head)}]");
			else
			{
				foreach (var ((flag, type), (headFlag, _)) in types.Zip(kept))
				{
					if (headFlag != Expected(type, flag))
						problems.Add($"MonoScript table: {file} lists {type} with flags {headFlag}, expected {Expected(type, flag)} (base {flag})");
				}
			}
		}
		foreach (var (file, types) in headFiles.Where(f => !baseFiles.ContainsKey(f.Key)).OrderBy(f => f.Key, StringComparer.Ordinal))
		{
			foreach (var (flag, type) in types.Where(t => !IsNew(t.Name)))
			{
				if (!flags.TryGetValue(type, out var known))
					problems.Add($"MonoScript table: the new file {file} declares {type}, a type the base does not have");
				else if (flag != Expected(type, known))
					problems.Add($"MonoScript table: the new file {file} lists {type} with flags {flag}, expected {Expected(type, known)} (base {known})");
			}
		}
	}

	// The top-level types that derive from MonoBehaviour or ScriptableObject,
	// as MonoScript entries. A base type the proof cannot read counts as one,
	// so it is held to the stricter rule.
	internal static HashSet<string> UnityObjectEntries(ModuleDefinition module)
	{
		var entries = new HashSet<string>(StringComparer.Ordinal);
		foreach (var type in module.Types.Where(t => t.IsClass && !t.IsInterface))
		{
			var unity = false;
			for (var current = type.BaseType; current != null;)
			{
				var name = current.GetElementType().FullName;
				if (name is "UnityEngine.MonoBehaviour" or "UnityEngine.ScriptableObject")
				{
					unity = true;
					break;
				}
				if (name is "System.Object" or "System.ValueType" or "System.Enum" or "System.Attribute" or "System.Exception"
					or "System.Delegate" or "System.MulticastDelegate" or "UnityEngine.Object" or "UnityEngine.Component" or "UnityEngine.Behaviour")
					break;
				TypeDefinition? resolved;
				try
				{
					resolved = current.Resolve();
				}
				catch (AssemblyResolutionException)
				{
					resolved = null;
				}
				if (resolved == null)
				{
					unity = true;
					break;
				}
				current = resolved.BaseType;
			}
			if (unity)
			{
				var tick = type.Name.IndexOf('`');
				entries.Add(type.Namespace + "|" + (tick < 0 ? type.Name : type.Name[..tick]));
			}
		}
		return entries;
	}

	// The flag bit of a type declared in several files.
	private const byte Partial = 0x01;

	private static string Format(List<(string Flags, string Name)> types) => string.Join("; ", types.Select(t => t.Flags + " " + t.Name));
}
