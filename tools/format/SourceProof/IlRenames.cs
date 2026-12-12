using System.Text;
using FormatShared;
using Mono.Cecil;

namespace SourceProof;

// The IL comparison for a member rename (RenameMembers): the base assembly is
// renamed in memory as the mapping says, then both builds are dumped and must
// be identical, except that the head may carry exactly the attributes the
// mapping asks for. The head is dumped as it is, so a use the rename missed,
// a different name or any other change is still a difference.
//
// Members are found by documentation comment ID, the ID the rename tool reads
// from the compiler (Id writes it as the compiler does; Cecil's own
// DocCommentId puts a nested type's generic arguments in the wrong place), so
// one overload can be renamed and not the others. In the assembly that
// declares a member, renaming it renames what carries its name: the
// definition, every reference to it (also through a generic type instance),
// a property's or event's accessor methods (get_Old, add_Old ...) and backing
// field (<Old>k__BackingField, or the field of a field-like event), and the
// compiler-generated names that start with the method's or accessor's name:
// lambdas, local functions and iterator or async state machines
// (<Old>b__3_0, <Old>g__Local|3_0, <Old>d__3). A generated name is renamed
// only when the head has the renamed name and not the old one, which tells
// two overloads apart without guessing the compiler's method ordinals;
// everything else about the generated members still has to match. In any
// other assembly, references to the member and its accessors are renamed.
//
// A member the base does not have is skipped in a player build (--player)
// when the head has no member of the new name either: a member compiled only
// for the Editor is absent from a player. In the Editor build every mapped
// member of the assembly must be there: RenameMembers read the mapping from
// the Editor's compilations, so one that is not is a mistake in the mapping.
internal static class IlRenames
{
	public sealed record Result(List<string> Base, List<string> Head, List<string> Problems, int Renamed, int Attributes, string Accessors = "");

	private const string FormerlySerializedAs = "UnityEngine.Serialization.FormerlySerializedAsAttribute";
	// I3 step (d) deleted the attribute; the mapping files of the renames
	// before it still ask for it, and their proofs run on those commits.
	private const string LevelDataName = "RiseAndSwine.Core.LevelDataNameAttribute";
	internal const string SerializeField = "UnityEngine.SerializeField";

	private static readonly string[] PropertyAccessors = { "get_", "set_" };
	private static readonly string[] EventAccessors = { "add_", "remove_", "raise_" };

