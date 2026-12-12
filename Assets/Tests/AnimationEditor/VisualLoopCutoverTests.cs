#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the visual loop cutover: playback owners only, loading playbacks on the main menu, Toons renderer curves kept.</summary>
	public sealed class VisualLoopCutoverTests
	{
		private static readonly string[] Assets =
		{
			"Assets/Prefab/BoxChallenge.prefab",
			"Assets/Prefab/Cake.prefab",
			"Assets/Prefab/CakeFloating.prefab",
			"Assets/Prefab/DailyChallengeDialog.prefab",
			"Assets/Prefab/DynamicBoxChallenge.prefab",
			"Assets/Prefab/DynamicStarBox.prefab",
			"Assets/Prefab/FloatingStarBox.prefab",
			"Assets/Prefab/GoalArea_01.prefab",
			"Assets/Prefab/GoalArea_02.prefab",
			"Assets/Prefab/GoalArea_Halloween.prefab",
			"Assets/Prefab/GoalArea_MM.prefab",
			"Assets/Prefab/GoalArea_MM_Gold.prefab",
			"Assets/Prefab/GoalArea_MM_Grey_Light.prefab",
			"Assets/Prefab/GoalArea_MM_Light.prefab",
			"Assets/Prefab/GoalArea_Morning.prefab",
			"Assets/Prefab/GoalArea_StarLevel.prefab",
			"Assets/Prefab/SkullPopup.prefab",
			"Assets/Prefab/StarBox.prefab",
			"Assets/Prefab/StatuePopup.prefab",
			"Assets/Resources/ui/toons.prefab",
			"Assets/Resources/ui/toonsbutton.prefab",
			"Assets/Resources/ui/toonsbutton_cn.prefab",
		};

		private static readonly string[] Clips = { "RotatingGlow", "LoadingIndicatorRoll", "ToonsEyes" };

		[Test]
		public void AssetsHaveOnlyPlaybackOwnersForTheVisualLoops()
		{
			var counts = new Dictionary<string, int>();
			foreach (string path in Assets)
			{
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				Assert.IsNotNull(prefab, path);
				Count(prefab, path, counts);
			}
			Assert.AreEqual(25, counts.TryGetValue("RotatingGlow", out int glow) ? glow : 0);
			Assert.AreEqual(3, counts.TryGetValue("LoadingIndicatorRoll", out int loading) ? loading : 0);
			Assert.AreEqual(3, counts.TryGetValue("ToonsEyes", out int toons) ? toons : 0);
		}

		private static void Count(GameObject root, string path, Dictionary<string, int> counts)
		{
			foreach (Animation animation in root.GetComponentsInChildren<Animation>(true))
			{
				using (var serialized = new SerializedObject(animation))
				{
					SerializedProperty clips = serialized.FindProperty("m_Animations");
					for (int i = 0; i < clips.arraySize; i++)
					{
						AnimationClip clip = clips.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip;
						Assert.IsFalse(clip && Clips.Contains(clip.name), path + " still has " + (clip ? clip.name : "<null>"));
					}
				}
			}
			foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
			{
				foreach (string name in Clips)
				{
					if (playback.GetClip(name))
					{
						counts.TryGetValue(name, out int count);
						counts[name] = count + 1;
					}
				}
			}
		}

		[Test]
		public void MainMenuHasTwoLoadingPlaybacksAndNoLegacyOwner()
		{
			string text = File.ReadAllText("Assets/Scene/Scenes/UI/MainMenu.unity");
			string guid = AssetDatabase.AssetPathToGUID("Assets/AnimationClip/LoadingIndicatorRoll.anim");
			Assert.IsNotEmpty(guid, "LoadingIndicatorRoll GUID");
			Assert.AreEqual(2, Regex.Matches(text, Regex.Escape("m_Clip: {fileID: 7400000, guid: " + guid)).Count, "MainMenu loading playbacks");
			Assert.IsFalse(text.Contains("m_Animation: {fileID: 7400000, guid: " + guid), "MainMenu still has a legacy loading owner");
		}

		[Test]
		public void ClipsAreNotLegacyAndToonsKeepsItsRendererCurves()
		{
			foreach (string name in Clips)
			{
				AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + name + ".anim");
				Assert.IsNotNull(clip, name);
				Assert.IsFalse(clip.legacy, name + " is still legacy");
			}
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/ui/toons.prefab");
			AnimationPlayback playback = prefab.GetComponentInChildren<AnimationPlayback>(true);
			Assert.IsNotNull(playback, "toons playback");
			using (var serialized = new SerializedObject(playback))
			{
				SerializedProperty curves = serialized.FindProperty("m_MaterialCurves");
				Assert.AreEqual(3, curves.arraySize, "ToonsEyes renderer curves");
				for (int i = 0; i < curves.arraySize; i++)
				{
					Assert.AreEqual("m_Enabled", curves.GetArrayElementAtIndex(i).FindPropertyRelative("property").stringValue);
				}
			}
		}

		[Test]
		public void DisabledToonsButtonStaysDisabled()
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/ui/toonsbutton_cn.prefab");
			AnimationPlayback playback = prefab.GetComponentInChildren<AnimationPlayback>(true);
			Assert.IsNotNull(playback, "toonsbutton_cn playback");
			Assert.IsFalse(playback.enabled, "the disabled legacy component must stay disabled");
			Assert.IsTrue(playback.PlayAutomatically, "its autoplay flag must be preserved");
		}
	}
}
#endif
