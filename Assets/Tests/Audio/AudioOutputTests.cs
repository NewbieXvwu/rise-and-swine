using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>Checks AudioOutput's silent clock.</summary>
// The test assembly cannot reference Assembly-CSharp, so the layer is reached
// by reflection. These tests pin the silent clock that the replay exercises.
//
// The tests move the replay's clock (ReplayFixture.RealTime) with Advance
// instead of sleeping on the real-time one. Thread.Sleep only bounds the
// time the process is awake: during a run of system sleeps (2026-12-08) a
// test that NUnit timed at 0.36 s saw Time.realtimeSinceStartup move far
// enough to play a 1 s clip to its end.
public sealed class AudioOutputTests
{
	private const string AudioOutputTypeName = "RiseAndSwine.Audio.AudioOutput, Assembly-CSharp";
	private const string ReplayFixtureTypeName = "RiseAndSwine.Replay.ReplayFixture, Assembly-CSharp";
	// Any start will do; the replay starts its clock at 1000 s or later.
	private const double ClockStart = 1000.0;
	// The clock is exact; this only absorbs float rounding.
	private const float Tolerance = 0.0001f;
	private const string ShortClipPath = "Assets/BundledAssets/audio_collection.unity3d/pressurebutton_release.ogg";
	private const string LongClipPath = "Assets/BundledAssets/audio_collection.unity3d/goldenpig_hit_01.ogg";
	private static readonly Type AudioOutputType = Type.GetType(AudioOutputTypeName, throwOnError: true);
	private static readonly PropertyInfo s_realTimeProperty = Type.GetType(ReplayFixtureTypeName, throwOnError: true)
		.GetProperty("RealTime", BindingFlags.NonPublic | BindingFlags.Static);
	private GameObject m_gameObject;
	private bool m_previousSilentMode;
	private object m_previousRealTime;
	private double m_now;

	[SetUp]
	public void SetUp()
	{
		Assert.That(s_realTimeProperty, Is.Not.Null, "ReplayFixture.RealTime, the clock these tests drive, was not found");
		m_previousSilentMode = (bool)AudioOutputType
			.GetProperty("SilentMode", BindingFlags.Public | BindingFlags.Static).GetValue(null);
		m_previousRealTime = s_realTimeProperty.GetValue(null);
		m_now = ClockStart;
		s_realTimeProperty.SetValue(null, m_now);
		SetSilentMode(true);
		Invoke("SetListenerPause", false);
		Invoke("SetListenerVolume", 1f);
		m_gameObject = new GameObject("AudioOutputTests");
	}

	[TearDown]
	public void TearDown()
	{
		try
		{
			if (m_gameObject != null)
			{
				UnityEngine.Object.DestroyImmediate(m_gameObject);
			}
			Invoke("SetListenerPause", false);
			SetSilentMode(m_previousSilentMode);
		}
		finally
		{
			s_realTimeProperty.SetValue(null, m_previousRealTime);
		}
	}

	[Test]
	public void SilentClockStopsAtTheClipLength()
	{
		AudioSource source = CreateSource(0.1f, loop: false);
		Invoke("Play", source);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);

