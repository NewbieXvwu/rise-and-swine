#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class LegacyBatch4CutoverTests
{
	private const string KingPig = "Assets/Scene/Scenes/UI/KingPigFeed.unity";
	private const string Episode5 = "Assets/Scene/Scenes/Cutscenes/Episode5_Mid.unity";

	[Test]
	public void SceneWiringUsesPlayback()
	{
		AssertScene(KingPig, scene =>
		{
			var names = new List<string>();
			AnimationPlayback chief = null;
			foreach (GameObject root in scene.GetRootGameObjects())
			{
				foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
				{
					if (behaviour.GetType().Name == "RandomAnimPlay")
					{
						using (var serialized = new SerializedObject(behaviour))
						{
							names.Add(serialized.FindProperty("animationName").stringValue);
						}
					}
				}
				foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
				{
					if (playback.GetClip("ChiefPigSpying") && playback.GetClip("ChefPigSpying"))
					{
						chief = playback;
					}
				}
			}
			CollectionAssert.Contains(names, "ChefPigSpying");
			Assert.IsNotNull(chief, "Chief/Chef playback");
			Assert.IsNotNull(chief.GetClip("ChiefPigSpying"), "Chief clip");
		});
		AssertScene(Episode5, scene =>
		{
			AnimationPlayback crosslink = null;
			foreach (GameObject root in scene.GetRootGameObjects())
			{
				foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
				{
					if (playback.GetClip("CrossLinkPromoPulse"))
					{
						crosslink = playback;
					}
				}
			}
			Assert.IsNotNull(crosslink, "Crosslink playback");
			Assert.AreEqual(PlaybackWrapMode.PingPong, (PlaybackWrapMode)typeof(PlaybackState).GetProperty("RecordedWrapMode", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(crosslink["CrossLinkPromoPulse"]), "Crosslink PingPong");
		});
	}

	private static void AssertScene(string path, System.Action<Scene> assert)
	{
		Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
		try
		{
			assert(scene);
		}
		finally
		{
			EditorSceneManager.CloseScene(scene, true);
		}
	}
}
#endif
