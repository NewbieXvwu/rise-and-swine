using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

// The loading spinner is shared with DailyChallengeDialog, whose legacy
// Animation also plays RotatingGlow, and with MainMenu, which the text cutover
// is editing in parallel. This batch converts the seven owners that play only
// the spinner and keeps an isolated playback copy for them, because the
// original clip must stay legacy for the deferred owners.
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
	public void DailyChallengeKeepsItsLegacyOwner()
	{
		GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(DeferredPath);
		Assert.IsNotNull(root, DeferredPath);
		Animation[] owners = LoadingOwners(root).ToArray();
		Assert.AreEqual(3, owners.Length, DeferredPath + " deferred owner count");
		Assert.IsEmpty(root.GetComponentsInChildren<AnimationPlayback>(true)
			.Where(playback => playback.Clip && playback.Clip.name.StartsWith("LoadingIndicatorRoll", System.StringComparison.Ordinal)),
			DeferredPath + " must stay on the legacy path in this batch");
	}

	[Test]
	public void OriginalClipStaysLegacyAndTheCopyKeepsTheData()
	{
		AnimationClip original = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/LoadingIndicatorRoll.anim");
		Assert.IsNotNull(original);
		Assert.IsTrue(original.legacy, "the original clip is still needed by DailyChallengeDialog");
		AnimationClip copy = AssetDatabase.LoadAssetAtPath<AnimationClip>(PlaybackClipPath);
		Assert.IsNotNull(copy, PlaybackClipPath);
		Assert.IsFalse(copy.legacy, PlaybackClipPath + " is still legacy");
		Assert.AreEqual(1.45f, copy.length, 1e-4f, PlaybackClipPath + " length");
		Assert.AreEqual(7, AnimationUtility.GetCurveBindings(copy).Length, PlaybackClipPath + " curve count");
		Assert.AreEqual(0, AnimationUtility.GetObjectReferenceCurveBindings(copy).Length, PlaybackClipPath + " object curves");
		Assert.AreEqual(0, copy.events.Length, PlaybackClipPath + " events");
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