		Invoke("SetTime", source, 0.1f);
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0f).Within(Tolerance));
	}

	[Test]
	public void SilentClockResetsTimeAfterTheClipEndsBeforeIsPlayingIsRead()
	{
		AudioSource source = CreateSource(0.05f, loop: false);
		Invoke("Play", source);
		Advance(0.2);

		float time = InvokeFloat("GetTime", source);
		Assert.That(time, Is.LessThanOrEqualTo(source.clip.length));
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0f).Within(Tolerance));
	}

	[Test]
	public void PlayWithNoClipDoesNotStart()
	{
		AudioSource source = m_gameObject.AddComponent<AudioSource>();
		Invoke("Play", source);
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0f).Within(Tolerance));
	}

	[Test]
	public void PlayingAgainRestartsFromTheBeginning()
	{
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("Play", source);
		Invoke("SetTime", source, 0.4f);
		Invoke("Play", source);
		Assert.That(InvokeFloat("GetTime", source), Is.LessThan(0.05f));
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
	}

	// PlayDelayed, not PlayScheduled: a scheduled time is converted with
	// AudioSettings.dspTime, which runs in real time when Unity audio is on.
	// Both keep a pending delay through a listener pause the same way.
	[Test]
	public void ListenerPauseKeepsAScheduledDelay()
	{
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("PlayDelayed", source, 0.15f);
		Invoke("SetListenerPause", true);
		Advance(0.1);
		Invoke("SetListenerPause", false);
		Advance(0.1);
		// Had the paused 0.1 s counted, the clip would be 0.05 s in.
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0f).Within(Tolerance));
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
		Advance(0.1);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0.05f).Within(Tolerance));
	}

	[Test]
	public void PauseAndUnPauseResumeAOneShotOnly()
	{
		AudioSource source = m_gameObject.AddComponent<AudioSource>();
		Invoke("PlayOneShot", source, CreateClip(0.5f), 1f);
		Invoke("Pause", source);
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
		Invoke("UnPause", source);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
		Invoke("Stop", source);
	}

	[Test]
	public void PlayOnAwakeStopsNativePlaybackAndKeepsItsTime()
	{
		Assume.That(AudioSettings.outputSampleRate, Is.GreaterThan(0), "native playback needs Unity audio");
		AudioSource source = CreateSource(1f, loop: false);
		source.playOnAwake = true;
		source.Play();
		source.time = 0.3f;
		Invoke("PlayOnAwake", source);
		Assert.That(source.isPlaying, Is.False);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0.3f).Within(0.08f));
	}

	[Test]
	public void SilentClockKeepsALoopPlaying()
	{
		AudioSource source = CreateSource(0.05f, loop: true);
		Invoke("Play", source);
		Advance(0.12);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
		Assert.That(InvokeFloat("GetTime", source), Is.InRange(0f, source.clip.length));
	}

	[Test]
	public void SilentClockFreezesWhilePaused()
	{
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("Play", source);
		Invoke("SetTime", source, 0.25f);
		Invoke("Pause", source);
		float paused = InvokeFloat("GetTime", source);
		Advance(0.06);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(paused).Within(Tolerance));
		Assert.That(InvokeBool("IsPlaying", source), Is.False);

		Invoke("Play", source);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
		Assert.That(InvokeFloat("GetTime", source), Is.GreaterThanOrEqualTo(paused));
	}

	[Test]
	public void SilentClockRebasesWhenPitchChanges()
	{
		AudioSource source = CreateSource(1f, loop: false);
		AssumePitchIsKept(source, 2f);
		source.pitch = 1f;
		Invoke("Play", source);
		Advance(0.08);
		Invoke("Tick");
		source.pitch = 2f;
		Invoke("Tick");
		Advance(0.08);
		Invoke("Tick");
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0.24f).Within(Tolerance));
	}

	[Test]
	public void SilentClockFreezesAtPitchZero()
	{
		AudioSource source = CreateSource(1f, loop: false);
		AssumePitchIsKept(source, 0f);
		source.pitch = 1f;
		Invoke("Play", source);
		Invoke("SetTime", source, 0.2f);
		source.pitch = 0f;
		Invoke("Tick");
		Advance(0.08);
		Invoke("Tick");
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0.2f).Within(Tolerance));
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
	}

	[Test]
	public void NegativePitchIsClampedByUnity()
	{
		AudioSource source = CreateSource(1f, loop: true);
		source.pitch = -1f;
		Assert.That(source.pitch, Is.EqualTo(1f), "Unity 6.7 clamps a negative AudioSource.pitch to 1");
	}

	[Test]
	public void OneShotKeepsIsPlayingUntilItEnds()
	{
		AudioSource source = CreateSource(1f, loop: false);
		AudioClip clip = CreateClip(0.05f);
		Invoke("PlayOneShot", source, clip, 1f);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
		Advance(0.2);
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
	}

	[Test]
	public void OneShotOutlivesTheMainClipBeingRemoved()
	{
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("Play", source);
		Invoke("PlayOneShot", source, CreateClip(0.5f), 1f);
		source.clip = null;
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
		Invoke("Stop", source);
	}

	[Test]
	public void ScheduledPlaybackUpdatesTheClock()
	{
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("PlayScheduled", source, AudioSettings.dspTime + 0.05);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
		Advance(0.1);
		Invoke("Tick");
		Assert.That(InvokeFloat("GetTime", source), Is.GreaterThan(0f));
	}

	[Test]
	public void ListenerPauseFreezesAndResumesEveryClock()
	{
		const double Step = 0.08;
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("Play", source);
		Invoke("SetTime", source, 0.2f);
		Invoke("SetListenerPause", true);
		Advance(Step);
		Invoke("Tick");
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0.2f).Within(Tolerance));
		Assert.That(InvokeBool("IsPlaying", source), Is.True);

		// Only the step after the unpause counts, not the paused one.
		Invoke("SetListenerPause", false);
		Advance(Step);
		Invoke("Tick");
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0.2f + (float)Step).Within(Tolerance));
	}

	[Test]
	public void DisabledSourceStopsAndDoesNotResume()
	{
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("Play", source);
		source.enabled = false;
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0f).Within(Tolerance));
		source.enabled = true;
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
	}

	[Test]
	public void PlayOnAwakeStartsTheSilentClock()
	{
		AudioSource source = CreateSource(1f, loop: false);
		source.playOnAwake = true;
		Invoke("PlayOnAwake", source);
		Assert.That(source.playOnAwake, Is.False);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
	}

	[Test]
	public void SilentModeKeepsListenerVolume()
	{
		Invoke("SetListenerVolume", 0.5f);
		Assert.That(InvokeFloat("GetListenerVolume"), Is.EqualTo(0.5f).Within(Tolerance));
		Invoke("SetListenerVolume", 0f);
		Assert.That(InvokeFloat("GetListenerVolume"), Is.EqualTo(0f).Within(Tolerance));
	}

	// The silent clock reads the source's pitch, which is Unity's: skip, not
	// fail, where Unity does not keep the value (it is only known to with
	// Unity audio on; the local check turns it off).
	private static void AssumePitchIsKept(AudioSource source, float pitch)
	{
		source.pitch = pitch;
		Assume.That(source.pitch, Is.EqualTo(pitch), "this Unity does not keep AudioSource.pitch");
	}

	private void Advance(double seconds)
	{
		m_now += seconds;
		s_realTimeProperty.SetValue(null, m_now);
	}

	private AudioSource CreateSource(float length, bool loop)
	{
		AudioSource source = m_gameObject.AddComponent<AudioSource>();
		source.clip = CreateClip(length);
		source.loop = loop;
		return source;
	}

	private static AudioClip CreateClip(float length)
	{
		string path = length <= 0.2f ? ShortClipPath : LongClipPath;
		AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
		Assert.That(clip, Is.Not.Null, "Missing audio fixture " + path);
		return clip;
	}

	private static void SetSilentMode(bool silent)
	{
		AudioOutputType.GetProperty("SilentMode", BindingFlags.Public | BindingFlags.Static).SetValue(null, silent);
	}

	private static void Invoke(string name, params object[] arguments)
	{
		Method(name, arguments).Invoke(null, arguments);
	}

	private static bool InvokeBool(string name, params object[] arguments)
	{
		return (bool)Method(name, arguments).Invoke(null, arguments);
	}

	private static float InvokeFloat(string name, params object[] arguments)
	{
		return (float)Method(name, arguments).Invoke(null, arguments);
	}

	private static MethodInfo Method(string name, object[] arguments)
	{
		// Literal names, not GetMethods(): RenameMembers treats a loop over a
		// type it cannot resolve as a dynamic lookup, which would block every
		// member rename in the project. Each name is a string constant here.
		MethodInfo method = name switch
		{
			"GetListenerVolume" => AudioOutputType.GetMethod("GetListenerVolume", BindingFlags.Public | BindingFlags.Static),
			"GetTime" => AudioOutputType.GetMethod("GetTime", BindingFlags.Public | BindingFlags.Static),
			"IsPlaying" => AudioOutputType.GetMethod("IsPlaying", BindingFlags.Public | BindingFlags.Static),
			"Pause" => AudioOutputType.GetMethod("Pause", BindingFlags.Public | BindingFlags.Static),
			"Play" => AudioOutputType.GetMethod("Play", BindingFlags.Public | BindingFlags.Static),
			"PlayDelayed" => AudioOutputType.GetMethod("PlayDelayed", BindingFlags.Public | BindingFlags.Static),
			"PlayOnAwake" => AudioOutputType.GetMethod("PlayOnAwake", BindingFlags.Public | BindingFlags.Static),
			"PlayOneShot" => AudioOutputType.GetMethod("PlayOneShot", BindingFlags.Public | BindingFlags.Static),
			"PlayScheduled" => AudioOutputType.GetMethod("PlayScheduled", BindingFlags.Public | BindingFlags.Static),
			"SetListenerPause" => AudioOutputType.GetMethod("SetListenerPause", BindingFlags.Public | BindingFlags.Static),
			"SetListenerVolume" => AudioOutputType.GetMethod("SetListenerVolume", BindingFlags.Public | BindingFlags.Static),
			"SetTime" => AudioOutputType.GetMethod("SetTime", BindingFlags.Public | BindingFlags.Static),
			"Stop" => AudioOutputType.GetMethod("Stop", BindingFlags.Public | BindingFlags.Static),
			"Tick" => AudioOutputType.GetMethod("Tick", BindingFlags.Public | BindingFlags.Static),
			"UnPause" => AudioOutputType.GetMethod("UnPause", BindingFlags.Public | BindingFlags.Static),
			_ => null
		};
		Assert.That(method, Is.Not.Null, "Missing AudioOutput." + name);
		Assert.That(method.GetParameters().Length, Is.EqualTo(arguments.Length), "Wrong parameter count for AudioOutput." + name);
		return method;
	}
}
