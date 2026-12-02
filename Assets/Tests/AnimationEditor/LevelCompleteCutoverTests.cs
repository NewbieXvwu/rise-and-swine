#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

public sealed class LevelCompleteCutoverTests
{
	private const string PrefabPath = "Assets/Prefab/InGameLevelCompleteMenu.prefab";

	private static readonly string[] Clips =
	{
		"PigLevelCompleteAnimation",
		"LevelCompleteShadowAnimation",
		"LevelCompleteUnlockPartAnimation",
		"LevelCompleteLockAnimation",
		"RewardAnimation",
		"StarPulsing",
		"StarAppearing",
		"StarAppearing2",
		"StarAppearing3",
		"LevelCompleteLonePig1Star",
	};

	[Test]
	public void ScreenClipsUsePlaybackAndPigMechanicStaysLegacy()
	{
		GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
		Assert.IsNotNull(root);
		Animation[] legacy = root.GetComponentsInChildren<Animation>(true).ToArray();
		foreach (Animation animation in legacy)
		{
			using (var serialized = new SerializedObject(animation))
			{
				SerializedProperty clips = serialized.FindProperty("m_Animations");
				for (int i = 0; i < clips.arraySize; i++)
				{
					AnimationClip clip = clips.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip;
					Assert.IsFalse(clip && Clips.Contains(clip.name), Path(animation) + " still has " + clip.name);
				}
			}
		}
		Assert.AreEqual(21, legacy.Length, "PigMechanic/PigMechanicWrench and the unsupported stamp remain");
		Assert.AreEqual(30, root.GetComponentsInChildren<AnimationPlayback>(true).Count(playback => Clips.Any(clip => playback.GetClip(clip))), "screen playback owners");
	}

	[Test]
	public void SharedClipsKeepTheirStateNames()
	{
		GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
		foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
		{
			foreach (string clip in Clips)
			{
				if (!playback.GetClip(clip))
				{
					continue;
				}
				using (var serialized = new SerializedObject(playback))
				{
					SerializedProperty names = serialized.FindProperty("m_ClipNames");
					bool found = false;
					for (int i = 0; i < names.arraySize; i++)
					{
						found |= names.GetArrayElementAtIndex(i).stringValue == clip;
					}
					Assert.IsTrue(found, Path(playback) + " lost " + clip);
				}
			}
		}
	}

	[Test]
	public void LevelCompleteAndRewardViewNoLongerReadAnimation()
	{
		foreach (System.Type type in new[]
		{
			System.Type.GetType("LevelComplete, Assembly-CSharp", throwOnError: true),
			System.Type.GetType("RewardView, Assembly-CSharp", throwOnError: true),
		})
		{
			Assert.IsFalse(type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
				.Any(field => field.FieldType == typeof(Animation)), type.Name + " still has an Animation field");
		}
	}

	private static string Path(Component component)
	{
		string path = component.name;
		for (Transform parent = component.transform.parent; parent; parent = parent.parent)
		{
			path = parent.name + "/" + path;
		}
		return path;
	}
}
#endif
