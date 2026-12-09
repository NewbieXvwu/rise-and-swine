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

/// <summary>Checks the AnimationPlayback fixes against the legacy Animation: once wrapping, Play without sampling, reverse events.</summary>
public sealed class AnimationPlaybackParityFixTests
{
	private const float Delta = 1f / 60f;

	private sealed class Receiver : MonoBehaviour
	{
		public readonly List<string> Events = new List<string>();

		public GameObject DisableTarget;

		public void DisablePlayback()
		{
			Events.Add("disable");
			if (DisableTarget) DisableTarget.SetActive(false);
		}

		public void Second()
		{
			Events.Add("second");
		}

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
	public IEnumerator OnceCrossingMatchesLegacy()
	{
		Time.captureDeltaTime = 0f;
		Time.maximumDeltaTime = 10f;
		AnimationClip legacyClip = Clip("clip", true, WrapMode.Once, 1f, 0f, 10f);
		AnimationClip modernClip = Clip("clip", false, WrapMode.Once, 1f, 0f, 10f);
		legacyClip.AddEvent(new AnimationEvent { time = 1f, functionName = "Parameterless" });
		modernClip.AddEvent(new AnimationEvent { time = 1f, functionName = "Parameterless" });
		Rig legacy = MakeRig(true, legacyClip);
		Rig modern = MakeRig(false, modernClip);
		Time.captureDeltaTime = 0.2f;
		Play(legacy);
		Play(modern);
		yield return null;
		legacy.Legacy["clip"].time = 0.9f;
		modern.Playback["clip"].Time = 0.9f;
		legacy.Legacy.Sample();
		modern.Playback.Sample();
		legacy.Receiver.Events.Clear();
		modern.Receiver.Events.Clear();
		yield return null;
		Assert.IsFalse(legacy.Enabled, "legacy crossing completes");
		Assert.AreEqual(legacy.Enabled, modern.Enabled, "crossing enabled");
		Assert.AreEqual(legacy.X, modern.X, 1e-4f, "crossing end pose");
		Assert.AreEqual(legacy.Receiver.Events.Count, modern.Receiver.Events.Count, "crossing event count");

		Time.captureDeltaTime = 0f;
		float oldScale = Time.timeScale;
		Time.timeScale = 0f;
		Rig pausedLegacy = MakeRig(true, Clip("clip", true, WrapMode.Once, 1f, 0f, 10f));
		Rig pausedModern = MakeRig(false, Clip("clip", false, WrapMode.Once, 1f, 0f, 10f));
		Play(pausedLegacy);
		Play(pausedModern);
		yield return null;
		yield return null;
		pausedLegacy.Legacy["clip"].time = 0.9999f;
		pausedModern.Playback["clip"].Time = 0.9999f;
		pausedLegacy.Legacy.Sample();
		pausedModern.Playback.Sample();
		for (int i = 0; i < 5; i++)
		{
			yield return null;
		}
		Assert.IsTrue(pausedLegacy.Enabled, "legacy paused below the end stays active");
		Assert.AreEqual(pausedLegacy.Enabled, pausedModern.Enabled, "paused below the end enabled");
		Assert.AreEqual(pausedLegacy.X, pausedModern.X, 1e-4f, "paused below the end pose");
		Destroy(legacy);
		Destroy(modern);
		Destroy(pausedLegacy);
		Destroy(pausedModern);
		Time.timeScale = oldScale;
		Time.captureDeltaTime = 0f;
		Time.maximumDeltaTime = 1f / 3f;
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
	public IEnumerator DisabledPlaybackStartsWhenEnabled()
	{
		Time.captureDeltaTime = Delta;
		AnimationClip clip = Clip("clip", false, WrapMode.Loop, 1f, 0f, 10f);
		var go = new GameObject("enable");
		try
		{
			AnimationPlayback playback = go.AddComponent<AnimationPlayback>();
			playback.enabled = false;
			playback.Clip = clip;
			playback.PlayAutomatically = true;
			playback.enabled = true;
			for (int i = 0; i < 3; i++) yield return null;
			Assert.IsTrue(playback.IsPlayingClip("clip"), "enabling the component must start autoplay like legacy");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(go);
			Time.captureDeltaTime = 0f;
		}
	}

	[UnityTest]
	public IEnumerator DisablingDuringDispatchStopsLaterEvents()
	{
		Time.captureDeltaTime = Delta;
		AnimationClip legacyClip = Clip("clip", true, WrapMode.Once, 1f, 0f, 10f);
		AnimationClip modernClip = Clip("clip", false, WrapMode.Once, 1f, 0f, 10f);
		foreach (AnimationClip clip in new[] { legacyClip, modernClip })
		{
			clip.AddEvent(new AnimationEvent { time = 0.205f, functionName = "DisablePlayback" });
			clip.AddEvent(new AnimationEvent { time = 0.206f, functionName = "Second" });
		}
		Rig legacy = MakeRig(true, legacyClip);
		Rig modern = MakeRig(false, modernClip);
		legacy.Receiver.DisableTarget = legacy.Root;
		modern.Receiver.DisableTarget = modern.Root;
		Play(legacy);
		Play(modern);
		for (int i = 0; i < 30; i++) yield return null;
		Assert.AreEqual("disable", string.Join(",", legacy.Receiver.Events), "legacy stops after disabling");
		Assert.AreEqual(string.Join(",", legacy.Receiver.Events), string.Join(",", modern.Receiver.Events), "adapter stops after disabling");
		Destroy(legacy);
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator IdleOnceReRegistersWhenEnabledAgain()
	{
		Time.captureDeltaTime = Delta;
		AnimationClip clip = Clip("clip", false, WrapMode.Once, 0.1f, 0f, 10f);
		Rig modern = MakeRig(false, clip);
		Play(modern);
		for (int i = 0; i < 15; i++) yield return null;
		PlaybackState state = modern.Playback["clip"];
		Assert.IsFalse(state.Enabled, "the once clip completed");
		state.Time = 0f;
		state.Weight = 1f;
		state.Enabled = true;
		float before = state.Time;
		for (int i = 0; i < 5; i++) yield return null;
		Assert.IsTrue(state.Enabled, "re-enabled state is active");
		Assert.Greater(state.Time, before, "re-enabled state advances again");
		Destroy(modern);
		Time.captureDeltaTime = 0f;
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
	public void MaterialInstancesMatchLegacy()
	{
		Material legacySource = new Material(Shader.Find("Sprites/Default"));
		var legacyObject = new GameObject("legacy-material");
		var legacyRenderer = legacyObject.AddComponent<MeshRenderer>();
		legacyRenderer.sharedMaterial = legacySource;
		AnimationClip legacyClip = MaterialClip("mat", true);
		Animation animation = legacyObject.AddComponent<Animation>();
		animation.AddClip(legacyClip, "mat");
		animation.clip = legacyClip;
		animation.Play("mat");
		animation["mat"].time = 0.5f;
		animation.Sample();
		Assert.AreEqual(1f, legacySource.color.a, 1e-5f, "legacy must not mutate the shared asset");
		Assert.IsFalse(ReferenceEquals(legacyRenderer.sharedMaterial, legacySource), "legacy must instantiate a material");
		Assert.AreEqual(0.5f, legacyRenderer.sharedMaterial.color.a, 1e-4f, "legacy material alpha");
		var legacyBlock = new MaterialPropertyBlock();
		legacyRenderer.GetPropertyBlock(legacyBlock);
		Assert.IsTrue(legacyBlock.isEmpty, "legacy leaves the property block empty");

		Material modernSource = new Material(Shader.Find("Sprites/Default"));
		var modernObject = new GameObject("modern-material");
		var modernRenderer = modernObject.AddComponent<MeshRenderer>();
		modernRenderer.sharedMaterial = modernSource;
		AnimationClip modernClip = MaterialClip("mat", false);
		AnimationPlayback playback = modernObject.AddComponent<AnimationPlayback>();
		playback.AddClip(modernClip, "mat");
		playback.Clip = modernClip;
		SetCurves(playback, "mat", "", "_Color.a", AnimationCurve.Linear(0f, 1f, 1f, 0f));
		PlaybackState state = playback["mat"];
		state.Enabled = true;
		state.Time = 0.5f;
		state.Weight = 1f;
		playback.Sample();
		Assert.AreEqual(1f, modernSource.color.a, 1e-5f, "adapter must not mutate the shared asset");
		Assert.IsFalse(ReferenceEquals(modernRenderer.sharedMaterial, modernSource), "adapter must instantiate a material");
		Assert.AreEqual(0.5f, modernRenderer.sharedMaterial.color.a, 1e-4f, "adapter material alpha");
		var modernBlock = new MaterialPropertyBlock();
		modernRenderer.GetPropertyBlock(modernBlock);
		Assert.IsTrue(modernBlock.isEmpty, "adapter leaves the property block empty");
		Material instance = modernRenderer.sharedMaterial;
		UnityEngine.Object.DestroyImmediate(modernObject);
		Assert.IsTrue(instance, "the adapter must not destroy the material instance; Unity owns it");
		UnityEngine.Object.DestroyImmediate(legacyObject);
		UnityEngine.Object.DestroyImmediate(instance);
		UnityEngine.Object.DestroyImmediate(legacySource);
		UnityEngine.Object.DestroyImmediate(modernSource);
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

		var modernObject = new GameObject("modern-renderer");
		var modernRenderer = modernObject.AddComponent<MeshRenderer>();
		modernRenderer.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
		var modernClip = RendererClip("renderer", false);
		AnimationPlayback playback = modernObject.AddComponent<AnimationPlayback>();
		playback.AddClip(modernClip, "renderer");
		playback.Clip = modernClip;
		SetCurves(playback, "renderer", "", "m_Enabled", new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1.99f, 1f), new Keyframe(2f, 0f), new Keyframe(2.25f, 0f), new Keyframe(2.26f, 1f)));
		SetCurves(playback, "renderer", "", "_Color.g", AnimationCurve.Linear(0f, 1f, 2.5f, 0f));
		PlaybackState state = playback["renderer"];
		state.Enabled = true;
		state.Weight = 1f;
		state.Time = 0.5f;
		playback.Sample();
		float modernGreen = modernRenderer.material.color.g;
		Assert.AreEqual(legacyGreen, modernGreen, 1e-4f, "subclass material curve");
		foreach (float time in new[] { 1.99f, 2f, 2.26f })
		{
			animation["renderer"].time = time;
			animation.Sample();
			state.Time = time;
			playback.Sample();
			Assert.AreEqual(legacyRenderer.enabled, modernRenderer.enabled, "renderer enabled at " + time);
		}
		UnityEngine.Object.DestroyImmediate(legacyObject);
		UnityEngine.Object.DestroyImmediate(modernObject);
	}

	[UnityTest]
	public IEnumerator SteadyStateDoesNotAllocate()
	{
		Time.captureDeltaTime = Delta;
		AnimationClip clip = Clip("clip", false, WrapMode.Loop, 1f, 0f, 10f);
		var roots = new List<GameObject>();
		for (int i = 0; i < 3; i++)
		{
			var go = new GameObject("alloc" + i);
			roots.Add(go);
			AnimationPlayback playback = go.AddComponent<AnimationPlayback>();
			playback.AddClip(clip, "clip");
			playback.Clip = clip;
			playback.Play("clip");
		}
		try
		{
			for (int i = 0; i < 4; i++) yield return null;
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 120; i++) yield return null;
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
			Assert.Less(allocated, 512, "steady state allocated " + allocated + " bytes");
		}
		finally
		{
			foreach (GameObject root in roots)
			{
				if (root) UnityEngine.Object.DestroyImmediate(root);
			}
			Time.captureDeltaTime = 0f;
		}
	}

	private static AnimationClip RendererClip(string name, bool legacy)
	{
		var clip = new AnimationClip { name = name, legacy = legacy, wrapMode = WrapMode.Once };
		AnimationUtility.SetEditorCurve(clip, new EditorCurveBinding { path = "", type = typeof(MeshRenderer), propertyName = "m_Enabled" },
			new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1.99f, 1f), new Keyframe(2f, 0f), new Keyframe(2.25f, 0f), new Keyframe(2.26f, 1f)));
		AnimationUtility.SetEditorCurve(clip, new EditorCurveBinding { path = "", type = typeof(Material), propertyName = "_Color.g" },
			AnimationCurve.Linear(0f, 1f, 2.5f, 0f));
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
