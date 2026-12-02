#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

public sealed class PartTutorialCutoverTests
{
	private static readonly Dictionary<string, string> PlaybackOwners = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		{ "Assets/Prefab/Shop.prefab|Shop/ShopItems/Pages/BluePrints/Item0/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/Shop.prefab|Shop/ShopItems/Pages/BluePrints/Item0/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameBuildMenu.prefab|InGameBuildMenu/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameBuildMenu.prefab|InGameBuildMenu/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/CreditsMenu.prefab|CreditsMenu/CreditsScrollerNew/10Music/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/CreditsMenu.prefab|CreditsMenu/CreditsScrollerNew/10Music/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameMechanicGiftScreen.prefab|InGameMechanicGiftScreen/Panel/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameMechanicGiftScreen.prefab|InGameMechanicGiftScreen/Panel/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/TutorialBook.prefab|TutorialBook", "BringInTutorialBook" },
		{ "Assets/Prefab/TutorialBook.prefab|TutorialBook/Hinge", "BookOpen" },
		{ "Assets/Prefab/TutorialBook.prefab|TutorialBook/PagePivot", "PageTurn" },
		{ "Assets/Prefab/CakeRaceTutorialBook.prefab|CakeRaceTutorialBook", "BringInTutorialBook" },
		{ "Assets/Prefab/CakeRaceTutorialBook.prefab|CakeRaceTutorialBook/Hinge", "BookOpen" },
		{ "Assets/Prefab/CakeRaceTutorialBook.prefab|CakeRaceTutorialBook/PagePivot", "PageTurn" },
		{ "Assets/Prefab/PartUnavailableButton.prefab|PartUnavailableButton/Lock", "PartLockClickAnimation" },
		{ "Assets/Prefab/PartUnavailableButton.prefab|PartUnavailableButton/Star", "PartStarClickAnimation" },
		{ "Assets/Prefab/PartUnavailableButton.prefab|PartUnavailableButton/Starlimit", "PartStarlimitClickAnimation" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/UnlockRaceLevelPart/Open/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/UnlockRaceLevelPart/Open/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/SandboxUnlock/Locked/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/SandboxUnlock/Locked/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/SandboxUnlock/Open/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/SandboxUnlock/Open/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Locked/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Locked/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Open/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Open/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/UnlockPart/Open/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/UnlockPart/Open/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Locked/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Locked/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Open/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Open/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Locked/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Locked/PigMechanic/Wrench", "PigMechanicWrench" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Open/PigMechanic/Pig", "PigMechanic" },
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab|InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Open/PigMechanic/Wrench", "PigMechanicWrench" },
	};

	private static readonly string[] B10LegacyOwners =
	{
		"Assets/Prefab/InGameBuildMenu.prefab|InGameBuildMenu/PartSelector/ToolBox/Button",
		"Assets/Prefab/InGameBuildMenu.prefab|InGameBuildMenu/PartSelector/ToolBox/ToolBoxButton",
		"Assets/Prefab/InGameBuildMenu.prefab|InGameBuildMenu/Schematics/Button",
		"Assets/Prefab/InGameBuildMenu.prefab|InGameBuildMenu/Schematics/SchematicsButton",
		"Assets/Prefab/CreditsMenu.prefab|CreditsMenu/CreditsScrollerNew/11HeadofAudio/GameObject/PigJumpingParent/PigJumping",
		"Assets/Prefab/CreditsMenu.prefab|CreditsMenu/CreditsScrollerNew/11HeadofAudio/GameObject/PigJumpingParent/Pig_Shadow",
	};

	private static readonly string[] LevelCompleteLegacyOwners =
	{
		"InGameLevelCompleteMenu/EpisodeThreeStarStamp",
	};

	[Test]
	public void EveryConvertedOwnerHasItsDefaultClipAndStateName()
	{
		Assert.AreEqual(37, PlaybackOwners.Count, "part/tutorial converted owners");
		foreach (KeyValuePair<string, string> owner in PlaybackOwners)
		{
			string[] parts = owner.Key.Split('|');
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(parts[0]);
			string relative = parts[1] == root.name ? string.Empty : parts[1].StartsWith(root.name + "/", StringComparison.Ordinal) ? parts[1].Substring(root.name.Length + 1) : parts[1];
			Transform target = relative.Length == 0 ? root.transform : root.transform.Find(relative);
			Assert.IsNotNull(target, owner.Key);
			AnimationPlayback playback = target.GetComponent<AnimationPlayback>();
			Assert.IsNotNull(playback, owner.Key);
			using (var serialized = new SerializedObject(playback))
			{
				SerializedProperty defaultClip = serialized.FindProperty("m_Clip");
				SerializedProperty clips = serialized.FindProperty("m_Clips");
				SerializedProperty names = serialized.FindProperty("m_ClipNames");
				SerializedProperty wraps = serialized.FindProperty("m_ClipWrapModes");
				Assert.IsNotNull(defaultClip.objectReferenceValue, owner.Key);
				Assert.AreEqual(owner.Value, (defaultClip.objectReferenceValue as AnimationClip).name, owner.Key);
				Assert.Greater(clips.arraySize, 0, owner.Key);
				Assert.AreEqual(clips.arraySize, names.arraySize, owner.Key);
				Assert.AreEqual(clips.arraySize, wraps.arraySize, owner.Key);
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
				Assert.IsTrue(defaultInClips, owner.Key + " default is not in m_Clips");
				string expected = owner.Value.EndsWith("_Playback", StringComparison.Ordinal)
					? owner.Value.Substring(0, owner.Value.Length - "_Playback".Length)
					: owner.Value;
				Assert.IsNotNull(playback.GetClip(expected), owner.Key + " missing state " + expected);
			}
		}
	}

	[Test]
	public void BothTutorialBooksExposePageTurnLeftWithLegacyWrap()
	{
		AnimationClip left = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/PageTurnLeft.anim");
		AnimationClip right = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/PageTurn.anim");
		Assert.IsNotNull(left);
		Assert.IsNotNull(right);
		foreach (string asset in new[] { "Assets/Prefab/TutorialBook.prefab", "Assets/Prefab/CakeRaceTutorialBook.prefab" })
		{
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
			AnimationPlayback pivot = root.transform.Find("PagePivot").GetComponent<AnimationPlayback>();
			Assert.IsNotNull(pivot, asset + " PagePivot");
			Assert.AreSame(right, pivot.GetClip("PageTurn"), asset + " PageTurn clip");
			Assert.AreSame(left, pivot.GetClip("PageTurnLeft"), asset + " PageTurnLeft clip");
			PlaybackState leftState = pivot["PageTurnLeft"];
			Assert.IsNotNull(leftState, asset + " PageTurnLeft state");
			Assert.AreEqual(PlaybackWrapMode.Default, leftState.WrapMode, asset + " PageTurnLeft legacy wrap");
		}
	}

	[Test]
	public void ExactlyTheExpectedB10AndLevelCompleteOwnersRemainLegacy()
	{
		var actual = new List<string>();
		foreach (string asset in new[] { "Assets/Prefab/Shop.prefab", "Assets/Prefab/InGameBuildMenu.prefab", "Assets/Prefab/CreditsMenu.prefab", "Assets/Prefab/InGameMechanicGiftScreen.prefab", "Assets/Prefab/TutorialBook.prefab", "Assets/Prefab/CakeRaceTutorialBook.prefab", "Assets/Prefab/PartUnavailableButton.prefab" })
		{
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
			foreach (Animation animation in root.GetComponentsInChildren<Animation>(true))
			{
				actual.Add(asset + "|" + Path(animation.transform));
			}
		}
		CollectionAssert.AreEqual(B10LegacyOwners.OrderBy(path => path, StringComparer.Ordinal), actual.OrderBy(path => path, StringComparer.Ordinal));
		GameObject levelComplete = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/InGameLevelCompleteMenu.prefab");
		List<string> levelCompleteActual = levelComplete.GetComponentsInChildren<Animation>(true).Select(animation => Path(animation.transform)).ToList();
		CollectionAssert.AreEqual(LevelCompleteLegacyOwners.OrderBy(path => path, StringComparer.Ordinal), levelCompleteActual.OrderBy(path => path, StringComparer.Ordinal));
	}

	[Test]
	public void LevelCompletePigMechanicOwnersWereMergedBack()
	{
		AnimationClip pig = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/PigMechanic.anim");
		AnimationClip wrench = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/PigMechanicWrench.anim");
		Assert.IsFalse(pig.legacy, "PigMechanic was merged back");
		Assert.IsFalse(wrench.legacy, "PigMechanicWrench was merged back");
		Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/PigMechanic_Playback.anim"), "no PigMechanic copy");
		Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/PigMechanicWrench_Playback.anim"), "no PigMechanicWrench copy");
	}

	[Test]
	public void PartAndTutorialScriptsHaveNoAnimationFields()
	{
		foreach (string name in new[] { "PigMechanic", "TutorialBook", "AnimationStateRestore", "UnavailablePartButton", "CreditsScroller" })
		{
			Type type = Type.GetType(name + ", Assembly-CSharp", throwOnError: true);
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
