#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// The call a button's old MethodCaller would have made, replayed from the
	/// SetMethod, SetParameter and Reset calls the game made on it before the
	/// typed method calls
	/// (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md).
	/// The run-time checks (LevelButtonActionCheck, SelectionButtonActionCheck,
	/// LevelCompleteButtonActionCheck, CakeRaceMenuButtonActionCheck) replay
	/// those calls here and compare the button's action with the result
	/// (PressActionDispatch.Compare). It keeps MethodCaller's rules for the
	/// arguments: switching to another method keeps the stored values by
	/// position (a string slot read as a bool reads the bool it last held),
	/// adds defaults for new positions and drops the rest, and SetParameter
	/// sets the first. Unlike MethodCaller it holds the target component
	/// itself, not its GameObject and class name, so it finds nothing by a
	/// component name; the method names come from the checks' nameof.
	/// </summary>
	public sealed class ReplayedCall
	{
		private sealed class Entry
		{
			public Type Type;
			public string StringValue = string.Empty;
			public int IntValue;
			public bool BoolValue;

			// MethodCaller.Parameter.SetValue: a value of another type is ignored.
			public void Set(object value)
			{
				if (value.GetType() != Type)
				{
					return;
				}
				if (Type.IsEnum)
				{
					StringValue = value.ToString();
				}
				else if (Type == typeof(int))
				{
					IntValue = (int)value;
				}
				else if (Type == typeof(bool))
				{
					BoolValue = (bool)value;
				}
				else if (Type == typeof(string))
				{
					StringValue = (string)value;
				}
			}
		}

		private List<Entry> m_entries;

		/// <summary>The component the call goes to; null until SetMethod, and after Reset.</summary>
		public Component Target { get; private set; }

		/// <summary>The public method of that name on the target's class, or null.</summary>
		public MethodInfo Method { get; private set; }

		/// <summary>The method name SetMethod was given; null until then, and after Reset.</summary>
		public string MethodName { get; private set; }

		// Like MethodCaller.SetMethod, a null target throws before anything
		// changes, and the replay keeps what it had.
		public void SetMethod(Component target, string method)
		{
			MethodInfo found = target.GetType().GetMethod(method);
			Target = target;
			MethodName = method;
			Method = found;
			Entries();
		}

		public void SetMethod(Component target, string method, object argument)
		{
			SetMethod(target, method);
			SetParameter(argument);
		}

		public void SetMethod(Component target, string method, object[] arguments)
		{
			SetMethod(target, method);
			List<Entry> entries = Entries();
			for (int i = 0; i < arguments.Length; i++)
			{
				entries[i].Set(arguments[i]);
			}
		}

		public void SetParameter(object argument)
		{
			Entries()[0].Set(argument);
		}

		public void Reset()
		{
			Target = null;
			MethodName = null;
			Method = null;
			m_entries = null;
		}

		/// <summary>The arguments the call would pass, as MethodCaller.CreateParameterObjects made them.</summary>
		public object[] Arguments()
		{
			List<Entry> entries = Entries();
			int count = 0;
			foreach (Entry entry in entries)
			{
				if (entry.Type != null)
				{
					count++;
				}
			}
			object[] arguments = new object[count];
			for (int i = 0; i < count; i++)
			{
				Entry entry = entries[i];
				arguments[i] = entry.Type.IsEnum ? Enum.Parse(entry.Type, entry.StringValue)
					: entry.Type == typeof(int) ? entry.IntValue
					: entry.Type == typeof(bool) ? (object)entry.BoolValue
					: entry.StringValue;
			}
			return arguments;
		}

		// MethodCaller.GetParameters: the stored entries reshaped to the
		// method's parameters, keeping each entry's values by position.
		private List<Entry> Entries()
		{
			if (Method == null)
			{
				return new List<Entry>();
			}
			ParameterInfo[] parameters = Method.GetParameters();
			if (m_entries == null)
			{
				m_entries = new List<Entry>();
			}
			for (int i = 0; i < parameters.Length; i++)
			{
				if (i < m_entries.Count)
				{
					m_entries[i].Type = parameters[i].ParameterType;
				}
				else
				{
					m_entries.Add(new Entry { Type = parameters[i].ParameterType });
				}
			}
			for (int i = parameters.Length; i < m_entries.Count; i++)
			{
				m_entries[i].Type = null;
			}
			return m_entries;
		}
	}
}
#endif
