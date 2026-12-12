using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SourceProof;

// Compares two builds of one assembly as normalized text: declarations,
// signatures, attributes, constants, field data, marshalling, P/Invoke and
// security metadata, resources and every method body (locals, instructions
// with their operands resolved to names, branch targets and exception
// regions). Every type is written with the assembly or module it comes from,
// so a call that moves to an identically named type in another assembly is a
// difference. The module version ID, the debug directory and the symbols are
// not read, so build identity and source paths do not count as differences.
internal static class IlProof
{
	public static int Run(string basePath, string headPath, string? dumpDir, List<string> search, bool localNames = false,
		List<FormatShared.MemberRename>? memberRenames = null, IReadOnlyCollection<string>? skipBodies = null,
		bool generatedNames = false, IlNamespaces.Map? namespaceMap = null, bool partialSplit = false,
		IReadOnlyCollection<string>? dropAttributes = null, bool player = false)
	{
		List<string> a, b;
		if (dropAttributes is { Count: > 0 } && (namespaceMap != null || memberRenames != null))
			throw new ArgumentException("--drop-attribute goes with a plain comparison, not with --namespace-map or --member-renames");
		// --drop-attribute: custom attributes of these types are left out of
		// both dumps (H3c deletes every [FormerlySerializedAs]).
		Func<ICustomAttributeProvider, CustomAttribute, bool>? drop = dropAttributes is { Count: > 0 }
			? (_, attribute) => dropAttributes.Contains(attribute.AttributeType.FullName)
			: null;
		var renamed = "";
		if (partialSplit)
		{
			if (namespaceMap != null || memberRenames != null || generatedNames || skipBodies is { Count: > 0 } || drop != null)
				throw new ArgumentException("--partial-split is a proof of its own; run it without the other mappings");
			return IlLayout.Run(basePath, headPath, dumpDir, search, localNames);
		}
		if (namespaceMap != null && (memberRenames != null || generatedNames || skipBodies is { Count: > 0 }))
			throw new ArgumentException("--namespace-map is a proof of its own; run it without the other mappings");
		if (memberRenames != null && skipBodies is { Count: > 0 })
			throw new ArgumentException("--member-renames and --skip-body are separate proofs; run them one at a time");
		if (namespaceMap != null)
		{
			var problems = new List<string>();
			var moved = 0;
			var baseOrder = new List<string>();
			var headOrder = new List<string>();
			a = Dump(basePath, search, localNames, namespaceMap: namespaceMap, problems: problems, moved: m => moved = m, order: baseOrder);
			b = Dump(headPath, search, localNames, namespaceMap: namespaceMap, mapBase: false, problems: problems, order: headOrder);
			foreach (var problem in problems)
				Console.WriteLine($"{Path.GetFileName(basePath)}: {problem}");
			if (problems.Count > 0)
				return 1;
			// Unity compiles the sources sorted by path, so moves reorder the type
			// definitions: how many top-level types are in another place.
			var places = baseOrder.Zip(headOrder).Count(p => p.First != p.Second);
			renamed = $", {moved} types under their new names, MonoScript tables compared decoded, types compared in name order"
				+ $" ({places} of {baseOrder.Count} top-level type definitions in another place)";
		}
		else if (memberRenames == null)
		{
			GeneratedNames.Map? baseNames = null, headNames = null;
			if (generatedNames)
			{
				var pairing = GeneratedNames.Pair(GeneratedNames.Build(basePath, search), GeneratedNames.Build(headPath, search));
				if (pairing.Problems.Count > 0)
				{
					foreach (var problem in pairing.Problems)
						Console.WriteLine($"{Path.GetFileName(basePath)}: {problem}");
					return 1;
				}
				baseNames = pairing.Base;
				headNames = pairing.Head;
			}
			a = Dump(basePath, search, localNames, skipAttribute: drop, skipBodies: skipBodies, generatedMap: baseNames);
			b = Dump(headPath, search, localNames, skipAttribute: drop, skipBodies: skipBodies, generatedMap: headNames);
		}
		else
		{
			var result = IlRenames.Dump(basePath, headPath, search, localNames, memberRenames, generatedNames, player);
			if (result.Problems.Count > 0)
			{
				foreach (var problem in result.Problems)
					Console.WriteLine($"{Path.GetFileName(basePath)}: {problem}");
				return 1;
			}
			(a, b) = (result.Base, result.Head);
			renamed = $", {result.Renamed} names renamed by the mapping, {result.Attributes} requested attributes"
				+ (result.Accessors.Length > 0 ? ", " + result.Accessors : "");
		}
		if (dumpDir != null)
		{
			Directory.CreateDirectory(dumpDir);
			var name = Path.GetFileNameWithoutExtension(basePath);
			File.WriteAllLines(Path.Combine(dumpDir, name + ".base.il.txt"), a);
			File.WriteAllLines(Path.Combine(dumpDir, name + ".head.il.txt"), b);
		}
		var difference = FirstDifference(a, b);
		if (difference != null)
		{
			Console.WriteLine($"{Path.GetFileName(basePath)}: {difference}");
			return 1;
		}
		var methods = a.Count(l => l.StartsWith("  method ", StringComparison.Ordinal));
		var instructions = a.Count(l => l.StartsWith("      IL_", StringComparison.Ordinal));
		Console.WriteLine($"{Path.GetFileName(basePath)}: identical ({methods} methods, {instructions} instructions, {a.Count} dump lines{renamed})");
		return 0;
	}

	public static string? FirstDifference(List<string> a, List<string> b)
	{
		var count = Math.Min(a.Count, b.Count);
		for (var i = 0; i < count; i++)
		{
			if (a[i] != b[i])
				return $"first difference at dump line {i + 1}\n  base: {a[i]}\n  head: {b[i]}";
		}
		return a.Count == b.Count ? null : $"dump length changed from {a.Count} to {b.Count} lines";
	}

