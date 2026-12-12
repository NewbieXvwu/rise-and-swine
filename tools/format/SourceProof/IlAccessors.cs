using FormatShared;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SourceProof;

// The IL comparison for mapping entries that turn members into properties
// (MemberRename.Becomes, H5 step 4c). IlRenames renames what the entries
// rename (a method to its accessor's name, a field to its new name); this
// class makes the rest of the change on one side or the other, so that only
// what the entry describes may differ:
//
// - "getter" and "setter": in the base, the renamed method gets the
//   `specialname` flag and its accessor semantics, a setter's parameter is
//   called `value`, and a property of the getter's return type is added to
//   the type with the accessors. The head must declare exactly that: the
//   bodies, attributes and every call are compared as they are.
// - "property": in the head, the property and its accessors must be
//   trivial: not virtual, no attributes, the getter `ldarg.0; ldfld F; ret`
//   (`ldsfld F; ret`) and the setter `ldarg.0; ldarg.1; stfld F; ret`
//   (`ldarg.0; stsfld F; ret`), where F is the mapped field, now private,
//   with the property's type. A call to such an accessor does exactly what
//   the field access did (both throw NullReferenceException on null, and
//   `call` and `ldfld` have the same size and stack effect), so in every
//   assembly of the head each `call`/`callvirt` of one becomes that `ldfld`
//   or `stfld`, and the property and its accessors are left out of the
//   head's dump. The base field becomes private; if Unity serialized it
//   (public, an instance field that is neither readonly nor
//   [NonSerialized], in a UnityEngine.Object or a [Serializable] type), the
//   head must give it [SerializeField], so Unity still serializes it under
//   the same name. `ldflda F; ldfld G` (reading a field of a struct field)
//   is read as `ldfld F; ldfld G` on both sides, which is what the property
//   read does; any other use of F's address outside the type (a struct
//   method call on it, `ref`) has no equivalent through a property and
//   stays a difference. The getter must have the base field's accessibility,
//   and the setter that or private: the property may not widen the API.
//   A null receiver throws NullReferenceException at the `callvirt` exactly
//   as at the `ldfld`, in the caller's frame; only a `call` of the accessor
//   on null (which C# never emits for a receiver that can be null) would
//   throw one frame deeper, inside the accessor.
// - "private" (--allow-access): the base field becomes private, with
//   [SerializeField] in the head where Unity serialized it, and a rename if
//   New is not its name; no property, and every use stays as it was.
//
// A property adds members to its type, which renumbers the compiler's
// generated names after it and may move the setter next to the getter;
// IlRenames pairs generated names (GeneratedNames), and the methods and
// properties of a changed type are compared in the head's order when the
// members that are not accessors of a mapped property keep their order.
internal sealed class IlAccessors
{
	private readonly List<MemberRename> m_entries;
	private readonly List<string> m_problems;

	// Read from the base before IlRenames renames it.
	private readonly Dictionary<MemberRename, MethodDefinition> m_methods = new();
	private readonly Dictionary<MemberRename, FieldDefinition> m_fields = new();
	private readonly HashSet<MemberRename> m_serialized = new();
	// A field's accessibility before it became private.
	private readonly Dictionary<MemberRename, FieldAttributes> m_access = new();

	private int m_properties;
	private int m_calls;
	private int m_addresses;

	// In a player build (--player) an entry's member may be missing from
	// both builds: it is compiled only for the Editor.
	private readonly bool m_player;

	public IlAccessors(List<MemberRename> entries, List<string> problems, bool player = false)
	{
		m_entries = entries;
		m_problems = problems;
		m_player = player;
	}

	// The head IDs of the fields that must carry [SerializeField].
	public List<string> SerializeFields { get; } = new();

	public string Summary => m_entries.Count == 0 ? ""
		: $"{m_properties} properties made from methods and fields, {m_calls} accessor calls read as field accesses, {m_addresses} field addresses read as loads";

	// The plain renames the entries imply.
	public static IEnumerable<MemberRename> Renames(IEnumerable<MemberRename> entries) => entries.SelectMany(e => e.Becomes switch
	{
		MemberRename.Getter => new[] { new MemberRename(e.Assembly, e.Member, "get_" + e.New) },
		MemberRename.Setter => new[] { new MemberRename(e.Assembly, e.Member, "set_" + e.New) },
		_ when e.FieldName != e.Old => new[] { new MemberRename(e.Assembly, e.Member, e.FieldName, e.FormerlySerializedAs, e.LevelDataName) },
		_ => Array.Empty<MemberRename>(),
	});

