using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the ocean wave cutover.</summary>
	// The ocean background waves are the first A2 cutover batch: every owner of
	// OceanAnimation/OceanFoamAnimation is converted together, so both clips can
	// stop being legacy without leaving a legacy owner behind. Scenes were checked
	// by the converter's report and the E6 capture; this test covers the source
	// prefabs and the clips, which is where the curve bindings live.
	public sealed class OceanAnimationCutoverTests
	{
		private static readonly string[] Prefabs =
		{
			"Assets/Resources/environment/background/background_jungle_01_set.prefab",
			"Assets/Resources/environment/background/background_forest_01_set 1.prefab",
			"Assets/Resources/environment/background/background_mm_01_set.prefab",
		};

		private static readonly string[] Clips =
		{
			"Assets/AnimationClip/OceanAnimation.anim",
			"Assets/AnimationClip/OceanFoamAnimation.anim",
		};

		[Test]
		public void OceanPrefabsHaveOnlyPlaybackOwners()
		{
			foreach (string path in Prefabs)
			{
				GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				Assert.IsNotNull(root, path);
				Assert.IsEmpty(root.GetComponentsInChildren<Animation>(true), path + " still has a legacy Animation");
				AnimationPlayback[] playbacks = root.GetComponentsInChildren<AnimationPlayback>(true);
				Assert.AreEqual(2, playbacks.Length, path + " playback count");
				CollectionAssert.AreEquivalent(
					new[] { "OceanAnimation", "OceanFoamAnimation" },
					playbacks.Select(playback => playback.Clip ? playback.Clip.name : "<none>").ToArray(),
					path + " default clips");
				foreach (AnimationPlayback playback in playbacks)
				{
					Assert.IsTrue(playback.PlayAutomatically, path + ": autoplay");
					Assert.IsFalse(playback.AnimatePhysics, path + ": physics");
					Assert.AreEqual(PlaybackClock.Normal, playback.Clock, path + ": clock");
					Assert.AreEqual(PlaybackCulling.AlwaysAnimate, playback.Culling, path + ": culling");
					using (var serialized = new SerializedObject(playback))
					{
						SerializedProperty wraps = serialized.FindProperty("m_ClipWrapModes");
						Assert.AreEqual(1, wraps.arraySize, path + ": wrap count");
						Assert.AreEqual((int)PlaybackWrapMode.Loop, wraps.GetArrayElementAtIndex(0).intValue,
							path + ": the legacy clip wrap mode must survive the conversion");
					}
				}
			}
		}

		[Test]
		public void OceanClipsAreNotLegacyAndKeepTheirCurves()
		{
			var expectedCurves = new Dictionary<string, int>
			{
				{ "OceanAnimation", 3 },
				{ "OceanFoamAnimation", 3 },
			};
			foreach (string path in Clips)
			{
				AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
				Assert.IsNotNull(clip, path);
				Assert.IsFalse(clip.legacy, path + " is still legacy");
				Assert.AreEqual(6f, clip.length, 1e-4f, path + " length");
				Assert.AreEqual(expectedCurves[clip.name], AnimationUtility.GetCurveBindings(clip).Length, path + " curve count");
				Assert.AreEqual(0, AnimationUtility.GetObjectReferenceCurveBindings(clip).Length, path + " object curves");
				Assert.AreEqual(0, clip.events.Length, path + " events");
				CollectionAssert.AreEquivalent(
					new[] { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z" },
					AnimationUtility.GetCurveBindings(clip).Select(binding => binding.propertyName).ToArray(),
					path + " curve properties");
				Assert.That(AnimationUtility.GetCurveBindings(clip).All(binding => binding.type == typeof(Transform) && binding.path.Length == 0),
					path + " curves bind on the ocean root's Transform");
			}
		}
	}

}
