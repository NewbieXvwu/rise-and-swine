#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

public sealed class LevelCompleteCutoverTests
{
	private const string PrefabPath = "Assets/Prefab/InGameLevelCompleteMenu.prefab";
	private const string RootName = "InGameLevelCompleteMenu";

	private static readonly Dictionary<string, string> PlaybackOwners = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		{ "InGameLevelCompleteMenu/Rewards", "RewardAnimation" },
		{ "InGameLevelCompleteMenu/Rewards/UnlockRaceLevelPart/Open/PartOffset/AnimationNode", "LevelCompleteUnlockPartAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/UnlockRaceLevelPart/Open/PigLevelCompleteBL", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/UnlockRaceLevelPart/Open/Pig_ShadowBL", "LevelCompleteShadowAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/Pig/LonePig", "LevelCompleteLonePig1Star" },
		{ "InGameLevelCompleteMenu/Rewards/Pig/LonePig/LonePig1Star", "LevelCompleteLonePig1Star" },
		{ "InGameLevelCompleteMenu/Rewards/Pig/LonePig/LonePig2Star", "LevelCompleteLonePig1Star" },
		{ "InGameLevelCompleteMenu/Rewards/Pig/LonePig/LonePig3Star", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/SandboxUnlock/Locked/Pig", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/SandboxUnlock/Locked/Sandbox/Lock", "LevelCompleteLockAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/SandboxUnlock/Open/Pig_ShadowSB", "LevelCompleteShadowAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/SandboxUnlock/Open/PigLevelCompleteSB", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Locked/JokerLevelButton/Lock", "LevelCompleteLockAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Locked/Pig", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Open/PigLevelCompleteBL", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Open/Pig_ShadowBL", "LevelCompleteShadowAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/UnlockPart/Open/Pig_Shadow", "LevelCompleteShadowAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/UnlockPart/Open/PartOffset/AnimationNode", "LevelCompleteUnlockPartAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/UnlockPart/Open/PigLevelComplete", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Locked/JokerLevelButton/Lock", "LevelCompleteLockAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Locked/Pig", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Open/PigLevelCompleteBL", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Open/Pig_ShadowBL", "LevelCompleteShadowAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Locked/JokerLevelButton/Lock", "LevelCompleteLockAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Locked/Pig", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Open/PigLevelCompleteBL", "PigLevelCompleteAnimation_Playback" },
		{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Open/Pig_ShadowBL", "LevelCompleteShadowAnimation_Playback" },
		{ "InGameLevelCompleteMenu/StarPanel/StarOne", "StarPulsing" },
		{ "InGameLevelCompleteMenu/StarPanel/StarTwo", "StarPulsing" },
		{ "InGameLevelCompleteMenu/StarPanel/StarThree", "StarPulsing" },
	};

	private static readonly string[] LegacyOwners =
	{
		"InGameLevelCompleteMenu/Rewards/UnlockRaceLevelPart/Open/PigMechanic/Pig",
		"InGameLevelCompleteMenu/Rewards/UnlockRaceLevelPart/Open/PigMechanic/Wrench",
		"InGameLevelCompleteMenu/Rewards/SandboxUnlock/Locked/PigMechanic/Pig",
		"InGameLevelCompleteMenu/Rewards/SandboxUnlock/Locked/PigMechanic/Wrench",
		"InGameLevelCompleteMenu/Rewards/SandboxUnlock/Open/PigMechanic/Pig",
		"InGameLevelCompleteMenu/Rewards/SandboxUnlock/Open/PigMechanic/Wrench",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Locked/PigMechanic/Pig",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Locked/PigMechanic/Wrench",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Open/PigMechanic/Pig",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Open/PigMechanic/Wrench",
		"InGameLevelCompleteMenu/Rewards/UnlockPart/Open/PigMechanic/Pig",
		"InGameLevelCompleteMenu/Rewards/UnlockPart/Open/PigMechanic/Wrench",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Locked/PigMechanic/Pig",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Locked/PigMechanic/Wrench",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Open/PigMechanic/Pig",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Open/PigMechanic/Wrench",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Locked/PigMechanic/Pig",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Locked/PigMechanic/Wrench",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Open/PigMechanic/Pig",
		"InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Open/PigMechanic/Wrench",
		"InGameLevelCompleteMenu/EpisodeThreeStarStamp",
	};

	[Test]
	public void EveryPlaybackOwnerHasItsClipAndStateName()
	{
		GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
		Assert.IsNotNull(root);
		foreach (KeyValuePair<string, string> owner in PlaybackOwners)
		{
			Transform target = root.transform.Find(owner.Key.Substring(RootName.Length + 1));
			Assert.IsNotNull(target, owner.Key);
			AnimationPlayback playback = target.GetComponent<AnimationPlayback>();
			Assert.IsNotNull(playback, owner.Key);
			using (var serialized = new SerializedObject(playback))
			{
				SerializedProperty defaultClip = serialized.FindProperty("m_Clip");
				SerializedProperty clips = serialized.FindProperty("m_Clips");
				SerializedProperty names = serialized.FindProperty("m_ClipNames");
				SerializedProperty wraps = serialized.FindProperty("m_ClipWrapModes");
				Assert.IsNotNull(defaultClip.objectReferenceValue, owner.Key + " default clip");
				Assert.AreEqual(owner.Value, (defaultClip.objectReferenceValue as AnimationClip).name, owner.Key + " default clip");
				Assert.Greater(clips.arraySize, 0, owner.Key + " clip list");
				Assert.AreEqual(clips.arraySize, names.arraySize, owner.Key + " names");
				Assert.AreEqual(clips.arraySize, wraps.arraySize, owner.Key + " wrap modes");
				bool defaultInClips = false;
				for (int i = 0; i < clips.arraySize; i++)
				{
					AnimationClip clip = clips.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip;
					Assert.IsNotNull(clip, owner.Key + " clip " + i);
					string stateName = names.GetArrayElementAtIndex(i).stringValue;
					Assert.IsNotEmpty(stateName, owner.Key + " state " + i);
					Assert.IsTrue(Enum.IsDefined(typeof(PlaybackWrapMode), wraps.GetArrayElementAtIndex(i).enumValueIndex), owner.Key + " wrap " + i);
					defaultInClips |= clip == defaultClip.objectReferenceValue;
					Assert.IsNotNull(playback.GetClip(stateName), owner.Key + " lost state " + stateName);
				}
				Assert.IsTrue(defaultInClips, owner.Key + " default clip is not in m_Clips");
				string expectedState = owner.Value.EndsWith("_Playback", StringComparison.Ordinal)
					? owner.Value.Substring(0, owner.Value.Length - "_Playback".Length)
					: owner.Value;
				Assert.IsNotNull(playback.GetClip(expectedState), owner.Key + " missing state " + expectedState);
			}
		}
	}

	[Test]
	public void ExactlyTheExpectedOwnersRemainLegacy()
	{
		GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
		List<string> actual = root.GetComponentsInChildren<Animation>(true)
			.Select(animation => Path(animation.transform))
			.OrderBy(path => path, StringComparer.Ordinal)
			.ToList();
		CollectionAssert.AreEqual(LegacyOwners.OrderBy(path => path, StringComparer.Ordinal), actual);
	}

	[Test]
	public void LevelCompleteAndRewardViewNoLongerReadAnimation()
	{
		foreach (Type type in new[]
		{
			Type.GetType("LevelComplete, Assembly-CSharp", throwOnError: true),
			Type.GetType("RewardView, Assembly-CSharp", throwOnError: true),
		})
		{
			Assert.IsFalse(type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
				.Any(field => field.FieldType == typeof(Animation)), type.Name + " still has an Animation field");
		}
	}

	private static string Path(Transform transform)
	{
		string path = transform.name;
		for (Transform parent = transform.parent; parent; parent = parent.parent)
		{
			path = parent.name + "/" + path;
		}
		return path;
	}
}
#endif
