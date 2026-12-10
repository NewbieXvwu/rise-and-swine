#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>Asks for a playback state from its own Awake, before the playback has woken.</summary>
public sealed class GetStateFirstProbe : MonoBehaviour
{
	public AnimationPlayback Playback;
	public AnimationClip Clip;
	public PlaybackState State;

	private void Awake()
	{
		State = Playback.GetState(Clip);
	}
}

/// <summary>Checks the legacy Animation calls the game makes against AnimationPlayback: manual enable and sample, cross-fades, AddClip and calls on inactive objects.</summary>
public sealed class LegacyAnimationPlaybackParityTests
{
	// Clip "B" moves x from 2 to SecondClipEndX, apart from clip "A"'s range.
	private const float SecondClipEndX = 3f;

	private const float CrossFadeSeconds = 0.2f;

	// Float noise only.
	private const float Tolerance = 1e-4f;

	[Test]
	public void ManualEnableAndSampleMatchLegacy()
	{
		AnimationClip legacyClip = MakeClip("A", 0f, 1f);
		AnimationClip modernClip = MakeClip("A", 0f, 1f);
		modernClip.legacy = false;
		var legacyObject = new GameObject("Legacy");
		var modernObject = new GameObject("Modern");
		try
		{
			Animation legacy = legacyObject.AddComponent<Animation>();
			legacy.AddClip(legacyClip, "A");
			legacy.clip = legacyClip;
			AnimationPlayback modern = modernObject.AddComponent<AnimationPlayback>();
			modern.AddClip(modernClip, "A");
			modern.Clip = modernClip;

			legacy["A"].enabled = true;
			legacy.Sample();
			modern["A"].Enabled = true;
			modern.Sample();
			Assert.AreEqual(legacy["A"].weight, modern["A"].Weight, Tolerance, "a: fresh enable weight");
			Assert.AreEqual(legacyObject.transform.localPosition.x, modernObject.transform.localPosition.x, Tolerance, "a: fresh enable pose");

			legacy["A"].weight = 0f;
			legacy["A"].enabled = true;
			legacy.Sample();
			modern["A"].Weight = 0f;
			modern["A"].Enabled = true;
			modern.Sample();
			Assert.AreEqual(legacy["A"].weight, modern["A"].Weight, Tolerance, "b: explicit zero weight");
			Assert.AreEqual(legacyObject.transform.localPosition.x, modernObject.transform.localPosition.x, Tolerance, "b: explicit zero pose");

			legacy["A"].weight = 1f;
			legacy["A"].enabled = true;
			legacy.Play("A");
			modern["A"].Weight = 1f;
			modern["A"].Enabled = true;
			modern.Play("A");
			Assert.AreEqual(legacy["A"].weight, modern["A"].Weight, Tolerance, "c: Play weight");
			Assert.AreEqual(legacy.isPlaying, modern.IsPlaying, "c: playing");
		}
		finally
		{
			Object.DestroyImmediate(legacyObject);
			Object.DestroyImmediate(modernObject);
			Object.DestroyImmediate(legacyClip);
			Object.DestroyImmediate(modernClip);
		}
	}

	[Test]
	public void CrossFadeFromManualStateMatchesLegacy()
	{
		AnimationClip legacyA = MakeClip("A", 0f, 1f);
		AnimationClip modernA = MakeClip("A", 0f, 1f);
		modernA.legacy = false;
		AnimationClip legacyB = MakeClip("B", 2f, SecondClipEndX);
		AnimationClip modernB = MakeClip("B", 2f, SecondClipEndX);
		modernB.legacy = false;
		var legacyObject = new GameObject("Legacy");
		var modernObject = new GameObject("Modern");
		try
		{
			Animation legacy = legacyObject.AddComponent<Animation>();
			legacy.AddClip(legacyA, "A");
			legacy.AddClip(legacyB, "B");
			legacy.clip = legacyA;
			AnimationPlayback modern = modernObject.AddComponent<AnimationPlayback>();
			modern.AddClip(modernA, "A");
			modern.AddClip(modernB, "B");
			modern.Clip = modernA;
			legacy["A"].enabled = true;
			legacy["A"].weight = 1f;
			legacy["B"].weight = 1f;
			modern["A"].Enabled = true;
			modern["A"].Weight = 1f;
			modern["B"].Weight = 1f;
			legacy.CrossFade("B", CrossFadeSeconds);
			modern.CrossFade("B", CrossFadeSeconds);
			Assert.AreEqual(legacy["A"].weight, modern["A"].Weight, Tolerance, "d: source weight");
			Assert.AreEqual(legacy["B"].weight, modern["B"].Weight, Tolerance, "d: target weight");
		}
		finally
		{
			Object.DestroyImmediate(legacyObject);
			Object.DestroyImmediate(modernObject);
			Object.DestroyImmediate(legacyA);
			Object.DestroyImmediate(modernA);
			Object.DestroyImmediate(legacyB);
			Object.DestroyImmediate(modernB);
		}
	}

