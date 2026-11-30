using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SourceProof;

// Compares two builds of one assembly as normalized text: declarations,
// signatures, attributes, constants, field data, resources and every method
// body (locals, instructions with their operands resolved to names, branch
// targets and exception regions). The module version ID, the debug directory
// and the symbols are not read, so build identity and source paths do not
// count as differences.
internal static class IlProof
{
	public static int Run(string basePath, string headPath, string? dumpDir, List<string> search)
	{
		var a = Dump(basePath, search);
		var b = Dump(headPath, search);
		if (dumpDir != null)
		{
			Directory.CreateDirectory(dumpDir);
			var name = Path.GetFileNameWithoutExtension(basePath);
			File.WriteAllLines(Path.Combine(dumpDir, name + ".base.il.txt"), a);
			File.WriteAllLines(Path.Combine(dumpDir, name + ".head.il.txt"), b);
		}
		var count = Math.Min(a.Count, b.Count);
		for (var i = 0; i < count; i++)
		{
			if (a[i] != b[i])
			{
				Console.WriteLine($"{Path.GetFileName(basePath)}: first difference at dump line {i + 1}");
				Console.WriteLine($"  base: {a[i]}");
				Console.WriteLine($"  head: {b[i]}");
				return 1;
			}
		}
		if (a.Count != b.Count)
		{
			Console.WriteLine($"{Path.GetFileName(basePath)}: dump length changed from {a.Count} to {b.Count} lines");
			return 1;
		}
		var methods = a.Count(l => l.StartsWith("  method ", StringComparison.Ordinal));
		var instructions = a.Count(l => l.StartsWith("      IL_", StringComparison.Ordinal));
		Console.WriteLine($"{Path.GetFileName(basePath)}: identical ({methods} methods, {instructions} instructions, {a.Count} dump lines)");
		return 0;
	}

	private static List<string> Dump(string path, List<string> search)
	{
		var lines = new List<string>();
		using var resolver = new DefaultAssemblyResolver();
		foreach (var directory in search)
			resolver.AddSearchDirectory(directory);
		var parameters = new ReaderParameters { ReadSymbols = false, ReadingMode = ReadingMode.Immediate, AssemblyResolver = resolver };
		using var assembly = AssemblyDefinition.ReadAssembly(path, parameters);
		var module = assembly.MainModule;
		lines.Add($"assembly {assembly.FullName}");
		lines.Add($"module {module.Name} {module.Kind} {module.Architecture} {module.Attributes} {module.Characteristics} {module.RuntimeVersion}");
		AddAttributes(lines, "", assembly);
		AddAttributes(lines, "", module);
		foreach (var reference in module.AssemblyReferences)
			lines.Add($"assemblyref {reference.FullName}");
		foreach (var reference in module.ModuleReferences)
			lines.Add($"moduleref {reference.Name}");
		foreach (var resource in module.Resources)
		{
			var hash = resource is EmbeddedResource embedded ? Convert.ToHexString(SHA256.HashData(embedded.GetResourceData())) : "";
			lines.Add($"resource {resource.Name} {resource.ResourceType} {resource.Attributes} {hash}");
		}
		foreach (var type in module.GetTypes())
			AddType(lines, type);
		return lines;
	}

	private static void AddType(List<string> lines, TypeDefinition type)
	{
		lines.Add($"type {type.FullName} {type.Attributes} base={type.BaseType?.FullName} pack={type.PackingSize} size={type.ClassSize}");
		AddGenericParameters(lines, "  ", type);
		foreach (var implementation in type.Interfaces)
		{
			lines.Add($"  implements {implementation.InterfaceType.FullName}");
			AddAttributes(lines, "    ", implementation);
		}
		AddAttributes(lines, "  ", type);
		foreach (var field in type.Fields)
		{
			var constant = field.HasConstant ? " = " + Value(field.Constant) : "";
			var data = field.InitialValue is { Length: > 0 } initial ? " data=" + Convert.ToHexString(initial) : "";
			var offset = field.HasLayoutInfo ? $" offset={field.Offset}" : "";
			lines.Add($"  field {field.Attributes} {field.FieldType.FullName} {field.Name}{constant}{data}{offset}");
			AddAttributes(lines, "    ", field);
		}
		foreach (var property in type.Properties)
		{
			lines.Add($"  property {property.Attributes} {property.PropertyType.FullName} {property.Name} get={property.GetMethod?.Name} set={property.SetMethod?.Name}"
				+ (property.HasConstant ? " = " + Value(property.Constant) : ""));
			AddAttributes(lines, "    ", property);
		}
		foreach (var e in type.Events)
		{
			lines.Add($"  event {e.Attributes} {e.EventType.FullName} {e.Name} add={e.AddMethod?.Name} remove={e.RemoveMethod?.Name} raise={e.InvokeMethod?.Name}");
			AddAttributes(lines, "    ", e);
		}
		foreach (var method in type.Methods)
			AddMethod(lines, method);
	}

