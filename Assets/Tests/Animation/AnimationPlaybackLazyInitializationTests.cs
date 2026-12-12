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
	/// <summary>Plays a clip from its own Awake, before the playback has woken.</summary>
	public sealed class EarlyAwakePlaybackProbe : MonoBehaviour
	{
		public AnimationPlayback Playback;
		public string ClipName;

		private void Awake()
		{
			Playback.Play(ClipName);
		}
	}

	/// <summary>Checks that a parent's Awake can play a playback that has not woken yet.</summary>
	public sealed class AnimationPlaybackLazyInitializationTests
	{
		[UnityTest]
		public IEnumerator ParentAwakeCanPlayBeforeChildPlaybackAwake()
		{
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/LevelCompleteUnlockPartAnimation.anim");
			Assert.IsNotNull(clip);
			var root = new GameObject("EarlyParent");
			root.SetActive(false);
			var child = new GameObject("LatePlayback");
			child.transform.SetParent(root.transform);
			AnimationPlayback playback = child.AddComponent<AnimationPlayback>();
			SetSerializedClips(playback, clip, "Shake");
			EarlyAwakePlaybackProbe probe = root.AddComponent<EarlyAwakePlaybackProbe>();
			probe.Playback = playback;
			probe.ClipName = "Shake";
			root.SetActive(true);
			Assert.IsTrue(playback.IsPlayingClip("Shake"), "Play(string) before the child Awake must build the state");
			PlaybackState state = playback.GetState(clip);
			Assert.IsNotNull(state);
			float before = state.Time;
			for (int i = 0; i < 5; i++)
			{
				yield return null;
			}
			Assert.Greater(state.Time, before);
			Object.Destroy(root);
		}

		[UnityTest]
		public IEnumerator ParentAwakeCanPlayBeforeAnimationStateRestoreAwake()
		{
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/LevelCompleteUnlockPartAnimation.anim");
			Assert.IsNotNull(clip);
			var root = new GameObject("EarlyParent");
			root.SetActive(false);
			var child = new GameObject("LatePlayback");
			child.transform.SetParent(root.transform);
			AnimationPlayback playback = child.AddComponent<AnimationPlayback>();
			SetSerializedClips(playback, clip, "Shake");
			System.Type restoreType = System.Type.GetType("RiseAndSwine.Presentation.AnimationStateRestore, Assembly-CSharp", throwOnError: true);
			Component restore = child.AddComponent(restoreType);
			restoreType.GetField("m_time", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(restore, 0.4f);
			EarlyAwakePlaybackProbe probe = root.AddComponent<EarlyAwakePlaybackProbe>();
			probe.Playback = playback;
			probe.ClipName = "Shake";
			root.SetActive(true);
			PlaybackState state = playback.GetState(clip);
			Assert.IsNotNull(state);
			Assert.AreEqual(0.4f, state.Time, 1e-4f, "AnimationStateRestore must restore the state after the parent's early Play");
			float before = state.Time;
			for (int i = 0; i < 5; i++)
			{
				yield return null;
			}
			Assert.Greater(state.Time, before);
			Object.Destroy(root);
		}

		private static void SetSerializedClips(AnimationPlayback playback, AnimationClip clip, string name)
		{
			using (var serialized = new SerializedObject(playback))
			{
				serialized.FindProperty("m_Clip").objectReferenceValue = clip;
				SerializedProperty clips = serialized.FindProperty("m_Clips");
				SerializedProperty names = serialized.FindProperty("m_ClipNames");
				SerializedProperty wraps = serialized.FindProperty("m_ClipWrapModes");
				clips.arraySize = 1;
				names.arraySize = 1;
				wraps.arraySize = 1;
				clips.GetArrayElementAtIndex(0).objectReferenceValue = clip;
				names.GetArrayElementAtIndex(0).stringValue = name;
				wraps.GetArrayElementAtIndex(0).intValue = 0;
				serialized.FindProperty("m_PlayAutomatically").boolValue = false;
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}
		}
	}
}
#endif