	[Test]
	public void AddClipReplacementKeepsDefaultReferenceAndPlayResolvesIt()
	{
		AnimationClip legacyA = MakeClip("A", 0f, 1f);
		AnimationClip modernA = MakeClip("A", 0f, 1f);
		modernA.legacy = false;
		AnimationClip legacyB = MakeClip("B", 2f, SecondClipEndX);
		AnimationClip modernB = MakeClip("B", 2f, SecondClipEndX);
		modernB.legacy = false;
		var legacyObject = new GameObject("Legacy");
		var modernObject = new GameObject("Modern");
		try
		{
			Animation legacy = legacyObject.AddComponent<Animation>();
			legacy.AddClip(legacyA, "A");
			legacy.clip = legacyA;
			AnimationPlayback modern = modernObject.AddComponent<AnimationPlayback>();
			modern.AddClip(modernA, "A");
			modern.Clip = modernA;
			legacy.AddClip(legacyB, "A");
			bool legacyPlay = legacy.Play();
			modern.AddClip(modernB, "A");
			LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("default clip.*not in m_Clips"));
			bool modernPlay = modern.Play();
			Assert.AreEqual(legacyPlay, modernPlay, "e: Play return");
			Assert.AreEqual(legacy.clip.name, modern.Clip.name, "default clip reference stays consistent");
			Assert.AreEqual(legacy["A"].clip.name, modern["A"].Clip.name, "replacement state clip");
			Assert.AreEqual(legacy.isPlaying, modern.IsPlaying, "replacement playing");
		}
		finally
		{
			Object.DestroyImmediate(legacyObject);
			Object.DestroyImmediate(modernObject);
			Object.DestroyImmediate(legacyA);
			Object.DestroyImmediate(modernA);
			Object.DestroyImmediate(legacyB);
			Object.DestroyImmediate(modernB);
		}
	}

	[UnityTest]
	public IEnumerator InactiveCallsMatchLegacyAndCreateNoGraph()
	{
		AnimationClip legacyClip = MakeClip("A", 0f, 1f);
		AnimationClip modernClip = MakeClip("A", 0f, 1f);
		modernClip.legacy = false;
		var legacyObject = new GameObject("Legacy");
		var modernObject = new GameObject("Modern");
		legacyObject.SetActive(false);
		modernObject.SetActive(false);
		try
		{
			Animation legacy = legacyObject.AddComponent<Animation>();
			legacy.AddClip(legacyClip, "A");
			legacy.clip = legacyClip;
			AnimationPlayback modern = modernObject.AddComponent<AnimationPlayback>();
			modern.AddClip(modernClip, "A");
			modern.Clip = modernClip;
			bool legacyPlayed = legacy.Play("A");
			bool modernPlayed = modern.Play("A");
			legacy["A"].enabled = true;
			legacy["A"].time = 0.5f;
			legacy.Sample();
			modern["A"].Enabled = true;
			modern["A"].Time = 0.5f;
			modern.Sample();
			Assert.AreEqual(legacyPlayed, modernPlayed, "f: Play result");
			Assert.AreEqual(legacy["A"] != null, modern["A"] != null, "f: indexer state");
			Assert.IsNull(modernObject.GetComponent<Animator>(), "f: inactive playback must not create an Animator or graph");
			Assert.AreEqual(legacyObject.transform.localPosition.x, modernObject.transform.localPosition.x, Tolerance, "f: inactive pose");
			yield return null;
		}
		finally
		{
			Object.DestroyImmediate(legacyObject);
			Object.DestroyImmediate(modernObject);
			Object.DestroyImmediate(legacyClip);
			Object.DestroyImmediate(modernClip);
		}
	}

	[UnityTest]
	public IEnumerator GetStateFirstAccessBeforeChildAwakeKeepsOneState()
	{
		AnimationClip clip = MakeClip("A", 0f, 1f);
		clip.legacy = false;
		var root = new GameObject("Parent");
		root.SetActive(false);
		var child = new GameObject("Child");
		child.transform.SetParent(root.transform);
		AnimationPlayback playback = child.AddComponent<AnimationPlayback>();
		SetSerialized(playback, clip);
		GetStateFirstProbe probe = root.AddComponent<GetStateFirstProbe>();
		probe.Playback = playback;
		probe.Clip = clip;
		root.SetActive(true);
		Assert.IsNotNull(probe.State, "GetState first access");
		Assert.AreSame(probe.State, playback.GetState(clip));
		FieldInfo states = typeof(AnimationPlayback).GetField("m_States", BindingFlags.Instance | BindingFlags.NonPublic);
		var list = (System.Collections.IList)states.GetValue(playback);
		Assert.AreEqual(1, list.Count, "GetState must not duplicate or rebuild states");
		Object.Destroy(root);
		Object.Destroy(clip);
		yield return null;
	}

	private static AnimationClip MakeClip(string name, float from, float to)
	{
		var clip = new AnimationClip { name = name, legacy = true };
		clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, from, 1f, to));
		return clip;
	}

	private static void SetSerialized(AnimationPlayback playback, AnimationClip clip)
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
			names.GetArrayElementAtIndex(0).stringValue = "A";
			wraps.GetArrayElementAtIndex(0).intValue = 0;
			serialized.FindProperty("m_PlayAutomatically").boolValue = false;
			serialized.ApplyModifiedPropertiesWithoutUndo();
		}
	}
}
#endif
