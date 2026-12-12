#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the level complete screen's cutover: clips, state names, the unlock pose and the merged copies.</summary>
	public sealed class LevelCompleteCutoverTests
	{
		private const string PrefabPath = "Assets/Prefab/InGameLevelCompleteMenu.prefab";
		private const string RootName = "InGameLevelCompleteMenu";

		private static readonly Dictionary<string, string> PlaybackOwners = new Dictionary<string, string>(StringComparer.Ordinal)
		{
			{ "InGameLevelCompleteMenu/Rewards", "RewardAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/UnlockRaceLevelPart/Open/PartOffset/AnimationNode", "LevelCompleteUnlockPartAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/UnlockRaceLevelPart/Open/PigLevelCompleteBL", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/UnlockRaceLevelPart/Open/Pig_ShadowBL", "LevelCompleteShadowAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/Pig/LonePig", "LevelCompleteLonePig1Star" },
			{ "InGameLevelCompleteMenu/Rewards/Pig/LonePig/LonePig1Star", "LevelCompleteLonePig1Star" },
			{ "InGameLevelCompleteMenu/Rewards/Pig/LonePig/LonePig2Star", "LevelCompleteLonePig1Star" },
			{ "InGameLevelCompleteMenu/Rewards/Pig/LonePig/LonePig3Star", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/SandboxUnlock/Locked/Pig", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/SandboxUnlock/Locked/Sandbox/Lock", "LevelCompleteLockAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/SandboxUnlock/Open/Pig_ShadowSB", "LevelCompleteShadowAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/SandboxUnlock/Open/PigLevelCompleteSB", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Locked/JokerLevelButton/Lock", "LevelCompleteLockAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Locked/Pig", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Open/PigLevelCompleteBL", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlock/Open/Pig_ShadowBL", "LevelCompleteShadowAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/UnlockPart/Open/Pig_Shadow", "LevelCompleteShadowAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/UnlockPart/Open/PartOffset/AnimationNode", "LevelCompleteUnlockPartAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/UnlockPart/Open/PigLevelComplete", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Locked/JokerLevelButton/Lock", "LevelCompleteLockAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Locked/Pig", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Open/PigLevelCompleteBL", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockHalloween/Open/Pig_ShadowBL", "LevelCompleteShadowAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Locked/JokerLevelButton/Lock", "LevelCompleteLockAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Locked/Pig", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Open/PigLevelCompleteBL", "PigLevelCompleteAnimation" },
			{ "InGameLevelCompleteMenu/Rewards/BonusLevelUnlockGolden/Open/Pig_ShadowBL", "LevelCompleteShadowAnimation" },
			{ "InGameLevelCompleteMenu/StarPanel/StarOne", "StarPulsing" },
			{ "InGameLevelCompleteMenu/StarPanel/StarTwo", "StarPulsing" },
			{ "InGameLevelCompleteMenu/StarPanel/StarThree", "StarPulsing" },
			{ "InGameLevelCompleteMenu/EpisodeThreeStarStamp", "EpisodeThreeStarStamp" },
		};

		private static readonly string[] LegacyOwners = Array.Empty<string>();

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
		public void LockClipSamplesTheExpectedUnlockPose()
		{
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/LevelCompleteLockAnimation.anim");
			Assert.IsNotNull(clip);
			var root = new GameObject("LockPose");
			try
			{
				clip.SampleAnimation(root, 0.25f);
				Assert.AreEqual(2f, root.transform.localScale.x, 1e-3f);
				Assert.AreEqual(2f, root.transform.localScale.y, 1e-3f);
				clip.SampleAnimation(root, 0.5f);
				Assert.AreEqual(90f, Mathf.DeltaAngle(0f, root.transform.localEulerAngles.z), 1f);
				clip.SampleAnimation(root, 0.6666667f);
				Assert.AreEqual(0f, root.transform.localScale.x, 1e-3f);
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(root);
			}
		}

		[Test]
		public void LockClipKeepsTheCopiesGenericBindings()
		{
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/LevelCompleteLockAnimation.anim");
			Assert.IsNotNull(clip);
			using (var serialized = new SerializedObject(clip))
			{
				SerializedProperty bindings = serialized.FindProperty("m_ClipBindingConstant.genericBindings");
				Assert.IsNotNull(bindings);
				Assert.AreEqual(2, bindings.arraySize, "the copy had root rotation and scale bindings");
				CollectionAssert.AreEquivalent(new[] { 2, 3 }, new[]
				{
					bindings.GetArrayElementAtIndex(0).FindPropertyRelative("attribute").intValue,
					bindings.GetArrayElementAtIndex(1).FindPropertyRelative("attribute").intValue,
				});
			}
		}

		[Test]
		public void SharedLevelCompleteCopiesAreMergedBack()
		{
			foreach (string name in new[] { "LevelCompleteLockAnimation", "LevelCompleteShadowAnimation", "LevelCompleteUnlockPartAnimation", "PigLevelCompleteAnimation" })
			{
				AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + name + ".anim");
				Assert.IsNotNull(clip, name);
				Assert.IsFalse(clip.legacy, name + " must be nonlegacy");
				Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/" + name + "_Playback.anim"), name + " copy must be gone");
			}
		}

		[Test]
		public void EpisodeThreeStarStampKeepsItsAnimationEnabledCurve()
		{
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
			Transform target = root.transform.Find("EpisodeThreeStarStamp");
			Assert.IsNotNull(target);
			AnimationPlayback playback = target.GetComponent<AnimationPlayback>();
			Assert.IsNotNull(playback);
			Assert.IsNull(target.GetComponent<Animation>(), "stamp must be converted");
			using (var serialized = new SerializedObject(playback))
			{
				SerializedProperty curves = serialized.FindProperty("m_PlaybackCurves");
				Assert.AreEqual(1, curves.arraySize, "stamp typed curve");
				Assert.AreEqual("EpisodeThreeStarStamp", curves.GetArrayElementAtIndex(0).FindPropertyRelative("clip").stringValue);
				Assert.AreEqual("m_Enabled", curves.GetArrayElementAtIndex(0).FindPropertyRelative("property").stringValue);
			}
			Assert.IsFalse(playback.Clip.legacy, "stamp clip merged back");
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
				Type.GetType("RiseAndSwine.Menus.LevelComplete, Assembly-CSharp", throwOnError: true),
				Type.GetType("RiseAndSwine.Rewards.RewardView, Assembly-CSharp", throwOnError: true),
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
}
#endif
