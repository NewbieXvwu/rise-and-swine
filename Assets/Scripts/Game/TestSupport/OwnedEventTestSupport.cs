#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Play mode checks of EventManager's owned subscriptions (owner-scoped
	/// event subscriptions note), for OwnedEventTests, which lives in an asmdef
	/// and calls these through reflection. The checks send only their own
	/// probe event, which no game code connects to, and leave nothing
	/// connected and no object behind.
	/// </summary>
	public static class OwnedEventTestSupport
	{
		/// <summary>The event the checks send.</summary>
		public struct ProbeEvent : EventManager.Event
		{
		}

		/// <summary>
		/// What Unity's == says during OnDestroy, the two facts the note left
		/// open, keyed by case: "null" or "alive" for a component in its own
		/// OnDestroy, and for the other components of a hierarchy being torn
		/// down, split by whether their own OnDestroy already ran. Also
		/// whether an event sent from an owner's OnDestroy "reached" or
		/// "skipped" the handler that owner owns.
		/// </summary>
		public static IEnumerator MeasureTeardown(Dictionary<string, string> facts)
		{
			List<string> calls = new List<string>();
			foreach (bool immediate in new[] { false, true })
			{
				string how = immediate ? "DestroyImmediate" : "Destroy";
				OwnedEventOwner self = NewOwner("self");
				self.Destroying = destroyed => Note(facts, $"self in OnDestroy after {how}", Alive(destroyed));
				yield return Destroy(self.gameObject, immediate);

				OwnedEventOwner first = NewOwner("siblings");
				OwnedEventOwner second = first.gameObject.AddComponent<OwnedEventOwner>();
				yield return Teardown(facts, $"sibling after {how}", first.gameObject, immediate, first, second);

				OwnedEventOwner parent = NewOwner("parent");
				OwnedEventOwner child = NewOwner("child");
				child.transform.SetParent(parent.transform);
				yield return Teardown(facts, $"parent or child after {how}", parent.gameObject, immediate, parent, child);

				calls.Clear();
				OwnedEventOwner sender = NewOwner("sender");
				EventManager.OnEvent<ProbeEvent> own = Record(calls, "own");
				EventManager.Connect(sender, own);
				sender.Destroying = destroyed =>
				{
					EventManager.Send(default(ProbeEvent));
					Note(facts, $"own handler from OnDestroy after {how}", calls.Contains("own") ? "reached" : "skipped");
					EventManager.Disconnect(own);
				};
				yield return Destroy(sender.gameObject, immediate);
				calls.Clear();
			}
		}

		/// <summary>
		/// The owned subscriptions keep the plain ones' order, snapshot and
		/// Disconnect rules; an owned handler stops once its owner is
		/// destroyed and then leaves the bus. Adds what went wrong to errors.
		/// </summary>
		public static IEnumerator CheckSubscriptions(List<string> errors)
		{
			List<string> calls = new List<string>();
			int before = Entries();
			if (before != 0)
			{
				errors.Add($"{before} handlers of the probe event were connected before the checks");
			}
			OwnedEventOwner owner = NewOwner("owner");

			// Owned and plain handlers run in the order they were connected.
			EventManager.OnEvent<ProbeEvent> one = Record(calls, "1");
			EventManager.OnEvent<ProbeEvent> two = Record(calls, "2");
			EventManager.OnEvent<ProbeEvent> three = Record(calls, "3");
			EventManager.OnEvent<ProbeEvent> four = Record(calls, "4");
			EventManager.Connect(one);
			EventManager.Connect(owner, two);
			EventManager.Connect(three);
			EventManager.Connect(owner, four);
			Expect(errors, calls, "mixed order", "1", "2", "3", "4");
			EventManager.Disconnect(one);
			EventManager.Disconnect(two);
			EventManager.Disconnect(three);
			EventManager.Disconnect(four);
			Empty(errors, "mixed order");

			// A send calls the handlers connected when it started: one
			// connected during it waits for the next send, and one
			// disconnected during it is still called this time.
			EventManager.OnEvent<ProbeEvent> late = Record(calls, "late");
			EventManager.OnEvent<ProbeEvent> gone = Record(calls, "gone");
			bool connectedLate = false;
			EventManager.OnEvent<ProbeEvent> changer = data =>
			{
				calls.Add("changer");
				if (!connectedLate)
				{
					connectedLate = true;
					EventManager.Connect(owner, late);
					EventManager.Disconnect(gone);
				}
			};
			EventManager.Connect(owner, changer);
			EventManager.Connect(owner, gone);
			Expect(errors, calls, "snapshot, first send", "changer", "gone");
			Expect(errors, calls, "snapshot, second send", "changer", "late");
			EventManager.Disconnect(changer);
			EventManager.Disconnect(late);
			Empty(errors, "snapshot");

			// Disconnect removes the last entry equal to its argument, owned
			// or not.
			EventManager.OnEvent<ProbeEvent> twice = Record(calls, "twice");
			EventManager.Connect(twice);
			EventManager.Connect(twice);
			EventManager.Disconnect(twice);
			Expect(errors, calls, "plain handler connected twice, disconnected once", "twice");
			EventManager.Disconnect(twice);
			Empty(errors, "plain handler connected twice");
			EventManager.Disconnect(twice);
			Empty(errors, "disconnect from an empty bus");
			EventManager.Connect(one);
			EventManager.Disconnect(twice);
			Expect(errors, calls, "disconnect of a handler that is not connected", "1");
			EventManager.Disconnect(one);
			EventManager.Connect(owner, twice);
			EventManager.Connect(owner, twice);
			EventManager.Disconnect(twice);
			Expect(errors, calls, "owned handler connected twice, disconnected once", "twice");
			EventManager.Disconnect(twice);
			Empty(errors, "owned handler connected twice");

			OwnedEventOwner plainLast = NewOwner("plain last");
			EventManager.Connect(plainLast, twice);
			EventManager.Connect(twice);
			EventManager.Disconnect(twice);
			Object.DestroyImmediate(plainLast.gameObject);
			Expect(errors, calls, "owned then plain, disconnected once: the plain one goes");
			Empty(errors, "owned then plain");
			OwnedEventOwner ownedLast = NewOwner("owned last");
			EventManager.Connect(twice);
			EventManager.Connect(ownedLast, twice);
			EventManager.Disconnect(twice);
			Object.DestroyImmediate(ownedLast.gameObject);
			Expect(errors, calls, "plain then owned, disconnected once: the owned one goes", "twice");
			EventManager.Disconnect(twice);
			Empty(errors, "plain then owned");

			// Disconnect(null) removes nothing, with or without owned entries.
			EventManager.Connect(one);
			EventManager.Connect(owner, two);
			EventManager.Disconnect<ProbeEvent>(null);
			Expect(errors, calls, "disconnect null", "1", "2");
			EventManager.Disconnect(one);
			EventManager.Disconnect(two);
			Empty(errors, "disconnect null");

			// A handler that disconnects itself while it runs (TimeBomb).
			EventManager.OnEvent<ProbeEvent> once = null;
			once = data =>
			{
				calls.Add("once");
				EventManager.Disconnect(once);
			};
			EventManager.Connect(owner, once);
			EventManager.Connect(owner, one);
			Expect(errors, calls, "self-disconnect, first send", "once", "1");
			Expect(errors, calls, "self-disconnect, second send", "1");
			EventManager.Disconnect(one);
			Empty(errors, "self-disconnect");

			// Destroy waits for the end of the frame: until then the owner is
			// alive and its handler runs, after it the handler is skipped and
			// leaves the bus.
			OwnedEventOwner deferred = NewOwner("deferred");
			EventManager.Connect(deferred, one);
			Object.Destroy(deferred.gameObject);
			Expect(errors, calls, "owner destroyed with Destroy, same frame", "1");
			yield return null;
			if (Entries() != 1)
			{
				errors.Add($"owner destroyed with Destroy: {Entries()} entries before the next send, expected the dead one");
			}
			Expect(errors, calls, "owner destroyed with Destroy, next frame");
			Empty(errors, "owner destroyed with Destroy");

			// Only the component owns the subscription, not its object.
			OwnedEventOwner component = NewOwner("component");
			GameObject holder = component.gameObject;
			EventManager.Connect(component, one);
			Object.DestroyImmediate(component);
			Expect(errors, calls, "owner component destroyed, object kept");
			Empty(errors, "owner component destroyed");
			Object.Destroy(holder);

			// An owner destroyed while the event is being sent: with Destroy
			// its handler still runs in this send, with DestroyImmediate the
			// later entry finds it dead and is skipped.
			foreach (bool immediate in new[] { false, true })
			{
				OwnedEventOwner victim = NewOwner("victim");
				EventManager.OnEvent<ProbeEvent> killer = data =>
				{
					calls.Add("killer");
					if (victim)
					{
						if (immediate)
						{
							Object.DestroyImmediate(victim.gameObject);
						}
						else
						{
							Object.Destroy(victim.gameObject);
						}
					}
				};
				EventManager.OnEvent<ProbeEvent> victimHandler = Record(calls, "victim");
				EventManager.Connect(killer);
				EventManager.Connect(victim, victimHandler);
				EventManager.Connect(three);
				string check = immediate ? "owner destroyed with DestroyImmediate during the send" : "owner destroyed with Destroy during the send";
				if (immediate)
				{
					Expect(errors, calls, check, "killer", "3");
				}
				else
				{
					Expect(errors, calls, check, "killer", "victim", "3");
				}
				yield return null;
				Expect(errors, calls, check + ", next frame", "killer", "3");
				EventManager.Disconnect(killer);
				EventManager.Disconnect(three);
				Empty(errors, check);
			}

			// A send nested in another, after the outer one's dead owned entry
			// was read: the inner send removes it, and the outer one, which
			// still holds it, skips it without removing anything again.
			OwnedEventOwner nestedVictim = NewOwner("nested victim");
			bool nested = false;
			EventManager.OnEvent<ProbeEvent> nester = data =>
			{
				calls.Add(nested ? "inner" : "outer");
				if (!nested)
				{
					nested = true;
					Object.DestroyImmediate(nestedVictim.gameObject);
					EventManager.Send(default(ProbeEvent));
				}
			};
			EventManager.OnEvent<ProbeEvent> nestedHandler = Record(calls, "victim");
			EventManager.Connect(nester);
			EventManager.Connect(nestedVictim, nestedHandler);
			EventManager.Connect(owner, three);
			Expect(errors, calls, "nested send over a dead owned entry", "outer", "inner", "3", "3");
			if (Entries() != 2 || OwnedEntries() != 1)
			{
				errors.Add($"nested send over a dead owned entry: {Entries()} entries and {OwnedEntries()} owned left, expected 2 and 1");
			}
			EventManager.Disconnect(nester);
			EventManager.Disconnect(three);
			Empty(errors, "nested send over a dead owned entry");

			// An owner kept with DontDestroyOnLoad outlives the scene it came
			// from; an owner in that scene dies with it.
			Scene scene = SceneManager.CreateScene("OwnedEventScene");
			OwnedEventOwner inScene = NewOwner("in scene");
			SceneManager.MoveGameObjectToScene(inScene.gameObject, scene);
			OwnedEventOwner persistent = NewOwner("persistent");
			Object.DontDestroyOnLoad(persistent.gameObject);
			EventManager.OnEvent<ProbeEvent> sceneHandler = Record(calls, "scene");
			EventManager.OnEvent<ProbeEvent> persistentHandler = Record(calls, "persistent");
			EventManager.Connect(inScene, sceneHandler);
			EventManager.Connect(persistent, persistentHandler);
			Expect(errors, calls, "DontDestroyOnLoad owner, before the unload", "scene", "persistent");
			yield return SceneManager.UnloadSceneAsync(scene);
			Expect(errors, calls, "DontDestroyOnLoad owner, after the unload", "persistent");
			EventManager.Disconnect(persistentHandler);
			Object.Destroy(persistent.gameObject);
			Empty(errors, "DontDestroyOnLoad owner");

			Object.Destroy(owner.gameObject);
			yield return null;
		}

		/// <summary>
		/// Connects a handler to a missing owner: "null" passes null, anything
		/// else a destroyed component. Returns how many entries the bus gained,
		/// which must be none; EventManager logs an error.
		/// </summary>
		public static int ConnectToMissingOwner(string which)
		{
			OwnedEventOwner owner = null;
			if (which != "null")
			{
				owner = NewOwner("destroyed");
				Object.DestroyImmediate(owner.gameObject);
			}
			int before = Entries();
			EventManager.OnEvent<ProbeEvent> handler = data => { };
			EventManager.Connect(owner, handler);
			int gained = Entries() - before;
			EventManager.Disconnect(handler);
			return gained;
		}

		/// <summary>
		/// Combined (multicast) delegates. Connect with an owner refuses one
		/// and logs; Disconnect with one removes the plain entries as -= always
		/// did and logs when it names an owned handler, which stays connected.
		/// Each case that logs is marked "logs"; the test expects one error
		/// for each, in order. Adds what went wrong to errors.
		/// </summary>
		public static void CheckCombinedDelegates(List<string> errors)
		{
			List<string> calls = new List<string>();
			OwnedEventOwner owner = NewOwner("combined");
			EventManager.OnEvent<ProbeEvent> one = Record(calls, "1");
			EventManager.OnEvent<ProbeEvent> two = Record(calls, "2");
			EventManager.OnEvent<ProbeEvent> three = Record(calls, "3");

			// logs
			EventManager.Connect(owner, one + two);
			Expect(errors, calls, "owned connect of a combined delegate");
			Empty(errors, "owned connect of a combined delegate");

			// The plain rule, with an unrelated owned entry on the bus. The
			// owned entry is all the plain -= leaves, in the one-entry
			// multicast delegate Mono's Delegate.Remove then throws on, so
			// its Disconnect must still empty the bus.
			EventManager.Connect(owner, three);
			EventManager.Connect(one);
			EventManager.Connect(two);
			EventManager.Disconnect(one + two);
			Expect(errors, calls, "plain entries disconnected as a combined delegate", "3");
			EventManager.Disconnect(three);
			Empty(errors, "plain entries disconnected as a combined delegate");

			// logs
			OwnedEventOwner other = NewOwner("combined other");
			EventManager.Connect(owner, one);
			EventManager.Connect(other, two);
			EventManager.Disconnect(one + two);
			Expect(errors, calls, "owned entries named in a combined delegate stay", "1", "2");
			EventManager.Disconnect(one);
			EventManager.Disconnect(two);
			Empty(errors, "owned entries named in a combined delegate");

			Object.DestroyImmediate(owner.gameObject);
			Object.DestroyImmediate(other.gameObject);
		}

		/// <summary>
		/// Disconnects everything from the probe event and destroys every
		/// owner the checks made, so a check that failed half way cannot
		/// leave entries for the next one. Returns what it found, "" when
		/// the bus was empty and no owner was left.
		/// </summary>
		public static string Clear()
		{
			List<string> left = new List<string>();
			int entries = Entries();
			int owned = OwnedEntries();
			if (entries != 0 || owned != 0)
			{
				left.Add($"{entries} entries and {owned} owned entries of the probe event");
			}
			HandlerField().SetValue(null, null);
			OwnedCountField().SetValue(null, 0);
			OwnedEventOwner[] owners = Object.FindObjectsByType<OwnedEventOwner>(FindObjectsInactive.Include);
			if (owners.Length != 0)
			{
				left.Add($"{owners.Length} owners");
			}
			foreach (OwnedEventOwner owner in owners)
			{
				// Without its check, its OnDestroy has nothing to report.
				owner.Destroying = null;
				Object.DestroyImmediate(owner.gameObject);
			}
			return string.Join(", ", left);
		}

		private static OwnedEventOwner NewOwner(string name)
		{
			return new GameObject("Owned event " + name).AddComponent<OwnedEventOwner>();
		}

		private static IEnumerator Destroy(GameObject gameObject, bool immediate)
		{
			if (immediate)
			{
				Object.DestroyImmediate(gameObject);
			}
			else
			{
				Object.Destroy(gameObject);
				yield return null;
			}
		}

		// Tears down a hierarchy and notes, in each component's OnDestroy,
		// whether the others are null: those whose OnDestroy already ran and
		// those whose OnDestroy is still to come.
		private static IEnumerator Teardown(Dictionary<string, string> facts, string label, GameObject root, bool immediate, params OwnedEventOwner[] owners)
		{
			List<OwnedEventOwner> done = new List<OwnedEventOwner>();
			foreach (OwnedEventOwner owner in owners)
			{
				owner.Destroying = destroyed =>
				{
					foreach (OwnedEventOwner other in owners)
					{
						if (!ReferenceEquals(other, destroyed))
						{
							string when = done.Contains(other) ? "already torn down" : "not torn down yet";
							Note(facts, $"{label}, other {when}", Alive(other));
						}
					}
					done.Add(destroyed);
				};
			}
			yield return Destroy(root, immediate);
		}

		// Records one observation; a case observed both ways is "mixed".
		private static void Note(Dictionary<string, string> facts, string key, string value)
		{
			facts[key] = facts.TryGetValue(key, out string seen) && seen != value ? "mixed" : value;
		}

		private static string Alive(OwnedEventOwner owner)
		{
			return owner == null ? "null" : "alive";
		}

		private static EventManager.OnEvent<ProbeEvent> Record(List<string> calls, string name)
		{
			return data => calls.Add(name);
		}

		// Sends the probe event once and compares the handlers it reached.
		private static void Expect(List<string> errors, List<string> calls, string check, params string[] expected)
		{
			calls.Clear();
			EventManager.Send(default(ProbeEvent));
			string actual = string.Join(", ", calls);
			if (actual != string.Join(", ", expected))
			{
				errors.Add($"{check}: called [{actual}], expected [{string.Join(", ", expected)}]");
			}
			calls.Clear();
		}

		private static void Empty(List<string> errors, string check)
		{
			int entries = Entries();
			if (entries != 0)
			{
				errors.Add($"{check}: {entries} entries left on the bus");
			}
			int owned = OwnedEntries();
			if (owned != 0)
			{
				errors.Add($"{check}: EventManager counts {owned} owned entries on an empty bus");
			}
		}

		// The entries of the probe event's multicast delegate, read through
		// reflection because the bus keeps it private.
		private static int Entries()
		{
			Delegate handler = (Delegate)HandlerField().GetValue(null);
			return handler == null ? 0 : handler.GetInvocationList().Length;
		}

		// EventManager's count of the probe event's owned entries.
		private static int OwnedEntries()
		{
			return (int)OwnedCountField().GetValue(null);
		}

		// reflection because the bus keeps it private.
		internal static int Entries<T>() where T : EventManager.Event
		{
			Type manager = typeof(EventManager).GetNestedType("EventTypeManager`1", BindingFlags.NonPublic)
				?? throw new InvalidOperationException("EventManager.EventTypeManager<T> not found");
			FieldInfo field = manager.MakeGenericType(typeof(T)).GetField("handler", BindingFlags.Public | BindingFlags.Static)
				?? throw new InvalidOperationException("EventManager.EventTypeManager<T>.handler not found");
			Delegate handler = (Delegate)field.GetValue(null);
			return handler == null ? 0 : handler.GetInvocationList().Length;
		}

		// EventManager's count of an event's owned entries.
		internal static int OwnedEntries<T>() where T : EventManager.Event
		{
			Type manager = typeof(EventManager).GetNestedType("EventTypeManager`1", BindingFlags.NonPublic)
				?? throw new InvalidOperationException("EventManager.EventTypeManager<T> not found");
			FieldInfo field = manager.MakeGenericType(typeof(T)).GetField("OwnedCount", BindingFlags.Public | BindingFlags.Static)
				?? throw new InvalidOperationException("EventManager.EventTypeManager<T>.OwnedCount not found");
			return (int)field.GetValue(null);
		}

		private static FieldInfo HandlerField()
		{
			return ProbeManager().GetField("handler", BindingFlags.Public | BindingFlags.Static)
				?? throw new InvalidOperationException("EventManager.EventTypeManager<T>.handler not found");
		}

		private static FieldInfo OwnedCountField()
		{
			return ProbeManager().GetField("OwnedCount", BindingFlags.Public | BindingFlags.Static)
				?? throw new InvalidOperationException("EventManager.EventTypeManager<T>.OwnedCount not found");
		}

		private static Type ProbeManager()
		{
			Type manager = typeof(EventManager).GetNestedType("EventTypeManager`1", BindingFlags.NonPublic)
				?? throw new InvalidOperationException("EventManager.EventTypeManager<T> not found");
			return manager.MakeGenericType(typeof(ProbeEvent));
		}
	}
}
#endif
