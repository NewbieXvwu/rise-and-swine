#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// What a PressAction's Invoke calls, read from Invoke's compiled IL for
	/// the action's current field values: the method, the object it is
	/// called on, and the fields passed as its arguments. The run-time checks
	/// of buttons that code gives their actions (LevelButtonActionCheck,
	/// SelectionButtonActionCheck) compare that with what the old
	/// MethodCaller.SetMethod calls would have called, so a kind that Invoke
	/// dispatches to the wrong method fails them; a second copy of the kind
	/// to method mapping in the check would agree with itself instead.
	///
	/// The reader follows the one shape namecheck allows for Invoke
	/// (tools/namecheck/PressActionChecks.cs): a switch on m_kind whose cases
	/// each call one method of m_target with the action's own fields, or that
	/// call alone. It runs Invoke's instructions on constants (m_kind's value)
	/// up to the first call, and reports any instruction outside that shape.
	/// Editor only: it needs Mono's IL, which an IL2CPP player does not keep.
	/// </summary>
	public static class PressActionDispatch
	{
		// Enough for any switch namecheck lets through; guards a loop.
		private const int StepLimit = 10000;

		// The first byte of a two-byte opcode, and the value of such an
		// opcode with a zero second byte (OpCode.Value).
		private const byte TwoByteOpCodePrefix = 0xFE;

		private const int TwoByteOpCodeBase = 0xFE00;

		private static readonly Dictionary<short, OpCode> s_opCodes = typeof(OpCodes)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Select(field => (OpCode)field.GetValue(null))
			.ToDictionary(code => code.Value);

		/// <summary>A call that Invoke makes.</summary>
		public sealed class Call
		{
			// The object Invoke calls the method on: the action's m_target.
			public object Target;

			// The method as Invoke's IL names it, before virtual dispatch.
			public MethodInfo Method;

			// The values Invoke passes, in parameter order, and the action's
			// fields they come from.
			public object[] Arguments;

			public string[] ArgumentFields;

			/// <summary>
			/// The method the call runs on Target: for a virtual method, the
			/// override that Target's class has.
			/// </summary>
			public MethodInfo Reached()
			{
				if (!Method.IsVirtual || Target == null)
				{
					return Method;
				}
				MethodInfo slot = Method.GetBaseDefinition();
				for (Type type = Target.GetType(); type != null; type = type.BaseType)
				{
					foreach (MethodInfo candidate in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
					{
						if (candidate.IsVirtual && SameMethod(candidate.GetBaseDefinition(), slot))
						{
							return candidate;
						}
					}
				}
				return Method;
			}
		}

		/// <summary>
		/// Null when action calls the method that a MethodCaller set up by
		/// SetMethod would call, on the same component, with the same
		/// arguments; otherwise what differs. A MethodCaller that SetMethod
		/// never set expects no action.
		/// </summary>
		public static string Compare(PressAction action, MethodCaller expected)
		{
			if (string.IsNullOrEmpty(expected.MethodToInvoke))
			{
				return action == null ? null : "SetMethod would have set nothing, but the button has a " + action.GetType().Name;
			}
			if (action == null)
			{
				return "SetMethod would call " + expected.TargetComponent + "." + expected.MethodToInvoke + ", but the button has no action";
			}
			Call call = Resolve(action, out string error);
			if (call == null)
			{
				return action.GetType().Name + ": " + error;
			}
			// What MethodCaller.PrepareCall resolves the stored names to.
			Component component = expected.TargetObject.GetComponent(expected.TargetComponent);
			if (component == null)
			{
				return "GetComponent(\"" + expected.TargetComponent + "\") finds nothing on " + expected.TargetObject.name;
			}
			MethodInfo wouldCall = component.GetType().GetMethod(expected.MethodToInvoke);
			if (wouldCall == null)
			{
				return component.GetType().Name + " has no public method " + expected.MethodToInvoke;
			}
			if (!ReferenceEquals(call.Target, component))
			{
				return action.GetType().Name + " calls " + Describe(call.Target) + ", SetMethod would call " + Describe(component);
			}
			MethodInfo reached = call.Reached();
			if (!SameMethod(reached, wouldCall))
			{
				return action.GetType().Name + " calls " + reached.DeclaringType.Name + "." + reached.Name + ", SetMethod would call " + wouldCall.DeclaringType.Name + "." + wouldCall.Name;
			}
			object[] wouldPassArguments = expected.CreateParameterObjects();
			if (SameArguments(call.Arguments, wouldPassArguments))
			{
				return null;
			}
			string passed = string.Join(", ", call.Arguments.Select(Text));
			string wouldPass = string.Join(", ", wouldPassArguments.Select(Text));
			return action.GetType().Name + " passes (" + passed + "), SetMethod would pass (" + wouldPass + ")";
		}

		// Element by element, each of the same type and equal: text would let
		// a string "1" stand for an int 1, or a separator inside a string
		// shift the arguments after it.
		private static bool SameArguments(object[] passed, object[] wouldPass)
		{
			if (passed.Length != wouldPass.Length)
			{
				return false;
			}
			for (int i = 0; i < passed.Length; i++)
			{
				if (passed[i] == null || wouldPass[i] == null)
				{
					if (passed[i] != null || wouldPass[i] != null)
					{
						return false;
					}
				}
				else if (passed[i].GetType() != wouldPass[i].GetType() || !passed[i].Equals(wouldPass[i]))
				{
					return false;
				}
			}
			return true;
		}

		/// <summary>
		/// The call Invoke makes for the action's current fields, or null with
		/// the reason when it makes none (a kind of None reaches the default
		/// branch, which only logs) or when its IL has another shape.
		/// </summary>
		public static Call Resolve(PressAction action, out string error)
		{
			MethodInfo invoke = action.GetType().GetMethod(nameof(PressAction.Invoke), BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
			if (invoke == null || invoke.DeclaringType != action.GetType())
			{
				error = "does not declare Invoke";
				return null;
			}
			byte[] il = invoke.GetMethodBody()?.GetILAsByteArray();
			if (il == null)
			{
				error = "Invoke has no IL";
				return null;
			}
			try
			{
				return Run(action, invoke.Module, il, out error);
			}
			catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException || exception is IndexOutOfRangeException)
			{
				error = "cannot read Invoke: " + exception.Message;
				return null;
			}
		}

		public static bool SameMethod(MethodInfo a, MethodInfo b)
		{
			return a.Module == b.Module && a.MetadataToken == b.MetadataToken;
		}

		private static Call Run(PressAction action, Module module, byte[] il, out string error)
		{
			var stack = new Stack<Value>();
			var locals = new Dictionary<int, Value>();
			int pc = 0;
			for (int step = 0; step < StepLimit; step++)
			{
				int start = pc;
				short codeValue = il[pc++];
				if (codeValue == TwoByteOpCodePrefix)
				{
					codeValue = unchecked((short)(TwoByteOpCodeBase | il[pc++]));
				}
				if (!s_opCodes.TryGetValue(codeValue, out OpCode code))
				{
					throw new InvalidOperationException("unknown opcode 0x" + codeValue.ToString("X") + " at IL_" + start.ToString("X4"));
				}
				long operand = 0;
				int[] switchTargets = null;
				switch (code.OperandType)
				{
					case OperandType.InlineNone:
						break;
					case OperandType.ShortInlineBrTarget:
					case OperandType.ShortInlineI:
						operand = (sbyte)il[pc];
						pc += 1;
						break;
					case OperandType.ShortInlineVar:
						operand = il[pc];
						pc += 1;
						break;
					case OperandType.InlineVar:
						operand = BitConverter.ToUInt16(il, pc);
						pc += sizeof(ushort);
						break;
					case OperandType.InlineSwitch:
						int count = BitConverter.ToInt32(il, pc);
						pc += sizeof(int);
						switchTargets = new int[count];
						for (int i = 0; i < count; i++)
						{
							switchTargets[i] = BitConverter.ToInt32(il, pc);
							pc += sizeof(int);
						}
						for (int i = 0; i < count; i++)
						{
							switchTargets[i] += pc;
						}
						break;
					case OperandType.InlineI8:
					case OperandType.InlineR:
						operand = BitConverter.ToInt64(il, pc);
						pc += sizeof(long);
						break;
					default:
						// InlineBrTarget, InlineI, ShortInlineR and the 4-byte tokens.
						operand = BitConverter.ToInt32(il, pc);
						pc += sizeof(int);
						break;
				}
				if (code.OperandType == OperandType.ShortInlineBrTarget || code.OperandType == OperandType.InlineBrTarget)
				{
					operand += pc;
				}

				if (code == OpCodes.Nop)
				{
					continue;
				}
				if (code == OpCodes.Ldarg_0 || ((code == OpCodes.Ldarg_S || code == OpCodes.Ldarg) && operand == 0))
				{
					stack.Push(Value.This);
				}
				else if (code == OpCodes.Ldfld)
				{
					if (!stack.Pop().IsThis)
					{
						throw new InvalidOperationException("IL_" + start.ToString("X4") + " reads a field of another object");
					}
					FieldInfo field = module.ResolveField((int)operand);
					stack.Push(Value.OfField(field, field.GetValue(action)));
				}
				else if (LoadsConstant(code, operand, out int constant))
				{
					stack.Push(Value.OfConstant(constant));
				}
				else if (code == OpCodes.Ldstr)
				{
					stack.Push(Value.OfConstant(module.ResolveString((int)operand)));
				}
				else if (code == OpCodes.Ldnull)
				{
					stack.Push(Value.OfConstant(null));
				}
				else if (LocalIndex(code, operand, OpCodes.Stloc_0, OpCodes.Stloc_1, OpCodes.Stloc_2, OpCodes.Stloc_3, OpCodes.Stloc_S, OpCodes.Stloc, out int stored))
				{
					locals[stored] = stack.Pop();
				}
				else if (LocalIndex(code, operand, OpCodes.Ldloc_0, OpCodes.Ldloc_1, OpCodes.Ldloc_2, OpCodes.Ldloc_3, OpCodes.Ldloc_S, OpCodes.Ldloc, out int loaded))
				{
					if (!locals.TryGetValue(loaded, out Value local))
					{
						throw new InvalidOperationException("IL_" + start.ToString("X4") + " reads a local before it is stored");
					}
					stack.Push(local);
				}
				else if (code == OpCodes.Pop)
				{
					stack.Pop();
				}
				else if (code == OpCodes.Add || code == OpCodes.Sub)
				{
					long right = stack.Pop().Number;
					long left = stack.Pop().Number;
					stack.Push(Value.OfConstant(code == OpCodes.Add ? left + right : left - right));
				}
				else if (code == OpCodes.Ceq || code == OpCodes.Cgt || code == OpCodes.Cgt_Un || code == OpCodes.Clt || code == OpCodes.Clt_Un)
				{
					long right = stack.Pop().Number;
					long left = stack.Pop().Number;
					bool result = code == OpCodes.Ceq ? left == right
						: code == OpCodes.Cgt ? left > right
						: code == OpCodes.Cgt_Un ? (ulong)left > (ulong)right
						: code == OpCodes.Clt ? left < right
						: (ulong)left < (ulong)right;
					stack.Push(Value.OfConstant(result ? 1 : 0));
				}
				else if (code == OpCodes.Switch)
				{
					long index = stack.Pop().Number;
					if (index >= 0 && index < switchTargets.Length)
					{
						pc = switchTargets[index];
					}
				}
				else if (code == OpCodes.Br || code == OpCodes.Br_S)
				{
					pc = (int)operand;
				}
				else if (code == OpCodes.Brtrue || code == OpCodes.Brtrue_S || code == OpCodes.Brfalse || code == OpCodes.Brfalse_S)
				{
					bool isTrue = stack.Pop().IsTrue;
					if (isTrue == (code == OpCodes.Brtrue || code == OpCodes.Brtrue_S))
					{
						pc = (int)operand;
					}
				}
				else if (Compares(code, out Func<long, long, bool> compare))
				{
					long right = stack.Pop().Number;
					long left = stack.Pop().Number;
					if (compare(left, right))
					{
						pc = (int)operand;
					}
				}
				else if (code == OpCodes.Call || code == OpCodes.Callvirt)
				{
					return Called(action, module, (int)operand, stack, start, out error);
				}
				else if (code == OpCodes.Ret)
				{
					error = "Invoke returns without calling anything for this kind";
					return null;
				}
				else
				{
					throw new InvalidOperationException("Invoke has " + code.Name + " at IL_" + start.ToString("X4") + ", outside the shape namecheck allows");
				}
			}
			throw new InvalidOperationException("Invoke runs for more than " + StepLimit + " instructions");
		}

		// The first call Invoke makes: the dispatch when it is a call on
		// m_target with the action's fields, and a sign that this kind
		// dispatches nothing otherwise (the default branch's first call
		// builds its log message).
		private static Call Called(PressAction action, Module module, int token, Stack<Value> stack, int start, out string error)
		{
			MethodInfo method = module.ResolveMethod(token) as MethodInfo;
			if (method == null)
			{
				throw new InvalidOperationException("IL_" + start.ToString("X4") + " calls a constructor");
			}
			ParameterInfo[] parameters = method.GetParameters();
			var arguments = new Value[parameters.Length];
			for (int i = parameters.Length - 1; i >= 0; i--)
			{
				arguments[i] = stack.Pop();
			}
			Value instance = method.IsStatic ? null : stack.Pop();
			bool onTarget = instance != null && instance.Field != null && action.Target != null && ReferenceEquals(instance.Data, action.Target);
			if (!onTarget)
			{
				error = "for this kind, Invoke calls " + method.DeclaringType.Name + "." + method.Name + " first, not a method of its target";
				return null;
			}
			if (arguments.Any(argument => argument.Field == null))
			{
				throw new InvalidOperationException(method.Name + " is passed something other than the action's fields");
			}
			error = null;
			return new Call
			{
				Target = instance.Data,
				Method = method,
				Arguments = arguments.Select(argument => argument.Data).ToArray(),
				ArgumentFields = arguments.Select(argument => argument.Field.Name).ToArray(),
			};
		}

		private static bool LoadsConstant(OpCode code, long operand, out int value)
		{
			OpCode[] shortForms = { OpCodes.Ldc_I4_0, OpCodes.Ldc_I4_1, OpCodes.Ldc_I4_2, OpCodes.Ldc_I4_3, OpCodes.Ldc_I4_4, OpCodes.Ldc_I4_5, OpCodes.Ldc_I4_6, OpCodes.Ldc_I4_7, OpCodes.Ldc_I4_8 };
			int index = Array.IndexOf(shortForms, code);
			if (index >= 0)
			{
				value = index;
				return true;
			}
			if (code == OpCodes.Ldc_I4_M1)
			{
				value = -1;
				return true;
			}
			if (code == OpCodes.Ldc_I4_S || code == OpCodes.Ldc_I4)
			{
				value = (int)operand;
				return true;
			}
			value = 0;
			return false;
		}

		private static bool LocalIndex(OpCode code, long operand, OpCode zero, OpCode one, OpCode two, OpCode three, OpCode shortForm, OpCode longForm, out int index)
		{
			index = Array.IndexOf(new[] { zero, one, two, three }, code);
			if (index < 0 && (code == shortForm || code == longForm))
			{
				index = (int)operand;
			}
			return index >= 0;
		}

		private static bool Compares(OpCode code, out Func<long, long, bool> compare)
		{
			if (code == OpCodes.Beq || code == OpCodes.Beq_S) compare = (a, b) => a == b;
			else if (code == OpCodes.Bne_Un || code == OpCodes.Bne_Un_S) compare = (a, b) => a != b;
			else if (code == OpCodes.Bgt || code == OpCodes.Bgt_S) compare = (a, b) => a > b;
			else if (code == OpCodes.Bge || code == OpCodes.Bge_S) compare = (a, b) => a >= b;
			else if (code == OpCodes.Blt || code == OpCodes.Blt_S) compare = (a, b) => a < b;
			else if (code == OpCodes.Ble || code == OpCodes.Ble_S) compare = (a, b) => a <= b;
			else if (code == OpCodes.Bgt_Un || code == OpCodes.Bgt_Un_S) compare = (a, b) => (ulong)a > (ulong)b;
			else if (code == OpCodes.Bge_Un || code == OpCodes.Bge_Un_S) compare = (a, b) => (ulong)a >= (ulong)b;
			else if (code == OpCodes.Blt_Un || code == OpCodes.Blt_Un_S) compare = (a, b) => (ulong)a < (ulong)b;
			else if (code == OpCodes.Ble_Un || code == OpCodes.Ble_Un_S) compare = (a, b) => (ulong)a <= (ulong)b;
			else compare = null;
			return compare != null;
		}

		private static string Describe(object target)
		{
			return target is Component component && component != null ? component.GetType().Name + " on " + component.name : "nothing";
		}

		private static string Text(object value)
		{
			return value == null ? "null" : value.GetType().Name + " " + value;
		}

		// A value on Invoke's evaluation stack: the action itself, one of its
		// fields (with the field's current value), or a constant.
		private sealed class Value
		{
			public static readonly Value This = new Value { IsThis = true };

			public bool IsThis;

			public FieldInfo Field;

			public object Data;

			public static Value OfField(FieldInfo field, object data)
			{
				return new Value { Field = field, Data = data };
			}

			public static Value OfConstant(object data)
			{
				return new Value { Data = data };
			}

			public long Number
			{
				get
				{
					switch (Data)
					{
						case Enum member:
							return Convert.ToInt64(member);
						case int number:
							return number;
						case long number:
							return number;
						case bool truth:
							return truth ? 1 : 0;
						default:
							throw new InvalidOperationException("Invoke does arithmetic on " + (Data == null ? "null" : Data.GetType().Name));
					}
				}
			}

			public bool IsTrue => Data is UnityEngine.Object unityObject ? unityObject != null : Data != null && (!(Data is ValueType) || Number != 0);
		}
	}
}
#endif
