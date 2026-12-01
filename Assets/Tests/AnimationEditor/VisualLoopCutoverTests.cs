#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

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
		"Assets/Scene/Scenes/UI/MainMenu.unity",
	};

	private static readonly string[] Clips = { "RotatingGlow", "LoadingIndicatorRoll", "ToonsEyes" };

	[Test]
	public void AssetsHaveOnlyPlaybackOwnersForTheVisualLoops()
	{
		var counts = new Dictionary<string, int>();
		foreach (string path in Assets)
		{
			if (path.EndsWith(".unity"))
			{
				Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
				try
				{
					foreach (GameObject root in scene.GetRootGameObjects())
					{
						Count(root, path, counts);
					}
				}
				finally
				{
					EditorSceneManager.CloseScene(scene, true);
				}
				continue;
			}
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			Assert.IsNotNull(prefab, path);
			Count(prefab, path, counts);
		}
		Assert.AreEqual(25, counts.TryGetValue("RotatingGlow", out int glow) ? glow : 0);
		Assert.AreEqual(5, counts.TryGetValue("LoadingIndicatorRoll", out int loading) ? loading : 0);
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
#endif
