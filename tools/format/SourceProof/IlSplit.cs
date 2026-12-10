using System.Text.Json;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SourceProof;

// The IL comparison for the H4d assembly split
// (.agents/notes/proposed/architecture/2026-12-05-assembly-split.md): the
// base compiles the game into one assembly (Assembly-CSharp), the head into
// several (RiseAndSwine.Game, RiseAndSwine.Desktop), each side with the
// compiler inputs Unity wrote for it. `--split-names` names all of them.
//
// Everywhere, in every assembly of either side, a reference to a type of any
// of those assemblies is written with the scope "<split>" instead of the
// assembly's name, and the assembly references to them are one line, so a
// call that moved with its callee's assembly is the same call. The type full
// names of the parts must not overlap (a type in two parts is a difference),
// so "<split>" names one type.
//
// The split assembly is compared with the union of its parts:
// - the assembly and module lines with the assembly's name written as
//   "<split>"; the assembly and module attributes, security declarations and
//   assembly references (other than to the parts) as sets: each part's lines
//   are the base's, and together all of them;
// - the top-level types in name order, each with its nested types; each type
//   must be in exactly one part, except the compiler's and Unity's per
//   assembly helpers (`<Module>`, `<PrivateImplementationDetails>`, the
//   embedded attributes, the MonoScript table, the factory registration
//   class and its module initializer), whose members are compared as the
//   union of the parts' members, sorted;
// - Unity's MonoScript table decoded (IlNamespaces.MonoScript), as the union
//   of the parts' tables, with each table's file and type totals checked
//   against its decoded entries and then left out;
// - Unity's TypeManagerV2 factory registration class (IlNamespaces.
//   FactoryRegistrations) under the name "<split>__SFR", with its keys
//   ("Assembly_CSharp____X") and type name strings ("X, Assembly-CSharp")
//   written for "<split>", the registrations its chunk methods call as one
//   sorted list over the parts, and the chunk methods and their calls left
//   out: how many chunks an assembly has depends on how many types it has.
//
// Every other assembly is compared with the assembly of the same name on the
// other side as IlProof does, with the scopes above.
//
// A string can name the split assemblies without the IL showing it: in
// every assembly of the head, a string (an ldstr operand or a constant)
// that still names the split assembly ("X, Assembly-CSharp" or
// "Assembly-CSharp") is a lookup that fails once it no longer exists, and
// "X, Part" for one of the parts must name a type that part defines, so a
// string the rewrite missed or sent to the wrong part is a difference even
// where the base's dump reads the same (the dry run of --synthesize-split,
// which leaves the strings as they are, passes --keep-old-names). The first
// of --split-names is the split assembly, the rest its parts.
//
// --strings names the string changes the split makes on purpose ("X,
// Assembly-CSharp" becoming "X, RiseAndSwine.Game"): each entry is an
// assembly of the base, a type (its methods, fields and nested types) or one
// member of it (`Type::Name`), and the old and new text. The base's
// occurrences are rewritten before the comparison, and there must be exactly
// as many as there are identical entries (at most as many with
// --strings-at-most, for a player configuration that compiles some of them
// out), so a string the rewrite missed, one it changed without an entry, and
// an entry for nothing are all differences.
internal static class IlSplit
{
	public const string Marker = "<split>";

	public sealed record StringMigration(string Assembly, string Member, string Old, string New);

	public static List<StringMigration> LoadStrings(string path)
	{
		using var document = JsonDocument.Parse(File.ReadAllText(path));
		return document.RootElement.GetProperty("strings").EnumerateArray().Select(e => new StringMigration(
			e.GetProperty("assembly").GetString()!, e.GetProperty("member").GetString()!,
			e.GetProperty("old").GetString()!, e.GetProperty("new").GetString()!)).ToList();
	}

