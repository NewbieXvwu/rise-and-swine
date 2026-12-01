#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AnimationPlaybackParityFixTests
{
	private const float Delta = 1f / 60f;

	private sealed class Receiver : MonoBehaviour
	{
		public readonly List<string> Events = new List<string>();

		public void Receive(AnimationEvent evt)
		{
			Events.Add(evt.stringParameter + "@" + evt.time.ToString("R", CultureInfo.InvariantCulture));
		}

		public void ReceiveInt(int value)
		{
			Events.Add("int:" + value);
		}

		public void Parameterless()
		{
			Events.Add("parameterless");
		}
	}

	private sealed class Rig
	{
		public GameObject Root;
		public Animation Legacy;
		public AnimationPlayback Playback;
		public Receiver Receiver;

		public bool Playing => Legacy ? Legacy.isPlaying : Playback.IsPlayingClip("clip");

		public float Time => Legacy ? Legacy["clip"].time : Playback["clip"].Time;

		public bool Enabled => Legacy ? Legacy["clip"].enabled : Playback["clip"].Enabled;

		public float X => Root.transform.localPosition.x;
	}

	private static AnimationClip Clip(string name, bool legacy, WrapMode wrap, float length, float from, float to)
	{
		var clip = new AnimationClip { name = name, legacy = legacy, wrapMode = wrap };
		clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, from, length, to));
		return clip;
	}

	private static Rig MakeRig(bool legacy, params AnimationClip[] clips)
	{
		var root = new GameObject(legacy ? "legacy" : "modern");
		var rig = new Rig { Root = root, Receiver = root.AddComponent<Receiver>() };
		if (legacy)
		{
			rig.Legacy = root.AddComponent<Animation>();
			foreach (AnimationClip clip in clips)
			{
				rig.Legacy.AddClip(clip, clip.name);
			}
			rig.Legacy.clip = clips[0];
		}
		else
		{
			rig.Playback = root.AddComponent<AnimationPlayback>();
			foreach (AnimationClip clip in clips)
			{
				rig.Playback.AddClip(clip, clip.name);
			}
			rig.Playback.Clip = clips[0];
		}
		return rig;
	}

	private static void Destroy(Rig rig)
	{
		if (rig.Root)
		{
			UnityEngine.Object.DestroyImmediate(rig.Root);
		}
	}

	private static void Play(Rig rig)
	{
		if (rig.Legacy)
		{
			rig.Legacy.Play("clip");
		}
		else
		{
			rig.Playback.Play("clip");
		}
	}

	[UnityTest]
	public IEnumerator OnceCompletionIsDeltaGated()
	{
		Time.captureDeltaTime = Delta;
		AnimationClip modernClip = Clip("clip", false, WrapMode.Once, 1f, 0f, 10f);
		Rig modern = MakeRig(false, modernClip);
		Play(modern);
		yield return null;
		Action<float> tick = Tick(modern.Playback);
		PlaybackState state = modern.Playback["clip"];
		state.Time = 1.10f;
		tick(0.08f);
		Assert.IsFalse(state.Enabled, "crossing the end completes once");
		Assert.AreEqual(10f, modern.X, 1e-4f, "crossing the end keeps the exact end pose");

		AnimationClip zeroClip = Clip("clip", false, WrapMode.Once, 1f, 0f, 10f);
		Rig zero = MakeRig(false, zeroClip);
		Play(zero);
		yield return null;
		Action<float> zeroTick = Tick(zero.Playback);
		PlaybackState zeroState = zero.Playback["clip"];
		zeroState.Time = 0.9999f;
		for (int i = 0; i < 5; i++)
		{
			zeroTick(0f);
		}
		Assert.IsTrue(zeroState.Enabled, "paused below the end must not complete");
		Assert.Less(zero.X, 10f, "paused below the end keeps a pre-end pose");
		Destroy(modern);
		Destroy(zero);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator PlayDoesNotSampleAndDeactivateMatches()
	{
		Time.captureDeltaTime = Delta;
		Rig legacy = MakeRig(true, Clip("clip", true, WrapMode.Once, 1f, 5f, 10f));
		Rig modern = MakeRig(false, Clip("clip", false, WrapMode.Once, 1f, 5f, 10f));
		Play(legacy);
		Play(modern);
		Assert.AreEqual(0f, legacy.X, 1e-5f, "legacy Play must not sample synchronously");
		Assert.AreEqual(legacy.X, modern.X, 1e-5f, "adapter Play must not sample synchronously");
		yield return null;
		Assert.AreEqual(legacy.X, modern.X, 1e-4f, "first animation phase");
		Destroy(legacy);
		Destroy(modern);

		legacy = MakeRig(true, Clip("clip", true, WrapMode.Once, 1f, 5f, 10f));
		modern = MakeRig(false, Clip("clip", false, WrapMode.Once, 1f, 5f, 10f));
		Play(legacy);
		Play(modern);
		legacy.Root.SetActive(false);
		modern.Root.SetActive(false);
		for (int i = 0; i < 3; i++) yield return null;
		legacy.Root.SetActive(true);
		modern.Root.SetActive(true);
		for (int i = 0; i < 4; i++)
		{
			yield return null;
			Assert.AreEqual(legacy.Playing, modern.Playing, "re-enabled playing frame " + i);
			Assert.AreEqual(legacy.Enabled, modern.Enabled, "re-enabled state frame " + i);
			Assert.AreEqual(legacy.Time, modern.Time, 1e-3f, "re-enabled time frame " + i);
			Assert.AreEqual(legacy.X, modern.X, 1e-3f, "re-enabled pose frame " + i);
		}
		Destroy(legacy);
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator ReverseEventsDescendInTime()
	{
		Time.captureDeltaTime = Delta;
		Time.maximumDeltaTime = 10f;
		AnimationClip legacyClip = Clip("clip", true, WrapMode.Loop, 1f, 0f, 10f);
		AnimationClip modernClip = Clip("clip", false, WrapMode.Loop, 1f, 0f, 10f);
		foreach (AnimationClip clip in new[] { legacyClip, modernClip })
		{
			clip.AddEvent(new AnimationEvent { time = 0.2f, functionName = "Receive", stringParameter = "a" });
			clip.AddEvent(new AnimationEvent { time = 0.5f, functionName = "Receive", stringParameter = "b" });
			clip.AddEvent(new AnimationEvent { time = 0.8f, functionName = "Receive", stringParameter = "c" });
		}
		Rig legacy = MakeRig(true, legacyClip);
		Rig modern = MakeRig(false, modernClip);
		Play(legacy);
		Play(modern);
		for (int i = 0; i < 2; i++) yield return null;
		Time.captureDeltaTime = 0.7f;
		yield return null;
		legacy.Legacy["clip"].time = 0.9f;
		legacy.Legacy["clip"].speed = -1f;
		modern.Playback["clip"].Time = 0.9f;
		modern.Playback["clip"].Speed = -1f;
		legacy.Receiver.Events.Clear();
		modern.Receiver.Events.Clear();
		yield return null;
		Assert.AreEqual("c@0.8,b@0.5,a@0.2", string.Join(",", legacy.Receiver.Events), "legacy reverse order");
		Assert.AreEqual(string.Join(",", legacy.Receiver.Events), string.Join(",", modern.Receiver.Events), "adapter reverse order");
		Destroy(legacy);
		Destroy(modern);
		Time.captureDeltaTime = 0f;
		Time.maximumDeltaTime = 1f / 3f;
	}

	[UnityTest]
	public IEnumerator UnsupportedEventParametersLogTheReceiver()
	{
		Time.captureDeltaTime = Delta;
		AnimationClip clip = Clip("clip", false, WrapMode.Once, 1f, 0f, 10f);
		clip.AddEvent(new AnimationEvent { time = 0.5f, functionName = "ReceiveInt", intParameter = 7 });
		Rig modern = MakeRig(false, clip);
		Play(modern);
		LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("ReceiveInt.*parameters.*cannot pass"));
		for (int i = 0; i < 40; i++) yield return null;
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	[Test]
	public void MaterialIsReusedNotOwnedWhenItAlreadyExists()
	{
		var go = new GameObject("material");
		var renderer = go.AddComponent<MeshRenderer>();
		Material source = new Material(Shader.Find("Sprites/Default"));
		renderer.sharedMaterial = source;
		AnimationClip legacyClip = MaterialClip("mat", true);
		AnimationClip modernClip = MaterialClip("mat", false);
		AnimationPlayback playback = go.AddComponent<AnimationPlayback>();
		playback.AddClip(modernClip, "mat");
		playback.Clip = modernClip;
		SetCurves(playback, "mat", "", "_Color.a", AnimationCurve.Linear(0f, 1f, 1f, 0f));

		Animation animation = go.AddComponent<Animation>();
		animation.AddClip(legacyClip, "mat");
		animation.clip = legacyClip;
		animation.Play("mat");
		animation["mat"].time = 0.5f;
		animation.Sample();
		float legacyAlpha = renderer.material.color.a;
		Material cached = renderer.material;

		PlaybackState state = playback["mat"];
		state.Enabled = true;
		state.Time = 0.5f;
		state.Weight = 1f;
		playback.Sample();
		Assert.AreEqual(legacyAlpha, cached.color.a, 1e-4f, "adapter material alpha");
		Assert.IsTrue(ReferenceEquals(renderer.material, cached), "adapter must reuse the existing material instance");
		UnityEngine.Object.DestroyImmediate(go);
		Assert.IsTrue(cached, "a material created before the adapter must not be destroyed by it");
		UnityEngine.Object.DestroyImmediate(cached);
		UnityEngine.Object.DestroyImmediate(source);
	}

	[Test]
	public void RendererEnabledAndSubclassMaterialCurvesApply()
	{
		var legacyObject = new GameObject("legacy-renderer");
		var legacyRenderer = legacyObject.AddComponent<MeshRenderer>();
		legacyRenderer.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
		var legacyClip = RendererClip("renderer", true);
		Animation animation = legacyObject.AddComponent<Animation>();
		animation.AddClip(legacyClip, "renderer");
		animation.clip = legacyClip;
		animation.Play("renderer");
		animation["renderer"].time = 0.5f;
		animation.Sample();
		float legacyGreen = legacyRenderer.material.color.g;
		animation["renderer"].time = 1f;
		animation.Sample();

		var modernObject = new GameObject("modern-renderer");
		var modernRenderer = modernObject.AddComponent<MeshRenderer>();
		modernRenderer.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
		var modernClip = RendererClip("renderer", false);
		AnimationPlayback playback = modernObject.AddComponent<AnimationPlayback>();
		playback.AddClip(modernClip, "renderer");
		playback.Clip = modernClip;
		SetCurves(playback, "renderer", "", "m_Enabled", AnimationCurve.Linear(0f, 1f, 1f, 0f));
		SetCurves(playback, "renderer", "", "_Color.g", AnimationCurve.Linear(0f, 1f, 1f, 0f));
		PlaybackState state = playback["renderer"];
		state.Enabled = true;
		state.Weight = 1f;
		state.Time = 0.5f;
		playback.Sample();
		float modernGreen = modernRenderer.material.color.g;
		state.Time = 1f;
		playback.Sample();
		Assert.AreEqual(legacyRenderer.enabled, modernRenderer.enabled, "renderer enabled");
		Assert.AreEqual(legacyGreen, modernGreen, 1e-4f, "subclass material curve");
		UnityEngine.Object.DestroyImmediate(legacyObject);
		UnityEngine.Object.DestroyImmediate(modernObject);
	}

	[Test]
	public void SteadyStateDoesNotAllocate()
	{
		AnimationClip clip = Clip("clip", false, WrapMode.Loop, 1f, 0f, 10f);
		GameObject go = new GameObject("alloc");
		AnimationPlayback playback = go.AddComponent<AnimationPlayback>();
		playback.AddClip(clip, "clip");
		playback.Clip = clip;
		playback.Play("clip");
		MethodInfo tick = typeof(AnimationPlayback).GetMethod("TickFromPlayerLoop", BindingFlags.Instance | BindingFlags.NonPublic);
		var action = (Action<float>)tick.CreateDelegate(typeof(Action<float>), playback);
		for (int i = 0; i < 10; i++) action(Delta);
		long before = GC.GetAllocatedBytesForCurrentThread();
		for (int i = 0; i < 300; i++) action(Delta);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
		Assert.Less(allocated, 512, "steady state allocated " + allocated + " bytes");
		UnityEngine.Object.DestroyImmediate(go);
	}

	private static AnimationClip RendererClip(string name, bool legacy)
	{
		var clip = new AnimationClip { name = name, legacy = legacy, wrapMode = WrapMode.Once };
		AnimationUtility.SetEditorCurve(clip, new EditorCurveBinding { path = "", type = typeof(MeshRenderer), propertyName = "m_Enabled" },
			AnimationCurve.Linear(0f, 1f, 1f, 0f));
		AnimationUtility.SetEditorCurve(clip, new EditorCurveBinding { path = "", type = typeof(Material), propertyName = "_Color.g" },
			AnimationCurve.Linear(0f, 1f, 1f, 0f));
		return clip;
	}

	private static Action<float> Tick(AnimationPlayback playback)
	{
		MethodInfo tick = typeof(AnimationPlayback).GetMethod("TickFromPlayerLoop", BindingFlags.Instance | BindingFlags.NonPublic);
		return (Action<float>)tick.CreateDelegate(typeof(Action<float>), playback);
	}

	private static AnimationClip MaterialClip(string name, bool legacy)
	{
		var clip = new AnimationClip { name = name, legacy = legacy, wrapMode = WrapMode.Once };
		AnimationUtility.SetEditorCurve(clip, new EditorCurveBinding { path = "", type = typeof(Material), propertyName = "_Color.a" },
			AnimationCurve.Linear(0f, 1f, 1f, 0f));
		return clip;
	}

	private static void SetCurves(AnimationPlayback playback, string clip, string path, string property, AnimationCurve curve)
	{
		using (var serialized = new SerializedObject(playback))
		{
			SerializedProperty curves = serialized.FindProperty("m_MaterialCurves");
			int index = curves.arraySize;
			curves.arraySize = index + 1;
			SerializedProperty entry = curves.GetArrayElementAtIndex(index);
			entry.FindPropertyRelative("clip").stringValue = clip;
			entry.FindPropertyRelative("path").stringValue = path;
			entry.FindPropertyRelative("property").stringValue = property;
			entry.FindPropertyRelative("curve").animationCurveValue = curve;
			serialized.ApplyModifiedPropertiesWithoutUndo();
		}
	}
}
#endif
