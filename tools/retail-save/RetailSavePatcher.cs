using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Copies the compiled RetailSaveProbe type from its own assembly into the
// retail Assembly-CSharp.dll and calls RetailSaveProbe.Tick from
// GameProgress.Update. Copying the type, rather than adding a new managed
// assembly, keeps Unity's assembly loader untouched.
public static class RetailSavePatcher
{
	public static int Main(string[] args)
	{
		if (args.Length != 3)
		{
			Console.Error.WriteLine("usage: RetailSavePatcher <Assembly-CSharp.dll> <RetailSaveProbe.dll> <output.dll>");
			return 2;
		}

		DefaultAssemblyResolver resolver = new DefaultAssemblyResolver();
		resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0])));
		resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1])));
		ReaderParameters readerParameters = new ReaderParameters { AssemblyResolver = resolver };
		AssemblyDefinition game = AssemblyDefinition.ReadAssembly(args[0], readerParameters);
		AssemblyDefinition probe = AssemblyDefinition.ReadAssembly(args[1], readerParameters);
		ModuleDefinition module = game.MainModule;
		TypeDefinition source = probe.MainModule.GetType("RetailSaveProbe");
		if (source == null)
		{
			Console.Error.WriteLine("RetailSaveProbe type not found in " + args[1]);
			return 3;
		}

		TypeDefinition target = new TypeDefinition(
			string.Empty,
			"RetailSaveProbe",
			TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit | TypeAttributes.Class,
			module.TypeSystem.Object);
		module.Types.Add(target);

		var fieldMap = new Dictionary<FieldDefinition, FieldDefinition>();
		foreach (FieldDefinition field in source.Fields)
		{
			FieldDefinition copy = new FieldDefinition(field.Name, field.Attributes, ImportType(field.FieldType, module));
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

		TypeDefinition gameProgress = module.GetType("GameProgress");
		if (gameProgress == null)
		{
			Console.Error.WriteLine("GameProgress type not found");
			return 4;
		}
		MethodDefinition update = gameProgress.Methods.FirstOrDefault(m => m.Name == "Update" && m.Parameters.Count == 0);
		if (update == null || !update.HasBody)
		{
			Console.Error.WriteLine("GameProgress.Update not found");
			return 5;
		}
		MethodDefinition tick = methodMap[source.Methods.First(m => m.Name == "Tick" && m.Parameters.Count == 0)];
		Hook(update, tick);

		TypeDefinition gameManager = module.GetType("GameManager");
		MethodDefinition awake = gameManager == null ? null : gameManager.Methods.FirstOrDefault(m => m.Name == "Awake" && m.Parameters.Count == 0);
		if (awake != null && awake.HasBody)
		{
			MethodDefinition boot = methodMap[source.Methods.First(m => m.Name == "Boot" && m.Parameters.Count == 0)];
			Hook(awake, boot);
		}

		game.Write(args[2]);
		Console.WriteLine("patched " + args[2] + " with " + target.Methods.Count + " probe methods; hook GameProgress.Update and GameManager.Awake");
		return 0;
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

	private static void Hook(MethodDefinition method, MethodDefinition target)
	{
		ILProcessor il = method.Body.GetILProcessor();
		il.InsertBefore(method.Body.Instructions[0], il.Create(OpCodes.Call, target));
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
