#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

public sealed class ButtonShakeCutoverTests
{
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
		Assert.AreEqual(14, Owners.Count);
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
				Assert.AreEqual(playback.Clip, serialized.FindProperty("m_Clip").objectReferenceValue, owner.Key);
				Assert.AreEqual(1, serialized.FindProperty("m_Clips").arraySize, owner.Key);
				Assert.AreEqual(owner.Value, serialized.FindProperty("m_ClipNames").GetArrayElementAtIndex(0).stringValue, owner.Key);
			}
			Assert.IsNull(target.GetComponent<Animation>(), owner.Key + " still has a legacy Animation");
		}
	}

	[Test]
	public void CakeRaceMenuSceneUsesPlaybackAndNotAnimation()
	{
		string text = File.ReadAllText("Assets/Scene/Scenes/UI/CakeRaceMenu.unity");
		StringAssert.Contains("m_ClipNames:\n  - ButtonShake", text);
		Assert.IsFalse(RegexHasLegacyButtonShake(text), "CakeRaceMenu still has a legacy ButtonShake Animation");
	}

	[Test]
	public void ButtonShakeClipAndUnscaledAnimationAreMerged()
	{
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/ButtonShake.anim");
		Assert.IsNotNull(clip);
		Assert.IsFalse(clip.legacy);
		Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/ButtonShake_Playback.anim"));
		GameObject dialog = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/DailyChallengeDialog.prefab");
		Type unscaledType = Type.GetType("UnscaledAnimation, Assembly-CSharp", throwOnError: true);
		foreach (Component unscaled in dialog.GetComponentsInChildren(unscaledType, true))
		{
			using (var serialized = new SerializedObject(unscaled))
			{
				Assert.IsInstanceOf<AnimationPlayback>(serialized.FindProperty("animation").objectReferenceValue, "UnscaledAnimation must be rebound");
			}
		}
	}

	[Test]
	public void ConsumersHaveNoAnimationFields()
	{
		foreach (string name in new[] { "DailyChallengeButton", "UnscaledAnimation", "RaceLevelButton" })
		{
			Type type = Type.GetType(name + ", Assembly-CSharp", throwOnError: true);
			Assert.IsFalse(type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
				.Any(field => field.FieldType == typeof(Animation)), name + " still has an Animation field");
		}
	}

	private static bool RegexHasLegacyButtonShake(string text)
	{
		const string guid = "25c3839c99f242944e85d865a7abd119";
		foreach (System.Text.RegularExpressions.Match block in System.Text.RegularExpressions.Regex.Matches(text, @"(?ms)^--- !u!111 &(\d+).*?(?=^--- !u!|\z)"))
		{
			if (block.Value.Contains(guid))
			{
				return true;
			}
		}
		return false;
	}
}
#endif
