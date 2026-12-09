using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks that clips with authored events keep them after the conversion.</summary>
	public sealed class AuthoredAnimationAssetTests
	{
		private static bool HasReceiver(GameObject go, string typeName)
		{
			return go.GetComponents<MonoBehaviour>().Any(component => component.GetType().Name == typeName);
		}

		private static bool HasReceiverInChildren(GameObject go, string typeName)
		{
			return go.GetComponentsInChildren<MonoBehaviour>(true).Any(component => component.GetType().Name == typeName);
		}

		private const string OverlayPath = "Assets/Prefab/CrossPromotionOverlay.prefab";
		private const string TransitionPath = "Assets/Scene/Scenes/UI/StarLevelTransition.unity";

		[Test]
		public void ConverterDoesNotExposeABatchSingleAssetEntry()
		{
			Type converter = Type.GetType("AnimationPlaybackConverter, Assembly-CSharp-Editor", throwOnError: false);
			Assert.IsNotNull(converter, "AnimationPlaybackConverter");
			MethodInfo[] methods = converter.GetMethods(BindingFlags.Public | BindingFlags.Static);
			Assert.IsFalse(methods.Any(method => method.Name == "ConvertPrefab" && method.GetParameters().Length == 2),
				"ConvertPrefab(path, batch) converts one asset but treats the rest of the batch as already converted");
			Assert.IsFalse(methods.Any(method => method.Name == "ConvertScene" && method.GetParameters().Length == 2),
				"ConvertScene(path, batch) converts one asset but treats the rest of the batch as already converted");
		}

		[Test]
		public void CrossPromotionOverlayKeepsItsDismissDialogEvent()
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(OverlayPath);
			Assert.IsNotNull(prefab, OverlayPath);
			AnimationPlayback playback = prefab.GetComponent<AnimationPlayback>();
			Assert.IsNotNull(playback, "CrossPromotionOverlay has no AnimationPlayback");
			Assert.IsNull(prefab.GetComponent<Animation>(), "CrossPromotionOverlay still has a legacy Animation");
			Assert.IsTrue(playback.PlayAutomatically, "the overlay must keep its autoplay fade-in");
			Assert.IsNotNull(playback.Clip, "the overlay must keep its default clip");
			Assert.AreEqual("CrossPromotionOverlayFadeIn", playback.Clip.name);

			AnimationClip fadeOut = playback.GetClip("CrossPromotionOverlayFadeOut");
			Assert.IsNotNull(fadeOut, "fade-out clip");
			AnimationEvent[] events = fadeOut.events;
			Assert.AreEqual(1, events.Length, "fade-out event count");
			Assert.AreEqual("DismissDialog", events[0].functionName);
			Assert.AreEqual(0.25f, events[0].time, 1e-6f);
			Assert.AreEqual(SendMessageOptions.RequireReceiver, events[0].messageOptions);
			Assert.IsTrue(HasReceiver(prefab, "CrossPromotionOverlay"), "the receiver must stay on the same object");
			Assert.IsFalse(fadeOut.legacy, "the converted clip must not be legacy");
		}

		[Test]
		public void StarLevelTransitionKeepsItsLoadLevelEvent()
		{
			Scene scene = EditorSceneManager.OpenScene(TransitionPath, OpenSceneMode.Additive);
			try
			{
				GameObject root = scene.GetRootGameObjects().FirstOrDefault(go => HasReceiverInChildren(go, "StarLevelTransition"));
				Assert.IsNotNull(root, "StarLevelTransition root");
				AnimationPlayback playback = root.GetComponentInChildren<AnimationPlayback>(true);
				Assert.IsNotNull(playback, "StarLevelTransition has no AnimationPlayback");
				Assert.IsNull(root.GetComponentInChildren<Animation>(true), "StarLevelTransition still has a legacy Animation");
				Assert.IsTrue(playback.PlayAutomatically, "the transition must keep its autoplay");
				Assert.IsNotNull(playback.Clip, "the transition must keep its default clip");
				Assert.AreEqual("StarLevelMapTransition", playback.Clip.name);
				Assert.IsTrue(HasReceiver(playback.gameObject, "StarLevelTransition"), "the receiver must stay on the same object");
				AnimationClip clip = playback.GetClip("StarLevelMapTransition");
				Assert.IsNotNull(clip, "transition clip");
				var bindings = AnimationUtility.GetCurveBindings(clip)
					.Where(binding => binding.type == typeof(Material))
					.ToDictionary(binding => (binding.path, binding.propertyName));
				CollectionAssert.AreEquivalent(new[] { ("", "_Color.r"), ("", "_Color.g"), ("", "_Color.b") }, bindings.Keys);
				using (var serialized = new SerializedObject(playback))
				{
					SerializedProperty curves = serialized.FindProperty("m_MaterialCurves");
					Assert.AreEqual(3, curves.arraySize, "the hat RGB curves must be copied");
					for (int i = 0; i < curves.arraySize; i++)
					{
						SerializedProperty entry = curves.GetArrayElementAtIndex(i);
						Assert.AreEqual("StarLevelMapTransition", entry.FindPropertyRelative("clip").stringValue);
						string path = entry.FindPropertyRelative("path").stringValue;
						string channel = entry.FindPropertyRelative("property").stringValue;
						Assert.IsTrue(bindings.Remove((path, channel), out EditorCurveBinding binding), $"unexpected or duplicate curve {path}/{channel}");
						AnimationCurve expected = AnimationUtility.GetEditorCurve(clip, binding);
						AnimationCurve stored = entry.FindPropertyRelative("curve").animationCurveValue;
						CollectionAssert.AreEqual(expected.keys, stored.keys, channel);
						Assert.AreEqual(expected.preWrapMode, stored.preWrapMode, channel);
						Assert.AreEqual(expected.postWrapMode, stored.postWrapMode, channel);
					}
				}

				AnimationEvent[] events = clip.events;
				Assert.AreEqual(1, events.Length, "transition event count");
				Assert.AreEqual("LoadLevel", events[0].functionName);
				Assert.AreEqual(5.016667f, events[0].time, 1e-4f);
				Assert.AreEqual(SendMessageOptions.RequireReceiver, events[0].messageOptions);
				Assert.IsFalse(clip.legacy, "the converted clip must not be legacy");
			}
			finally
			{
				EditorSceneManager.CloseScene(scene, true);
			}
		}
	}
}
