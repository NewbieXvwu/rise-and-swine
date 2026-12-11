using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SourceProof;

// Pairs the compiler-generated types and methods of two builds by what they
// belong to, not by the compiler's ordinal. Deleting a private method moves
// the ordinal of every later generated type (`<M>d__5` -> `<M>d__4`,
// `<>c__DisplayClass12_0` -> `11_0`); the name a reference dumps must be the
// same on both sides or the IL comparison sees a change that is only
// bookkeeping. A pair is made only when the base and head entries have the
// same owner, kind, stable ordinal (the lambda/local-function ordinal, which
// does not depend on the method's position) and, when several entries share
// that key, the same signature and body fingerprint. Two entries with the same
// key and fingerprint are ambiguous and fail; a reference to an unpaired
// entry keeps its own name, so a retargeted `ldftn` or `newobj` still differs.
internal static class GeneratedNames
{
	internal sealed class Map
	{
		public Dictionary<string, string> Types { get; } = new(StringComparer.Ordinal);
		public Dictionary<string, string> Methods { get; } = new(StringComparer.Ordinal);

		// The delegate cache of a lambda (`<>9__5_0` beside `<A>b__5_0`), by
		// `Type::field`; it carries the same method ordinal as the lambda.
		public Dictionary<string, string> Fields { get; } = new(StringComparer.Ordinal);
	}

	internal sealed record Entry(TypeDefinition Type, string Key, string Fingerprint);
	internal sealed record MethodEntry(TypeDefinition Type, MethodDefinition Method, string Key, string Fingerprint);

	private sealed record Pairing(Entry Base, Entry Head, string Canonical);

	[ThreadStatic]
	private static Dictionary<string, int> s_methodIndex = new(StringComparer.Ordinal);

	// The compiler's method ordinal in a generated name: `<M>d__5`,
	// `<M>b__5_0`, `<M>c__DisplayClass5_0`, `<M>g__Local|5_0` and the
	// `<>c__DisplayClass5_0` form. Only used for a pairing fingerprint; the
	// proof itself never rewrites text with it.
	private static readonly Regex Ordinal = new(@"(<>|<[^<>/]+>)(d__|b__|c__DisplayClass|g__[^|<>/]*\|)\d+", RegexOptions.Compiled);

	public static (List<Entry> Types, List<MethodEntry> Methods) Build(string path, List<string> search)
	{
		using var resolver = new DefaultAssemblyResolver();
		foreach (var directory in search)
			resolver.AddSearchDirectory(directory);
		var parameters = new ReaderParameters { ReadSymbols = false, ReadingMode = ReadingMode.Immediate, AssemblyResolver = resolver };
		using var assembly = AssemblyDefinition.ReadAssembly(path, parameters);
		return Build(assembly.MainModule);
	}

	// The generated types and methods of a module already read: a module
	// changed in memory (IlMoves) or a member rename's base after the mapping.
	public static (List<Entry> Types, List<MethodEntry> Methods) Build(ModuleDefinition module)
	{
		var entries = new List<Entry>();
		var methods = new List<MethodEntry>();
		foreach (var type in module.GetTypes())
		{
			var generatedType = type.Name.StartsWith('<')
				&& type.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute");
			if (generatedType)
			{
				var parsed = Parse(type.Name);
				var owner = Owner(type, module);
				var key = $"{owner}|{parsed.Kind}|{parsed.Ordinal}";
				entries.Add(new Entry(type, key, Fingerprint(type)));
			}
			else
			{
				foreach (var method in type.Methods.Where(m => m.Name.StartsWith('<')))
					methods.Add(new MethodEntry(type, method, MethodKey(method), MethodFingerprint(method)));
			}
		}
		return (entries, methods);
	}

	// Only the generated types and methods that belong to the given types
	// (by full name): a generated type through the types it is nested in.
	public static (List<Entry> Types, List<MethodEntry> Methods) Only((List<Entry> Types, List<MethodEntry> Methods) build, HashSet<string> types)
	{
		static TypeDefinition OwnerType(TypeDefinition type)
		{
			while (type.Name.StartsWith('<') && type.DeclaringType != null)
				type = type.DeclaringType;
			return type;
		}
		return (build.Types.Where(e => types.Contains(OwnerType(e.Type).FullName)).ToList(),
			build.Methods.Where(e => types.Contains(OwnerType(e.Type).FullName)).ToList());
	}