	// Set while a module is dumped with localNames: the compiler-generated
	// fields that carry a local variable's name, and the name they get instead.
	[ThreadStatic]
	private static Dictionary<(string Type, string Field), string>? s_localFields;

	// Set while a module is dumped with skipAttribute: the custom attributes
	// left out of the dump (the attributes a member rename inserted).
	[ThreadStatic]
	private static Func<ICustomAttributeProvider, CustomAttribute, bool>? s_skipAttribute;

	// Set while a module is dumped with skipBodies: the methods whose bodies
	// are left out (`Type::Method`, nested types with '/'), for a control-flow
	// rewrite whose paths PathProof compares instead; their declarations are
	// still compared.
	[ThreadStatic]
	private static HashSet<string>? s_skipBodies;

	// Set while a module is dumped with generatedMap: the canonical names of
	// the generated types and methods the two builds pair, by full name.
	[ThreadStatic]
	private static GeneratedNames.Map? s_generatedMap;

	// Set while the base of a namespace pass is dumped (IlNamespaces): the new
	// full name of each moved top-level type, by assembly and old full name,
	// and the name of the assembly being dumped.
	[ThreadStatic]
	private static Dictionary<(string Assembly, string Name), string>? s_typeMap;

	[ThreadStatic]
	private static string? s_thisAssembly;

	// Set while a build is dumped for the assembly split (IlSplit): the names
	// of the split assembly and of the assemblies it splits into, whose types
	// are written with the scope "<split>", and whether the module being
	// dumped is one of them (its own types are then "<split>" too, not "this").
	[ThreadStatic]
	internal static HashSet<string>? s_splitNames;

	[ThreadStatic]
	internal static bool s_splitThis;

	// Set while either side of a namespace pass is dumped: types are dumped in
	// name order, followed by the decoded MonoScript table.
	[ThreadStatic]
	private static List<string>? s_monoScript;

	// Set while either side of a partial split or member move is dumped
	// (IlLayout): methods, properties and events compared as sets, fields in
	// order, nested types by name.
	[ThreadStatic]
	private static IlLayout.State? s_layout;

	// With localNames, the fields the compiler names after locals are compared
	// without those names: locals hoisted into an iterator or async state
	// machine (`<name>5__2`) and locals captured by a lambda (a display-class
	// field named like the local). Renaming a local changes those names and
	// nothing else; every other name, and the fields' order, types and uses,
	// still has to match.
	//
	// transform changes the module in memory before it is dumped (IlRenames).
	public static List<string> Dump(string path, List<string> search, bool localNames = false, Action<ModuleDefinition>? transform = null,
		Func<ICustomAttributeProvider, CustomAttribute, bool>? skipAttribute = null, IReadOnlyCollection<string>? skipBodies = null,
		GeneratedNames.Map? generatedMap = null, IlNamespaces.Map? namespaceMap = null, bool mapBase = true, List<string>? problems = null,
		Action<int>? moved = null, List<string>? order = null, IlLayout.State? layout = null)
	{
		using var resolver = namespaceMap != null ? new IlNamespaces.ReferenceResolver(search) : new DefaultAssemblyResolver();
		foreach (var directory in search)
			resolver.AddSearchDirectory(directory);
		var parameters = new ReaderParameters { ReadSymbols = false, ReadingMode = ReadingMode.Immediate, AssemblyResolver = resolver };
		using var assembly = AssemblyDefinition.ReadAssembly(path, parameters);
		transform?.Invoke(assembly.MainModule);
		s_localFields = localNames ? LocalFields(assembly.MainModule) : null;
		s_skipAttribute = skipAttribute;
		s_skipBodies = skipBodies == null ? null : new HashSet<string>(skipBodies, StringComparer.Ordinal);
		s_generatedMap = generatedMap;
		s_layout = layout;
		if (layout != null)
		{
			problems ??= new List<string>();
			layout.MonoScript = IlNamespaces.DecodeMonoScript(assembly.MainModule, problems);
			layout.UnityObjects = IlLayout.UnityObjectEntries(assembly.MainModule);
			layout.Tail = IlNamespaces.FactoryRegistrations(assembly.MainModule, null, Name, problems);
			layout.Tail.Add(IlNamespaces.CallerInfo(assembly.MainModule, unityOnly: true));
			order?.AddRange(assembly.MainModule.Types.Where(t => !layout.NewTypes.Contains(t.FullName)).Select(t => Name(t)));
		}
		if (namespaceMap != null)
		{
			var unnested = mapBase ? IlNamespaces.Unnest(assembly.MainModule, namespaceMap, problems ?? new List<string>()) : 0;
			s_monoScript = IlNamespaces.MonoScript(assembly.MainModule, mapBase ? namespaceMap : null, problems ?? new List<string>());
			s_thisAssembly = assembly.Name.Name;
			if (mapBase)
			{
				s_typeMap = namespaceMap.Types;
				moved?.Invoke(unnested + assembly.MainModule.Types.Count(t => s_typeMap.ContainsKey((s_thisAssembly, t.FullName))));
			}
			order?.AddRange(assembly.MainModule.Types.Select(t => Name(t)));
			s_monoScript.AddRange(IlNamespaces.FactoryRegistrations(assembly.MainModule, mapBase ? namespaceMap : null, Name,
				problems ?? new List<string>()));
			s_monoScript.Add(IlNamespaces.CallerInfo(assembly.MainModule));
			if (mapBase)
			{
				IlNamespaces.MapStubAttributes(assembly.MainModule, namespaceMap);
				IlNamespaces.MapQualifiedNameStrings(assembly.MainModule, namespaceMap);
			}
		}
		try
		{
			return DumpModule(assembly);
		}
		finally
		{
			s_localFields = null;
			s_skipAttribute = null;
			s_skipBodies = null;
			s_generatedMap = null;
			s_typeMap = null;
			s_thisAssembly = null;
			s_monoScript = null;
			s_layout = null;
		}
	}

