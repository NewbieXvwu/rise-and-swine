#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationTests
{
	/// <summary>Checks that AnimationStateRestore resumes a part tutorial's state and advances it.</summary>
	public sealed class PartTutorialPlaybackTests
	{
		[UnityTest]
		public IEnumerator AnimationStateRestoreResumesTheCopyStateAndAdvances()
		{
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/LevelCompleteUnlockPartAnimation.anim");
			Assert.IsNotNull(clip);
			var root = new GameObject("Restore");
			root.SetActive(false);
			AnimationPlayback playback = root.AddComponent<AnimationPlayback>();
			playback.AddClip(clip, "LevelCompleteUnlockPartAnimation");
			playback.Clip = clip;
			playback.PlayAutomatically = false;
			System.Type restoreType = System.Type.GetType("RiseAndSwine.Presentation.AnimationStateRestore, Assembly-CSharp", throwOnError: true);
			Component restore = root.AddComponent(restoreType);
			restoreType.GetField("m_time", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(restore, 0.4f);
			root.SetActive(true);
			PlaybackState state = playback.GetState(clip);
			Assert.IsNotNull(state, "AnimationStateRestore must find the state by clip");
			Assert.AreEqual(0.4f, state.Time, 1e-4f);
			float before = state.Time;
			for (int i = 0; i < 5; i++)
			{
				yield return null;
			}
			Assert.Greater(state.Time, before, "restored playback must advance after OnEnable");
			Object.Destroy(root);
		}
	}
}
#endif