	public static (Map Base, Map Head, List<string> Problems) Pair(
		(List<Entry> Types, List<MethodEntry> Methods) baseBuild,
		(List<Entry> Types, List<MethodEntry> Methods) headBuild)
	{
		s_methodIndex = new Dictionary<string, int>(StringComparer.Ordinal);
		var baseEntries = baseBuild.Types;
		var headEntries = headBuild.Types;
		var problems = new List<string>();
		var pairs = new List<Pairing>();
		foreach (var group in baseEntries.Concat(headEntries).GroupBy(e => e.Key, StringComparer.Ordinal))
		{
			var b = group.Where(e => baseEntries.Contains(e)).ToList();
			var h = group.Where(e => headEntries.Contains(e)).ToList();
			if (b.Count == 0 || h.Count == 0)
				continue;
			if (b.Count == 1 && h.Count == 1)
			{
				pairs.Add(new Pairing(b[0], h[0], group.Key));
				continue;
			}
			foreach (var fingerprint in b.Select(e => e.Fingerprint).Distinct(StringComparer.Ordinal).ToList())
			{
				var bf = b.Where(e => e.Fingerprint == fingerprint).ToList();
				var hf = h.Where(e => e.Fingerprint == fingerprint).ToList();
				if (bf.Count == 1 && hf.Count == 1)
				{
					pairs.Add(new Pairing(bf[0], hf[0], group.Key + "|" + fingerprint));
					b.Remove(bf[0]);
					h.Remove(hf[0]);
				}
			}
			if (b.Count > 0 && h.Count > 0)
				problems.Add($"{group.Key}: {b.Count} base and {h.Count} head generated types share a key but cannot be paired");
			else if (b.Count > 1 || h.Count > 1)
				problems.Add($"{group.Key}: more than one generated type has the same key and fingerprint");
		}
		var maps = (Base: new Map(), Head: new Map());
		var typeIndex = 0;
		foreach (var pair in pairs.OrderBy(p => p.Base.Type.MetadataToken.ToInt32()))
		{
			var parsed = Parse(pair.Base.Type.Name);
			var canonical = $"{parsed.Prefix}{parsed.Kind}#{typeIndex++}";
			maps.Base.Types[pair.Base.Type.FullName] = canonical;
			maps.Head.Types[pair.Head.Type.FullName] = canonical;
			PairMethods(pair.Base.Type, pair.Head.Type, maps, problems);
		}
		PairNormalMethods(baseBuild.Methods, headBuild.Methods, maps, problems);
		return (maps.Base, maps.Head, problems);
	}

	private static void PairNormalMethods(List<MethodEntry> baseMethods, List<MethodEntry> headMethods, (Map Base, Map Head) maps, List<string> problems)
	{
		foreach (var group in baseMethods.Concat(headMethods).GroupBy(e => e.Type.FullName + "|" + e.Key, StringComparer.Ordinal))
		{
			var bg = group.Where(e => baseMethods.Contains(e)).ToList();
			var hg = group.Where(e => headMethods.Contains(e)).ToList();
			if (bg.Count == 0 || hg.Count == 0)
				continue;
			var candidates = new List<(MethodEntry Base, MethodEntry Head)>();
			if (bg.Count == 1 && hg.Count == 1)
				candidates.Add((bg[0], hg[0]));
			else
			{
				foreach (var fingerprint in bg.Select(e => e.Fingerprint).Distinct(StringComparer.Ordinal).ToList())
				{
					var bf = bg.Where(e => e.Fingerprint == fingerprint).ToList();
					var hf = hg.Where(e => e.Fingerprint == fingerprint).ToList();
					if (bf.Count == 1 && hf.Count == 1)
					{
						candidates.Add((bf[0], hf[0]));
						bg.Remove(bf[0]);
						hg.Remove(hf[0]);
					}
				}
				if (bg.Count > 0 && hg.Count > 0)
					problems.Add($"{group.Key}: generated methods share a key but cannot be paired");
			}
			foreach (var (baseMethod, headMethod) in candidates)
			{
				var parsed = Parse(baseMethod.Method.Name);
				var canonical = $"{parsed.Prefix}{parsed.Kind}#{NextIndex(maps, baseMethod.Type.FullName)}";
				maps.Base.Methods[baseMethod.Method.FullName] = canonical;
				maps.Head.Methods[headMethod.Method.FullName] = canonical;
				PairCache(baseMethod.Type, baseMethod.Method, headMethod.Type, headMethod.Method, canonical, maps);
			}
		}
	}

