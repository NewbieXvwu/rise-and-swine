#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the goal area cutover: no legacy goal animations, and the material curve kept.</summary>
	public sealed class GoalAreaCutoverTests
	{
		private static readonly string[] GoalPrefabs =
		{
			"Assets/Prefab/GoalArea_01.prefab",
			"Assets/Prefab/GoalArea_02.prefab",
			"Assets/Prefab/GoalArea_Halloween.prefab",
			"Assets/Prefab/GoalArea_MM.prefab",
			"Assets/Prefab/GoalArea_MM_Gold.prefab",
			"Assets/Prefab/GoalArea_MM_Grey_Light.prefab",
			"Assets/Prefab/GoalArea_MM_Light.prefab",
			"Assets/Prefab/GoalArea_Morning.prefab",
			"Assets/Prefab/GoalArea_Night.prefab",
			"Assets/Prefab/GoalArea_StarLevel.prefab",
		};

		[Test]
		public void GoalPrefabsHaveNoGoalOrMapAnimations()
		{
			int flags = 0;
			int maps = 0;
			foreach (string path in GoalPrefabs)
			{
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				Assert.IsNotNull(prefab, path);
				foreach (Animation animation in prefab.GetComponentsInChildren<Animation>(true))
				{
					using (var serialized = new SerializedObject(animation))
					{
						SerializedProperty clips = serialized.FindProperty("m_Animations");
						for (int i = 0; i < clips.arraySize; i++)
						{
							AnimationClip clip = clips.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip;
							Assert.IsFalse(clip && (clip.name == "GoalVanishing" || clip.name == "MapVanishing"), path + " still has a legacy goal clip");
						}
					}
				}
				AnimationPlayback[] playbacks = prefab.GetComponentsInChildren<AnimationPlayback>(true);
				flags += playbacks.Count(playback => playback.Clip && playback.Clip.name == "GoalVanishing");
				maps += playbacks.Count(playback => playback.Clip && playback.Clip.name == "MapVanishing");
				foreach (AnimationPlayback playback in playbacks)
				{
					Assert.IsNotNull(playback.Clip, path + " has a playback without a clip");
					Assert.IsTrue(playback.Clip.name == "GoalVanishing" || playback.Clip.name == "MapVanishing" || playback.Clip.name == "RotatingGlow", path + " unexpected playback " + playback.Clip.name);
				}
			}
			Assert.AreEqual(10, flags, "GoalVanishing owners");
			Assert.AreEqual(13, maps, "MapVanishing owners");
		}

		[Test]
		public void GoalClipsAreNotLegacyAndKeepTheMaterialCurve()
		{
			AnimationClip goal = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/GoalVanishing.anim");
			AnimationClip map = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/MapVanishing.anim");
			Assert.IsNotNull(goal);
			Assert.IsNotNull(map);
			Assert.IsFalse(goal.legacy);
			Assert.IsFalse(map.legacy);
			Assert.AreEqual(7, AnimationUtility.GetCurveBindings(goal).Length, "GoalVanishing curves");
			Assert.AreEqual(3, AnimationUtility.GetCurveBindings(map).Length, "MapVanishing curves");
			Assert.IsTrue(AnimationUtility.GetCurveBindings(goal).Any(binding => binding.type == typeof(Material) && binding.propertyName == "_Color.a"));
		}

		[Test]
		public void GoalFlagPlaybacksCarryTheMaterialCurve()
		{
			foreach (string path in GoalPrefabs)
			{
				foreach (AnimationPlayback playback in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<AnimationPlayback>(true))
				{
					if (!playback.Clip || playback.Clip.name != "GoalVanishing")
					{
						continue;
					}
					using (var serialized = new SerializedObject(playback))
					{
						SerializedProperty curves = serialized.FindProperty("m_MaterialCurves");
						bool found = false;
						for (int i = 0; i < curves.arraySize; i++)
						{
							SerializedProperty entry = curves.GetArrayElementAtIndex(i);
							if (entry.FindPropertyRelative("clip").stringValue == "GoalVanishing"
								&& entry.FindPropertyRelative("property").stringValue == "_Color.a")
							{
								found = true;
							}
						}
						Assert.IsTrue(found, path + " lost the flag alpha curve");
					}
				}
			}
		}
	}
}
#endif