	private static void AddMethod(List<string> lines, MethodDefinition method)
	{
		lines.Add($"  method {method.Attributes} {method.ImplAttributes} {method.SemanticsAttributes} {method.FullName}");
		if (method.HasPInvokeInfo)
			lines.Add($"    pinvoke {method.PInvokeInfo.Module.Name} {method.PInvokeInfo.EntryPoint} {method.PInvokeInfo.Attributes}");
		AddGenericParameters(lines, "    ", method);
		foreach (var overridden in method.Overrides)
			lines.Add($"    overrides {overridden.FullName}");
		AddAttributes(lines, "    ", method);
		lines.Add($"    return {method.MethodReturnType.Attributes}");
		AddAttributes(lines, "      ", method.MethodReturnType);
		foreach (var parameter in method.Parameters)
		{
			lines.Add($"    param {parameter.Index} {parameter.Attributes} {parameter.ParameterType.FullName} {parameter.Name}"
				+ (parameter.HasConstant ? " = " + Value(parameter.Constant) : ""));
			AddAttributes(lines, "      ", parameter);
		}
		if (!method.HasBody)
			return;
		var body = method.Body;
		lines.Add($"    body maxstack={body.MaxStackSize} initlocals={body.InitLocals} size={body.CodeSize}");
		foreach (var local in body.Variables)
			lines.Add($"      local {local.Index} {local.VariableType.FullName}");
		foreach (var instruction in body.Instructions)
			lines.Add($"      IL_{instruction.Offset:x4} {instruction.OpCode.Name}{Operand(instruction.Operand)}");
		foreach (var handler in body.ExceptionHandlers)
		{
			lines.Add($"      handler {handler.HandlerType} try={Label(handler.TryStart)}..{Label(handler.TryEnd)} "
				+ $"handler={Label(handler.HandlerStart)}..{Label(handler.HandlerEnd)} filter={Label(handler.FilterStart)} catch={handler.CatchType?.FullName}");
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
		CallSite site => $" callsite {site.FullName}",
		MemberReference member => " " + member.FullName,
		_ => " " + Value(operand),
	};

	private static void AddGenericParameters(List<string> lines, string indent, IGenericParameterProvider provider)
	{
		foreach (var parameter in provider.GenericParameters)
		{
			var constraints = string.Join(", ", parameter.Constraints.Select(c => c.ConstraintType.FullName));
			lines.Add($"{indent}generic {parameter.Position} {parameter.Name} {parameter.Attributes} [{constraints}]");
			AddAttributes(lines, indent + "  ", parameter);
		}
	}

	private static void AddAttributes(List<string> lines, string indent, ICustomAttributeProvider provider)
	{
		if (!provider.HasCustomAttributes)
			return;
		foreach (var attribute in provider.CustomAttributes)
		{
			var arguments = attribute.ConstructorArguments.Select(Argument)
				.Concat(attribute.Fields.Select(f => $"{f.Name}={Argument(f.Argument)}"))
				.Concat(attribute.Properties.Select(p => $"{p.Name}={Argument(p.Argument)}"));
			lines.Add($"{indent}attribute {attribute.Constructor.FullName}({string.Join(", ", arguments)})");
		}
	}

	private static string Argument(CustomAttributeArgument argument) =>
		$"{argument.Type.FullName}:{Value(argument.Value)}";

	private static string Value(object? value) => value switch
	{
		null => "null",
		string s => "\"" + Escape(s) + "\"",
		char c => $"'{Escape(c.ToString())}'",
		TypeReference type => "typeof(" + type.FullName + ")",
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