	private static int NextIndex((Map Base, Map Head) maps, string type)
	{
		if (!s_methodIndex.TryGetValue(type, out var index))
			s_methodIndex[type] = index = 0;
		s_methodIndex[type] = index + 1;
		return index;
	}

	private static void PairMethods(TypeDefinition baseType, TypeDefinition headType, (Map Base, Map Head) maps, List<string> problems)
	{
		var b = baseType.Methods.Where(m => m.Name.StartsWith('<')).ToList();
		var h = headType.Methods.Where(m => m.Name.StartsWith('<')).ToList();
		var methodIndex = 0;
		foreach (var group in b.Concat(h).GroupBy(m => MethodKey(m), StringComparer.Ordinal))
		{
			var bg = group.Where(m => b.Contains(m)).ToList();
			var hg = group.Where(m => h.Contains(m)).ToList();
			if (bg.Count == 0 || hg.Count == 0)
				continue;
			var candidates = new List<(MethodDefinition Base, MethodDefinition Head)>();
			if (bg.Count == 1 && hg.Count == 1)
				candidates.Add((bg[0], hg[0]));
			else
			{
				foreach (var fingerprint in bg.Select(MethodFingerprint).Distinct(StringComparer.Ordinal).ToList())
				{
					var bf = bg.Where(m => MethodFingerprint(m) == fingerprint).ToList();
					var hf = hg.Where(m => MethodFingerprint(m) == fingerprint).ToList();
					if (bf.Count == 1 && hf.Count == 1)
					{
						candidates.Add((bf[0], hf[0]));
						bg.Remove(bf[0]);
						hg.Remove(hf[0]);
					}
				}
				if (bg.Count > 0 && hg.Count > 0)
					problems.Add($"{baseType.FullName}/{group.Key}: generated methods share a key but cannot be paired");
			}
			foreach (var (baseMethod, headMethod) in candidates)
			{
				var parsed = Parse(baseMethod.Name);
				var canonical = $"{parsed.Prefix}{parsed.Kind}#{methodIndex++}";
				maps.Base.Methods[baseMethod.FullName] = canonical;
				maps.Head.Methods[headMethod.FullName] = canonical;
				PairCache(baseType, baseMethod, headType, headMethod, canonical, maps);
			}
		}
	}

	// A lambda `<A>b__5_0` that captures nothing is cached in the static field
	// `<>9__5_0` of the same type. When the lambdas pair, their caches pair
	// too, under a name built from the lambda's canonical name. A cache on
	// one side only keeps its own name, so it still differs.
	private static void PairCache(TypeDefinition baseType, MethodDefinition baseMethod, TypeDefinition headType, MethodDefinition headMethod,
		string canonical, (Map Base, Map Head) maps)
	{
		var baseField = CacheField(baseType, baseMethod);
		var headField = CacheField(headType, headMethod);
		if (baseField == null || headField == null)
			return;
		maps.Base.Fields[baseType.FullName + "::" + baseField.Name] = "<>9__" + canonical;
		maps.Head.Fields[headType.FullName + "::" + headField.Name] = "<>9__" + canonical;
	}

	private static FieldDefinition? CacheField(TypeDefinition type, MethodDefinition lambda)
	{
		var close = lambda.Name.IndexOf('>');
		if (close < 0 || !lambda.Name.AsSpan(close + 1).StartsWith("b__"))
			return null;
		var name = "<>9__" + lambda.Name[(close + 4)..];
		return type.Fields.FirstOrDefault(f => f.Name == name && f.IsStatic);
	}

	// The signature in a key leaves out the ordinals of generated types: a
	// local function that captures a local takes its closure struct
	// (`<>c__DisplayClass5_0`) by reference, so the ordinal is in its
	// parameters too.
	private static string MethodKey(MethodDefinition method)
	{
		var parsed = Parse(method.Name);
		return $"{parsed.Prefix}|{parsed.Kind}|{parsed.Ordinal}|{Ordinal.Replace(Signature(method), "$1$2#")}";
	}

