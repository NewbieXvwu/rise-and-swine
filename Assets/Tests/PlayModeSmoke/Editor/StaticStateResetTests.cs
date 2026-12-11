using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>
	/// From Unity 6.8 entering Play mode does not reload the scripting domain, so
	/// static fields keep what the last Play session left in them. The game puts
	/// its static state back when Play mode starts (the ResetStatics methods and
	/// StaticState; tools/namecheck checks that every mutable static member is
	/// reset or listed in tools/namecheck/static-state.txt with a reason).
	///
	/// Both sessions start without a domain reload, the first right after a
	/// script reload, so it starts from a fresh domain on 6.7 and on 6.8 alike.
	/// It records every static field of the game's own code that the list does
	/// not name. Back in Edit mode the test writes a different value into each,
	/// then starts the second session. Each field must hold what it held in the
	/// fresh one: the same value; for a reference, the same nullness and not the
	/// object written; a collection of the same size; a keyed table without the
	/// key written.
	/// </summary>
	public sealed class StaticStateResetTests
	{
		private const string PhaseKey = "RiseAndSwine.StaticStateResetTests.Phase";
		private const string OptionsEnabledKey = "RiseAndSwine.StaticStateResetTests.OptionsEnabled";
		private const string OptionsKey = "RiseAndSwine.StaticStateResetTests.Options";
		private const string FirstPartyNamespace = "RiseAndSwine";
		// Far fewer written fields means the search lost the game's types.
		private const int ExpectedFields = 100;
		// Added to a number or an enum to make a value the field did not hold.
		private const int Offset = 3;

		private static readonly string[] s_assemblies = { "Assembly-CSharp", "RiseAndSwine.Messages", "RiseAndSwine.Modding", "RiseAndSwine.ModLoader" };

		// The fields that may still hold what the test wrote; TearDown undoes the
		// writes so a failure leaves nothing behind.
		private readonly List<Slot> m_written = new List<Slot>();

		[UnityTest]
		public IEnumerator SecondPlaySessionWithoutDomainReloadStartsFresh()
		{
			if (SessionState.GetInt(PhaseKey, 0) == 0)
			{
				SessionState.SetBool(OptionsEnabledKey, EditorSettings.enterPlayModeOptionsEnabled);
				SessionState.SetInt(OptionsKey, (int)EditorSettings.enterPlayModeOptions);
				SessionState.SetInt(PhaseKey, 1);
				EditorSettings.enterPlayModeOptionsEnabled = true;
				EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
				// A fresh domain for the first session. From Unity 6.8 entering
				// Play mode cannot reload it, but a script reload still does.
				// The reload loses this iterator's locals; it resumes below.
				EditorUtility.RequestScriptReload();
				yield return new WaitForDomainReload();
			}

			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode(expectDomainReload: false);

			List<Slot> slots = Slots(Listed());
			foreach (Slot slot in slots)
			{
				slot.Record();
			}
			yield return new ExitPlayMode();

			var written = new List<Slot>();
			int unwritable = 0;
			foreach (Slot slot in slots)
			{
				if (slot.Write())
				{
					written.Add(slot);
					m_written.Add(slot);
				}
				else
				{
					unwritable++;
				}
			}
			var generics = GenericSlots();
			foreach (Slot slot in generics)
			{
				Assert.That(slot.Write(), Is.True, $"Cannot write {slot.Name}.");
				m_written.Add(slot);
			}

			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode(expectDomainReload: false);

			var stale = new StringBuilder();
			foreach (Slot slot in written.Concat(generics))
			{
				if (slot.Stale() is string why)
				{
					stale.Append(slot.Name).Append(": ").Append(why).Append('\n');
				}
				else
				{
					m_written.Remove(slot);
				}
			}
			yield return new ExitPlayMode();

			Assert.That(written.Count, Is.GreaterThan(ExpectedFields), $"Only {written.Count} static fields were written ({unwritable} could not be).");
			Assert.That(stale.ToString(), Is.Empty,
				"Static fields kept the previous Play session's value when Play mode started without a domain reload; "
				+ "reset them in a [RuntimeInitializeOnLoadMethod(SubsystemRegistration)] method (StaticStateChecks):\n" + stale);
		}

		[TearDown]
		public void Restore()
		{
			// The Play mode options first: they must come back even if undoing a
			// write fails.
			if (SessionState.GetInt(PhaseKey, 0) != 0)
			{
				EditorSettings.enterPlayModeOptionsEnabled = SessionState.GetBool(OptionsEnabledKey, false);
				EditorSettings.enterPlayModeOptions = (EnterPlayModeOptions)SessionState.GetInt(OptionsKey, 0);
			}
			SessionState.EraseInt(PhaseKey);
			SessionState.EraseBool(OptionsEnabledKey);
			SessionState.EraseInt(OptionsKey);
			foreach (Slot slot in m_written)
			{
				try
				{
					slot.Undo();
				}
				catch (Exception exception)
				{
					Debug.LogWarning($"StaticStateResetTests could not undo its write to {slot.Name}: {exception.Message}");
				}
			}
			m_written.Clear();
		}

		// The members tools/namecheck/static-state.txt lists ("Type+Nested.member"):
		// constants, caches and state the game restores itself, which no reset
		// puts back.
		private static HashSet<string> Listed()
		{
			string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "tools", "namecheck", "static-state.txt"));
			var listed = new HashSet<string>(StringComparer.Ordinal);
			foreach (string line in File.ReadAllLines(path))
			{
				if (line.Length == 0 || line[0] == '#' || line[0] == '[')
				{
					continue;
				}
				listed.Add(line.Split('\t')[0]);
			}
			Assert.That(listed, Is.Not.Empty, "static-state.txt lists nothing.");
			return listed;
		}

		// Every static field of the game's own non-generic types that a reset
		// must put back: not constant, not listed, and not readonly unless it
		// holds a collection (which a reset empties with Clear).
		private static List<Slot> Slots(HashSet<string> listed)
		{
			var slots = new List<Slot>();
			foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies().Where(a => s_assemblies.Contains(a.GetName().Name)))
			{
				foreach (Type type in assembly.GetTypes())
				{
					if (type.ContainsGenericParameters || type.Namespace == null
						|| !(type.Namespace == FirstPartyNamespace || type.Namespace.StartsWith(FirstPartyNamespace + ".", StringComparison.Ordinal))
						|| type.IsDefined(typeof(CompilerGeneratedAttribute), false))
					{
						continue;
					}
					string typeKey = type.FullName.Substring(type.Namespace.Length + 1);
					foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
					{
						string member = MemberName(field);
						if (member == null || field.IsLiteral || field.IsDefined(typeof(ThreadStaticAttribute), false)
							|| field.FieldType.IsPointer || field.FieldType.IsByRefLike || listed.Contains(typeKey + "." + member)
							|| field.IsInitOnly && !Collection(field.FieldType) && !KeyedTable(field.FieldType))
						{
							continue;
						}
						slots.Add(new Slot(field, typeKey + "." + member));
					}
				}
			}
			Assert.That(slots, Is.Not.Empty, "Found no static fields in " + string.Join(", ", s_assemblies));
			return slots;
		}

		// Generic types register their reset when they are initialized
		// (StaticState.ResetOnPlay): one closed Singleton<T> and one event type's
		// handler list and owned entry count stand for the rest.
		private static List<Slot> GenericSlots()
		{
			Assembly game = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "Assembly-CSharp");
			Type singleton = game.GetType("RiseAndSwine.Core.Singleton`1", throwOnError: true);
			Type owner = game.GetTypes().First(type => type.BaseType != null && type.BaseType.IsGenericType
				&& type.BaseType.GetGenericTypeDefinition() == singleton && !type.ContainsGenericParameters);
			Type events = game.GetType("RiseAndSwine.Core.EventManager", throwOnError: true);
			Type eventInterface = events.GetNestedType("Event", BindingFlags.Public);
			Type eventType = game.GetTypes().First(type => eventInterface.IsAssignableFrom(type) && !type.IsInterface && !type.ContainsGenericParameters);
			Type handlers = events.GetNestedType("EventTypeManager`1", BindingFlags.NonPublic).MakeGenericType(eventType);
			var slots = new List<Slot>
			{
				new Slot(singleton.MakeGenericType(owner).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic), $"Singleton<{owner.Name}>.instance"),
				new Slot(handlers.GetField("handler", BindingFlags.Static | BindingFlags.Public), $"EventManager+EventTypeManager<{eventType.Name}>.handler"),
				new Slot(handlers.GetField("OwnedCount", BindingFlags.Static | BindingFlags.Public), $"EventManager+EventTypeManager<{eventType.Name}>.OwnedCount"),
			};
			foreach (Slot slot in slots)
			{
				slot.Record();
			}
			return slots;
		}

		// The member a field stores: itself, or the auto-property it backs.
		private static string MemberName(FieldInfo field)
		{
			const string Backing = ">k__BackingField";
			if (field.Name.StartsWith("<", StringComparison.Ordinal))
			{
				return field.Name.EndsWith(Backing, StringComparison.Ordinal) ? field.Name.Substring(1, field.Name.Length - 1 - Backing.Length) : null;
			}
			return field.IsDefined(typeof(CompilerGeneratedAttribute), false) ? null : field.Name;
		}

		// A table with no Count, such as ConditionalWeakTable: probed with a key.
		private static bool KeyedTable(Type type) => !Collection(type) && Adder(type) is MethodInfo add && add.GetParameters().Length == 2
			&& type.GetMethod("TryGetValue") != null;

		private static bool Collection(Type type) => !type.IsArray && Adder(type) != null && type.GetProperty("Count") != null;

		private static MethodInfo Adder(Type type) => type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
			.FirstOrDefault(method => method.Name is "Add" or "Push" or "Enqueue" && !method.IsGenericMethodDefinition
				&& method.GetParameters().Length is 1 or 2);

		private sealed class Slot
		{
			public Slot(FieldInfo field, string name)
			{
				Field = field;
				Name = name;
			}

			public FieldInfo Field { get; }

			public string Name { get; }

			public object Fresh { get; private set; }

			private object m_written;
			private int m_freshCount = -1;
			private object m_key;
			private object m_added;

			// A collection is compared by size: a reset may empty it with Clear
			// rather than replace it.
			private bool IsCollection => m_freshCount >= 0;

			public void Record()
			{
				Fresh = Field.GetValue(null);
				if (Fresh != null && Collection(Fresh.GetType()))
				{
					m_freshCount = Count(Fresh);
				}
			}

			// Writes a value that a fresh session cannot hold; false when there
			// is none to make without running the type's code.
			public bool Write()
			{
				if (IsCollection || Field.IsInitOnly)
				{
					if (Fresh == null || Adder(Fresh.GetType()) is not MethodInfo add
						|| !TryArguments(add, out object[] arguments))
					{
						return false;
					}
					add.Invoke(Fresh, arguments);
					m_added = arguments[0];
					if (KeyedTable(Fresh.GetType()))
					{
						m_key = arguments[0];
					}
					return true;
				}
				if (!TryOther(Field.FieldType, Fresh, out m_written))
				{
					return false;
				}
				Field.SetValue(null, m_written);
				return true;
			}

			public string Stale()
			{
				object current = Field.GetValue(null);
				if (m_key != null)
				{
					var arguments = new[] { m_key, null };
					return current != null && (bool)current.GetType().GetMethod("TryGetValue").Invoke(current, arguments)
						? "still holds the entry the last session added" : null;
				}
				if (IsCollection)
				{
					if (current == null)
					{
						return $"is null, {m_freshCount} items after a domain reload";
					}
					int count = Count(current);
					return count == m_freshCount ? null : $"holds {count} items, {m_freshCount} after a domain reload";
				}
				if (m_written is Delegate written && current is Delegate handlers && handlers.GetInvocationList().Contains(written))
				{
					return "still calls the handler the last session added";
				}
				if (Field.FieldType.IsValueType || Field.FieldType == typeof(string))
				{
					return Equals(current, Fresh) ? null : $"is {Describe(current)}, {Describe(Fresh)} after a domain reload";
				}
				if (ReferenceEquals(current, m_written))
				{
					return "still holds the object the last session left";
				}
				return (current == null) == (Fresh == null) ? null
					: $"is {(current == null ? "null" : "set")}, {(Fresh == null ? "null" : "set")} after a domain reload";
			}

			// Takes out the item the test added to a collection the reset kept
			// (a readonly field cannot be assigned), or puts the fresh value back.
			public void Undo()
			{
				if (m_added != null)
				{
					MethodInfo remove = Fresh.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public)
						.FirstOrDefault(method => method.Name == "Remove" && method.GetParameters().Length == 1
							&& method.GetParameters()[0].ParameterType.IsInstanceOfType(m_added));
					if (remove == null)
					{
						throw new InvalidOperationException("the collection has no Remove for the added item");
					}
					remove.Invoke(Fresh, new[] { m_added });
					return;
				}
				Field.SetValue(null, Fresh);
			}

			private static int Count(object collection) => (int)collection.GetType().GetProperty("Count").GetValue(collection);

			private static string Describe(object value) => value == null ? "null" : value is string text ? "\"" + text + "\"" : value.ToString();
		}

		private static bool TryArguments(MethodInfo method, out object[] arguments)
		{
			ParameterInfo[] parameters = method.GetParameters();
			arguments = new object[parameters.Length];
			for (int i = 0; i < parameters.Length; i++)
			{
				if (!TryOther(parameters[i].ParameterType, null, out arguments[i]) || arguments[i] == null)
				{
					return false;
				}
			}
			return true;
		}

		// A value of the type other than the given one, made without running any
		// constructor of the game or the engine.
		private static bool TryOther(Type type, object value, out object other)
		{
			other = null;
			if (type == typeof(bool))
			{
				other = !(bool)value;
				return true;
			}
			if (type == typeof(string))
			{
				other = (string)value + "\u0001written by StaticStateResetTests";
				return true;
			}
			if (type.IsEnum)
			{
				long current = Convert.ToInt64(value ?? 0);
				other = Enum.ToObject(type, current > long.MaxValue - Offset ? current - Offset : current + Offset);
				return true;
			}
			if (type.IsPrimitive && type != typeof(IntPtr) && type != typeof(UIntPtr))
			{
				double number = type == typeof(char) ? (char)(value ?? '\0') : Convert.ToDouble(value ?? 0);
				try
				{
					other = Convert.ChangeType(type == typeof(char) ? (object)(char)(number + Offset) : number + Offset, type);
				}
				catch (OverflowException)
				{
					// The field holds the type's largest value (int.MaxValue).
					other = Convert.ChangeType(type == typeof(char) ? (object)(char)(number - Offset) : number - Offset, type);
				}
				return true;
			}
			if (Nullable.GetUnderlyingType(type) is Type underlying)
			{
				if (value != null)
				{
					return true;
				}
				return TryOther(underlying, Activator.CreateInstance(underlying), out other);
			}
			if (type.IsValueType)
			{
				// Change the first field that can change, in a copy of the box so
				// the recorded value stays as it was.
				object copy = value == null ? Activator.CreateInstance(type)
					: typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(value, null);
				foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
				{
					if (TryOther(field.FieldType, field.GetValue(copy), out object changed) && changed != null)
					{
						field.SetValue(copy, changed);
						other = copy;
						return true;
					}
				}
				return false;
			}
			if (typeof(Delegate).IsAssignableFrom(type))
			{
				if (type == typeof(Delegate) || type == typeof(MulticastDelegate))
				{
					return false;
				}
				MethodInfo invoke = type.GetMethod("Invoke");
				ParameterExpression[] parameters = invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType)).ToArray();
				Expression body = invoke.ReturnType == typeof(void) ? Expression.Empty() : Expression.Default(invoke.ReturnType);
				other = Expression.Lambda(type, body, parameters).Compile();
				return true;
			}
			if (type.IsArray)
			{
				other = Array.CreateInstance(type.GetElementType(), 1);
				return true;
			}
			if (type == typeof(object))
			{
				other = new object();
				return true;
			}
			if (type.IsAbstract || type.IsInterface)
			{
				return false;
			}
			// A managed object no constructor has run on; for an engine type, one
			// with no native object behind it, as a destroyed object looks.
			other = RuntimeHelpers.GetUninitializedObject(type);
			return true;
		}
	}
}