	// Dumps an assembly another proof has read and changed in memory
	// (IlRenames keeps both builds open to pair them).
	public static List<string> DumpLoaded(AssemblyDefinition assembly, bool localNames,
		Func<ICustomAttributeProvider, CustomAttribute, bool>? skipAttribute = null, GeneratedNames.Map? generatedMap = null)
	{
		s_localFields = localNames ? LocalFields(assembly.MainModule) : null;
		s_skipAttribute = skipAttribute;
		s_generatedMap = generatedMap;
		try
		{
			return DumpModule(assembly);
		}
		finally
		{
			s_localFields = null;
			s_skipAttribute = null;
			s_generatedMap = null;
		}
	}

	// Dumps an assembly read and changed in memory by the caller (IlMoves),
	// with the generated names paired on the changed module. The bodies of
	// the methods normalized selects are written without offsets, code size,
	// max stack or short branch and macro forms (NormalizedBody); trailer is
	// added at the end (the decoded MonoScript table).
	internal static List<string> DumpLoaded(AssemblyDefinition assembly, GeneratedNames.Map? generatedMap,
		Func<MethodDefinition, bool>? normalized, List<string> trailer)
	{
		s_generatedMap = generatedMap;
		s_normalizedBodies = normalized;
		try
		{
			var lines = DumpModule(assembly);
			lines.AddRange(trailer);
			return lines;
		}
		finally
		{
			s_generatedMap = null;
			s_normalizedBodies = null;
		}
	}

	// Set while IlMoves dumps a build: the methods whose bodies are written
	// in the normalized form.
	[ThreadStatic]
	private static Func<MethodDefinition, bool>? s_normalizedBodies;

