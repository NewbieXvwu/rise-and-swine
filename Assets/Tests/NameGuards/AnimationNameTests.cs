using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// Animation clips name game code by string. An event names a method Unity
// calls on the animated GameObject, and a curve names a component type, a
// field and a child path. A rename compiles and the clip silently does
// nothing, so every clip is checked on every object in a prefab or scene
// that plays it (an Animation or an Animator), as Unity resolves it there.
public class AnimationNameTests
{
	// Curves that resolve to nothing on an object that plays them today, so
	// they have never had an effect. Key: asset, clip, curve path, curve type.
	// Remove an entry when the clip or the prefab is fixed; a stale entry fails.
	private static readonly Dictionary<string, string> KnownUnresolved = new Dictionary<string, string>
	{
		{ "Assets/Prefab/InGameBuildMenu.prefab|GearAnimation|Gear|Transform", "the Animation is on Gear itself, so the clip's child path Gear does not exist here; it does in MainMenu.unity" },
		{ "Assets/Prefab/InGameBuildMenu.prefab|ToolBoxButtonSlide|MoreBundles|Transform", "the tool box has no MoreBundles button any more" },
		{ "Assets/Prefab/InGameFlightMenu.prefab|SandboxStarCounterCompleted|Background|ScreenPlacement", "the counters' children have no ScreenPlacement, so relativePosition is never animated" },
		{ "Assets/Prefab/InGameFlightMenu.prefab|SandboxStarCounterCompleted|StarIcon|ScreenPlacement", "the counters' children have no ScreenPlacement, so relativePosition is never animated" },
		{ "Assets/Prefab/InGameFlightMenu.prefab|SandboxStarCounterCompleted|StarsCounter|ScreenPlacement", "the counters' children have no ScreenPlacement, and DessertsCounter has no StarsCounter child" },
		{ "Assets/Prefab/InGameFlightMenu.prefab|SandboxStarCounterCompleted|StarburstEffect|ScreenPlacement", "neither counter has a StarburstEffect child" },
	};

	// The parameter types Unity can pass to an animation event receiver.
	private static readonly Type[] EventParameterTypes = { typeof(float), typeof(int), typeof(string), typeof(AnimationEvent) };

	[Test]
	public void AnimationEventsHaveReceivers()
	{
		List<string> clipPaths = NameGuardAssets.Paths(".anim")
			.Where(path => AnimationUtility.GetAnimationEvents(AssetDatabase.LoadAssetAtPath<AnimationClip>(path)).Length > 0)
			.ToList();
		Assert.IsNotEmpty(clipPaths, "No clip has an animation event; the test would check nothing.");
		List<string> problems = new List<string>();
		int checkedEvents = 0;
		NameGuardAssets.ForEachRootUsing(clipPaths, (assetPath, root) =>
		{
			foreach (GameObject animated in AnimationNameTests.AnimatedObjects(root))
			{
				foreach (AnimationClip clip in AnimationNameTests.ClipsPlayedBy(animated))
				{
					checkedEvents += AnimationUtility.GetAnimationEvents(clip).Length;
					problems.AddRange(AnimationNameTests.EventProblems(animated, clip)
						.Select(problem => assetPath + ": " + NameGuardAssets.HierarchyPath(animated.transform) + ": " + problem));
				}
			}
		});
		Assert.That(checkedEvents, Is.GreaterThan(0), "No object plays a clip with events.");
		Assert.IsEmpty(problems, string.Join("\n", problems));
	}

	[Test]
	public void AnimationCurvesResolve()
	{
		List<string> problems = new List<string>();
		HashSet<string> knownSeen = new HashSet<string>();
		int checkedBindings = 0;
		NameGuardAssets.ForEachRootUsing(NameGuardAssets.Paths(".anim"), (assetPath, root) =>
		{
			foreach (GameObject animated in AnimationNameTests.AnimatedObjects(root))
			{
				foreach (AnimationClip clip in AnimationNameTests.ClipsPlayedBy(animated))
				{
					checkedBindings += AnimationUtility.GetCurveBindings(clip).Length + AnimationUtility.GetObjectReferenceCurveBindings(clip).Length;
					foreach (EditorCurveBinding binding in AnimationNameTests.UnresolvedBindings(animated, clip))
					{
						string key = assetPath + "|" + clip.name + "|" + binding.path + "|" + (binding.type == null ? "?" : binding.type.Name);
						if (AnimationNameTests.KnownUnresolved.ContainsKey(key))
						{
							knownSeen.Add(key);
							continue;
						}
						problems.Add(assetPath + ": " + NameGuardAssets.HierarchyPath(animated.transform) + " plays " + clip.name + ", whose curve " + AnimationNameTests.Describe(binding) + " resolves to nothing");
					}
				}
			}
		});
		foreach (string key in AnimationNameTests.KnownUnresolved.Keys.Where(key => !knownSeen.Contains(key)))
		{
			problems.Add("KnownUnresolved entry " + key + " now resolves (or is no longer played); remove it");
		}
		Assert.That(checkedBindings, Is.GreaterThan(0), "No curve was checked.");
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
	public void CurveCheckFindsRenamedFieldsAndMissingPaths()
	{
		GameObject animated = new GameObject("AnimationProbe");
		AnimationClip clip = new AnimationClip { legacy = true };
		try
		{
			// Real clips are played by an Animation component, so the probe has one.
			animated.AddComponent<Animation>().AddClip(clip, "Probe");
			animated.AddComponent<AnimationProbe>();
			new GameObject("Child").transform.SetParent(animated.transform, false);
			AnimationCurve curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
			AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(AnimationProbe), "value"), curve);
			AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(AnimationProbe), "renamedValue"), curve);
			AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Child", typeof(Transform), "m_LocalPosition.x"), curve);
			AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("MissingChild", typeof(Transform), "m_LocalPosition.x"), curve);
			List<string> unresolved = AnimationNameTests.UnresolvedBindings(animated, clip)
				.Select(binding => binding.path + "/" + binding.propertyName)
				.OrderBy(name => name, StringComparer.Ordinal)
				.ToList();
			CollectionAssert.AreEqual(new[] { "/renamedValue", "MissingChild/m_LocalPosition.x" }, unresolved);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(animated);
			UnityEngine.Object.DestroyImmediate(clip);
		}
	}

	private static IEnumerable<GameObject> AnimatedObjects(GameObject root)
	{
		return root.GetComponentsInChildren<Animation>(true).Select(animation => animation.gameObject)
			.Concat(root.GetComponentsInChildren<Animator>(true).Select(animator => animator.gameObject))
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
			else if (!named.Any(AnimationNameTests.CanReceiveEvent))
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

	private static bool CanReceiveEvent(MethodInfo method)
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
		return AnimationNameTests.EventParameterTypes.Contains(type) || type.IsEnum || typeof(UnityEngine.Object).IsAssignableFrom(type);
	}

	// The curves Unity cannot bind on the object that plays the clip: the
	// path, the component type or the property is missing.
	private static IEnumerable<EditorCurveBinding> UnresolvedBindings(GameObject animated, AnimationClip clip)
	{
		foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
		{
			// Unity 3-era legacy clips animate Material properties directly
			// (class ID 21). Unity cannot bind a curve to a material, so these
			// have never applied, and no game code name is involved.
			if (binding.type != null && typeof(Material).IsAssignableFrom(binding.type))
			{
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

	private static string Describe(EditorCurveBinding binding)
	{
		return (binding.path.Length == 0 ? "(root)" : binding.path) + " " + (binding.type == null ? "?" : binding.type.Name) + "." + binding.propertyName;
	}
}
