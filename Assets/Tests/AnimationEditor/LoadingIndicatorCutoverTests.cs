using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the loading indicator cutover.</summary>
	// Batch 2 converted the seven owners that played only the spinner. After the
	// later batches converted every owner, the isolated copy was redundant; all
	// owners now point at the original clip and keep their state names.
	public sealed class LoadingIndicatorCutoverTests
	{
		private const string DeferredPath = "Assets/Prefab/DailyChallengeDialog.prefab";

		private static readonly Dictionary<string, int> Prefabs = new Dictionary<string, int>
		{
			{ "Assets/Prefab/InGameLevelCompleteMenu.prefab", 1 },
			{ "Assets/Prefab/LeaderboardDialog.prefab", 1 },
			{ "Assets/Prefab/Loader.prefab", 1 },
			{ "Assets/Prefab/SeasonEndDialog.prefab", 1 },
			{ "Assets/Prefab/Shop.prefab", 2 },
		};

		[Test]
		public void LoadingPrefabsUseTheOriginalClip()
		{
			foreach (KeyValuePair<string, int> entry in Prefabs)
			{
				GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(entry.Key);
				Assert.IsNotNull(root, entry.Key);
				Assert.IsEmpty(LoadingOwners(root), entry.Key + " still has a legacy loading spinner");
				AnimationPlayback[] playbacks = root.GetComponentsInChildren<AnimationPlayback>(true)
					.Where(playback => playback.GetClip("LoadingIndicatorRoll_Playback"))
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
		public void OriginalClipKeepsTheDataAndTheCopyIsDeleted()
		{
			AnimationClip original = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/LoadingIndicatorRoll.anim");
			Assert.IsNotNull(original);
			Assert.IsFalse(original.legacy, "every owner is converted");
			Assert.AreEqual(1.45f, original.length, 1e-4f, original.name + " length");
			Assert.AreEqual(7, AnimationUtility.GetCurveBindings(original).Length, original.name + " curve count");
			Assert.AreEqual(0, AnimationUtility.GetObjectReferenceCurveBindings(original).Length, original.name + " object curves");
			Assert.AreEqual(0, original.events.Length, original.name + " events");
			Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/LoadingIndicatorRoll_Playback.anim"), "the copy is deleted");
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
}
