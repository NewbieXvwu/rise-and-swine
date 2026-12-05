using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

// Copies the compiled RetailLightProbe type from its own assembly into the
// retail Assembly-CSharp.dll and calls it from the retail methods that load
// a level and build the light pool. The type copy is the one in
// tools/retail-save/RetailSavePatcher.cs; the hooks here also run at every
// return of a method and can pass the method's own arguments.
public static class RetailLightPatcher
{
	public static int Main(string[] args)
	{
		if (args.Length != 3)
		{
			Console.Error.WriteLine("usage: RetailLightPatcher <Assembly-CSharp.dll> <RetailLightProbe.dll> <output.dll>");
			return 2;
		}

		DefaultAssemblyResolver resolver = new DefaultAssemblyResolver();
		resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0])));
		resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1])));
		ReaderParameters readerParameters = new ReaderParameters { AssemblyResolver = resolver };
		AssemblyDefinition game = AssemblyDefinition.ReadAssembly(args[0], readerParameters);
		AssemblyDefinition probe = AssemblyDefinition.ReadAssembly(args[1], readerParameters);
		ModuleDefinition module = game.MainModule;
		TypeDefinition source = probe.MainModule.GetType("RetailLightProbe");
		if (source == null)
		{
			Console.Error.WriteLine("RetailLightProbe type not found in " + args[1]);
			return 3;
		}
		if (source.HasNestedTypes)
		{
			Console.Error.WriteLine("RetailLightProbe has nested types (a lambda or iterator?); only its own members are copied");
			return 3;
		}

		TypeDefinition target = new TypeDefinition(
			string.Empty,
			"RetailLightProbe",
			TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit | TypeAttributes.Class,
			module.TypeSystem.Object);
		module.Types.Add(target);

		var fieldMap = new Dictionary<FieldDefinition, FieldDefinition>();
		foreach (FieldDefinition field in source.Fields)
		{
			FieldDefinition copy = new FieldDefinition(field.Name, field.Attributes, ImportType(field.FieldType, module));
			if (field.HasConstant)
			{
				copy.Constant = field.Constant;
			}
			target.Fields.Add(copy);
			fieldMap.Add(field, copy);
		}

		var methodMap = new Dictionary<MethodDefinition, MethodDefinition>();
		foreach (MethodDefinition method in source.Methods)
		{
			MethodDefinition copy = new MethodDefinition(method.Name, method.Attributes, ImportType(method.ReturnType, module));
			foreach (ParameterDefinition parameter in method.Parameters)
			{
				copy.Parameters.Add(new ParameterDefinition(parameter.Name, parameter.Attributes, ImportType(parameter.ParameterType, module)));
			}
			target.Methods.Add(copy);
			methodMap.Add(method, copy);
		}

		foreach (MethodDefinition method in source.Methods)
		{
			CopyBody(method, methodMap[method], module, fieldMap, methodMap);
		}

		Func<string, MethodDefinition> probeMethod = name => methodMap[source.Methods.Single(m => m.Name == name)];

		// What each hook passes: -1 for nothing, 0 for this, n for argument n.
		HookEntry(Find(module, "GameProgress", "Update", 0), probeMethod("Tick"));
		HookEntry(Find(module, "LevelLoader", "Awake", 0), probeMethod("OnLoaderAwake"), 0);
		HookEntry(Find(module, "LevelLoader", "ReadObject", 2), probeMethod("OnReadObject"));
		HookEntry(Find(module, "LevelLoader", "ReadData", 2), probeMethod("OnReadData"), 1);
		HookEntry(Find(module, "PointLightContainer", "CollectMeshes", 0), probeMethod("OnCollectMeshes"), 0);
		HookExit(Find(module, "PointLightContainer", "CollectMeshes", 0), probeMethod("OnCollectMeshesDone"));
		HookEntry(Find(module, "PointLightSource", "Init", 0), probeMethod("OnInitBegin"), 0);
		HookExit(Find(module, "PointLightSource", "Init", 0), probeMethod("OnInitEnd"), 0);

		game.Write(args[2]);
		Console.WriteLine("patched " + args[2] + " with " + target.Methods.Count + " probe methods");
		return 0;
	}

	private static MethodDefinition Find(ModuleDefinition module, string typeName, string methodName, int parameterCount)
	{
		TypeDefinition type = module.GetType(typeName);
		MethodDefinition method = type == null ? null : type.Methods.SingleOrDefault(m => m.Name == methodName && m.Parameters.Count == parameterCount);
		if (method == null || !method.HasBody)
		{
			throw new InvalidOperationException(typeName + "." + methodName + " not found");
		}
		return method;
	}

	private static Instruction Load(int argument)
	{
		switch (argument)
		{
			case 0: return Instruction.Create(OpCodes.Ldarg_0);
			case 1: return Instruction.Create(OpCodes.Ldarg_1);
			case 2: return Instruction.Create(OpCodes.Ldarg_2);
			case 3: return Instruction.Create(OpCodes.Ldarg_3);
			default: throw new ArgumentOutOfRangeException("argument");
		}
	}

	// Calls target before the method's first instruction. A branch back to
	// that instruction would skip the call, so such a method is refused.
	private static void HookEntry(MethodDefinition method, MethodDefinition target, params int[] arguments)
	{
		MethodBody body = method.Body;
		body.SimplifyMacros();
		Instruction first = body.Instructions[0];
		if (body.Instructions.Any(i => i.Operand == first || (i.Operand is Instruction[] && ((Instruction[])i.Operand).Contains(first))))
		{
			throw new InvalidOperationException(method.FullName + " branches to its first instruction");
		}
		ILProcessor il = body.GetILProcessor();
		foreach (int argument in arguments)
		{
			il.InsertBefore(first, Load(argument));
		}
		il.InsertBefore(first, il.Create(OpCodes.Call, target));
		body.OptimizeMacros();
	}

	// Calls target before every ret. The ret itself becomes the first new
	// instruction, so branches that went to it now run the call too.
	private static void HookExit(MethodDefinition method, MethodDefinition target, params int[] arguments)
	{
		MethodBody body = method.Body;
		body.SimplifyMacros();
		ILProcessor il = body.GetILProcessor();
		foreach (Instruction ret in body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
		{
			var sequence = new List<Instruction>();
			foreach (int argument in arguments)
			{
				sequence.Add(Load(argument));
			}
			sequence.Add(il.Create(OpCodes.Call, target));
			sequence.Add(il.Create(OpCodes.Ret));
			ret.OpCode = sequence[0].OpCode;
			ret.Operand = sequence[0].Operand;
			Instruction previous = ret;
			for (int i = 1; i < sequence.Count; i++)
			{
				il.InsertAfter(previous, sequence[i]);
				previous = sequence[i];
			}
		}
		body.OptimizeMacros();
	}

	private static TypeReference ImportType(TypeReference type, ModuleDefinition module)
	{
		TypeDefinition resolved = type.Resolve();
		if (resolved != null && resolved.Module == module)
		{
			return resolved;
		}
		return module.ImportReference(type);
	}

	private static Instruction CreateInstruction(Instruction source)
	{
		object operand = source.Operand;
		if (operand == null) return Instruction.Create(source.OpCode);
		TypeReference type = operand as TypeReference;
		if (type != null) return Instruction.Create(source.OpCode, type);
		MethodReference method = operand as MethodReference;
		if (method != null) return Instruction.Create(source.OpCode, method);
		FieldReference field = operand as FieldReference;
		if (field != null) return Instruction.Create(source.OpCode, field);
		string text = operand as string;
		if (text != null) return Instruction.Create(source.OpCode, text);
		if (operand is sbyte) return Instruction.Create(source.OpCode, (sbyte)operand);
		if (operand is byte) return Instruction.Create(source.OpCode, (byte)operand);
		if (operand is int) return Instruction.Create(source.OpCode, (int)operand);
		if (operand is long) return Instruction.Create(source.OpCode, (long)operand);
		if (operand is float) return Instruction.Create(source.OpCode, (float)operand);
		if (operand is double) return Instruction.Create(source.OpCode, (double)operand);
		Instruction instruction = operand as Instruction;
		if (instruction != null) return Instruction.Create(source.OpCode, instruction);
		Instruction[] instructions = operand as Instruction[];
		if (instructions != null) return Instruction.Create(source.OpCode, instructions);
		VariableDefinition variable = operand as VariableDefinition;
		if (variable != null) return Instruction.Create(source.OpCode, variable);
		ParameterDefinition parameter = operand as ParameterDefinition;
		if (parameter != null) return Instruction.Create(source.OpCode, parameter);
		CallSite callSite = operand as CallSite;
		if (callSite != null) return Instruction.Create(source.OpCode, callSite);
		throw new InvalidOperationException("Unsupported operand " + operand.GetType());
	}

	private static void CopyBody(
		MethodDefinition source,
		MethodDefinition target,
		ModuleDefinition module,
		Dictionary<FieldDefinition, FieldDefinition> fieldMap,
		Dictionary<MethodDefinition, MethodDefinition> methodMap)
	{
		if (!source.HasBody)
		{
			return;
		}

		MethodBody body = new MethodBody(target);
		target.Body = body;
		body.InitLocals = source.Body.InitLocals;
		body.MaxStackSize = source.Body.MaxStackSize;

		var variableMap = new Dictionary<VariableDefinition, VariableDefinition>();
		foreach (VariableDefinition variable in source.Body.Variables)
		{
			VariableDefinition copy = new VariableDefinition(ImportType(variable.VariableType, module));
			body.Variables.Add(copy);
			variableMap.Add(variable, copy);
		}

		var instructionMap = new Dictionary<Instruction, Instruction>();
		foreach (Instruction instruction in source.Body.Instructions)
		{
			Instruction copy = CreateInstruction(instruction);
			body.Instructions.Add(copy);
			instructionMap.Add(instruction, copy);
		}

		foreach (Instruction instruction in source.Body.Instructions)
		{
			Instruction copy = instructionMap[instruction];
			copy.Operand = MapOperand(instruction.Operand, source, target, module, variableMap, instructionMap, fieldMap, methodMap);
		}

		foreach (ExceptionHandler handler in source.Body.ExceptionHandlers)
		{
			ExceptionHandler copy = new ExceptionHandler(handler.HandlerType);
			if (handler.CatchType != null)
			{
				copy.CatchType = ImportType(handler.CatchType, module);
			}
			copy.TryStart = instructionMap[handler.TryStart];
			copy.TryEnd = handler.TryEnd == null ? null : instructionMap[handler.TryEnd];
			copy.HandlerStart = instructionMap[handler.HandlerStart];
			copy.HandlerEnd = handler.HandlerEnd == null ? null : instructionMap[handler.HandlerEnd];
			copy.FilterStart = handler.FilterStart == null ? null : instructionMap[handler.FilterStart];
			body.ExceptionHandlers.Add(copy);
		}
	}

	private static object MapOperand(
		object operand,
		MethodDefinition sourceMethod,
		MethodDefinition targetMethod,
		ModuleDefinition module,
		Dictionary<VariableDefinition, VariableDefinition> variableMap,
		Dictionary<Instruction, Instruction> instructionMap,
		Dictionary<FieldDefinition, FieldDefinition> fieldMap,
		Dictionary<MethodDefinition, MethodDefinition> methodMap)
	{
		if (operand == null)
		{
			return null;
		}

		VariableDefinition variable = operand as VariableDefinition;
		if (variable != null)
		{
			return variableMap[variable];
		}

		ParameterDefinition parameter = operand as ParameterDefinition;
		if (parameter != null)
		{
			return targetMethod.Parameters[parameter.Index];
		}

		Instruction instruction = operand as Instruction;
		if (instruction != null)
		{
			return instructionMap[instruction];
		}

		Instruction[] instructions = operand as Instruction[];
		if (instructions != null)
		{
			Instruction[] copies = new Instruction[instructions.Length];
			for (int i = 0; i < instructions.Length; i++)
			{
				copies[i] = instructionMap[instructions[i]];
			}
			return copies;
		}

		MethodDefinition method = operand as MethodDefinition;
		if (method != null)
		{
			MethodDefinition copy;
			return methodMap.TryGetValue(method, out copy) ? (object)copy : module.ImportReference(method);
		}

		MethodReference methodReference = operand as MethodReference;
		if (methodReference != null)
		{
			MethodDefinition resolved = methodReference.Resolve();
			if (resolved != null && resolved.Module == module)
			{
				return resolved;
			}
			return module.ImportReference(methodReference);
		}

		FieldDefinition field = operand as FieldDefinition;
		if (field != null)
		{
			FieldDefinition copy;
			return fieldMap.TryGetValue(field, out copy) ? (object)copy : module.ImportReference(field);
		}

		FieldReference fieldReference = operand as FieldReference;
		if (fieldReference != null)
		{
			FieldDefinition resolved = fieldReference.Resolve();
			if (resolved != null && resolved.Module == module)
			{
				return resolved;
			}
			return module.ImportReference(fieldReference);
		}

		TypeReference type = operand as TypeReference;
		if (type != null)
		{
			return ImportType(type, module);
		}

		return operand;
	}
}