	// Both builds are read and kept open: the base is renamed in memory and,
	// for entries that make properties (IlAccessors), both are changed and
	// their generated names paired before either is dumped. generatedNames
	// pairs them for plain renames too (GeneratedNames).
	public static Result Dump(string basePath, string headPath, List<string> search, bool localNames, IReadOnlyList<MemberRename> renames,
		bool generatedNames = false, bool player = false)
	{
		var problems = new List<string>();
		using var headResolver = Resolver(search);
		using var head = Read(headPath, headResolver);
		using var baseResolver = Resolver(search);
		using var @base = Read(basePath, baseResolver);
		var (headAssembly, headNames, headIds) = Names(head);
		var accessors = renames.Where(r => r.Becomes != null).ToList();
		// What the accessor entries rename: a method to its accessor's name,
		// a field to its new name.
		var plain = renames.Where(r => r.Becomes == null).Concat(IlAccessors.Renames(accessors)).ToList();
		var accessorProof = new IlAccessors(accessors, problems, player);
		accessorProof.Read(@base.MainModule, head.MainModule);
		var gaining = accessorProof.GainingTypes;
		var renamed = Apply(@base.MainModule, plain, headNames, headIds, problems, gaining, player);
		accessorProof.Transform(@base.MainModule, head.MainModule);

		GeneratedNames.Map? baseNames = null, headNamesMap = null;
		if (generatedNames || gaining.Count > 0)
		{
			// A property adds members before the ones after it, which renumbers
			// the lambdas, closures and state machines of its type. Without
			// --generated-names only those types' generated names are paired:
			// everywhere else they must match as they are.
			var baseBuild = GeneratedNames.Build(@base.MainModule);
			var headBuild = GeneratedNames.Build(head.MainModule);
			if (!generatedNames)
			{
				baseBuild = GeneratedNames.Only(baseBuild, gaining);
				headBuild = GeneratedNames.Only(headBuild, gaining);
			}
			var pairing = GeneratedNames.Pair(baseBuild, headBuild);
			problems.AddRange(pairing.Problems);
			(baseNames, headNamesMap) = (pairing.Base, pairing.Head);
		}

		// The requested attributes, by the ID of the head's member: type and
		// argument (null for none).
		var expected = new Dictionary<string, List<(string Type, string? Argument)>>(StringComparer.Ordinal);
		// Only members this assembly declares: another assembly may have a
		// member with the same ID.
		foreach (var rename in plain.Where(r => r.Assembly == headAssembly && headIds.Contains(r.NewMember)))
		{
			if (rename.FormerlySerializedAs)
				Expect(expected, rename.NewMember, FormerlySerializedAs, rename.Old);
			if (rename.LevelDataName)
				Expect(expected, rename.NewMember, LevelDataName, rename.Old);
		}
		foreach (var id in accessorProof.SerializeFields)
			Expect(expected, id, SerializeField, null);
		var attributes = 0;
		var baseDump = IlProof.DumpLoaded(@base, localNames, generatedMap: baseNames);
		var headDump = IlProof.DumpLoaded(head, localNames, generatedMap: headNamesMap, skipAttribute: (provider, attribute) =>
		{
			if (expected.Count == 0 || provider is not (FieldDefinition or PropertyDefinition) || !expected.TryGetValue(Id((MemberReference)provider), out var wanted))
				return false;
			var type = attribute.AttributeType.FullName;
			var inThisModule = attribute.AttributeType.Scope is ModuleDefinition;
			if (type == LevelDataName ? !inThisModule : type is not (FormerlySerializedAs or SerializeField) || inThisModule)
				return false;
			if (attribute.HasFields || attribute.HasProperties)
				return false;
			string? argument = null;
			if (type == SerializeField ? attribute.ConstructorArguments.Count != 0
				: attribute.ConstructorArguments.Count != 1 || (argument = attribute.ConstructorArguments[0].Value as string) == null)
				return false;
			var index = wanted.IndexOf((type, argument));
			if (index < 0)
				return false;
			wanted.RemoveAt(index);
			attributes++;
			return true;
		});
		foreach (var (id, missing) in expected)
		{
			foreach (var (type, argument) in missing)
				problems.Add($"{id}: the head has no [{type}{(argument == null ? "" : $"(\"{argument}\")")}] the mapping asks for");
		}
		return new Result(baseDump, headDump, problems, renamed, attributes, accessorProof.Summary);
	}

	private static DefaultAssemblyResolver Resolver(List<string> search)
	{
		var resolver = new DefaultAssemblyResolver();
		foreach (var directory in search)
			resolver.AddSearchDirectory(directory);
		return resolver;
	}

	private static AssemblyDefinition Read(string path, IAssemblyResolver resolver) =>
		AssemblyDefinition.ReadAssembly(path, new ReaderParameters { ReadSymbols = false, ReadingMode = ReadingMode.Immediate, AssemblyResolver = resolver });

	private static void Expect(Dictionary<string, List<(string, string?)>> expected, string id, string type, string? argument)
	{
		if (!expected.TryGetValue(id, out var list))
			expected[id] = list = new List<(string, string?)>();
		list.Add((type, argument));
	}

	// A member's documentation comment ID, as the C# compiler writes it. A
	// reference is written as the definition it names.
	public static string Id(MemberReference member)
	{
		var builder = new StringBuilder();
		builder.Append(member switch { FieldReference => 'F', MethodReference => 'M', PropertyReference => 'P', _ => 'E' }).Append(':');
		builder.Append(TypeId(member.DeclaringType.GetElementType())).Append('.').Append(member.Name.Replace('.', '#'));
		IList<ParameterDefinition> parameters = member switch
		{
			MethodReference method => method.Parameters,
			PropertyReference property => property.Parameters,
			_ => Array.Empty<ParameterDefinition>(),
		};
		if (member is MethodReference { HasGenericParameters: true } generic)
			builder.Append("``").Append(generic.GenericParameters.Count);
		if (parameters.Count > 0)
			builder.Append('(').Append(string.Join(",", parameters.Select(p => TypeId(p.ParameterType)))).Append(')');
		if (member is MethodReference { Name: "op_Implicit" or "op_Explicit" } conversion)
			builder.Append('~').Append(TypeId(conversion.ReturnType));
		return builder.ToString();
	}

	// A type as a documentation comment ID writes it in a signature. The
	// arguments of a generic instance go to the types of the nesting chain that
	// declare them: N.Outer{`0}.Inner, not N.Outer`1.Inner{`0}.
	internal static string TypeId(TypeReference type)
	{
		switch (type)
		{
			case GenericParameter parameter:
				return (parameter.Type == GenericParameterType.Method ? "``" : "`") + parameter.Position;
			case ByReferenceType byReference:
				return TypeId(byReference.ElementType) + "@";
			case PointerType pointer:
				return TypeId(pointer.ElementType) + "*";
			case ArrayType array:
				return TypeId(array.ElementType) + (array.IsVector ? "[]" : "[" + string.Join(",", Enumerable.Repeat("0:", array.Rank)) + "]");
			case IModifierType modified:
				return TypeId(modified.ElementType);
			case GenericInstanceType instance:
			{
				var chain = new List<TypeReference>();
				for (var current = instance.ElementType; current != null; current = current.DeclaringType)
					chain.Insert(0, current);
				var builder = new StringBuilder();
				if (chain[0].Namespace.Length > 0)
					builder.Append(chain[0].Namespace).Append('.');
				var used = 0;
				foreach (var link in chain)
				{
					if (link != chain[0])
						builder.Append('.');
					var tick = link.Name.IndexOf('`');
					var arity = tick < 0 ? 0 : int.Parse(link.Name[(tick + 1)..]);
					builder.Append(tick < 0 ? link.Name : link.Name[..tick]);
					if (arity > 0)
						builder.Append('{').Append(string.Join(",", instance.GenericArguments.Skip(used).Take(arity).Select(TypeId))).Append('}');
					used += arity;
				}
				return builder.ToString();
			}
			default:
				return type.DeclaringType != null ? TypeId(type.DeclaringType) + "." + type.Name
					: type.Namespace.Length > 0 ? type.Namespace + "." + type.Name : type.Name;
		}
	}

	// The head's assembly name, "Type" and "Type::member" names, and the IDs of its members.
	private static (string Assembly, HashSet<string> Names, HashSet<string> Ids) Names(AssemblyDefinition assembly)
	{
		var names = new HashSet<string>(StringComparer.Ordinal);
		var ids = new HashSet<string>(StringComparer.Ordinal);
		foreach (var type in assembly.MainModule.GetTypes())
		{
			names.Add(type.FullName);
			foreach (var member in Members(type))
			{
				names.Add(type.FullName + "::" + member.Name);
				ids.Add(Id((MemberReference)member));
			}
		}
		return (assembly.Name.Name, names, ids);
	}

	internal static IEnumerable<IMemberDefinition> Members(TypeDefinition type) =>
		type.Fields.Cast<IMemberDefinition>().Concat(type.Methods).Concat(type.Properties).Concat(type.Events);

	// The assembly a type comes from, by name.
	internal static string AssemblyOf(TypeReference type, ModuleDefinition module)
	{
		var outer = type.GetElementType();
		while (outer.DeclaringType != null)
			outer = outer.DeclaringType;
		return outer.Scope switch
		{
			AssemblyNameReference reference => reference.Name,
			ModuleDefinition => module.Assembly.Name.Name,
			_ => "",
		};
	}

	// Renames the base module in memory; returns the number of renamed names.
	// In the types of anyPrefix (the full names of the types that gain a
	// property), a generated name whose candidate the head lacks is renamed
	// all the same when the head has no name with the old prefix left in that
	// type: a property renumbers the generated names after it, and
	// GeneratedNames pairs them by everything but that number.
	private static int Apply(ModuleDefinition module, IReadOnlyList<MemberRename> renames, HashSet<string> headNames, HashSet<string> headIds,
		List<string> problems, HashSet<string>? anyPrefix = null, bool player = false)
	{
		var assembly = module.Assembly.Name.Name;
		var byId = new Dictionary<string, IMemberDefinition>(StringComparer.Ordinal);
		foreach (var type in module.GetTypes())
		{
			foreach (var member in Members(type))
				byId.TryAdd(Id((MemberReference)member), member);
		}

		// References that are not the definition itself (a member of a generic
		// type instance, or of another assembly), resolved while the names
		// still match: to the definition in this module, or to the assembly
		// the reference names.
		var local = new List<(MemberReference Reference, IMemberDefinition Definition)>();
		var foreign = new List<(MemberReference Reference, string Assembly)>();
		foreach (var type in module.GetTypes())
		{
			foreach (var method in type.Methods.Where(m => m.HasBody))
			{
				foreach (var instruction in method.Body.Instructions)
				{
					var reference = instruction.Operand switch
					{
						GenericInstanceMethod generic => generic.ElementMethod,
						MemberReference other => other,
						_ => null,
					};
					if (reference is null or IMemberDefinition or TypeReference || reference.DeclaringType == null)
						continue;
					if (reference.DeclaringType.GetElementType() is TypeDefinition declaring && declaring.Module == module)
					{
						IMemberDefinition? definition = reference switch
						{
							FieldReference field => field.Resolve(),
							MethodReference called => called.Resolve(),
							_ => null,
						};
						if (definition != null)
							local.Add((reference, definition));
					}
					else
					{
						foreign.Add((reference, AssemblyOf(reference.DeclaringType, module)));
					}
				}
			}
		}

		var count = 0;
		var prefixes = new List<(TypeDefinition Type, string Old, string New)>();
		foreach (var rename in renames.Where(r => r.Assembly == assembly))
		{
			if (!byId.TryGetValue(rename.Member, out var member))
			{
				if (headIds.Contains(rename.NewMember))
					problems.Add($"{rename.Member}: no such member in the base assembly, but the head has {rename.NewMember}");
				else if (!player)
					problems.Add($"{rename.Member}: no such member in the base assembly, which is the Editor's build");
				continue;
			}
			member.Name = rename.New;
			count++;
			var declaring = member.DeclaringType;
			switch (member)
			{
				case MethodDefinition:
					prefixes.Add((declaring, $"<{rename.Old}>", $"<{rename.New}>"));
					break;
				case PropertyDefinition property:
					count += Accessor(property.GetMethod, "get_", rename, prefixes) + Accessor(property.SetMethod, "set_", rename, prefixes);
					count += RenameField(declaring, $"<{rename.Old}>k__BackingField", $"<{rename.New}>k__BackingField");
					break;
				case EventDefinition e:
					count += Accessor(e.AddMethod, "add_", rename, prefixes) + Accessor(e.RemoveMethod, "remove_", rename, prefixes)
						+ Accessor(e.InvokeMethod, "raise_", rename, prefixes);
					count += RenameField(declaring, rename.Old, rename.New);
					break;
			}
		}
		foreach (var (type, oldPrefix, newPrefix) in prefixes)
			count += RenameGenerated(type, oldPrefix, newPrefix, headNames, anyPrefix?.Contains(type.FullName) == true);
		foreach (var (reference, definition) in local)
			reference.Name = definition.Name;

		// A member of another assembly: the reference names it by its ID, an
		// accessor by its type and name (a property or event has no overloads).
		var renamedElsewhere = renames.Where(r => r.Assembly != assembly).ToList();
		var elsewhere = renamedElsewhere.Select(r => r.Assembly).ToHashSet(StringComparer.Ordinal);
		if (renamedElsewhere.Count > 0)
		{
			foreach (var (reference, from) in foreign.Where(f => elsewhere.Contains(f.Assembly)))
			{
				var id = Id(reference);
				var type = TypeId(reference.DeclaringType.GetElementType());
				foreach (var rename in renamedElsewhere.Where(r => r.Assembly == from && r.Type == type))
				{
					var accessors = rename.Kind switch { 'P' => PropertyAccessors, 'E' => EventAccessors, _ => Array.Empty<string>() };
					if (rename.Kind is 'F' or 'M' && id == rename.Member)
						reference.Name = rename.New;
					else if (reference is MethodReference && accessors.FirstOrDefault(a => reference.Name == a + rename.Old) is { } prefix)
						reference.Name = prefix + rename.New;
					else
						continue;
					count++;
					break;
				}
			}
		}
		return count;
	}

	private static int Accessor(MethodDefinition? accessor, string prefix, MemberRename rename, List<(TypeDefinition, string, string)> prefixes)
	{
		if (accessor == null || accessor.Name != prefix + rename.Old)
			return 0;
		accessor.Name = prefix + rename.New;
		prefixes.Add((accessor.DeclaringType, $"<{prefix}{rename.Old}>", $"<{prefix}{rename.New}>"));
		return 1;
	}

	private static int RenameField(TypeDefinition type, string oldName, string newName)
	{
		var field = type.Fields.FirstOrDefault(f => f.Name == oldName);
		if (field == null)
			return 0;
		field.Name = newName;
		return 1;
	}

	// Generated names in the type and in its generated nested types.
	private static int RenameGenerated(TypeDefinition type, string oldPrefix, string newPrefix, HashSet<string> headNames, bool anyPrefix)
	{
		var count = 0;
		var oldLeft = !anyPrefix || headNames.Any(n => n.StartsWith(type.FullName + "/" + oldPrefix, StringComparison.Ordinal)
			|| n.StartsWith(type.FullName + "::" + oldPrefix, StringComparison.Ordinal));
		foreach (var nested in type.NestedTypes)
		{
			if (nested.Name.StartsWith(oldPrefix, StringComparison.Ordinal))
			{
				var candidate = newPrefix + nested.Name[oldPrefix.Length..];
				if ((headNames.Contains(type.FullName + "/" + candidate) || !oldLeft) && !headNames.Contains(nested.FullName))
				{
					nested.Name = candidate;
					count++;
				}
			}
			if (nested.Name.StartsWith('<'))
				count += RenameGenerated(nested, oldPrefix, newPrefix, headNames, anyPrefix);
		}
		foreach (var member in Members(type).ToList())
		{
			if (!member.Name.StartsWith(oldPrefix, StringComparison.Ordinal))
				continue;
			var candidate = newPrefix + member.Name[oldPrefix.Length..];
			if ((headNames.Contains(type.FullName + "::" + candidate) || !oldLeft) && !headNames.Contains(type.FullName + "::" + member.Name))
			{
				member.Name = candidate;
				count++;
			}
		}
		return count;
	}
}
