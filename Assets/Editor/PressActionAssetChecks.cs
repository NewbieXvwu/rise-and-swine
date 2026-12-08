using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.EditorTools
{
	/// <summary>
	/// What Unity itself binds for a button's PressAction in a prefab, read
	/// through the AssetDatabase without instantiating anything (the name guard
	/// EditMode test PressActionTests calls it): every action is on its button's
	/// (Button, AnimatedButton or PullButton) GameObject and used by exactly that button,
	/// its target is set and in the same prefab, its Kind is a defined value
	/// other than None, a button with an action has no MethodCaller call left,
	/// and no animation event of the GameObject names a method of the action.
	/// Scenes are not opened; namecheck checks their YAML
	/// (tools/namecheck/PressActionChecks.cs).
	/// </summary>
	public static class PressActionAssetChecks
	{
		// Deliberately broken assets of the name guard tests.
		private const string FixtureFolder = "Assets/Tests/NameGuards/Fixtures/";

		/// <summary>Checks every prefab that uses a PressAction; null when all pass.</summary>
		public static string CheckPrefabs()
		{
			HashSet<string> scripts = new HashSet<string>(
				MonoImporter.GetAllRuntimeMonoScripts()
					.Where(script => script.GetClass() != null && typeof(PressAction).IsAssignableFrom(script.GetClass()))
					.Select(AssetDatabase.GetAssetPath),
				StringComparer.Ordinal);
			List<string> errors = new List<string>();
			foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" })
						 .Select(AssetDatabase.GUIDToAssetPath)
						 .Where(path => !path.StartsWith(FixtureFolder, StringComparison.Ordinal))
						 .OrderBy(path => path, StringComparer.Ordinal))
			{
				if (!AssetDatabase.GetDependencies(path, false).Any(scripts.Contains))
				{
					continue;
				}
				GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				if (root == null)
				{
					errors.Add(path + ": not a prefab");
					continue;
				}
				CheckRoot(path, root, errors);
			}
			return errors.Count == 0 ? null : errors.Count + " problem(s):\n" + string.Join("\n", errors);
		}

		/// <summary>
		/// Checks the buttons and actions below a root: a prefab asset, or an
		/// in-memory copy of one (MethodCallerMigration.CheckMigrateInMemory).
		/// </summary>
		public static void CheckRoot(string label, GameObject root, List<string> errors)
		{
			Dictionary<PressAction, List<Widget>> users = root.GetComponentsInChildren<PressAction>(true).ToDictionary(action => action, action => new List<Widget>());
			foreach (Widget button in root.GetComponentsInChildren<Widget>(true))
			{
				PressAction action = ActionOf(button);
				if (action == null)
				{
					continue;
				}
				string owner = label + " " + HierarchyPath(button.transform, root.transform);
				if (!users.TryGetValue(action, out List<Widget> list))
				{
					errors.Add(owner + ": m_action is not an action of this prefab");
					continue;
				}
				list.Add(button);
				if (action.gameObject != button.gameObject)
				{
					errors.Add(owner + ": m_action is on " + HierarchyPath(action.transform, root.transform) + ", not on the button's GameObject");
				}
				if (HasOldCall(button))
				{
					errors.Add(owner + ": has an action and a MethodCaller call");
				}
			}
			foreach (KeyValuePair<PressAction, List<Widget>> pair in users)
			{
				PressAction action = pair.Key;
				string place = label + " " + HierarchyPath(action.transform, root.transform) + " " + action.GetType().Name;
				if (pair.Value.Count != 1)
				{
					errors.Add(place + ": used by " + pair.Value.Count + " buttons; an action belongs to one button");
				}
				if (action.Target == null)
				{
					errors.Add(place + ": no target");
				}
				else if (!action.Target.transform.IsChildOf(root.transform))
				{
					errors.Add(place + ": the target is outside this prefab");
				}
				SerializedProperty kind = new SerializedObject(action).FindProperty("m_kind");
				if (kind != null && (kind.propertyType != SerializedPropertyType.Enum || kind.intValue == 0 || kind.enumValueIndex < 0))
				{
					// 0 is None; index -1 is a number the enum does not define.
					errors.Add(place + ": m_kind " + kind.intValue + " is None or not a value of its Kind");
				}
				string clash = AnimationEventClash(action.gameObject, action.GetType());
				if (clash != null)
				{
					errors.Add(place + ": " + clash);
				}
			}
		}

		/// <summary>The action of a Button, an AnimatedButton or a PullButton; null for another widget or none.</summary>
		public static PressAction ActionOf(Widget widget)
		{
			return widget is Button button ? button.Action
				: widget is AnimatedButton animated ? animated.Action
				: widget is PullButton pull ? pull.Action
				: null;
		}

		// Whether the widget still names a call the old way: a MethodCaller
		// with a target or a name, or a PullButton's callObject or
		// methodToCall, which only the serialized data shows.
		private static bool HasOldCall(Widget widget)
		{
			if (widget is PullButton)
			{
				SerializedObject pull = new SerializedObject(widget);
				return pull.FindProperty("callObject").objectReferenceValue != null || !string.IsNullOrEmpty(pull.FindProperty("methodToCall").stringValue);
			}
			MethodCaller call = widget is Button button ? button.MethodToCall : ((AnimatedButton)widget).MethodToCall;
			return call.TargetObject != null || !string.IsNullOrEmpty(call.TargetComponent) || !string.IsNullOrEmpty(call.MethodToInvoke);
		}

		/// <summary>
		/// An animation event of the GameObject that would call a method of
		/// the action type, or null. AnimationPlayback, like Unity's Animation
		/// and Animator, calls an event's function on every MonoBehaviour of
		/// its GameObject that has a method of that name, public or not, so an
		/// action added there would receive an event named Invoke or Prepare.
		/// The clips are the Animation's and the Animator's, and every clip a
		/// component of the GameObject references (AnimationPlayback's).
		/// </summary>
		public static string AnimationEventClash(GameObject gameObject, Type actionType)
		{
			HashSet<AnimationClip> clips = new HashSet<AnimationClip>(AnimationUtility.GetAnimationClips(gameObject).Where(clip => clip != null));
			foreach (Component component in gameObject.GetComponents<Component>())
			{
				if (component == null)
				{
					continue;
				}
				SerializedProperty property = new SerializedObject(component).GetIterator();
				while (property.Next(true))
				{
					if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue is AnimationClip clip)
					{
						clips.Add(clip);
					}
				}
			}
			const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
			HashSet<string> methods = new HashSet<string>(actionType.GetMethods(Instance).Select(method => method.Name), StringComparer.Ordinal);
			foreach (AnimationClip clip in clips.OrderBy(clip => clip.name, StringComparer.Ordinal))
			{
				foreach (AnimationEvent animationEvent in AnimationUtility.GetAnimationEvents(clip))
				{
					if (methods.Contains(animationEvent.functionName))
					{
						return "the animation event " + animationEvent.functionName + " of " + clip.name + " would call " + actionType.Name + "." + animationEvent.functionName;
					}
				}
			}
			return null;
		}

		/// <summary>The names from root down to transform, joined with '/'.</summary>
		public static string HierarchyPath(Transform transform, Transform root)
		{
			string path = transform.name;
			for (Transform parent = transform.parent; parent != null && transform != root; parent = parent.parent)
			{
				path = parent.name + "/" + path;
				if (parent == root)
				{
					break;
				}
			}
			return path;
		}
	}
}
