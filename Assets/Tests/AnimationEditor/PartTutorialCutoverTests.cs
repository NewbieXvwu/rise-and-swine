#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

public sealed class PartTutorialCutoverTests
{
	private static readonly string[] Clips =
	{
		"PigMechanic",
		"PigMechanicWrench",
		"BringInTutorialBook",
		"BookOpen",
		"PageTurn",
		"PageTurnLeft",
		"PartLockClickAnimation",
		"PartStarClickAnimation",
		"PartStarlimitClickAnimation",
	};

	private static readonly string[] Assets =
	{
		"Assets/Prefab/Shop.prefab",
		"Assets/Prefab/InGameBuildMenu.prefab",
		"Assets/Prefab/CreditsMenu.prefab",
		"Assets/Prefab/InGameMechanicGiftScreen.prefab",
		"Assets/Prefab/TutorialBook.prefab",
		"Assets/Prefab/CakeRaceTutorialBook.prefab",
		"Assets/Prefab/PartUnavailableButton.prefab",
	};

	[Test]
	public void ConvertedOwnersUsePlaybackAndKeepStateNames()
	{
		int owners = 0;
		foreach (string path in Assets)
		{
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			Assert.IsNotNull(root, path);
			foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
			{
				bool counted = false;
				foreach (string clip in Clips)
				{
					if (!playback.GetClip(clip))
					{
						continue;
					}
					if (!counted)
					{
						owners++;
						counted = true;
					}
					Assert.IsFalse(playback.GetClip(clip).legacy, path + " " + clip + " is legacy");
					using (var serialized = new SerializedObject(playback))
					{
						SerializedProperty names = serialized.FindProperty("m_ClipNames");
						bool named = false;
						for (int i = 0; i < names.arraySize; i++)
						{
							named |= names.GetArrayElementAtIndex(i).stringValue == clip;
						}
						Assert.IsTrue(named, path + " lost state name " + clip);
					}
				}
			}
		}
		Assert.AreEqual(17, owners, "part/tutorial converted owners");
	}

	[Test]
	public void LevelCompletePigMechanicOwnersStayLegacyAndCopiesExist()
	{
		GameObject levelComplete = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/InGameLevelCompleteMenu.prefab");
		int legacyPig = 0;
		foreach (Animation animation in levelComplete.GetComponentsInChildren<Animation>(true))
		{
			using (var serialized = new SerializedObject(animation))
			{
				SerializedProperty clips = serialized.FindProperty("m_Animations");
				for (int i = 0; i < clips.arraySize; i++)
				{
					AnimationClip clip = clips.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip;
					if (clip && (clip.name == "PigMechanic" || clip.name == "PigMechanicWrench"))
					{
						legacyPig++;
					}
				}
			}
		}
		Assert.AreEqual(20, legacyPig, "LevelComplete PigMechanic/Wrench owners");
		AnimationClip pig = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/PigMechanic.anim");
		AnimationClip wrench = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/PigMechanicWrench.anim");
		Assert.IsTrue(pig.legacy && wrench.legacy, "originals stay legacy until the LevelComplete owners convert");
		Assert.IsFalse(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/PigMechanic_Playback.anim").legacy);
		Assert.IsFalse(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/PigMechanicWrench_Playback.anim").legacy);
	}

	[Test]
	public void PartAndTutorialScriptsHaveNoAnimationFields()
	{
		foreach (string name in new[] { "PigMechanic", "TutorialBook", "AnimationStateRestore", "UnavailablePartButton", "CreditsScroller" })
		{
			System.Type type = System.Type.GetType(name + ", Assembly-CSharp", throwOnError: true);
			Assert.IsFalse(type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
				.Any(field => field.FieldType == typeof(Animation)), name + " still has an Animation field");
		}
	}

	[Test]
	public void TutorialAndPartClipsAreFlipped()
	{
		foreach (string clip in new[] { "BringInTutorialBook", "BookOpen", "PageTurn", "PageTurnLeft", "PartLockClickAnimation", "PartStarClickAnimation", "PartStarlimitClickAnimation" })
		{
			AnimationClip asset = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + clip + ".anim");
			Assert.IsNotNull(asset, clip);
			Assert.IsFalse(asset.legacy, clip + " should be nonlegacy");
		}
	}
}
#endif
