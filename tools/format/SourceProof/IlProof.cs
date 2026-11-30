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
		List<FormatShared.MemberRename>? memberRenames = null, IReadOnlyCollection<string>? skipBodies = null)
	{
		var a = Dump(basePath, search, localNames, memberRenames, skipBodies);
		var b = Dump(headPath, search, localNames, skipBodies: skipBodies);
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
		Console.WriteLine($"{Path.GetFileName(basePath)}: identical ({methods} methods, {instructions} instructions, {a.Count} dump lines)");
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

	// Set while the base is dumped with member renames: each renamed member,
	// its accessors, and the name the head should have instead.
	[ThreadStatic]
	private static Dictionary<(string Assembly, string Type, string Member), string>? s_memberRenames;

	[ThreadStatic]
	private static HashSet<string>? s_skipBodies;

	// With localNames, the fields the compiler names after locals are compared
	// without those names: locals hoisted into an iterator or async state
	// machine (`<name>5__2`) and locals captured by a lambda (a display-class
	// field named like the local). Renaming a local changes those names and
	// nothing else; every other name, and the fields' order, types and uses,
	// still has to match.
	// With memberRenames (the base side of a member rename, H4), every
	// definition of and reference to a renamed member is written under its
	// new name: a property with its get_/set_ methods, an event with its
	// add_/remove_ methods, a field, or every method of that name on the type.
	// The head is dumped as it is, so the rename is the only difference
	// allowed; anything else, including a reference the rename missed, stays a
	// difference.
	// skipBodies (`Type::Method`, nested types with '/') leaves those
	// methods' bodies out, for a control-flow rewrite whose paths PathProof
	// compares instead; their declarations are still compared.
	public static List<string> Dump(string path, List<string> search, bool localNames = false,
		List<FormatShared.MemberRename>? memberRenames = null, IReadOnlyCollection<string>? skipBodies = null)
	{
		using var resolver = new DefaultAssemblyResolver();
		foreach (var directory in search)
			resolver.AddSearchDirectory(directory);
		var parameters = new ReaderParameters { ReadSymbols = false, ReadingMode = ReadingMode.Immediate, AssemblyResolver = resolver };
		using var assembly = AssemblyDefinition.ReadAssembly(path, parameters);
		s_localFields = localNames ? LocalFields(assembly.MainModule) : null;
		s_memberRenames = memberRenames == null ? null : MemberRenames(memberRenames);
		s_skipBodies = skipBodies == null ? null : new HashSet<string>(skipBodies, StringComparer.Ordinal);
		try
		{
			return DumpModule(assembly);
		}
		finally
		{
			s_localFields = null;
			s_memberRenames = null;
			s_skipBodies = null;
		}
	}

	private static Dictionary<(string, string, string), string> MemberRenames(List<FormatShared.MemberRename> renames)
	{
		var map = new Dictionary<(string, string, string), string>();
		foreach (var rename in renames)
		{
			map[(rename.Assembly, rename.Type, rename.Old)] = rename.New;
			var accessors = rename.Kind switch
			{
				'P' => new[] { "get_", "set_" },
				'E' => new[] { "add_", "remove_", "raise_" },
				_ => Array.Empty<string>(),
			};
			foreach (var prefix in accessors)
				map[(rename.Assembly, rename.Type, prefix + rename.Old)] = prefix + rename.New;
		}
		return map;
	}

	// A member's name, renamed when the base side of a member rename is
	// dumped. Types are matched by the assembly they come from and their name
	// as documentation IDs write it (nested types joined with '.').
	private static string MemberName(TypeReference declaringType, string name)
	{
		if (s_memberRenames == null)
			return name;
		var type = declaringType.GetElementType();
		var scope = type;
		while (scope.DeclaringType != null)
			scope = scope.DeclaringType;
		var assembly = scope.Scope switch
		{
			AssemblyNameReference reference => reference.Name,
			ModuleDefinition module => module.Assembly.Name.Name,
			_ => "",
		};
		return s_memberRenames.TryGetValue((assembly, type.FullName.Replace('/', '.'), name), out var renamed) ? renamed : name;
	}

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
		s_localFields != null && s_localFields.TryGetValue((declaringType.GetElementType().FullName, name), out var normalized) ? normalized : MemberName(declaringType, name);

	private static List<string> DumpModule(AssemblyDefinition assembly)
	{
		var lines = new List<string>();
		var module = assembly.MainModule;
		lines.Add($"assembly {assembly.FullName} {assembly.Name.Attributes} {assembly.Name.HashAlgorithm}");
		lines.Add($"module {module.Name} {module.Kind} {module.Architecture} {module.Attributes} {module.Characteristics} {module.RuntimeVersion}");
		AddAttributes(lines, "", assembly);
		AddSecurity(lines, "", assembly);
		AddAttributes(lines, "", module);
		foreach (var reference in module.AssemblyReferences)
			lines.Add($"assemblyref {reference.FullName} {reference.Attributes}");
		foreach (var reference in module.ModuleReferences)
			lines.Add($"moduleref {reference.Name}");
		foreach (var exported in module.ExportedTypes)
			lines.Add($"exported {exported.FullName} {exported.Attributes} from {Scope(exported.Scope)}");
		foreach (var resource in module.Resources)
		{
			var detail = resource switch
			{
				EmbeddedResource embedded => Convert.ToHexString(SHA256.HashData(embedded.GetResourceData())),
				LinkedResource linked => "file " + linked.File,
				AssemblyLinkedResource linked => "assembly " + linked.Assembly.FullName,
				_ => "",
			};
			lines.Add($"resource {resource.Name} {resource.ResourceType} {resource.Attributes} {detail}");
		}
		foreach (var type in module.GetTypes())
			AddType(lines, type);
		return lines;
	}

	private static void AddType(List<string> lines, TypeDefinition type)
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
		foreach (var field in type.Fields)
		{
			var constant = field.HasConstant ? " = " + Value(field.Constant) : "";
			var data = field.InitialValue is { Length: > 0 } initial ? " data=" + Convert.ToHexString(initial) : "";
			var offset = field.HasLayoutInfo ? $" offset={field.Offset}" : "";
			var rva = field.RVA != 0 ? " rva" : "";
			lines.Add($"  field {field.Attributes} {Name(field.FieldType)} {FieldName(type, field.Name)}{constant}{data}{offset}{rva}{Marshal(field)}");
			AddAttributes(lines, "    ", field);
		}
		foreach (var property in type.Properties)
		{
			var parameters = string.Join(", ", property.Parameters.Select(p => Name(p.ParameterType)));
			lines.Add($"  property {property.Attributes} {(property.HasThis ? "instance " : "")}{Name(property.PropertyType)} {MemberName(type, property.Name)}[{parameters}] "
				+ $"get={Short(property.GetMethod)} set={Short(property.SetMethod)} other=[{string.Join(", ", property.OtherMethods.Select(Short))}]"
				+ (property.HasConstant ? " = " + Value(property.Constant) : ""));
			AddAttributes(lines, "    ", property);
		}
		foreach (var e in type.Events)
		{
			lines.Add($"  event {e.Attributes} {Name(e.EventType)} {MemberName(type, e.Name)} add={Short(e.AddMethod)} remove={Short(e.RemoveMethod)} "
				+ $"raise={Short(e.InvokeMethod)} other=[{string.Join(", ", e.OtherMethods.Select(Short))}]");
			AddAttributes(lines, "    ", e);
		}
		foreach (var method in type.Methods)
			AddMethod(lines, method);
	}

	private static string Short(MethodReference? method) => method == null ? "-" : Name(method);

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
		lines.Add($"    body maxstack={body.MaxStackSize} initlocals={body.InitLocals} size={body.CodeSize}");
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
	private static string Scope(IMetadataScope? scope) => scope switch
	{
		AssemblyNameReference assembly => assembly.FullName,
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
		_ when type.DeclaringType != null => Name(type.DeclaringType) + "/" + type.Name,
		_ => $"[{Scope(type.Scope)}]{type.FullName}",
	};

	public static string Name(MethodReference method)
	{
		var builder = new StringBuilder();
		builder.Append(method.CallingConvention).Append(' ');
		if (method.HasThis)
			builder.Append(method.ExplicitThis ? "instance explicit " : "instance ");
		builder.Append(Name(method.ReturnType)).Append(' ').Append(Name(method.DeclaringType)).Append("::").Append(MemberName(method.DeclaringType, method.Name));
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

	private static void AddSecurity(List<string> lines, string indent, ISecurityDeclarationProvider provider)
	{
		if (!provider.HasSecurityDeclarations)
			return;
		foreach (var declaration in provider.SecurityDeclarations)
		{
			var blob = declaration.HasSecurityAttributes
				? string.Join("; ", declaration.SecurityAttributes.Select(a => Name(a.AttributeType) + "("
					+ string.Join(", ", a.Fields.Concat(a.Properties).Select(n => $"{n.Name}={Argument(n.Argument)}")) + ")"))
				: Convert.ToHexString(declaration.GetBlob());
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

	private static void AddAttributes(List<string> lines, string indent, ICustomAttributeProvider provider)
	{
		if (!provider.HasCustomAttributes)
			return;
		foreach (var attribute in provider.CustomAttributes)
		{
			var arguments = attribute.ConstructorArguments.Select(Argument)
				.Concat(attribute.Fields.Select(f => $"field {f.Name}={Argument(f.Argument)}"))
				.Concat(attribute.Properties.Select(p => $"property {p.Name}={Argument(p.Argument)}"));
			lines.Add($"{indent}attribute {Name(attribute.Constructor)}({string.Join(", ", arguments)})");
		}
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