	private static Dictionary<(string Type, string Field), string> LocalFields(ModuleDefinition module)
	{
		var map = new Dictionary<(string, string), string>();
		foreach (var type in module.GetTypes())
		{
			if (!type.Name.StartsWith('<')
				|| !type.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute"))
				continue;
			var captured = 0;
			foreach (var field in type.Fields)
			{
				if (field.Name.StartsWith("<>", StringComparison.Ordinal))
					continue;
				var hoisted = field.Name.IndexOf(">5__", StringComparison.Ordinal);
				if (field.Name.StartsWith('<') && hoisted > 0)
					map[(type.FullName, field.Name)] = "<local>" + field.Name[(hoisted + 1)..];
				else if (!field.Name.StartsWith('<'))
					map[(type.FullName, field.Name)] = $"<captured#{captured++}>";
			}
		}
		return map;
	}

	private static string FieldName(TypeReference declaringType, string name) =>
		s_generatedMap != null && s_generatedMap.Fields.TryGetValue(declaringType.GetElementType().FullName + "::" + name, out var cache) ? cache :
		s_typeMap != null ? IlNamespaces.MapDisplayNames(name, s_typeMap, member: true) :
		s_localFields != null && s_localFields.TryGetValue((declaringType.GetElementType().FullName, name), out var normalized) ? normalized : name;

	private static List<string> DumpModule(AssemblyDefinition assembly)
	{
		var lines = new List<string>();
		var module = assembly.MainModule;
		lines.Add($"assembly {assembly.FullName} {assembly.Name.Attributes} {assembly.Name.HashAlgorithm}");
		lines.Add($"module {module.Name} {module.Kind} {module.Architecture} {module.Attributes} {module.Characteristics} {module.RuntimeVersion}");
		AddAttributes(lines, "", assembly);
		AddSecurity(lines, "", assembly);
		AddAttributes(lines, "", module);
		// The compiler lists references in the order the code first uses them,
		// which moved sources change: a namespace pass compares them as a set.
		var sorted = s_monoScript != null || s_layout != null;
		var references = module.AssemblyReferences.Select(r => $"assemblyref {r.FullName} {r.Attributes}");
		lines.AddRange(sorted ? references.OrderBy(r => r, StringComparer.Ordinal) : references);
		var modules = module.ModuleReferences.Select(r => $"moduleref {r.Name}");
		lines.AddRange(sorted ? modules.OrderBy(r => r, StringComparer.Ordinal) : modules);
		foreach (var exported in module.ExportedTypes)
			lines.Add($"exported {exported.FullName} {exported.Attributes} from {Scope(exported.Scope)}");
		foreach (var resource in module.Resources)
			lines.Add(ResourceLine(resource));
		if (s_layout != null)
		{
			// Top-level types in definition order, a type the head adds (a
			// member move's new type) after them by name.
			foreach (var type in module.Types.Where(t => !s_layout.NewTypes.Contains(t.FullName)))
				AddTypeTree(lines, type);
			foreach (var type in module.Types.Where(t => s_layout.NewTypes.Contains(t.FullName)).OrderBy(t => Name(t), StringComparer.Ordinal))
				AddTypeTree(lines, type);
			lines.AddRange(s_layout.Tail);
			return lines;
		}
		if (s_monoScript == null)
		{
			foreach (var type in s_generatedMap == null ? module.GetTypes() : module.Types.SelectMany(InGeneratedOrder))
				AddType(lines, type);
			return lines;
		}
		foreach (var type in module.Types.OrderBy(t => Name(t), StringComparer.Ordinal))
		{
			foreach (var nested in WithNested(type))
				AddType(lines, nested);
		}
		lines.AddRange(s_monoScript);
		return lines;
	}

	// With --generated-names, the compiler's ordinals must not order anything
	// either: Roslyn lists a type's generated nested types by name, so an
	// ordinal that goes from `<>c__DisplayClass9_0` to `10_0` moves the closure
	// behind the others. A type is followed by its other nested types in
	// metadata order, then by its paired generated types in their canonical
	// order, each with its own nested types the same way.
	private static IEnumerable<TypeDefinition> InGeneratedOrder(TypeDefinition type)
	{
		yield return type;
		var nested = type.NestedTypes
			.Select((t, i) => (Type: t, Index: s_generatedMap!.Types.TryGetValue(t.FullName, out var canonical) ? int.MaxValue / 2 + CanonicalIndex(canonical) : i))
			.OrderBy(n => n.Index);
		foreach (var (inner, _) in nested)
			foreach (var nestedType in InGeneratedOrder(inner))
				yield return nestedType;
	}

	private static int CanonicalIndex(string canonical) =>
		int.Parse(canonical[(canonical.LastIndexOf('#') + 1)..], CultureInfo.InvariantCulture);

	// A type and its nested types, in the order Cecil's GetTypes lists them.
	internal static IEnumerable<TypeDefinition> WithNested(TypeDefinition type)
	{
		yield return type;
		foreach (var nested in type.NestedTypes.SelectMany(WithNested))
			yield return nested;
	}

	// A type and its nested types, which a partial split may declare in
	// another order (a part's types come with the file), by name.
	private static void AddTypeTree(List<string> lines, TypeDefinition type)
	{
		AddType(lines, type);
		foreach (var nested in type.NestedTypes.OrderBy(t => Name(t), StringComparer.Ordinal))
			AddTypeTree(lines, nested);
	}

	private static bool IsCompilerGenerated(TypeDefinition type) =>
		type.Name.StartsWith('<') && type.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute");

	// A resource with its contents (an embedded one's SHA-256), so a changed
	// resource is a difference even where its name and type are the same.
	internal static string ResourceLine(Resource resource)
	{
		var detail = resource switch
		{
			EmbeddedResource embedded => Convert.ToHexString(SHA256.HashData(embedded.GetResourceData())),
			LinkedResource linked => "file " + linked.File,
			AssemblyLinkedResource linked => "assembly " + linked.Assembly.FullName,
			_ => "",
		};
		return $"resource {resource.Name} {resource.ResourceType} {resource.Attributes} {detail}";
	}

	internal static void AddType(List<string> lines, TypeDefinition type)
	{
		if (s_layout != null && s_layout.NewTypes.Contains(type.FullName))
			lines.Add($"type {Name(type)} (new in the head: its declaration is not compared)");
		else
		{
			lines.Add($"type {Name(type)} {type.Attributes} base={(type.BaseType == null ? "-" : Name(type.BaseType))} pack={type.PackingSize} size={type.ClassSize}");
			AddGenericParameters(lines, "  ", type);
			foreach (var implementation in type.Interfaces)
			{
				lines.Add($"  implements {Name(implementation.InterfaceType)}");
				AddAttributes(lines, "    ", implementation);
			}
			AddAttributes(lines, "  ", type);
			AddSecurity(lines, "  ", type);
		}
		// With a layout, fields stay in order (their order is the type's
		// layout and what Unity serializes), except in a compiler-generated
		// type, where it is the order the compiler met the code that needed
		// them (the lambda caches of `<>c`, <PrivateImplementationDetails>).
		var fields = type.Fields.Select(field => Block(block =>
		{
			var constant = field.HasConstant ? " = " + Value(field.Constant) : "";
			var data = field.InitialValue is { Length: > 0 } initial ? " data=" + Convert.ToHexString(initial) : "";
			var offset = field.HasLayoutInfo ? $" offset={field.Offset}" : "";
			var rva = field.RVA != 0 ? " rva" : "";
			block.Add($"  field {field.Attributes} {Name(field.FieldType)} {FieldName(type, field.Name)}{constant}{data}{offset}{rva}{Marshal(field)}");
			AddAttributes(block, "    ", field);
		}));
		AddBlocks(lines, fields, s_layout != null && IsCompilerGenerated(type));
		AddBlocks(lines, type.Properties.Select(property => Block(block =>
		{
			var parameters = string.Join(", ", property.Parameters.Select(p => Name(p.ParameterType)));
			block.Add($"  property {property.Attributes} {(property.HasThis ? "instance " : "")}{Name(property.PropertyType)} {Member(property.Name)}[{parameters}] "
				+ $"get={Short(property.GetMethod)} set={Short(property.SetMethod)} other=[{string.Join(", ", property.OtherMethods.Select(Short))}]"
				+ (property.HasConstant ? " = " + Value(property.Constant) : ""));
			AddAttributes(block, "    ", property);
		})), s_layout != null);
		AddBlocks(lines, type.Events.Select(e => Block(block =>
		{
			block.Add($"  event {e.Attributes} {Name(e.EventType)} {Member(e.Name)} add={Short(e.AddMethod)} remove={Short(e.RemoveMethod)} "
				+ $"raise={Short(e.InvokeMethod)} other=[{string.Join(", ", e.OtherMethods.Select(Short))}]");
			AddAttributes(block, "    ", e);
		})), s_layout != null);
		AddBlocks(lines, type.Methods.Select(method => Block(block => AddMethod(block, method))), s_layout != null);
	}

	private static List<string> Block(Action<List<string>> add)
	{
		var block = new List<string>();
		add(block);
		return block;
	}

	// The members' lines, in metadata order or sorted by their whole text
	// (a member's first line names it with its signature).
	private static void AddBlocks(List<string> lines, IEnumerable<List<string>> blocks, bool sorted)
	{
		var list = blocks.ToList();
		if (sorted)
			list.Sort((x, y) => string.CompareOrdinal(string.Join("\n", x), string.Join("\n", y)));
		foreach (var block in list)
			lines.AddRange(block);
	}

	private static string Short(MethodReference? method) => method == null ? "-" : Name(method);

	// A member name, with the base's type names in an explicit interface
	// implementation's name (`IEnumerator<AudioOutput.Playback>.Current`)
	// written as the namespace pass renames them.
	private static string Member(string name) => s_typeMap != null ? IlNamespaces.MapDisplayNames(name, s_typeMap, member: true) : name;

	private static void AddMethod(List<string> lines, MethodDefinition method)
	{
		lines.Add($"  method {method.Attributes} {method.ImplAttributes} {method.SemanticsAttributes} {Name(method)}");
		if (method.HasPInvokeInfo)
			lines.Add($"    pinvoke {method.PInvokeInfo.Module.Name} {method.PInvokeInfo.EntryPoint} {method.PInvokeInfo.Attributes}");
		AddGenericParameters(lines, "    ", method);
		foreach (var overridden in method.Overrides)
			lines.Add($"    overrides {Name(overridden)}");
		AddAttributes(lines, "    ", method);
		AddSecurity(lines, "    ", method);
		lines.Add($"    return {method.MethodReturnType.Attributes}{Marshal(method.MethodReturnType)}"
			+ (method.MethodReturnType.HasConstant ? " = " + Value(method.MethodReturnType.Constant) : ""));
		AddAttributes(lines, "      ", method.MethodReturnType);
		foreach (var parameter in method.Parameters)
		{
			lines.Add($"    param {parameter.Index} {parameter.Attributes} {Name(parameter.ParameterType)} {parameter.Name}"
				+ (parameter.HasConstant ? " = " + Value(parameter.Constant) : "") + Marshal(parameter));
			AddAttributes(lines, "      ", parameter);
		}
		if (!method.HasBody)
			return;
		if (s_skipBodies != null && s_skipBodies.Contains($"{method.DeclaringType.FullName}::{method.Name}"))
		{
			lines.Add("    body compared by paths");
			return;
		}
		var body = method.Body;
		if (s_normalizedBodies != null && s_normalizedBodies(method))
		{
			NormalizedBody(lines, body);
			return;
		}
		// The namespace and layout proofs rewrite a few generated bodies (the
		// MonoScript table's, the factory registrations'), so the size is
		// that of the code dumped; for any other body it is the same number.
		var size = IlNamespaces.Rewritten.Contains(method) || s_monoScript != null || s_layout != null
			? body.Instructions.Sum(i => i.GetSize()) : body.CodeSize;
		lines.Add($"    body maxstack={body.MaxStackSize} initlocals={body.InitLocals} size={size}");
		foreach (var local in body.Variables)
			lines.Add($"      local {local.Index} {Name(local.VariableType)}");
		foreach (var instruction in body.Instructions)
			lines.Add($"      IL_{instruction.Offset:x4} {instruction.OpCode.Name}{Operand(instruction.Operand)}");
		foreach (var handler in body.ExceptionHandlers)
		{
			lines.Add($"      handler {handler.HandlerType} try={Label(handler.TryStart)}..{Label(handler.TryEnd)} "
				+ $"handler={Label(handler.HandlerStart)}..{Label(handler.HandlerEnd)} filter={Label(handler.FilterStart)} "
				+ $"catch={(handler.CatchType == null ? "-" : Name(handler.CatchType))}");
		}
	}

	// A body IlMoves rewrote in memory: the instructions it inserted have no
	// offsets, and the compiler picks the short form of a branch or of an
	// argument, local or constant load by the distance or the number, which
	// an inserted instruction can change. So instructions are numbered,
	// branches name the number they go to, every macro is written in its
	// long form (`ldarg.1` and `ldarg.s 1` are `ldarg 1`, `br.s` is `br`),
	// and the code size and max stack, which follow from the instructions,
	// are left out. Everything else is written as in a plain body, except
	// initlocals in a body with no locals and no localloc: the flag only
	// zeroes those, and the compiler sets it whenever a body outgrows the
	// tiny header (64 bytes), which a field read through the helper can make
	// it do.
	private static void NormalizedBody(List<string> lines, MethodBody body)
	{
		var initLocals = body.HasVariables || body.Instructions.Any(i => i.OpCode.Code == Code.Localloc) ? body.InitLocals.ToString() : "-";
		lines.Add($"    body normalized initlocals={initLocals}");
		foreach (var local in body.Variables)
			lines.Add($"      local {local.Index} {Name(local.VariableType)}");
		var index = new Dictionary<Instruction, int>();
		for (var i = 0; i < body.Instructions.Count; i++)
			index[body.Instructions[i]] = i;
		string Number(Instruction? instruction) => instruction == null ? "-" : index.TryGetValue(instruction, out var n) ? "#" + n : "#?";
		for (var i = 0; i < body.Instructions.Count; i++)
		{
			var instruction = body.Instructions[i];
			var (opcode, operand) = Normalized(instruction, body.Method);
			var text = instruction.Operand switch
			{
				_ when operand != null => " " + operand,
				Instruction target => " " + Number(target),
				Instruction[] targets => " (" + string.Join(", ", targets.Select(Number)) + ")",
				_ => Operand(instruction.Operand),
			};
			lines.Add($"      #{i} {opcode}{text}");
		}
		foreach (var handler in body.ExceptionHandlers)
		{
			lines.Add($"      handler {handler.HandlerType} try={Number(handler.TryStart)}..{Number(handler.TryEnd)} "
				+ $"handler={Number(handler.HandlerStart)}..{Number(handler.HandlerEnd)} filter={Number(handler.FilterStart)} "
				+ $"catch={(handler.CatchType == null ? "-" : Name(handler.CatchType))}");
		}
	}

	// The long form of a macro instruction and its operand, or the opcode as
	// it is and null.
	private static (string OpCode, string? Operand) Normalized(Instruction instruction, MethodDefinition method)
	{
		static string Argument(object? operand) => operand is ParameterDefinition p ? p.Sequence.ToString(CultureInfo.InvariantCulture) : "?";
		static string Local(object? operand) => operand is VariableDefinition v ? v.Index.ToString(CultureInfo.InvariantCulture) : "?";
		var code = instruction.OpCode.Code;
		switch (code)
		{
			case >= Code.Ldarg_0 and <= Code.Ldarg_3:
				return ("ldarg", ((int)(code - Code.Ldarg_0)).ToString(CultureInfo.InvariantCulture));
			case >= Code.Ldloc_0 and <= Code.Ldloc_3:
				return ("ldloc", ((int)(code - Code.Ldloc_0)).ToString(CultureInfo.InvariantCulture));
			case >= Code.Stloc_0 and <= Code.Stloc_3:
				return ("stloc", ((int)(code - Code.Stloc_0)).ToString(CultureInfo.InvariantCulture));
			case Code.Ldarg_S or Code.Ldarg:
				return ("ldarg", Argument(instruction.Operand));
			case Code.Ldarga_S or Code.Ldarga:
				return ("ldarga", Argument(instruction.Operand));
			case Code.Starg_S or Code.Starg:
				return ("starg", Argument(instruction.Operand));
			case Code.Ldloc_S or Code.Ldloc:
				return ("ldloc", Local(instruction.Operand));
			case Code.Ldloca_S or Code.Ldloca:
				return ("ldloca", Local(instruction.Operand));
			case Code.Stloc_S or Code.Stloc:
				return ("stloc", Local(instruction.Operand));
			case >= Code.Ldc_I4_M1 and <= Code.Ldc_I4_8:
				return ("ldc.i4", ((int)(code - Code.Ldc_I4_0)).ToString(CultureInfo.InvariantCulture));
			case Code.Ldc_I4_S:
				return ("ldc.i4", ((sbyte)instruction.Operand).ToString(CultureInfo.InvariantCulture));
			case Code.Ldc_I4:
				return ("ldc.i4", ((int)instruction.Operand).ToString(CultureInfo.InvariantCulture));
		}
		var name = instruction.OpCode.Name;
		if (instruction.OpCode.OperandType == OperandType.ShortInlineBrTarget)
			return (name[..^2], null);
		return (name, null);
	}

	private static string Label(Instruction? instruction) => instruction == null ? "-" : $"IL_{instruction.Offset:x4}";

	private static string Operand(object? operand) => operand switch
	{
		null => "",
		Instruction target => " " + Label(target),
		Instruction[] targets => " (" + string.Join(", ", targets.Select(Label)) + ")",
		VariableDefinition local => $" V_{local.Index}",
		ParameterDefinition parameter => $" A_{parameter.Index}",
		CallSite site => $" callsite {site.CallingConvention} {(site.HasThis ? "instance " : "")}{Name(site.ReturnType)}({string.Join(", ", site.Parameters.Select(p => Name(p.ParameterType)))})",
		TypeReference type => " " + Name(type),
		MethodReference method => " " + Name(method),
		FieldReference field => " " + Name(field),
		_ => " " + Value(operand),
	};

	// Where a type comes from: its assembly (with version and key), a module of
	// this assembly, or "this" for the module being dumped.
	internal static string Scope(IMetadataScope? scope) => scope switch
	{
		AssemblyNameReference assembly when s_splitNames != null && s_splitNames.Contains(assembly.Name) => IlSplit.Marker,
		AssemblyNameReference assembly => assembly.FullName,
		ModuleDefinition when s_splitThis => IlSplit.Marker,
		ModuleDefinition => "this",
		ModuleReference module => "module " + module.Name,
		null => "?",
		_ => scope.Name,
	};

	public static string Name(TypeReference type) => type switch
	{
		GenericInstanceType generic => Name(generic.ElementType) + "<" + string.Join(", ", generic.GenericArguments.Select(Name)) + ">",
		ArrayType array => Name(array.ElementType) + "[" + string.Join(",", array.Dimensions.Select(d => d.ToString())) + "]",
		ByReferenceType byRef => Name(byRef.ElementType) + "&",
		PointerType pointer => Name(pointer.ElementType) + "*",
		PinnedType pinned => Name(pinned.ElementType) + " pinned",
		SentinelType sentinel => Name(sentinel.ElementType) + " sentinel",
		RequiredModifierType required => $"{Name(required.ElementType)} modreq({Name(required.ModifierType)})",
		OptionalModifierType optional => $"{Name(optional.ElementType)} modopt({Name(optional.ModifierType)})",
		FunctionPointerType function => $"method {function.CallingConvention} {Name(function.ReturnType)}*({string.Join(", ", function.Parameters.Select(p => Name(p.ParameterType)))})",
		GenericParameter parameter => (parameter.Type == GenericParameterType.Method ? "!!" : "!") + parameter.Position.ToString(CultureInfo.InvariantCulture),
		_ when s_generatedMap != null && s_generatedMap.Types.TryGetValue(type.FullName, out var canonical) =>
			type.DeclaringType != null ? Name(type.DeclaringType) + "/" + canonical : $"[{Scope(type.Scope)}]{canonical}",
		_ when type.DeclaringType != null => Name(type.DeclaringType) + "/" + type.Name,
		_ when s_typeMap != null && s_typeMap.TryGetValue((type.Scope is ModuleDefinition ? s_thisAssembly! : type.Scope.Name, type.FullName), out var moved) =>
			$"[{Scope(type.Scope)}]{moved}",
		_ => $"[{Scope(type.Scope)}]{type.FullName}",
	};

	public static string Name(MethodReference method)
	{
		var builder = new StringBuilder();
		builder.Append(method.CallingConvention).Append(' ');
		if (method.HasThis)
			builder.Append(method.ExplicitThis ? "instance explicit " : "instance ");
		var name = s_generatedMap != null && s_generatedMap.Methods.TryGetValue(method.FullName, out var canonical)
			? canonical : Member(method.Name);
		builder.Append(Name(method.ReturnType)).Append(' ').Append(Name(method.DeclaringType)).Append("::").Append(name);
		if (method is GenericInstanceMethod generic)
			builder.Append('<').Append(string.Join(", ", generic.GenericArguments.Select(Name))).Append('>');
		else if (method.HasGenericParameters)
			builder.Append('`').Append(method.GenericParameters.Count);
		builder.Append('(').Append(string.Join(", ", method.Parameters.Select(p => Name(p.ParameterType)))).Append(')');
		return builder.ToString();
	}

	internal static string Name(FieldReference field) =>
		$"{Name(field.FieldType)} {Name(field.DeclaringType)}::{FieldName(field.DeclaringType, field.Name)}";

	private static string Marshal(IMarshalInfoProvider provider)
	{
		if (!provider.HasMarshalInfo)
			return "";
		var info = provider.MarshalInfo;
		var detail = info switch
		{
			ArrayMarshalInfo array => $" element={array.ElementType} sizeParameter={array.SizeParameterIndex} size={array.Size} multiplier={array.SizeParameterMultiplier}",
			FixedArrayMarshalInfo fixedArray => $" element={fixedArray.ElementType} size={fixedArray.Size}",
			SafeArrayMarshalInfo safeArray => $" element={safeArray.ElementType}",
			FixedSysStringMarshalInfo fixedString => $" size={fixedString.Size}",
			CustomMarshalInfo custom => $" guid={custom.Guid} native={custom.UnmanagedType} type={(custom.ManagedType == null ? "-" : Name(custom.ManagedType))} cookie={custom.Cookie}",
			_ => "",
		};
		return $" marshal({info.NativeType}{detail})";
	}

	internal static void AddSecurity(List<string> lines, string indent, ISecurityDeclarationProvider provider)
	{
		if (!provider.HasSecurityDeclarations)
			return;
		foreach (var declaration in provider.SecurityDeclarations)
		{
			string blob;
			if (!declaration.HasSecurityAttributes)
				blob = Convert.ToHexString(declaration.GetBlob());
			else
			{
				// Named arguments in the order the blob lists them, as for a
				// custom attribute (DeepSeek's review of #505).
				var orders = SecurityNamedOrders(declaration);
				blob = string.Join("; ", declaration.SecurityAttributes.Select((a, i) => Name(a.AttributeType) + "("
					+ string.Join(", ", InOrder(a, orders?[i], f => $"{f.Name}={Argument(f.Argument)}", p => $"{p.Name}={Argument(p.Argument)}")) + ")"));
				if (orders == null)
					blob += " named-blob " + Convert.ToHexString(declaration.GetBlob());
			}
			lines.Add($"{indent}security {declaration.Action} {blob}");
		}
	}

	private static void AddGenericParameters(List<string> lines, string indent, IGenericParameterProvider provider)
	{
		foreach (var parameter in provider.GenericParameters)
		{
			lines.Add($"{indent}generic {parameter.Position} {parameter.Name} {parameter.Attributes}");
			AddAttributes(lines, indent + "  ", parameter);
			foreach (var constraint in parameter.Constraints)
			{
				lines.Add($"{indent}  constraint {Name(constraint.ConstraintType)}");
				AddAttributes(lines, indent + "    ", constraint);
			}
		}
	}

	internal static void AddAttributes(List<string> lines, string indent, ICustomAttributeProvider provider)
	{
		if (!provider.HasCustomAttributes)
			return;
		foreach (var attribute in provider.CustomAttributes)
		{
			if (s_skipAttribute != null && s_skipAttribute(provider, attribute))
				continue;
			var arguments = attribute.ConstructorArguments.Select(Argument).Concat(NamedArguments(attribute));
			lines.Add($"{indent}attribute {Name(attribute.Constructor)}({string.Join(", ", arguments)})");
		}
	}

	// An attribute's named arguments in the order its blob lists them. Cecil
	// keeps the fields and the properties in two lists, but the runtime sets
	// them in blob order, and a property setter may read a field another
	// argument sets: swapping a field and a property changes what the
	// attribute holds (GPT-6.2-Astra's review of #502). The order is read
	// from the blob; when the blob cannot be read as expected, its bytes are
	// dumped instead, which can only add a difference.
	private static IEnumerable<string> NamedArguments(CustomAttribute attribute)
	{
		var order = attribute.Fields.Count == 0 || attribute.Properties.Count == 0 ? null : NamedOrder(attribute);
		var arguments = InOrder(attribute, order, f => $"field {f.Name}={Argument(f.Argument)}",
			p => $"property {p.Name}={Argument(p.Argument)}");
		return order == null && attribute.Fields.Count > 0 && attribute.Properties.Count > 0
			? arguments.Append("named-blob " + Convert.ToHexString(attribute.GetBlob()))
			: arguments;
	}

	// The named arguments, fields then properties, or in the blob order
	// given (true for a field).
	private static List<string> InOrder(ICustomAttribute attribute, List<bool>? order,
		Func<CustomAttributeNamedArgument, string> field, Func<CustomAttributeNamedArgument, string> property)
	{
		var fields = attribute.Fields.Select(field).ToList();
		var properties = attribute.Properties.Select(property).ToList();
		if (order == null)
			return fields.Concat(properties).ToList();
		int f = 0, p = 0;
		return order.Select(isField => isField ? fields[f++] : properties[p++]).ToList();
	}

	// For each security attribute of a declaration, the blob order of its
	// named arguments (II.23.1.3: '.', the attribute count, and per attribute
	// its type name, the length of the rest and the named arguments, counted
	// as a compressed integer); null when the blob does not read so. A
	// declaration with neither kind mixed needs no order, but is read all
	// the same.
	private static List<List<bool>>? SecurityNamedOrders(SecurityDeclaration declaration)
	{
		try
		{
			var reader = new BlobReader(declaration.GetBlob());
			if (reader.Byte() != (byte)'.' || reader.CompressedLength() != declaration.SecurityAttributes.Count)
				return null;
			var orders = new List<List<bool>>();
			foreach (var attribute in declaration.SecurityAttributes)
			{
				reader.SerString();
				reader.CompressedLength();
				var order = ReadNamed(reader, reader.CompressedLength(), attribute);
				if (order == null)
					return null;
				orders.Add(order);
			}
			return reader.AtEnd ? orders : null;
		}
		catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or InvalidDataException)
		{
			return null;
		}
	}