	// The full names of the types that gain a property (and so members whose
	// generated names may be renumbered after them), once Read has run.
	public HashSet<string> GainingTypes { get; } = new(StringComparer.Ordinal);

	// Before the renames: the base's mapped members and what Unity made of the fields.
	public void Read(ModuleDefinition baseModule, ModuleDefinition headModule)
	{
		var assembly = baseModule.Assembly.Name.Name;
		var byId = Index(baseModule);
		var headIds = Index(headModule);
		foreach (var entry in m_entries.Where(e => e.Assembly == assembly))
		{
			if (!byId.TryGetValue(entry.Member, out var member))
			{
				// A member compiled only for the Editor is absent from a player.
				if (headIds.ContainsKey(PropertyId(entry)))
					m_problems.Add($"{entry.Member}: no such member in the base assembly, but the head has {PropertyId(entry)}");
				else if (!m_player)
					m_problems.Add($"{entry.Member}: no such member in the base assembly, which is the Editor's build");
				continue;
			}
			if (member is MethodDefinition method)
			{
				var problem = entry.Becomes switch
				{
					MemberRename.Getter when method.HasParameters || method.ReturnType.MetadataType == MetadataType.Void || method.HasGenericParameters
						|| method.ReturnType is ByReferenceType => "a getter returns a value by value and takes no parameters or type parameters",
					MemberRename.Setter when method.Parameters.Count != 1 || method.ReturnType.MetadataType != MetadataType.Void || method.HasGenericParameters
						|| method.Parameters[0].ParameterType is ByReferenceType => "a setter returns nothing and takes one parameter by value",
					MemberRename.Getter or MemberRename.Setter when method.IsConstructor || method.IsSpecialName || method.HasOverrides => "only an ordinary method becomes an accessor",
					MemberRename.Getter or MemberRename.Setter => null,
					_ => "only a field becomes a property's backing field",
				};
				if (problem != null)
					m_problems.Add($"{entry.Member}: {problem}");
				else
				{
					m_methods[entry] = method;
					GainingTypes.Add(method.DeclaringType.FullName);
				}
			}
			else if (member is FieldDefinition field && entry.Becomes is MemberRename.Property or MemberRename.Private)
			{
				if (field.HasConstant || field.IsLiteral)
					m_problems.Add($"{entry.Member}: a constant is inlined where it is used and cannot become a property");
				else if (field.DeclaringType.IsValueType && entry.Becomes == MemberRename.Property)
					m_problems.Add($"{entry.Member}: a struct's field is used through its address; only a class's field becomes a property's backing field");
				else if (entry.Becomes == MemberRename.Private && field.IsPrivate)
					m_problems.Add($"{entry.Member}: it is private already");
				else
				{
					m_fields[entry] = field;
					m_access[entry] = field.Attributes & FieldAttributes.FieldAccessMask;
					if (entry.Becomes == MemberRename.Property)
						GainingTypes.Add(field.DeclaringType.FullName);
					if (UnitySerializes(field) is { } serialized)
					{
						if (serialized)
							m_serialized.Add(entry);
					}
					else
						m_problems.Add($"{entry.Member}: cannot tell whether Unity serializes it (a base type does not resolve)");
				}
			}
			else
				m_problems.Add($"{entry.Member}: only a method becomes an accessor");
		}
		foreach (var entry in m_serialized)
			SerializeFields.Add($"F:{entry.Type}.{entry.FieldName}");
	}