	public static int Run(string basePath, IReadOnlyList<string> headPaths, IReadOnlyList<string> splitNames,
		IReadOnlyList<StringMigration> strings, bool atMost, bool keepOldNames, string? dumpDir, List<string> search)
	{
		var baseName = AssemblyName(basePath);
		var (problems, a, b, detail) = Prove(basePath, headPaths, splitNames, strings, atMost, search, keepOldNames);
		if (dumpDir != null)
		{
			Directory.CreateDirectory(dumpDir);
			File.WriteAllLines(Path.Combine(dumpDir, baseName + ".base.il.txt"), a);
			File.WriteAllLines(Path.Combine(dumpDir, baseName + ".head.il.txt"), b);
		}
		var difference = Difference(problems, a, b);
		if (difference != null)
		{
			Console.WriteLine($"{baseName}: {difference}");
			return 1;
		}
		var migrated = strings.Count(s => s.Assembly == baseName);
		Console.WriteLine($"{baseName}: identical as split ({a.Count} dump lines, {migrated} string migrations{detail})");
		return 0;
	}

	/// <summary>The problems, or else the first difference of the dumps, or null.</summary>
	public static string? Difference(List<string> problems, List<string> a, List<string> b) =>
		problems.Count > 0 ? string.Join("\n", problems) : IlProof.FirstDifference(a, b);

	public static (List<string> Problems, List<string> Base, List<string> Head, string Detail) Prove(string basePath, IReadOnlyList<string> headPaths,
		IReadOnlyList<string> splitNames, IReadOnlyList<StringMigration> strings, bool atMost, List<string> search, bool keepOldNames = false)
	{
		var problems = new List<string>();
		var names = new HashSet<string>(splitNames, StringComparer.Ordinal);
		var baseName = AssemblyName(basePath);
		ValidateStrings(strings, splitNames[0], splitNames.Skip(1).ToList(), problems);
		var lookup = new NameLookup(splitNames[0], splitNames.Skip(1).ToList(), headPaths, search, keepOldNames);
		if (headPaths.Count == 1 && AssemblyName(headPaths[0]) == baseName && !names.Contains(baseName))
		{
			var a = Other(basePath, names, strings, atMost, search, problems, null);
			var b = Other(headPaths[0], names, Array.Empty<StringMigration>(), atMost, search, problems, lookup);
			return (problems, a, b, "");
		}
		var parts = headPaths.Select(AssemblyName).ToList();
		if (!names.Contains(baseName) || parts.Any(p => !names.Contains(p)))
			throw new ArgumentException($"--split-names {string.Join(",", names)} must name {baseName} and {string.Join(", ", parts)}");
		if (baseName != splitNames[0])
			throw new ArgumentException($"--split-names must name the split assembly {baseName} first");
		if (names.Count != parts.Distinct().Count() + 1)
			throw new ArgumentException($"--split-names {string.Join(",", splitNames)} must name {baseName} and exactly the parts given ({string.Join(", ", parts)})");
		var whole = Read(basePath, names, strings, atMost, search, problems, null);
		var pieces = headPaths.Select(p => Read(p, names, Array.Empty<StringMigration>(), atMost, search, problems, lookup)).ToList();
		var (left, right) = Compare(whole, pieces, problems);
		return (problems, left, right,
			$", {baseName} as {string.Join(" + ", parts)}: {whole.Types.Count} top-level types, {whole.MonoScript.Count} MonoScript files, {whole.Registrations.Count} factory registrations");
	}