	private static string Signature(MethodReference method) =>
		IlProof.Name(method.ReturnType) + "(" + string.Join(",", method.Parameters.Select(p => IlProof.Name(p.ParameterType))) + ")";

	private static (string Prefix, string Kind, int Ordinal) Parse(string name)
	{
		if (!name.StartsWith('<'))
			return ("", "", 0);
		var close = name.IndexOf('>');
		if (close < 0)
			return ("", "", 0);
		var prefix = name[..(close + 1)];
		var rest = name[(close + 1)..];
		if (rest.StartsWith("d__"))
			return (prefix, "d__", 0);
		if (rest.StartsWith("b__"))
			return (prefix, "b__", LastOrdinal(rest));
		if (rest.StartsWith("c__DisplayClass"))
			return (prefix, "c__DisplayClass", LastOrdinal(rest));
		if (rest.StartsWith("g__"))
		{
			var bar = rest.IndexOf('|');
			return (prefix, bar < 0 ? rest : rest[..bar], LastOrdinal(rest));
		}
		if (rest == "c")
			return (prefix, "c", 0);
		return (prefix, rest, 0);
	}

	private static int LastOrdinal(string text)
	{
		var underscore = text.LastIndexOf('_');
		var number = underscore < 0 ? text : text[(underscore + 1)..];
		return int.TryParse(number, out var value) ? value : 0;
	}

	private static string Owner(TypeDefinition type, ModuleDefinition module)
	{
		if (type.DeclaringType == null)
			return type.Name;
		foreach (var method in module.GetTypes().SelectMany(t => t.Methods))
		{
			foreach (var attribute in method.CustomAttributes)
			{
				if (attribute.AttributeType.Name is not ("IteratorStateMachineAttribute" or "AsyncStateMachineAttribute"))
					continue;
				if (attribute.ConstructorArguments.Count == 1 && attribute.ConstructorArguments[0].Value is TypeReference stateMachine
					&& stateMachine.FullName == type.FullName)
					return method.FullName;
			}
		}
		var parsed = Parse(type.Name);
		if (parsed.Prefix.Length > 0 && parsed.Prefix != "<>")
			return type.DeclaringType!.FullName + "::" + parsed.Prefix;
		var prefixes = type.Methods.Select(m => Parse(m.Name).Prefix)
			.Where(p => p.Length > 0 && p != "<>").Distinct(StringComparer.Ordinal).ToList();
		if (prefixes.Count == 1)
			return type.DeclaringType!.FullName + "::" + prefixes[0];
		return type.DeclaringType!.FullName + "::" + (type.Name == "<>c" ? "<>c" : "<>c__DisplayClass");
	}

	private static string Fingerprint(TypeDefinition type)
	{
		var builder = new StringBuilder();
		builder.Append(type.Attributes).Append('|').Append(type.BaseType == null ? "" : IlProof.Name(type.BaseType)).Append('|');
		foreach (var field in type.Fields)
			builder.Append("F|").Append(field.Attributes).Append('|').Append(IlProof.Name(field.FieldType)).Append('|').Append(field.Name).Append('|');
		foreach (var method in type.Methods)
			builder.Append("M|").Append(MethodKey(method)).Append('|').Append(MethodFingerprint(method)).Append('|');
		return Ordinal.Replace(builder.ToString(), "$1$2#");
	}

	private static string MethodFingerprint(MethodDefinition method)
	{
		var builder = new StringBuilder();
		builder.Append(Signature(method)).Append('|');
		if (!method.HasBody)
			return builder.ToString();
		foreach (var instruction in method.Body.Instructions)
		{
			builder.Append(instruction.OpCode.Name).Append('|');
			builder.Append(instruction.Operand switch
			{
				null => "",
				MethodReference m => IlProof.Name(m),
				FieldReference f => IlProof.Name(f),
				TypeReference t => IlProof.Name(t),
				string s => s,
				_ => instruction.Operand.ToString() ?? "",
			}).Append('|');
		}
		return Ordinal.Replace(builder.ToString(), "$1$2#");
	}
}
