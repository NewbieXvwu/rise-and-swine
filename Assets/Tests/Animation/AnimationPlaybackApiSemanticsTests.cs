#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationTests
{
	/// <summary>Plays a clip from its own Awake, before the playback's child states exist, and can restore a time.</summary>
	public sealed class ApiEarlyPlaybackProbe : MonoBehaviour
	{
		public AnimationPlayback Playback;
		public string ClipName;
		public float RestoreTime = -1f;

		private void Awake()
		{
			Playback.Play(ClipName);
			if (RestoreTime >= 0f)
			{
				Playback.GetState(Playback.Clip).Time = RestoreTime;
			}
		}
	}

	/// <summary>Checks AnimationPlayback's lookups by name and clip, and that a parent's Awake can play and restore time before the child states exist.</summary>
	public sealed class AnimationPlaybackApiSemanticsTests
	{
		[Test]
		public void IndexerReturnsNullForUnknownAndEmptyNames()
		{
			AnimationClip clip = CreateClip();
			var root = new GameObject("Playback");
			try
			{
				AnimationPlayback playback = root.AddComponent<AnimationPlayback>();
				playback.AddClip(clip, "Shake");
				playback.Clip = clip;
				Assert.IsNotNull(playback["Shake"]);
				Assert.IsNull(playback[""]);
				Assert.IsNull(playback["Missing"]);
				Assert.IsNotNull(playback.DefaultState);
				Assert.AreSame(playback["Shake"], playback.DefaultState);
			}
			finally
			{
				Object.DestroyImmediate(root);
				Object.DestroyImmediate(clip);
			}
		}

		[Test]
		public void GetStateDoesNotMatchAnotherClipWithTheSameAssetName()
		{
			AnimationClip clip = CreateClip();
			var root = new GameObject("Playback");
			var other = new AnimationClip { name = clip.name };
			try
			{
				AnimationPlayback playback = root.AddComponent<AnimationPlayback>();
				playback.AddClip(clip, "Shake");
				playback.Clip = clip;
				LogAssert.Expect(LogType.Error, new Regex("no state for clip"));
				Assert.IsNull(playback.GetState(other));
			}
			finally
			{
				Object.DestroyImmediate(root);
				Object.DestroyImmediate(clip);
				Object.DestroyImmediate(other);
			}
		}


		[UnityTest]
		public IEnumerator ParentAwakeCanPlayBeforeChildStatesExist()
		{
			AnimationClip clip = CreateClip();
			var root = new GameObject("Parent");
			root.SetActive(false);
			var child = new GameObject("Child");
			child.transform.SetParent(root.transform);
			AnimationPlayback playback = child.AddComponent<AnimationPlayback>();
			SetSerialized(playback, clip, "Move");
			ApiEarlyPlaybackProbe probe = root.AddComponent<ApiEarlyPlaybackProbe>();
			probe.Playback = playback;
			probe.ClipName = "Move";
			root.SetActive(true);
			Assert.IsTrue(playback.IsPlayingClip("Move"));
			PlaybackState state = playback.GetState(clip);
			float before = state.Time;
			for (int i = 0; i < 5; i++)
			{
				yield return null;
			}
			Assert.Greater(state.Time, before);
			Object.Destroy(root);
			Object.Destroy(clip);
		}

		[UnityTest]
		public IEnumerator ParentAwakeCanRestoreTimeBeforeChildStatesExist()
		{
			AnimationClip clip = CreateClip();
			var root = new GameObject("Parent");
			root.SetActive(false);
			var child = new GameObject("Child");
			child.transform.SetParent(root.transform);
			AnimationPlayback playback = child.AddComponent<AnimationPlayback>();
			SetSerialized(playback, clip, "Move");
			ApiEarlyPlaybackProbe probe = root.AddComponent<ApiEarlyPlaybackProbe>();
			probe.Playback = playback;
			probe.ClipName = "Move";
			probe.RestoreTime = 0.4f;
			root.SetActive(true);
			PlaybackState state = playback.GetState(clip);
			Assert.AreEqual(0.4f, state.Time, 1e-4f);
			float before = state.Time;
			for (int i = 0; i < 5; i++)
			{
				yield return null;
			}
			Assert.Greater(state.Time, before);
			Object.Destroy(root);
			Object.Destroy(clip);
		}

		private static AnimationClip CreateClip()
		{
			var clip = new AnimationClip { legacy = false };
			clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 1f));
			return clip;
		}

		private static void SetSerialized(AnimationPlayback playback, AnimationClip clip, string name)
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