	// For each named argument in blob order, whether it is a field; null when
	// the blob does not read as ECMA-335 II.23.3 says, or does not match what
	// Cecil decoded.
	private static List<bool>? NamedOrder(CustomAttribute attribute)
	{
		try
		{
			var reader = new BlobReader(attribute.GetBlob());
			if (reader.UInt16() != 1)
				return null;
			foreach (var argument in attribute.ConstructorArguments)
				reader.Skip(argument);
			var order = ReadNamed(reader, reader.UInt16(), attribute);
			return order != null && reader.AtEnd ? order : null;
		}
		catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or InvalidDataException)
		{
			return null;
		}
	}

	// count named arguments read from the blob, checked against what Cecil
	// decoded: for each, whether it is a field. Null when they differ.
	private static List<bool>? ReadNamed(BlobReader reader, int count, ICustomAttribute attribute)
	{
		if (count != attribute.Fields.Count + attribute.Properties.Count)
			return null;
		var order = new List<bool>();
		int field = 0, property = 0;
		for (var i = 0; i < count; i++)
		{
			var kind = reader.Byte();
			reader.FieldOrPropType();
			var name = reader.SerString();
			CustomAttributeNamedArgument named;
			if (kind == 0x53 && field < attribute.Fields.Count)
				named = attribute.Fields[field++];
			else if (kind == 0x54 && property < attribute.Properties.Count)
				named = attribute.Properties[property++];
			else
				return null;
			if (named.Name != name)
				return null;
			reader.Skip(named.Argument);
			order.Add(kind == 0x53);
		}
		return order;
	}

	private sealed class BlobReader
	{
		private readonly byte[] m_blob;
		private int m_position;

		public BlobReader(byte[] blob) => m_blob = blob;

		public bool AtEnd => m_position == m_blob.Length;

		public byte Byte() => m_blob[m_position++];

		public int UInt16() => Byte() | (Byte() << 8);

		private void Advance(int count)
		{
			if (count < 0 || m_position + count > m_blob.Length)
				throw new InvalidDataException("past the end of the blob");
			m_position += count;
		}

		public int CompressedLength()
		{
			var first = Byte();
			if ((first & 0x80) == 0)
				return first;
			if ((first & 0xC0) == 0x80)
				return ((first & 0x3F) << 8) | Byte();
			return ((first & 0x1F) << 24) | (Byte() << 16) | (Byte() << 8) | Byte();
		}

		public string? SerString()
		{
			if (m_blob[m_position] == 0xFF)
			{
				m_position++;
				return null;
			}
			var length = CompressedLength();
			var start = m_position;
			Advance(length);
			return Encoding.UTF8.GetString(m_blob, start, length);
		}

		// A FieldOrPropType: an element type, a boxed object, an enum named
		// by a SerString, or an array of one of those.
		public void FieldOrPropType()
		{
			var type = Byte();
			if (type == 0x1D)
				FieldOrPropType();
			else if (type == 0x55)
				SerString();
		}

		// One value, its encoding told by what Cecil decoded from it: an
		// enum's value is its underlying integer.
		public void Skip(CustomAttributeArgument argument)
		{
			switch (argument.Value)
			{
				case CustomAttributeArgument boxed:
					FieldOrPropType();
					Skip(boxed);
					return;
				case CustomAttributeArgument[] elements:
					if (UInt32() != (uint)elements.Length)
						throw new InvalidDataException("array length");
					foreach (var element in elements)
						Skip(element);
					return;
				case null when argument.Type is ArrayType:
					if (UInt32() != uint.MaxValue)
						throw new InvalidDataException("null array");
					return;
				case null or string or TypeReference:
					SerString();
					return;
				case bool or byte or sbyte:
					Advance(1);
					return;
				case char or short or ushort:
					Advance(2);
					return;
				case int or uint or float:
					Advance(4);
					return;
				case long or ulong or double:
					Advance(8);
					return;
				default:
					throw new InvalidDataException("unknown value " + argument.Value.GetType());
			}
		}

		private uint UInt32() => (uint)(Byte() | (Byte() << 8) | (Byte() << 16) | (Byte() << 24));
	}

	private static string Argument(CustomAttributeArgument argument) =>
		$"{Name(argument.Type)}:{Value(argument.Value)}";

	private static string Value(object? value) => value switch
	{
		null => "null",
		string s => "\"" + Escape(s) + "\"",
		char c => $"'{Escape(c.ToString())}'",
		TypeReference type => "typeof(" + Name(type) + ")",
		CustomAttributeArgument argument => Argument(argument),
		CustomAttributeArgument[] array => "[" + string.Join(", ", array.Select(Argument)) + "]",
		float f => f.ToString("R", CultureInfo.InvariantCulture) + "f" + $"({BitConverter.SingleToInt32Bits(f):x8})",
		double d => d.ToString("R", CultureInfo.InvariantCulture) + "d" + $"({BitConverter.DoubleToInt64Bits(d):x16})",
		IFormattable formattable => value.GetType().Name + ":" + formattable.ToString(null, CultureInfo.InvariantCulture),
		_ => value.GetType().Name + ":" + value,
	};

	private static string Escape(string s)
	{
		var builder = new StringBuilder(s.Length);
		foreach (var c in s)
		{
			if (c < 0x20 || c > 0x7e || c == '"' || c == '\\' || c == '\'')
				builder.Append($"\\u{(int)c:x4}");
			else
				builder.Append(c);
		}
		return builder.ToString();
	}
}
