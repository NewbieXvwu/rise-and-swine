using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

// Batch 2 converted the seven owners that played only the spinner and kept an
// isolated copy because DailyChallengeDialog and MainMenu still needed the
// original clip. Batch 5 converts those remaining owners, so the original is
// no longer legacy; the batch 2 copy keeps the same data.
public sealed class LoadingIndicatorCutoverTests
{
	private const string DeferredPath = "Assets/Prefab/DailyChallengeDialog.prefab";
	private const string PlaybackClipPath = "Assets/AnimationClip/Playback/LoadingIndicatorRoll_Playback.anim";

	private static readonly Dictionary<string, int> Prefabs = new Dictionary<string, int>
	{
		{ "Assets/Prefab/InGameLevelCompleteMenu.prefab", 1 },
		{ "Assets/Prefab/LeaderboardDialog.prefab", 1 },
		{ "Assets/Prefab/Loader.prefab", 1 },
		{ "Assets/Prefab/SeasonEndDialog.prefab", 1 },
		{ "Assets/Prefab/Shop.prefab", 2 },
	};

	[Test]
	public void LoadingPrefabsUseThePlaybackCopy()
	{
		foreach (KeyValuePair<string, int> entry in Prefabs)
		{
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(entry.Key);
			Assert.IsNotNull(root, entry.Key);
			Assert.IsEmpty(LoadingOwners(root), entry.Key + " still has a legacy loading spinner");
			AnimationPlayback[] playbacks = root.GetComponentsInChildren<AnimationPlayback>(true)
				.Where(playback => playback.Clip && playback.Clip.name == "LoadingIndicatorRoll_Playback")
				.ToArray();
			Assert.AreEqual(entry.Value, playbacks.Length, entry.Key + " playback count");
			foreach (AnimationPlayback playback in playbacks)
			{
				Assert.IsTrue(playback.PlayAutomatically, entry.Key + ": autoplay");
				Assert.IsFalse(playback.AnimatePhysics, entry.Key + ": physics");
				Assert.AreEqual(PlaybackClock.Normal, playback.Clock, entry.Key + ": clock");
				Assert.AreEqual(PlaybackCulling.AlwaysAnimate, playback.Culling, entry.Key + ": culling");
				using (var serialized = new SerializedObject(playback))
				{
					SerializedProperty wraps = serialized.FindProperty("m_ClipWrapModes");
					Assert.AreEqual(1, wraps.arraySize, entry.Key + ": wrap count");
					Assert.AreEqual((int)PlaybackWrapMode.Loop, wraps.GetArrayElementAtIndex(0).intValue,
						entry.Key + ": the legacy clip wrap mode must survive the conversion");
				}
			}
		}
	}

	[Test]
	public void DailyChallengeUsesTheOriginalPlayback()
	{
		GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(DeferredPath);
		Assert.IsNotNull(root, DeferredPath);
		Assert.IsEmpty(LoadingOwners(root), DeferredPath + " still has a legacy loading spinner");
		AnimationPlayback[] playbacks = root.GetComponentsInChildren<AnimationPlayback>(true)
			.Where(playback => playback.GetClip("LoadingIndicatorRoll"))
			.ToArray();
		Assert.AreEqual(3, playbacks.Length, DeferredPath + " original playback owner count");
	}

	[Test]
	public void OriginalClipAndTheCopyKeepTheData()
	{
		AnimationClip original = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/LoadingIndicatorRoll.anim");
		Assert.IsNotNull(original);
		Assert.IsFalse(original.legacy, "batch 5 converted every original owner");
		AnimationClip copy = AssetDatabase.LoadAssetAtPath<AnimationClip>(PlaybackClipPath);
		Assert.IsNotNull(copy, PlaybackClipPath);
		Assert.IsFalse(copy.legacy, PlaybackClipPath + " is still legacy");
		foreach (AnimationClip clip in new[] { original, copy })
		{
			Assert.AreEqual(1.45f, clip.length, 1e-4f, clip.name + " length");
			Assert.AreEqual(7, AnimationUtility.GetCurveBindings(clip).Length, clip.name + " curve count");
			Assert.AreEqual(0, AnimationUtility.GetObjectReferenceCurveBindings(clip).Length, clip.name + " object curves");
			Assert.AreEqual(0, clip.events.Length, clip.name + " events");
		}
	}

	private static IEnumerable<Animation> LoadingOwners(GameObject root)
	{
		foreach (Animation animation in root.GetComponentsInChildren<Animation>(true))
		{
			bool owns = animation.clip && animation.clip.name == "LoadingIndicatorRoll";
			using (var serialized = new SerializedObject(animation))
			{
				SerializedProperty clips = serialized.FindProperty("m_Animations");
				for (int i = 0; i < clips.arraySize; i++)
				{
					AnimationClip clip = clips.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip;
					if (clip && clip.name == "LoadingIndicatorRoll")
					{
						owns = true;
					}
				}
			}
			if (owns)
			{
				yield return animation;
			}
		}
	}
}
