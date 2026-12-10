#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>Checks DisableAfterAnimation with shared clips and ButtonLock's read of a playback being disabled.</summary>
public sealed class DisableAfterAnimationTests
{
	private const string SharedClipPath = "Assets/AnimationClip/LevelCompleteUnlockPartAnimation.anim";

	[UnityTest]
	public IEnumerator EnablingTwiceDoesNotMutateTheSharedClipOrBreakLevelComplete()
	{
		AnimationClip shared = AssetDatabase.LoadAssetAtPath<AnimationClip>(SharedClipPath);
		Assert.IsNotNull(shared);
		int before = AnimationUtility.GetAnimationEvents(shared).Length;
		var reward = new GameObject("Reward");
		reward.SetActive(false);
		var level = new GameObject("LevelCompleteNode");
		try
		{
			AnimationPlayback rewardPlayback = reward.AddComponent<AnimationPlayback>();
			rewardPlayback.AddClip(shared, "LevelCompleteUnlockPartAnimation");
			var target = new GameObject("Target");
			target.transform.SetParent(reward.transform);
			System.Type type = System.Type.GetType("RiseAndSwine.Presentation.DisableAfterAnimation, Assembly-CSharp", throwOnError: true);
			Component disable = reward.AddComponent(type);
			using (var serialized = new SerializedObject(disable))
			{
				serialized.FindProperty("m_targetObject").objectReferenceValue = target;
				serialized.FindProperty("m_animationName").stringValue = "LevelCompleteUnlockPartAnimation";
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}
			reward.SetActive(true);
			reward.SetActive(false);
			reward.SetActive(true);
			Assert.AreEqual(before, AnimationUtility.GetAnimationEvents(shared).Length, "shared clip must not gain events");

			AnimationPlayback levelPlayback = level.AddComponent<AnimationPlayback>();
			levelPlayback.AddClip(shared, "LevelCompleteUnlockPartAnimation");
			Assert.IsTrue(levelPlayback.Play("LevelCompleteUnlockPartAnimation"));
			yield return new WaitForSeconds(1f);
			Assert.AreEqual(before, AnimationUtility.GetAnimationEvents(shared).Length, "shared clip stayed clean after playback");
		}
		finally
		{
			Object.Destroy(reward);
			Object.Destroy(level);
		}
	}
	[UnityTest]
	public IEnumerator ButtonLockReadsPlaybackBeforeItsDisableStopsIt()
	{
		var root = new GameObject("Lock");
		AnimationClip clip = new AnimationClip { legacy = false };
		clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 1f));
		try
		{
			System.Type type = System.Type.GetType("RiseAndSwine.Ui.ButtonLock, Assembly-CSharp", throwOnError: true);
			Component buttonLock = root.AddComponent(type);
			AnimationPlayback playback = root.AddComponent<AnimationPlayback>();
			playback.AddClip(clip, "Lock");
			playback.Clip = clip;
			Assert.IsTrue(playback.Play("Lock"));
			root.SetActive(false);
			var field = type.GetField("isBeingUnlocked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
			Assert.IsNotNull(field);
			Assert.IsTrue((bool)field.GetValue(buttonLock), "OnDisable must read the playback before AnimationPlayback clears it");
			yield return null;
		}
		finally
		{
			Object.Destroy(root);
			Object.Destroy(clip);
		}
	}

}
#endif
