#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Checks the button shake cutover: every owner converted, the clips merged, no Animation fields left.</summary>
public sealed class ButtonShakeCutoverTests
{
	// The cutover touched this many owners; DailyChallengeDialog has this many
	// UnscaledAnimation targets left to rebind, and the playback clock may move
	// by this much.
	private const int ExpectedOwnerCount = 14;
	private const int UnscaledAnimationCount = 3;
	private const float TimeTolerance = 1e-4f;

	private static readonly Dictionary<string, string> Owners = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		{ "Assets/Prefab/DailyChallengeDialog.prefab|DailyChallengeDialog/Ads/WatchAd_0/Loading", "ButtonShake" },
		{ "Assets/Prefab/DailyChallengeDialog.prefab|DailyChallengeDialog/Ads/WatchAd_1/Loading", "ButtonShake" },
		{ "Assets/Prefab/DailyChallengeDialog.prefab|DailyChallengeDialog/Ads/WatchAd_2/Loading", "ButtonShake" },
		{ "Assets/Prefab/LPASandboxUnlock.prefab|LPASandboxUnlock/SkeletonUtility-Root/root/BN_Shake/DisabledOKButton", "ButtonShake" },
		{ "Assets/Prefab/SpecialSandboxUnlock.prefab|SpecialSandboxUnlock/SkeletonUtility-Root/root/BN_Shake/DisabledOKButton", "ButtonShake" },
		{ "Assets/Prefab/LevelButton.prefab|LevelButton", "ButtonShake" },
		{ "Assets/Prefab/RoadHogsUnlockDialog.prefab|RoadHogsUnlockDialog/SkeletonUtility-Root/root/BN_Shake/DisabledOKButton", "ButtonShake" },
		{ "Assets/Prefab/UnlockRoadHogsPartsDialog.prefab|UnlockRoadHogsPartsDialog/SkeletonUtility-Root/root/BN_Shake/DisabledOKButton", "ButtonShake" },
		{ "Assets/Prefab/LevelJokerButton.prefab|LevelJokerButton", "ButtonShake" },
		{ "Assets/Prefab/LevelJokerButtonHalloween.prefab|LevelJokerButtonHalloween", "ButtonShake" },
		{ "Assets/Prefab/InGamePauseMenu.prefab|InGamePauseMenu/EpisodeLootCrate/NoConnection", "ButtonShake" },
		{ "Assets/Prefab/LevelJokerButtonMM.prefab|LevelJokerButtonMM", "ButtonShake" },
		{ "Assets/Prefab/EpisodeLootCrate.prefab|EpisodeLootCrate/NoConnection", "ButtonShake" },
		{ "Assets/Prefab/GetMoreScrapPopup.prefab|GetMoreScrapPopup/SkeletonUtility-Root/root/BN_Shake/DisabledOKButton", "ButtonShake" },
	};

	[Test]
	public void EveryPrefabOwnerHasButtonShakeAndNoLegacyAnimation()
	{
		Assert.AreEqual(ExpectedOwnerCount, Owners.Count);
		foreach (KeyValuePair<string, string> owner in Owners)
		{
			string[] parts = owner.Key.Split('|');
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(parts[0]);
			string relative = parts[1] == root.name ? string.Empty : parts[1].StartsWith(root.name + "/", StringComparison.Ordinal) ? parts[1].Substring(root.name.Length + 1) : parts[1];
			Transform target = relative.Length == 0 ? root.transform : root.transform.Find(relative);
			Assert.IsNotNull(target, owner.Key);
			AnimationPlayback playback = target.GetComponent<AnimationPlayback>();
			Assert.IsNotNull(playback, owner.Key);
			Assert.AreEqual(owner.Value, playback.Clip.name, owner.Key);
			using (var serialized = new SerializedObject(playback))
			{
				SerializedProperty clip = serialized.FindProperty("m_Clip");
				SerializedProperty clips = serialized.FindProperty("m_Clips");
				SerializedProperty names = serialized.FindProperty("m_ClipNames");
				SerializedProperty wraps = serialized.FindProperty("m_ClipWrapModes");
				Assert.AreEqual(playback.Clip, clip.objectReferenceValue, owner.Key);
				Assert.AreEqual(1, clips.arraySize, owner.Key);
				Assert.AreSame(clip.objectReferenceValue, clips.GetArrayElementAtIndex(0).objectReferenceValue, owner.Key + " clip reference");
				Assert.AreEqual(owner.Value, names.GetArrayElementAtIndex(0).stringValue, owner.Key);
				Assert.AreEqual((int)PlaybackWrapMode.Once, wraps.GetArrayElementAtIndex(0).intValue, owner.Key + " wrap");
			}
			Assert.IsNull(target.GetComponent<Animation>(), owner.Key + " still has a legacy Animation");
			System.Type buttonType = Type.GetType("RiseAndSwine.Ui.ButtonAnimation, Assembly-CSharp", throwOnError: true);
			Component button = target.GetComponentInParent(buttonType);
			if (button)
			{
				using (var serialized = new SerializedObject(button))
				{
					Assert.AreEqual(owner.Value, serialized.FindProperty("activateAnimationName").stringValue, owner.Key + " wrong ButtonAnimation");
				}
			}
		}
	}

	[Test]
	public void ButtonAnimationOnEnableWithEmptyNameKeepsTheDefaultStatePlaying()
	{
		var root = new GameObject("Button");
		var clip = new AnimationClip { legacy = false };
		clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 1f));
		try
		{
			AnimationPlayback playback = root.AddComponent<AnimationPlayback>();
			playback.AddClip(clip, "ButtonShake");
			playback.Clip = clip;
			Assert.IsTrue(playback.Play("ButtonShake"));
			float before = playback.GetState(clip).Time;
			System.Type type = Type.GetType("RiseAndSwine.Ui.ButtonAnimation, Assembly-CSharp", throwOnError: true);
			root.AddComponent(type);
			Assert.IsTrue(playback.IsPlayingClip("ButtonShake"), "empty ActivateAnimationName must not stop the default state");
			Assert.AreEqual(before, playback.GetState(clip).Time, TimeTolerance, "empty ActivateAnimationName must not reset the default state");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(root);
			UnityEngine.Object.DestroyImmediate(clip);
		}
	}

	[Test]
	public void CakeRaceMenuLeaderboardUsesPlaybackAtTheExactPath()
	{
		Scene scene = EditorSceneManager.OpenScene("Assets/Scene/Scenes/UI/CakeRaceMenu.unity", OpenSceneMode.Additive);
		try
		{
			Transform target = scene.GetRootGameObjects().Select(root => root.transform.Find("RightButtons/Leaderboard")).FirstOrDefault(found => found);
			Assert.IsNotNull(target, "CakeRaceMenu/RightButtons/Leaderboard");
			AnimationPlayback playback = target.GetComponent<AnimationPlayback>();
			Assert.IsNotNull(playback, "Leaderboard playback");
			using (var serialized = new SerializedObject(playback))
			{
				SerializedProperty clip = serialized.FindProperty("m_Clip");
				Assert.AreEqual("ButtonShake", (clip.objectReferenceValue as AnimationClip).name);
				Assert.IsNull(target.GetComponent<Animation>(), "Leaderboard still has a legacy Animation");
			}
		}
		finally
		{
			EditorSceneManager.CloseScene(scene, true);
		}
	}

	[Test]
	public void ButtonShakeClipAndUnscaledAnimationAreMerged()
	{
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/ButtonShake.anim");
		Assert.IsNotNull(clip);
		Assert.IsFalse(clip.legacy);
		Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/ButtonShake_Playback.anim"));
		GameObject dialog = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/DailyChallengeDialog.prefab");
		Type unscaledType = Type.GetType("RiseAndSwine.Presentation.UnscaledAnimation, Assembly-CSharp", throwOnError: true);
		Component[] unscaledTargets = dialog.GetComponentsInChildren(unscaledType, true);
		Assert.AreEqual(UnscaledAnimationCount, unscaledTargets.Length, "expected three UnscaledAnimation targets");
		foreach (Component unscaled in unscaledTargets)
		{
			using (var serialized = new SerializedObject(unscaled))
			{
				AnimationPlayback playback = serialized.FindProperty("m_animationPlayback").objectReferenceValue as AnimationPlayback;
				Assert.IsNotNull(playback, "UnscaledAnimation must be rebound to a playback");
				Assert.AreEqual("ButtonShake", playback.Clip.name, "UnscaledAnimation points at the wrong clip");
			}
		}
	}

	[Test]
	public void ConsumersHaveNoAnimationFields()
	{
		foreach (string name in new[] { "DailyChallengeButton", "UnscaledAnimation", "RaceLevelButton" })
		{
			Type type = GameTypeByName.Find(name);
			Assert.IsFalse(type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
				.Any(field => field.FieldType == typeof(Animation)), name + " still has an Animation field");
		}
	}


}
#endif
