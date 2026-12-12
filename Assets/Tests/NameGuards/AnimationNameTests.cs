using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using RiseAndSwine.Tests.NameGuards.Probes;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>Checks the code names that animation clips store.</summary>
	// Animation clips name game code by string. An event names a method Unity
	// calls on the animated GameObject, and a curve names a component type, a
	// field and a child path. A rename compiles and the clip silently does
	// nothing, so every clip is checked on the prefabs that play it (an
	// Animation or an Animator), as Unity resolves it there. Scenes are not
	// opened (see NameGuardAssets); the name checker checks event receivers and
	// script curves in scenes from their YAML.
	public class AnimationNameTests : NameGuardTest
	{
		// Every animation event in the project, as clip: function. A clip that
		// loses or renames an event, or gains one, fails until this list is
		// updated, so a receiver cannot be orphaned without review. The receivers
		// carry a comment pointing here.
		private static readonly string[] ExpectedEvents =
		{
			"CrossPromotionOverlayFadeOut: DismissDialog",
			"StarLevelMapTransition: LoadLevel",
		};

		// The parameter types Unity can pass to an animation event receiver.
		private static readonly Type[] EventParameterTypes = { typeof(float), typeof(int), typeof(string), typeof(AnimationEvent) };

		[Test]
		public void AnimationEventsMatchTheList()
		{
			List<string> events = NameGuardAssets.Paths(".anim")
				.Select(AssetDatabase.LoadAssetAtPath<AnimationClip>)
				.SelectMany(clip => AnimationUtility.GetAnimationEvents(clip).Select(animationEvent => clip.name + ": " + animationEvent.functionName))
				.OrderBy(name => name, StringComparer.Ordinal)
				.ToList();
			CollectionAssert.AreEqual(AnimationNameTests.ExpectedEvents, events);
		}

		[Test]
		public void AnimationEventsHaveReceivers()
		{
			List<string> clipPaths = NameGuardAssets.Paths(".anim")
				.Where(path => AnimationUtility.GetAnimationEvents(AssetDatabase.LoadAssetAtPath<AnimationClip>(path)).Length > 0)
				.ToList();
			Assert.IsNotEmpty(clipPaths, "No clip has an animation event; the test would check nothing.");
			List<string> problems = new List<string>();
			HashSet<string> played = new HashSet<string>();
			int playbacks = 0;
			NameGuardAssets.ForEachPrefabUsing(clipPaths, (assetPath, root) =>
			{
				foreach (GameObject animated in AnimationNameTests.AnimatedObjects(root))
				{
					if (animated.GetComponent<AnimationPlayback>() != null)
					{
						playbacks++;
					}
					foreach (AnimationClip clip in AnimationNameTests.ClipsPlayedBy(animated))
					{
						played.Add(AssetDatabase.GetAssetPath(clip));
						problems.AddRange(AnimationNameTests.EventProblems(animated, clip)
							.Select(problem => assetPath + ": " + NameGuardAssets.HierarchyPath(animated.transform) + ": " + problem));
					}
				}
			});
			Assert.That(playbacks, Is.GreaterThan(0), "No AnimationPlayback owner was checked; the converted owners are not being covered.");
			// Every event is checked on every prefab object that plays its clip; a
			// clip with events that no prefab plays must be played in a scene, where
			// the name checker checks it.
			problems.AddRange(clipPaths.Where(path => !played.Contains(path) && !NameGuardAssets.AnySceneUses(path))
				.Select(path => path + " has animation events, but no prefab or scene plays it"));
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		// A curve must bind on at least one prefab object that plays its clip. A
		// clip can be shared by objects with different children, so a curve that
		// binds on one of them is alive; one that binds on none is broken by a
		// rename, or dead and should be deleted from the clip. A clip a scene also
		// plays may bind only there (GearAnimation turns a child Gear in
		// MainMenu.unity, while InGameBuildMenu plays it on Gear itself), and
		// scenes cannot be opened here, so its unbound curves are not failures;
		// the name checker still checks its script fields.
		[Test]
		public void AnimationCurvesResolve()
		{
			Dictionary<string, string> unresolved = new Dictionary<string, string>();
			HashSet<string> resolved = new HashSet<string>();
			int checkedBindings = 0;
			int playbacks = 0;
			NameGuardAssets.ForEachPrefabUsing(NameGuardAssets.Paths(".anim"), (assetPath, root) =>
			{
				foreach (GameObject animated in AnimationNameTests.AnimatedObjects(root))
				{
					if (animated.GetComponent<AnimationPlayback>() != null)
					{
						playbacks++;
					}
					foreach (AnimationClip clip in AnimationNameTests.ClipsPlayedBy(animated))
					{
						List<EditorCurveBinding> missing = AnimationNameTests.UnresolvedBindings(animated, clip).ToList();
						foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip).Concat(AnimationUtility.GetObjectReferenceCurveBindings(clip)))
						{
							checkedBindings++;
							string key = AssetDatabase.GetAssetPath(clip) + ": " + AnimationNameTests.Describe(binding);
							if (!missing.Contains(binding))
							{
								resolved.Add(key);
							}
							else if (!unresolved.ContainsKey(key))
							{
								unresolved[key] = key + " resolves on no object that plays it, e.g. " + assetPath + ": " + NameGuardAssets.HierarchyPath(animated.transform);
							}
						}
					}
				}
			});
			List<string> problems = unresolved
				.Where(entry => !resolved.Contains(entry.Key) && !NameGuardAssets.AnySceneUses(entry.Key.Substring(0, entry.Key.IndexOf(": ", StringComparison.Ordinal))))
				.Select(entry => entry.Value)
				.OrderBy(problem => problem, StringComparer.Ordinal)
				.ToList();
			Assert.That(checkedBindings, Is.GreaterThan(0), "No curve was checked.");
			Assert.That(playbacks, Is.GreaterThan(0), "No AnimationPlayback owner was checked; the converted owners are not being covered.");
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		[Test]
		public void EventCheckFindsMissingAndIncompatibleReceivers()
		{
			GameObject animated = new GameObject("AnimationProbe");
			AnimationClip clip = new AnimationClip();
			try
			{
				animated.AddComponent<AnimationProbe>();
				AnimationUtility.SetAnimationEvents(clip, new[]
				{
					new AnimationEvent { functionName = "Receive" },
					new AnimationEvent { functionName = "ReceiveFloat" },
					new AnimationEvent { functionName = "Renamed" },
					new AnimationEvent { functionName = "TakesTwo" },
				});
				List<string> problems = AnimationNameTests.EventProblems(animated, clip).ToList();
				Assert.That(problems.Count, Is.EqualTo(2), string.Join("\n", problems));
				StringAssert.Contains("\"Renamed\"", problems[0]);
				StringAssert.Contains("\"TakesTwo\"", problems[1]);
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(animated);
				UnityEngine.Object.DestroyImmediate(clip);
			}
		}

		[Test]
		public void AnimationPlaybackEventCheckFindsRenamedReceiver()
		{
			GameObject animated = new GameObject("AnimationPlaybackProbe");
			AnimationClip clip = new AnimationClip();
			try
			{
				animated.AddComponent<AnimationProbe>();
				AnimationPlayback playback = animated.AddComponent<AnimationPlayback>();
				playback.enabled = false;
				AnimationUtility.SetAnimationEvents(clip, new[]
				{
					new AnimationEvent { functionName = "Receive" },
					new AnimationEvent { functionName = "Renamed" },
					new AnimationEvent { functionName = "TakesTwo" },
				});
				playback.AddClip(clip, "Probe");
				CollectionAssert.Contains(AnimationNameTests.ClipsPlayedBy(animated).ToList(), clip, "the playback clip list must be checked");
				List<string> problems = AnimationNameTests.EventProblems(animated, clip).ToList();
				Assert.That(problems.Count, Is.EqualTo(2), string.Join("\n", problems));
				StringAssert.Contains("\"Renamed\"", problems[0]);
				StringAssert.Contains("\"TakesTwo\"", problems[1]);
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(animated);
				UnityEngine.Object.DestroyImmediate(clip);
			}
		}

		[Test]
		public void AnimationPlaybackEventCheckRejectsParameterItCannotPass()
		{
			GameObject animated = new GameObject("AnimationPlaybackProbe");
			AnimationClip clip = new AnimationClip();
			try
			{
				animated.AddComponent<AnimationProbe>();
				AnimationPlayback playback = animated.AddComponent<AnimationPlayback>();
				playback.enabled = false;
				AnimationUtility.SetAnimationEvents(clip, new[] { new AnimationEvent { functionName = "ReceiveFloat" } });
				playback.AddClip(clip, "Probe");
				List<string> problems = AnimationNameTests.EventProblems(animated, clip).ToList();
				Assert.That(problems.Count, Is.EqualTo(1), string.Join("\n", problems));
				StringAssert.Contains("ReceiveFloat", problems[0]);
				StringAssert.Contains("no method of that name takes", problems[0]);
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(animated);
				UnityEngine.Object.DestroyImmediate(clip);
			}
		}

		[Test]
		public void AnimationPlaybackCurveCheckFindsRenamedFields()
		{
			GameObject animated = new GameObject("AnimationPlaybackProbe");
			AnimationClip clip = new AnimationClip();
			Material material = new Material(Shader.Find("Sprites/Default"));
			try
			{
				animated.AddComponent<AnimationProbe>();
				AnimationPlayback playback = animated.AddComponent<AnimationPlayback>();
				playback.enabled = false;
				playback.AddClip(clip, "Probe");
				animated.AddComponent<MeshRenderer>().sharedMaterial = material;
				new GameObject("Child").transform.SetParent(animated.transform, false);
				AnimationCurve curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
				AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(AnimationProbe), "value"), curve);
				AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(AnimationProbe), "renamedValue"), curve);
				AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Material), "_Color.a"), curve);
				List<string> unresolved = AnimationNameTests.UnresolvedBindings(animated, clip)
					.Select(binding => binding.path + "/" + binding.propertyName)
					.OrderBy(name => name, StringComparer.Ordinal)
					.ToList();
				CollectionAssert.AreEqual(new[] { "/renamedValue" }, unresolved);
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(animated);
				UnityEngine.Object.DestroyImmediate(clip);
				UnityEngine.Object.DestroyImmediate(material);
			}
		}

		[Test]
		public void CurveCheckFindsRenamedFieldsAndMissingPaths()
		{
			GameObject animated = new GameObject("AnimationProbe");
			AnimationClip clip = new AnimationClip { legacy = true };
			Material material = new Material(Shader.Find("Sprites/Default"));
			try
			{
				// Real clips are played by an Animation component, so the probe has one.
				animated.AddComponent<Animation>().AddClip(clip, "Probe");
				animated.AddComponent<AnimationProbe>();
				animated.AddComponent<MeshRenderer>().sharedMaterial = material;
				new GameObject("Child").transform.SetParent(animated.transform, false);
				AnimationCurve curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
				AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(AnimationProbe), "value"), curve);
				AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(AnimationProbe), "renamedValue"), curve);
				AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Child", typeof(Transform), "m_LocalPosition.x"), curve);
				AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("MissingChild", typeof(Transform), "m_LocalPosition.x"), curve);
				AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Material), "_Color.a"), curve);
				AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("MissingChild", typeof(Material), "_Color.a"), curve);
				List<string> unresolved = AnimationNameTests.UnresolvedBindings(animated, clip)
					.Select(binding => binding.path + "/" + binding.propertyName)
					.OrderBy(name => name, StringComparer.Ordinal)
					.ToList();
				CollectionAssert.AreEqual(new[] { "/renamedValue", "MissingChild/_Color.a", "MissingChild/m_LocalPosition.x" }, unresolved);
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(animated);
				UnityEngine.Object.DestroyImmediate(clip);
				UnityEngine.Object.DestroyImmediate(material);
			}
		}

		private static IEnumerable<GameObject> AnimatedObjects(GameObject root)
		{
			return root.GetComponentsInChildren<Animation>(true).Select(animation => animation.gameObject)
				.Concat(root.GetComponentsInChildren<Animator>(true).Select(animator => animator.gameObject))
				.Concat(root.GetComponentsInChildren<AnimationPlayback>(true).Select(playback => playback.gameObject))
				.Distinct();
		}

		private static IEnumerable<AnimationClip> ClipsPlayedBy(GameObject animated)
		{
			HashSet<AnimationClip> clips = new HashSet<AnimationClip>(AnimationUtility.GetAnimationClips(animated).Where(clip => clip != null));
			Animator animator = animated.GetComponent<Animator>();
			if (animator != null && animator.runtimeAnimatorController != null)
			{
				clips.UnionWith(animator.runtimeAnimatorController.animationClips.Where(clip => clip != null));
			}
			foreach (AnimationPlayback playback in animated.GetComponents<AnimationPlayback>())
			{
				// The clip list is serialized data; read it through Unity's own
				// serialization instead of instantiating or playing the prefab.
				var serialized = new SerializedObject(playback);
				if (serialized.FindProperty("m_Clip")?.objectReferenceValue is AnimationClip defaultClip)
				{
					clips.Add(defaultClip);
				}
				SerializedProperty array = serialized.FindProperty("m_Clips");
				if (array != null)
				{
					for (int i = 0; i < array.arraySize; i++)
					{
						if (array.GetArrayElementAtIndex(i).objectReferenceValue is AnimationClip clip)
						{
							clips.Add(clip);
						}
					}
				}
			}
			return clips.OrderBy(clip => clip.name, StringComparer.Ordinal);
		}

		// Unity calls an event's function on every script of the animated
		// GameObject that has a method of that name, private ones included, with
		// no parameter or one it can fill from the event.
		private static IEnumerable<string> EventProblems(GameObject animated, AnimationClip clip)
		{
			MethodInfo[] methods = animated.GetComponents<MonoBehaviour>()
				.Where(script => script != null)
				.SelectMany(script => AnimationNameTests.InstanceMethods(script.GetType()))
				.ToArray();
			foreach (AnimationEvent animationEvent in AnimationUtility.GetAnimationEvents(clip))
			{
				MethodInfo[] named = methods.Where(method => method.Name == animationEvent.functionName).ToArray();
				if (named.Length == 0)
				{
					yield return clip.name + " sends event \"" + animationEvent.functionName + "\" at " + animationEvent.time + "s, which no script on the object has";
				}
				else if (!named.Any(method => AnimationNameTests.CanReceiveEvent(method, animated.GetComponent<AnimationPlayback>() != null)))
				{
					yield return clip.name + " sends event \"" + animationEvent.functionName + "\", but no method of that name takes no parameter or one an animation event can pass";
				}
			}
		}

		private static IEnumerable<MethodInfo> InstanceMethods(Type type)
		{
			for (Type current = type; current != null && current != typeof(MonoBehaviour); current = current.BaseType)
			{
				foreach (MethodInfo method in current.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				{
					yield return method;
				}
			}
		}

		private static bool CanReceiveEvent(MethodInfo method, bool playback)
		{
			ParameterInfo[] parameters = method.GetParameters();
			if (parameters.Length == 0)
			{
				return true;
			}
			if (parameters.Length > 1)
			{
				return false;
			}
			Type type = parameters[0].ParameterType;
			if (playback)
			{
				return type == typeof(AnimationEvent) || type == typeof(PlaybackEvent);
			}
			return AnimationNameTests.EventParameterTypes.Contains(type) || type.IsEnum || typeof(UnityEngine.Object).IsAssignableFrom(type);
		}

		// The curves Unity cannot bind on the object that plays the clip: the
		// path, the component type or the property is missing.
		private static IEnumerable<EditorCurveBinding> UnresolvedBindings(GameObject animated, AnimationClip clip)
		{
			EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
			foreach (EditorCurveBinding binding in bindings)
			{
				if (AnimationNameTests.IsEulerHint(binding, bindings))
				{
					continue;
				}
				if (binding.type == typeof(Animation) && binding.propertyName == "m_Enabled")
				{
					if (!AnimationNameTests.PlaybackCurveResolves(animated, clip, binding))
					{
						yield return binding;
					}
					continue;
				}
				if (binding.type != null && typeof(Material).IsAssignableFrom(binding.type))
				{
					if (!AnimationNameTests.MaterialCurveResolves(animated, binding))
					{
						yield return binding;
					}
					continue;
				}
				float value;
				if (!AnimationUtility.GetFloatValue(animated, binding, out value))
				{
					yield return binding;
				}
			}
			foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
			{
				UnityEngine.Object value;
				if (!AnimationUtility.GetObjectReferenceValue(animated, binding, out value))
				{
					yield return binding;
				}
			}
		}

		// Unity writes Transform's m_LocalEulerAnglesHint, an Editor-only
		// property players do not have, beside a rotation curve to remember how
		// the rotation was typed. It is never animated, and saving the clip writes
		// it again, so it is not a binding to check.
		private static bool IsEulerHint(EditorCurveBinding binding, EditorCurveBinding[] bindings)
		{
			return binding.type == typeof(Transform) &&
				   binding.propertyName.StartsWith("m_LocalEulerAnglesHint.", StringComparison.Ordinal) &&
				   bindings.Any(rotation => rotation.type == typeof(Transform) && rotation.path == binding.path &&
											(rotation.propertyName.StartsWith("m_LocalRotation.", StringComparison.Ordinal) ||
											 rotation.propertyName.StartsWith("localEulerAngles", StringComparison.Ordinal)));
		}

		private static bool PlaybackCurveResolves(GameObject animated, AnimationClip clip, EditorCurveBinding binding)
		{
			AnimationPlayback playback = animated.GetComponent<AnimationPlayback>();
			if (!playback)
			{
				return false;
			}
			using (var serialized = new SerializedObject(playback))
			{
				SerializedProperty curves = serialized.FindProperty("m_PlaybackCurves");
				if (curves == null)
				{
					return false;
				}
				for (int i = 0; i < curves.arraySize; i++)
				{
					SerializedProperty entry = curves.GetArrayElementAtIndex(i);
					if (entry.FindPropertyRelative("clip").stringValue == clip.name
						&& entry.FindPropertyRelative("path").stringValue == binding.path
						&& entry.FindPropertyRelative("property").stringValue == binding.propertyName)
					{
						return true;
					}
				}
			}
			return false;
		}

		// Legacy clips from Unity 3 animate a material directly (class ID 21).
		// Legacy Animation applies such a curve to the material of the renderer at
		// the curve's path (GoalVanishing fades the goal flag this way), but
		// GetFloatValue does not resolve it, so it is checked here: the renderer
		// must exist and one of its materials must have the property.
		private static bool MaterialCurveResolves(GameObject animated, EditorCurveBinding binding)
		{
			Transform target = binding.path.Length == 0 ? animated.transform : animated.transform.Find(binding.path);
			Renderer renderer = target == null ? null : target.GetComponent<Renderer>();
			int dot = binding.propertyName.IndexOf('.');
			string property = dot < 0 ? binding.propertyName : binding.propertyName.Substring(0, dot);
			return renderer != null && renderer.sharedMaterials.Any(material => material != null && material.HasProperty(property));
		}

		private static string Describe(EditorCurveBinding binding)
		{
			return (binding.path.Length == 0 ? "(root)" : binding.path) + " " + (binding.type == null ? "?" : binding.type.Name) + "." + binding.propertyName;
		}
	}
}