	private static string AssemblyName(string path)
	{
		using var assembly = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { ReadSymbols = false });
		return assembly.Name.Name;
	}

	private static AssemblyDefinition Load(string path, List<string> search)
	{
		var resolver = new IlNamespaces.ReferenceResolver(search);
		foreach (var directory in search.Append(Path.GetDirectoryName(Path.GetFullPath(path))!))
			resolver.AddSearchDirectory(directory);
		return AssemblyDefinition.ReadAssembly(path, new ReaderParameters { ReadSymbols = false, ReadingMode = ReadingMode.Immediate, AssemblyResolver = resolver });
	}

	// An assembly that is not split: IlProof's dump with the split scopes and
	// the assembly references to the split assemblies as one sorted set.
	private static List<string> Other(string path, HashSet<string> names, IReadOnlyList<StringMigration> strings, bool atMost,
		List<string> search, List<string> problems, NameLookup? lookup)
	{
		using var assembly = Load(path, search);
		ApplyStrings(assembly.MainModule, strings, atMost, problems);
		lookup?.Check(assembly.MainModule, problems);
		IlProof.s_splitNames = names;
		IlProof.s_splitThis = false;
		try
		{
			var lines = Header(assembly, names, split: false);
			foreach (var type in assembly.MainModule.GetTypes())
				IlProof.AddType(lines, type);
			return lines;
		}
		finally
		{
			IlProof.s_splitNames = null;
		}
	}

	private sealed class Build
	{
		public string Name = "";
		public List<string> Header = new();
		public Dictionary<string, List<string>> Types = new(StringComparer.Ordinal);
		public HashSet<string> Shared = new(StringComparer.Ordinal);
		public List<string> MonoScript = new();
		public List<string> Registrations = new();
	}

	private static Build Read(string path, HashSet<string> names, IReadOnlyList<StringMigration> strings, bool atMost,
		List<string> search, List<string> problems, NameLookup? lookup)
	{
		using var assembly = Load(path, search);
		var module = assembly.MainModule;
		var build = new Build { Name = assembly.Name.Name };
		ApplyStrings(module, strings, atMost, problems);
		lookup?.Check(module, problems);
		IlProof.s_splitNames = names;
		IlProof.s_splitThis = true;
		try
		{
			build.MonoScript = IlNamespaces.MonoScript(module, null, problems);
			CheckMonoScriptTotals(module, build, problems);
			build.Registrations = Registrations(module, names, problems);
			build.Header = Header(assembly, names, split: true);
			foreach (var type in module.Types)
			{
				var lines = new List<string>();
				foreach (var nested in IlProof.WithNested(type))
					IlProof.AddType(lines, nested);
				var name = IlProof.Name(type);
				if (IsShared(type))
				{
					build.Shared.Add(name);
					lines = Canonical(lines);
				}
				build.Types[name] = lines;
			}
			return build;
		}
		finally
		{
			IlProof.s_splitNames = null;
			IlProof.s_splitThis = false;
		}
	}

	// The per-assembly helpers the compiler and Unity's generators put in
	// every assembly that needs them: the compiler's own types (unspeakable
	// names, or embedded attributes), Unity's MonoScript table, its factory
	// registration class (named "<split>__SFR" by now) and the module
	// initializer class that calls it. Not any type marked [CompilerGenerated]:
	// a type of the game's with that attribute in two parts would be two types
	// merged into one.
	private static bool IsShared(TypeDefinition type) =>
		type.Namespace.Length == 0 && (type.Name.StartsWith('<')
			|| type.Name is "UnitySourceGeneratedAssemblyMonoScriptTypes_v1" or "__UnityModuleInitialization")
		|| type.CustomAttributes.Any(a => a.AttributeType.FullName == "Microsoft.CodeAnalysis.EmbeddedAttribute");

	private static List<string> Header(AssemblyDefinition assembly, HashSet<string> names, bool split)
	{
		var module = assembly.MainModule;
		var own = assembly.Name.Name;
		string Own(string text) => split && text.StartsWith(own, StringComparison.Ordinal) ? Marker + text[own.Length..] : text;
		var lines = new List<string>
		{
			$"assembly {Own(assembly.FullName)} {assembly.Name.Attributes} {assembly.Name.HashAlgorithm}",
			$"module {Own(module.Name)} {module.Kind} {module.Architecture} {module.Attributes} {module.Characteristics} {module.RuntimeVersion}",
		};
		var attributes = new List<string>();
		IlProof.AddAttributes(attributes, "assembly ", assembly);
		IlProof.AddSecurity(attributes, "assembly ", assembly);
		IlProof.AddAttributes(attributes, "module ", module);
		lines.AddRange(attributes);
		lines.AddRange(module.AssemblyReferences
			.Select(r => names.Contains(r.Name) ? $"assemblyref {Marker}" : $"assemblyref {r.FullName} {r.Attributes}")
			.Where(r => !split || r != $"assemblyref {Marker}")
			.Distinct().OrderBy(r => r, StringComparer.Ordinal));
		lines.AddRange(module.ModuleReferences.Select(r => $"moduleref {r.Name}").OrderBy(r => r, StringComparer.Ordinal));
		lines.AddRange(module.ExportedTypes.Select(e => $"exported {e.FullName} {e.Attributes} from {IlProof.Scope(e.Scope)}"));
		lines.AddRange(module.Resources.Select(r => $"resource {r.Name} {r.ResourceType} {r.Attributes}"));
		return lines;
	}

	// A type block with its member chunks sorted (each nested type's too): the
	// order of a per-assembly helper's members depends on which types the
	// assembly has.
	private static List<string> Canonical(List<string> lines, List<string>? problems = null)
	{
		var result = new List<string>();
		foreach (var type in Split(lines).GroupBy(t => t.Header[0], StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
		{
			var header = type.First().Header;
			if (type.Any(t => !t.Header.SequenceEqual(header)))
				problems?.Add($"{type.Key[5..]}: the parts declare it with different attributes or interfaces");
			result.AddRange(header);
			foreach (var member in type.SelectMany(t => t.Members).Distinct().OrderBy(m => m, StringComparer.Ordinal))
				result.Add(member);
		}
		return result;
	}

	// The types of a block, each as its declaration lines and its members
	// (a member line and the lines indented under it, joined by newlines).
	private static List<(List<string> Header, List<string> Members)> Split(List<string> lines)
	{
		var types = new List<(List<string>, List<string>)>();
		List<string>? header = null, members = null;
		foreach (var line in lines)
		{
			if (line.StartsWith("type ", StringComparison.Ordinal))
			{
				header = new List<string> { line };
				members = new List<string>();
				types.Add((header, members));
			}
			else if (Regex.IsMatch(line, "^  (field|property|event|method) "))
				members!.Add(line);
			else if (line.StartsWith("   ", StringComparison.Ordinal) && members!.Count > 0)
				members[^1] += "\n" + line;
			else
				header!.Add(line);
		}
		return types;
	}

	private static (List<string> Base, List<string> Head) Compare(Build whole, List<Build> parts, List<string> problems)
	{
		var a = new List<string>();
		var b = new List<string>();

		// Assembly-level lines: each part's are the base's, and together all of them.
		var baseHeader = whole.Header.ToHashSet(StringComparer.Ordinal);
		var union = new SortedSet<string>(StringComparer.Ordinal);
		foreach (var part in parts)
		{
			foreach (var line in part.Header.Where(l => !baseHeader.Contains(l)))
				problems.Add($"{part.Name} has an assembly-level line the base does not: {line}");
			union.UnionWith(part.Header);
		}
		a.AddRange(new SortedSet<string>(whole.Header, StringComparer.Ordinal));
		b.AddRange(union);

		// Types: each in one part, the shared helpers merged.
		var names = new SortedSet<string>(whole.Types.Keys, StringComparer.Ordinal);
		foreach (var part in parts)
			names.UnionWith(part.Types.Keys);
		foreach (var name in names)
		{
			var holders = parts.Where(p => p.Types.ContainsKey(name)).ToList();
			if (holders.Count > 1 && !holders.All(p => p.Shared.Contains(name)))
				problems.Add($"{name} is declared in {string.Join(" and ", holders.Select(p => p.Name))}");
			if (whole.Types.TryGetValue(name, out var lines))
				a.AddRange(lines);
			else
				a.Add($"(no type {name})");
			if (holders.Count == 0)
				b.Add($"(no type {name})");
			else if (holders.Count == 1)
				b.AddRange(holders[0].Types[name]);
			else
				b.AddRange(Canonical(holders.SelectMany(p => p.Types[name]).ToList(), problems));
		}

		// Unity's tables over the parts.
		var monoScript = parts.SelectMany(p => p.MonoScript).ToList();
		foreach (var duplicate in monoScript.GroupBy(l => l).Where(g => g.Count() > 1))
			problems.Add($"two parts' MonoScript tables have {duplicate.Key}");
		a.AddRange(whole.MonoScript.OrderBy(l => l, StringComparer.Ordinal));
		b.AddRange(monoScript.OrderBy(l => l, StringComparer.Ordinal));
		a.Add($"factory registrations ({whole.Registrations.Count}): {string.Join("; ", whole.Registrations.OrderBy(r => r, StringComparer.Ordinal))}");
		var registrations = parts.SelectMany(p => p.Registrations).OrderBy(r => r, StringComparer.Ordinal).ToList();
		b.Add($"factory registrations ({registrations.Count}): {string.Join("; ", registrations)}");
		return (a, b);
	}

	// The MonoScript table's file and type totals, which the decoded table
	// says, left out of the dump (each part has its own).
	private static void CheckMonoScriptTotals(ModuleDefinition module, Build build, List<string> problems)
	{
		var get = module.Types.FirstOrDefault(t => t.Name == "UnitySourceGeneratedAssemblyMonoScriptTypes_v1" && t.Namespace.Length == 0)
			?.Methods.FirstOrDefault(m => m.Name == "Get" && m.HasBody);
		if (get == null)
			return;
		var files = build.MonoScript.Count;
		var types = build.MonoScript.Sum(l =>
		{
			var list = l[(l.IndexOf('[') + 1)..^1];
			return list.Length == 0 ? 0 : list.Split("; ").Length;
		});
		foreach (var store in get.Body.Instructions.Where(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference { Name: "TotalFiles" or "TotalTypes" }))
		{
			var field = ((FieldReference)store.Operand).Name;
			var value = store.Previous;
			var expected = field == "TotalFiles" ? files : types;
			if (value?.OpCode.Name.StartsWith("ldc.i4", StringComparison.Ordinal) != true || Constant(value) != expected)
				problems.Add($"{build.Name}: the MonoScript table's {field} is not the {expected} its entries say");
			else
			{
				value.OpCode = OpCodes.Ldc_I4;
				value.Operand = 0;
			}
		}
		// The short and long forms of the constants changed the offsets: count them again.
		RemoveInstructions(get, _ => false, always: true);
	}

	private static int Constant(Instruction instruction) => instruction.OpCode.Code switch
	{
		Code.Ldc_I4_M1 => -1,
		>= Code.Ldc_I4_0 and <= Code.Ldc_I4_8 => instruction.OpCode.Code - Code.Ldc_I4_0,
		_ => Convert.ToInt32(instruction.Operand, System.Globalization.CultureInfo.InvariantCulture),
	};

	// Unity's factory registration class: its strings written for "<split>",
	// its registrations named (IlNamespaces.FactoryRegistrations), its chunk
	// methods and the calls to them left out, and the class named "<split>__SFR".
	private static List<string> Registrations(ModuleDefinition module, HashSet<string> names, List<string> problems)
	{
		var type = module.Types.FirstOrDefault(t => t.Namespace.Length == 0 && t.Name.EndsWith("__SFR", StringComparison.Ordinal));
		if (type == null)
			return new List<string>();
		// The key's assembly part: '-' becomes '_' and '.' becomes "__"
		// ("RiseAndSwine__ThirdParty__MentalTools____MentalTools__Bezier").
		var keys = names.Select(n => n.Replace("-", "_").Replace(".", "__") + "____").ToList();
		foreach (var instruction in type.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions))
		{
			if (instruction.OpCode != OpCodes.Ldstr || instruction.Operand is not string text)
				continue;
			foreach (var key in keys.Where(k => text.StartsWith(k, StringComparison.Ordinal)))
				text = Marker + "____" + text[key.Length..];
			foreach (var name in names.Where(n => text.EndsWith(", " + n, StringComparison.Ordinal)))
				text = text[..^name.Length] + Marker;
			instruction.Operand = text;
		}
		var line = IlNamespaces.FactoryRegistrations(module, null, IlProof.Name, problems).Single();
		var list = line[(line.IndexOf("): ", StringComparison.Ordinal) + 3)..];
		var registrations = list.Length == 0 ? new List<string>() : list.Split("; ").ToList();
		// With few types the generator calls the registrations from Register
		// itself, without chunks: those calls count as the chunks' do.
		var chunks = type.Methods.Where(m => Regex.IsMatch(m.Name, @"^Register_\d+$")).ToHashSet();
		bool Registers(Instruction i) => i.OpCode == OpCodes.Call && i.Operand is MethodDefinition d && d.DeclaringType == type
			&& (chunks.Contains(d) || d.Name.StartsWith("register ", StringComparison.Ordinal));
		foreach (var method in type.Methods.Where(m => m.HasBody && !chunks.Contains(m) && !m.Name.StartsWith("register ", StringComparison.Ordinal)))
		{
			registrations.AddRange(method.Body.Instructions.Where(Registers).Select(i => ((MethodDefinition)i.Operand).Name)
				.Where(n => n.StartsWith("register ", StringComparison.Ordinal)));
			RemoveInstructions(method, Registers);
		}
		foreach (var chunk in chunks)
			type.Methods.Remove(chunk);
		type.Name = Marker + "__SFR";
		return registrations;
	}

	// A method body without some instructions, in a new body so that the
	// dump's offsets and size are the same for every build that differs only
	// by them: a branch or exception region at a removed instruction moves to
	// the next one kept, and the offsets are counted again (the size of a new
	// body reads 0).
	private static void RemoveInstructions(MethodDefinition method, Func<Instruction, bool> remove, bool always = false)
	{
		var old = method.Body;
		if (!always && !old.Instructions.Any(remove))
			return;
		var kept = old.Instructions.Where(i => !remove(i)).ToList();
		Instruction? Next(Instruction? instruction)
		{
			while (instruction != null && remove(instruction))
				instruction = instruction.Next;
			return instruction;
		}
		var body = new MethodBody(method) { InitLocals = old.InitLocals, MaxStackSize = old.MaxStackSize };
		foreach (var variable in old.Variables)
			body.Variables.Add(variable);
		foreach (var instruction in kept)
		{
			instruction.Operand = instruction.Operand switch
			{
				Instruction target => Next(target),
				Instruction[] targets => targets.Select(t => Next(t)!).ToArray(),
				var operand => operand,
			};
		}
		foreach (var handler in old.ExceptionHandlers)
		{
			handler.TryStart = Next(handler.TryStart);
			handler.TryEnd = Next(handler.TryEnd);
			handler.HandlerStart = Next(handler.HandlerStart);
			handler.HandlerEnd = Next(handler.HandlerEnd);
			handler.FilterStart = Next(handler.FilterStart);
			body.ExceptionHandlers.Add(handler);
		}
		method.Body = body;
		var offset = 0;
		foreach (var instruction in kept)
		{
			body.Instructions.Add(instruction);
			instruction.Offset = offset;
			offset += instruction.GetSize();
		}
	}

	// The strings of a head assembly that name the split assemblies (see the
	// comment at the top): none may name the split assembly, and "X, Part"
	// must name a type of that part.
	private sealed class NameLookup
	{
		private const string InternalsVisibleTo = "System.Runtime.CompilerServices.InternalsVisibleToAttribute";

		private readonly string m_from;
		private readonly bool m_keepOldNames;
		private readonly Dictionary<string, HashSet<string>?> m_parts = new(StringComparer.Ordinal);
		private readonly List<string> m_folders;

		public NameLookup(string from, IReadOnlyList<string> parts, IReadOnlyList<string> headPaths, List<string> search, bool keepOldNames)
		{
			m_from = from;
			m_keepOldNames = keepOldNames;
			// The parts are found next to the head being dumped first: the
			// search folders hold the base's builds too.
			m_folders = headPaths.Select(p => Path.GetDirectoryName(Path.GetFullPath(p))!).Concat(search).Distinct().ToList();
			foreach (var part in parts)
				m_parts[part] = null;
		}

		public void Check(ModuleDefinition module, List<string> problems)
		{
			void Attributes(string where, ICustomAttributeProvider provider)
			{
				foreach (var attribute in provider.CustomAttributes)
				{
					foreach (var text in attribute.ConstructorArguments.Concat(attribute.Fields.Select(f => f.Argument))
						.Concat(attribute.Properties.Select(p => p.Argument)).SelectMany(Strings))
					{
						// An assembly that granted the split assembly its internals
						// keeps that grant until a follow-up deletes it (the S
						// runbook): it names an assembly that no longer exists, which
						// only the compiler reads and nothing finds a type by.
						if (where == "assembly" && attribute.AttributeType.FullName == InternalsVisibleTo && text == m_from)
							continue;
						Check(where + " [" + attribute.AttributeType.Name + "]", text, problems);
					}
				}
			}
			Attributes("assembly", module.Assembly);
			Attributes("module", module);
			foreach (var type in module.GetTypes())
			{
				var name = IlProof.Name(type);
				Attributes(name, type);
				foreach (var field in type.Fields)
				{
					if (field.HasConstant && field.Constant is string constant)
						Check(name + "::" + field.Name, constant, problems);
					Attributes(name + "::" + field.Name, field);
				}
				foreach (var property in type.Properties)
					Attributes(name + "::" + property.Name, property);
				foreach (var e in type.Events)
					Attributes(name + "::" + e.Name, e);
				foreach (var method in type.Methods)
				{
					Attributes(name + "::" + method.Name, method);
					Attributes(name + "::" + method.Name + " return", method.MethodReturnType);
					foreach (var parameter in method.Parameters)
						Attributes(name + "::" + method.Name + " " + parameter.Name, parameter);
					if (!method.HasBody)
						continue;
					foreach (var instruction in method.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr))
						Check(name + "::" + method.Name, (string)instruction.Operand, problems);
				}
			}
		}

		// The strings of an attribute argument, in arrays too.
		private static IEnumerable<string> Strings(CustomAttributeArgument argument) => argument.Value switch
		{
			string text => new[] { text },
			CustomAttributeArgument inner => Strings(inner),
			CustomAttributeArgument[] items => items.SelectMany(Strings),
			_ => Array.Empty<string>(),
		};

		private void Check(string where, string text, List<string> problems)
		{
			if (!m_keepOldNames && (text == m_from || Regex.IsMatch(text, "(?:^|,)\\s*" + Regex.Escape(m_from) + "\\s*(?=$|[,\\]])")))
				problems.Add($"{where}: \"{text}\" still names {m_from}, which the head does not have");
			if (Qualified(text) is not { } name || !m_parts.ContainsKey(name.Assembly))
				return;
			var part = name.Assembly;
			var types = Types(part);
			if (types == null)
				problems.Add($"{where}: \"{text}\" names {part}, which is not next to the head or in the search folders");
			else if (name.Type.Length > 0 && !types.Contains(name.Type))
				problems.Add($"{where}: \"{text}\" names a type {part} does not define");
		}

		// The reflection names ("Ns.Outer+Inner") of the types a part defines.
		private HashSet<string>? Types(string part)
		{
			if (m_parts[part] is { } known)
				return known;
			var path = m_folders.Select(f => Path.Combine(f, part + ".dll")).FirstOrDefault(File.Exists);
			if (path == null)
				return null;
			using var assembly = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { ReadSymbols = false });
			return m_parts[part] = assembly.MainModule.GetTypes().Select(t => t.FullName.Replace('/', '+')).ToHashSet(StringComparer.Ordinal);
		}
	}

	// An assembly-qualified type name ("Ns.Outer+Inner, Assembly, Version=…,
	// Culture=…, PublicKeyToken=…"), split at its top-level commas (a generic
	// type's arguments are in brackets): the type (empty for a fragment such
	// as ", Assembly-CSharp" that code appends to a name), the assembly, and
	// the qualifiers after it as written. Null for text with no comma.
	internal static (string Type, string Assembly, string Qualifiers)? Qualified(string text)
	{
		var parts = new List<string>();
		var depth = 0;
		var start = 0;
		for (var i = 0; i < text.Length; i++)
		{
			if (text[i] == '[')
				depth++;
			else if (text[i] == ']')
				depth--;
			else if (text[i] == ',' && depth == 0)
			{
				parts.Add(text[start..i]);
				start = i + 1;
			}
		}
		parts.Add(text[start..]);
		if (parts.Count < 2 || depth != 0)
			return null;
		return (parts[0].Trim(), parts[1].Trim(), string.Join(",", parts.Skip(2).Select(p => p.Trim())));
	}

	// An entry may only move a name from the split assembly to one of its
	// parts: "T, FROM[, qualifiers]" to "T, PART[, the same qualifiers]" with
	// the same T, or the bare "FROM" to "PART". Anything else would let the
	// allowlist hide a change.
	internal static void ValidateStrings(IReadOnlyList<StringMigration> strings, string from, IReadOnlyList<string> parts, List<string> problems)
	{
		foreach (var entry in strings.Distinct())
		{
			string? reason;
			if (entry.Old == from)
				reason = parts.Contains(entry.New) ? null : $"\"{entry.New}\" is not one of {string.Join(", ", parts)}";
			else if (Qualified(entry.Old) is { } old && old.Assembly == from)
			{
				var updated = Qualified(entry.New);
				reason = updated == null ? $"\"{entry.New}\" is not an assembly-qualified name"
					: updated.Value.Type != old.Type ? $"it names the type {updated.Value.Type}, not {old.Type}"
					: !parts.Contains(updated.Value.Assembly) ? $"{updated.Value.Assembly} is not one of {string.Join(", ", parts)}"
					: updated.Value.Qualifiers != old.Qualifiers ? $"its version, culture or key \"{updated.Value.Qualifiers}\" is not \"{old.Qualifiers}\""
					// The split rewrites only "T, FROM" with certainty (AssemblySplit
					// sites refuses the rest); a full identity is rewritten by hand
					// before the split, so the allowlist never carries one.
					: old.Qualifiers.Length > 0 ? $"\"{entry.Old}\" is a full identity, which the split does not rewrite"
					: null;
			}
			else
				reason = $"\"{entry.Old}\" does not name {from}";
			if (reason != null)
				problems.Add($"string migration {entry.Assembly} {entry.Member} \"{entry.Old}\" -> \"{entry.New}\": {reason}");
		}
	}

	// The whitelisted string changes, made in the base before it is dumped.
	internal static void ApplyStrings(ModuleDefinition module, IReadOnlyList<StringMigration> strings, bool atMost, List<string> problems)
	{
		var assembly = module.Assembly.Name.Name;
		foreach (var group in strings.Where(s => s.Assembly == assembly).GroupBy(s => s))
		{
			var (typeName, member) = group.Key.Member.Split("::", 2) is [var t, var m] ? (t, m) : (group.Key.Member, (string?)null);
			var type = module.GetTypes().FirstOrDefault(t => t.FullName == typeName);
			var found = 0;
			if (type != null)
			{
				var scope = member == null ? IlProof.WithNested(type).ToList() : new List<TypeDefinition> { type };
				foreach (var method in scope.SelectMany(t => t.Methods).Where(m => (member == null || m.Name == member) && m.HasBody))
				{
					foreach (var instruction in method.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == group.Key.Old))
					{
						instruction.Operand = group.Key.New;
						found++;
					}
				}
				foreach (var field in scope.SelectMany(t => t.Fields).Where(f => (member == null || f.Name == member) && f.HasConstant && f.Constant as string == group.Key.Old))
				{
					field.Constant = group.Key.New;
					found++;
				}
			}
			var wanted = group.Count();
			if (atMost ? found > wanted : found != wanted)
				problems.Add($"{group.Key.Member}: \"{group.Key.Old}\" occurs {found} time(s), the string migrations list {wanted}");
		}
	}
}
