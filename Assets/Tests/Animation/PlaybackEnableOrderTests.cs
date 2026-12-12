#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationTests
{
	/// <summary>Plays and sets a time from its own OnEnable.</summary>
	public sealed class PlaybackEnableProbe : MonoBehaviour
	{
		public AnimationPlayback Playback;
		public float Time;

		private void OnEnable()
		{
			Playback.Play();
			Playback.GetState(Playback.Clip).Time = Time;
		}
	}

	/// <summary>Checks playbacks that are played from a parent's OnEnable before their own object is enabled.</summary>
	public sealed class PlaybackEnableOrderTests
	{
		[UnityTest]
		public IEnumerator ParentOnEnableThenChildEnableKeepsPlaybackRegistered()
		{
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/LevelCompleteUnlockPartAnimation.anim");
			Assert.IsNotNull(clip);
			var root = new GameObject("Parent");
			root.SetActive(false);
			var child = new GameObject("Child");
			child.transform.SetParent(root.transform);
			AnimationPlayback playback = child.AddComponent<AnimationPlayback>();
			playback.AddClip(clip, "LevelCompleteUnlockPartAnimation");
			playback.Clip = clip;
			playback.PlayAutomatically = false;
			playback.enabled = false;
			PlaybackEnableProbe probe = root.AddComponent<PlaybackEnableProbe>();
			probe.Playback = playback;
			probe.Time = 0.4f;
			root.SetActive(true);
			PlaybackState state = playback.GetState(clip);
			Assert.IsNotNull(state, "the state is looked up by clip, not by its asset name");
			Assert.AreEqual(0.4f, state.Time, 1e-4f);
			playback.enabled = true;
			float before = state.Time;
			for (int i = 0; i < 5; i++)
			{
				yield return null;
			}
			Assert.Greater(state.Time, before, "a playback enabled after its parent set the time must keep advancing");
			Object.Destroy(root);
		}

		[UnityTest]
		public IEnumerator RewardViewRestoresTimeByClipWhenItsChildEnables()
		{
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/LevelCompleteUnlockPartAnimation.anim");
			Assert.IsNotNull(clip);
			var viewObject = new GameObject("Reward");
			viewObject.SetActive(false);
			var open = new GameObject("Open");
			open.transform.SetParent(viewObject.transform);
			var child = new GameObject("AnimationNode");
			child.transform.SetParent(open.transform);
			AnimationPlayback playback = child.AddComponent<AnimationPlayback>();
			playback.AddClip(clip, "LevelCompleteUnlockPartAnimation");
			playback.Clip = clip;
			playback.PlayAutomatically = false;
			playback.enabled = false;
			System.Type rewardViewType = System.Type.GetType("RiseAndSwine.Rewards.RewardView, Assembly-CSharp", throwOnError: true);
			Component view = viewObject.AddComponent(rewardViewType);
			SetField(view, "m_animationPlaying", playback);
			SetField(view, "m_animationTime", 0.4f);
			viewObject.SetActive(true);
			PlaybackState state = playback.GetState(clip);
			Assert.IsNotNull(state, "RewardView must find the state by clip");
			Assert.AreEqual(0.4f, state.Time, 1e-4f);
			playback.enabled = true;
			float before = state.Time;
			for (int i = 0; i < 5; i++)
			{
				yield return null;
			}
			Assert.Greater(state.Time, before, "RewardView's child playback must advance after enabling");
			Object.Destroy(viewObject);
		}

		private static void SetField(object target, string name, object value)
		{
			target.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(target, value);
		}

	}
}
#endif