	// After the renames: the base's accessors and properties, the head's
	// trivial properties read as their fields, and the member order.
	public void Transform(ModuleDefinition baseModule, ModuleDefinition headModule)
	{
		if (m_entries.Count == 0)
			return;
		var assembly = baseModule.Assembly.Name.Name;
		var properties = new Dictionary<(TypeDefinition, string), PropertyDefinition>();
		var changed = new HashSet<TypeDefinition>();
		foreach (var (entry, method) in m_methods.OrderBy(m => m.Key.Becomes == MemberRename.Setter))
		{
			var type = method.DeclaringType;
			changed.Add(type);
			method.IsSpecialName = true;
			// Read before it is set: Cecil reads the semantics from metadata
			// the first time they are asked for.
			_ = method.SemanticsAttributes;
			method.SemanticsAttributes = entry.Becomes == MemberRename.Getter ? MethodSemanticsAttributes.Getter : MethodSemanticsAttributes.Setter;
			if (entry.Becomes == MemberRename.Getter)
			{
				var property = new PropertyDefinition(entry.New, PropertyAttributes.None, method.ReturnType) { HasThis = method.HasThis, GetMethod = method };
				type.Properties.Add(property);
				properties[(type, entry.New)] = property;
				m_properties++;
				continue;
			}
			method.Parameters[0].Name = "value";
			if (!properties.TryGetValue((type, entry.New), out var owner))
			{
				m_problems.Add($"{entry.Member}: the base has no getter mapped to {entry.New} in {type.FullName}");
				continue;
			}
			if (IlProof.Name(owner.PropertyType) != IlProof.Name(method.Parameters[0].ParameterType) || owner.HasThis != method.HasThis)
				m_problems.Add($"{entry.Member}: the setter's parameter is not of the getter's type, or one of them is static");
			owner.SetMethod = method;
		}
		foreach (var (_, field) in m_fields)
		{
			field.Attributes = (field.Attributes & ~FieldAttributes.FieldAccessMask) | FieldAttributes.Private;
			changed.Add(field.DeclaringType);
		}

		var accessors = HeadProperties(headModule, assembly);
		foreach (var module in new[] { baseModule, headModule })
		{
			foreach (var method in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
				Normalize(method, module, module == headModule ? accessors : null);
		}
		foreach (var property in accessors.Values.Where(a => a.Remove).Select(a => a.Property!).Distinct())
		{
			var type = property.DeclaringType;
			type.Methods.Remove(property.GetMethod);
			if (property.SetMethod != null)
				type.Methods.Remove(property.SetMethod);
			type.Properties.Remove(property);
		}
		var headTypes = headModule.GetTypes().ToDictionary(t => t.FullName);
		foreach (var type in changed)
		{
			if (headTypes.TryGetValue(type.FullName, out var headType))
				Reorder(type, headType);
		}
	}

	// A head accessor that reads or writes a field: the field, whether it
	// writes, and its property, which the head's dump leaves out when it is
	// the declaring assembly's own (Remove).
	private sealed record Accessor(string FieldName, bool Setter, PropertyDefinition? Property, FieldDefinition? Field, bool Remove);

	// The trivial accessors of the mapped properties, by declaring assembly,
	// type ID and accessor name. In the declaring assembly the head's
	// property is checked; another assembly's calls are read by the mapping.
	private Dictionary<(string Assembly, string Type, string Name), Accessor> HeadProperties(ModuleDefinition head, string assembly)
	{
		var accessors = new Dictionary<(string, string, string), Accessor>();
		var byId = Index(head);
		foreach (var entry in m_entries.Where(e => e.Becomes == MemberRename.Property))
		{
			if (entry.Assembly != assembly)
			{
				accessors[(entry.Assembly, entry.Type, "get_" + entry.New)] = new Accessor(entry.FieldName, false, null, null, false);
				accessors[(entry.Assembly, entry.Type, "set_" + entry.New)] = new Accessor(entry.FieldName, true, null, null, false);
				continue;
			}
			if (!m_fields.TryGetValue(entry, out var baseField))
				continue;
			var propertyId = PropertyId(entry);
			if (!byId.TryGetValue(propertyId, out var member) || member is not PropertyDefinition property)
			{
				m_problems.Add($"{entry.Member}: the head has no property {propertyId}");
				continue;
			}
			var fieldId = $"F:{entry.Type}.{entry.FieldName}";
			if (!byId.TryGetValue(fieldId, out var fieldMember) || fieldMember is not FieldDefinition field)
			{
				m_problems.Add($"{entry.Member}: the head has no field {fieldId}");
				continue;
			}
			var problem = TrivialProblem(property, field, baseField, m_access[entry]);
			if (problem != null)
			{
				m_problems.Add($"{propertyId}: {problem}");
				continue;
			}
			m_properties++;
			accessors[(entry.Assembly, entry.Type, property.GetMethod.Name)] = new Accessor(field.Name, false, property, field, true);
			if (property.SetMethod != null)
				accessors[(entry.Assembly, entry.Type, property.SetMethod.Name)] = new Accessor(field.Name, true, property, field, true);
		}
		return accessors;
	}

	// Why the head's property is not a trivial wrapper of its field, or null.
	// access is the base field's accessibility before it became private.
	private static string? TrivialProblem(PropertyDefinition property, FieldDefinition field, FieldDefinition baseField, FieldAttributes access)
	{
		if (!field.IsPrivate)
			return $"its field {field.Name} is not private";
		if (field.IsStatic != baseField.IsStatic)
			return $"its field {field.Name} changed between static and instance";
		if (property.HasParameters || property.HasCustomAttributes || property.HasConstant || property.HasOtherMethods)
			return "it has parameters, attributes, a constant or other methods";
		if (IlProof.Name(property.PropertyType) != IlProof.Name(field.FieldType))
			return $"it is not of its field's type {IlProof.Name(field.FieldType)}";
		if (property.GetMethod == null)
			return "it has no getter";
		foreach (var accessor in new[] { property.GetMethod, property.SetMethod })
		{
			if (accessor == null)
				continue;
			if (accessor.IsVirtual || accessor.IsAbstract)
				return $"{accessor.Name} is virtual: an override could do more than read or write the field";
			if (accessor.HasCustomAttributes || accessor.MethodReturnType.HasCustomAttributes || accessor.Parameters.Any(p => p.HasCustomAttributes || p.HasConstant)
				|| accessor.HasGenericParameters || accessor.IsStatic != field.IsStatic)
				return $"{accessor.Name} has attributes or type parameters, or its static modifier is not its field's";
			var expected = (accessor == property.SetMethod, field.IsStatic) switch
			{
				(false, false) => new[] { OpCodes.Ldarg_0, OpCodes.Ldfld, OpCodes.Ret },
				(false, true) => new[] { OpCodes.Ldsfld, OpCodes.Ret },
				(true, false) => new[] { OpCodes.Ldarg_0, OpCodes.Ldarg_1, OpCodes.Stfld, OpCodes.Ret },
				(true, true) => new[] { OpCodes.Ldarg_0, OpCodes.Stsfld, OpCodes.Ret },
			};
			var body = accessor.Body;
			if (body == null || body.HasVariables || body.HasExceptionHandlers
				|| !body.Instructions.Select(i => i.OpCode).SequenceEqual(expected)
				|| body.Instructions.First(i => i.Operand != null).Operand is not FieldReference target
				|| target.Name != field.Name || target.DeclaringType.GetElementType() != field.DeclaringType)
				return $"{accessor.Name} does more than {(accessor == property.SetMethod ? "write" : "read")} {field.Name}: "
					+ string.Join("; ", body?.Instructions.Select(i => i.ToString()) ?? Array.Empty<string>());
			if (accessor == property.SetMethod && (accessor.Parameters.Count != 1 || accessor.ReturnType.MetadataType != MetadataType.Void))
				return $"{accessor.Name} is not a setter";
		}
		// The field and method access masks use the same values.
		var getter = (int)(property.GetMethod.Attributes & MethodAttributes.MemberAccessMask);
		if (getter != (int)access)
			return $"{property.GetMethod.Name} is {(MethodAttributes)getter & MethodAttributes.MemberAccessMask}, the field was {access}";
		if (property.SetMethod is { } setter && (int)(setter.Attributes & MethodAttributes.MemberAccessMask) is var set && set != getter
			&& set != (int)MethodAttributes.Private)
			return $"{setter.Name} is {(MethodAttributes)set & MethodAttributes.MemberAccessMask}; a setter has the getter's accessibility or is private";
		return null;
	}

	// Calls of a mapped property's trivial accessors become the field access
	// (head only), and a mapped field's address that is only read through
	// becomes a load (both sides).
	private void Normalize(MethodDefinition method, ModuleDefinition module, Dictionary<(string, string, string), Accessor>? accessors)
	{
		var instructions = method.Body.Instructions;
		for (var i = 0; i < instructions.Count; i++)
		{
			var instruction = instructions[i];
			if (accessors != null && instruction.OpCode.Code is Code.Call or Code.Callvirt && instruction.Operand is MethodReference called
				&& called.DeclaringType != null
				&& accessors.TryGetValue((IlRenames.AssemblyOf(called.DeclaringType, module), IlRenames.TypeId(called.DeclaringType.GetElementType()), called.Name),
					out var accessor)
				&& called.Parameters.Count == (accessor.Setter ? 1 : 0) && !called.HasGenericParameters)
			{
				var type = accessor.Setter ? called.Parameters[0].ParameterType : called.ReturnType;
				FieldReference field = accessor.Field != null && called.DeclaringType is TypeDefinition ? accessor.Field
					: new FieldReference(accessor.FieldName, accessor.Field?.FieldType ?? type, called.DeclaringType);
				instruction.OpCode = (accessor.Setter, called.HasThis) switch
				{
					(false, true) => OpCodes.Ldfld,
					(false, false) => OpCodes.Ldsfld,
					(true, true) => OpCodes.Stfld,
					(true, false) => OpCodes.Stsfld,
				};
				instruction.Operand = field;
				m_calls++;
				continue;
			}
			if (instruction.OpCode.Code is Code.Ldflda or Code.Ldsflda && instruction.Operand is FieldReference address
				&& i + 1 < instructions.Count && instructions[i + 1].OpCode.Code == Code.Ldfld && IsMappedField(address, module))
			{
				instruction.OpCode = instruction.OpCode.Code == Code.Ldflda ? OpCodes.Ldfld : OpCodes.Ldsfld;
				m_addresses++;
			}
		}
	}

	private bool IsMappedField(FieldReference field, ModuleDefinition module)
	{
		var assembly = IlRenames.AssemblyOf(field.DeclaringType, module);
		var type = IlRenames.TypeId(field.DeclaringType.GetElementType());
		return m_entries.Any(e => e.Becomes == MemberRename.Property && e.Assembly == assembly && e.Type == type && e.FieldName == field.Name);
	}

	// The base's methods and properties in the head's order, when the members
	// that are not accessors of a mapped property keep their relative order
	// and both sides have the same members; otherwise the order is left, and
	// the dump shows what moved.
	private void Reorder(TypeDefinition type, TypeDefinition head)
	{
		var mapped = m_methods.Values.Where(m => m.DeclaringType == type).Select(m => IlRenames.Id(m)).ToHashSet(StringComparer.Ordinal);
		ReorderCollection(type.Methods, head.Methods, mapped);
		var properties = type.Properties.Where(p => p.GetMethod != null && mapped.Contains(IlRenames.Id(p.GetMethod)))
			.Select(p => IlRenames.Id(p)).ToHashSet(StringComparer.Ordinal);
		ReorderCollection(type.Properties, head.Properties, properties);
	}

	// The compiler adds its generated methods (lambdas that use `this`) after
	// the declared members, under names a property renumbers: they stay
	// where they are, after the reordered members, and GeneratedNames pairs
	// them.
	private static void ReorderCollection<T>(Mono.Collections.Generic.Collection<T> members, Mono.Collections.Generic.Collection<T> head, HashSet<string> mapped)
		where T : MemberReference
	{
		static bool Generated(T member) => member.Name.StartsWith('<');
		var declared = members.TakeWhile(m => !Generated(m)).ToList();
		var generated = members.Skip(declared.Count).ToList();
		if (generated.Any(m => !Generated(m)))
			return;
		var baseIds = declared.Select(m => IlRenames.Id(m)).ToList();
		var headIds = head.Where(m => !Generated(m)).Select(m => IlRenames.Id(m)).ToList();
		if (baseIds.SequenceEqual(headIds) || !baseIds.OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(headIds.OrderBy(id => id, StringComparer.Ordinal))
			|| !baseIds.Where(id => !mapped.Contains(id)).SequenceEqual(headIds.Where(id => !mapped.Contains(id))))
			return;
		var byId = declared.ToDictionary(m => IlRenames.Id(m));
		members.Clear();
		foreach (var id in headIds)
			members.Add(byId[id]);
		foreach (var member in generated)
			members.Add(member);
	}

	// Whether Unity serializes the field: null when a base type does not
	// resolve. Unity serializes no delegate (an event-like `Action` field).
	private static bool? UnitySerializes(FieldDefinition field)
	{
		if (!field.IsPublic || field.IsStatic || field.IsInitOnly || field.IsNotSerialized
			|| field.CustomAttributes.Any(a => a.AttributeType.FullName == IlRenames.SerializeField))
			return false;
		if (field.FieldType is not (GenericParameter or ArrayType or PointerType or ByReferenceType))
		{
			var fieldType = field.FieldType.Resolve();
			if (fieldType == null)
				return null;
			if (fieldType.BaseType?.FullName == "System.MulticastDelegate")
				return false;
		}
		var type = field.DeclaringType;
		if (type.IsSerializable)
			return true;
		for (var current = type; current != null;)
		{
			if (current.FullName == "UnityEngine.Object")
				return true;
			if (current.BaseType == null)
				return false;
			current = current.BaseType.Resolve();
			if (current == null)
				return null;
		}
		return false;
	}

	private static string PropertyId(MemberRename entry) => $"P:{entry.Type}.{entry.New}";

	private static Dictionary<string, IMemberDefinition> Index(ModuleDefinition module)
	{
		var byId = new Dictionary<string, IMemberDefinition>(StringComparer.Ordinal);
		foreach (var type in module.GetTypes())
		{
			foreach (var member in IlRenames.Members(type))
				byId.TryAdd(IlRenames.Id((MemberReference)member), member);
		}
		return byId;
	}
}
