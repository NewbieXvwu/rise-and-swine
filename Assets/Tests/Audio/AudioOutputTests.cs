using System;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// The test assembly cannot reference Assembly-CSharp, so the layer is reached
// by reflection. These tests pin the silent clock that the replay exercises.
public sealed class AudioOutputTests
{
	private const string AudioOutputTypeName = "RiseAndSwine.Audio.AudioOutput, Assembly-CSharp";
	private const string ShortClipPath = "Assets/BundledAssets/audio_collection.unity3d/pressurebutton_release.ogg";
	private const string LongClipPath = "Assets/BundledAssets/audio_collection.unity3d/goldenpig_hit_01.ogg";
	private static readonly Type AudioOutputType = Type.GetType(AudioOutputTypeName, throwOnError: true);
	private GameObject m_gameObject;
	private bool m_previousSilentMode;

	[SetUp]
	public void SetUp()
	{
		m_previousSilentMode = (bool)AudioOutputType
			.GetProperty("SilentMode", BindingFlags.Public | BindingFlags.Static).GetValue(null);
		SetSilentMode(true);
		Invoke("SetListenerPause", false);
		Invoke("SetListenerVolume", 1f);
		m_gameObject = new GameObject("AudioOutputTests");
	}

	[TearDown]
	public void TearDown()
	{
		if (m_gameObject != null)
		{
			UnityEngine.Object.DestroyImmediate(m_gameObject);
		}
		Invoke("SetListenerPause", false);
		SetSilentMode(m_previousSilentMode);
	}

	[Test]
	public void SilentClockStopsAtTheClipLength()
	{
		AudioSource source = CreateSource(0.1f, loop: false);
		Invoke("Play", source);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);

		Invoke("SetTime", source, 0.1f);
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0f).Within(0.0001f));
	}

	[Test]
	public void SilentClockResetsTimeAfterTheClipEndsBeforeIsPlayingIsRead()
	{
		AudioSource source = CreateSource(0.05f, loop: false);
		Invoke("Play", source);
		Thread.Sleep(200);

		float time = InvokeFloat("GetTime", source);
		Assert.That(time, Is.LessThanOrEqualTo(source.clip.length));
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0f).Within(0.0001f));
	}

	[Test]
	public void PlayWithNoClipDoesNotStart()
	{
		AudioSource source = m_gameObject.AddComponent<AudioSource>();
		Invoke("Play", source);
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0f).Within(0.0001f));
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

	[Test]
	public void ListenerPauseKeepsAScheduledDelay()
	{
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("PlayScheduled", source, AudioSettings.dspTime + 0.4);
		Invoke("SetListenerPause", true);
		Thread.Sleep(100);
		Invoke("SetListenerPause", false);
		Thread.Sleep(100);
		Assert.That(InvokeFloat("GetTime", source), Is.LessThan(0.05f));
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
		Thread.Sleep(120);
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
		Thread.Sleep(60);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(paused).Within(0.0001f));
		Assert.That(InvokeBool("IsPlaying", source), Is.False);

		Invoke("Play", source);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
		Assert.That(InvokeFloat("GetTime", source), Is.GreaterThanOrEqualTo(paused));
	}

	[Test]
	public void SilentClockRebasesWhenPitchChanges()
	{
		Assume.That(AudioSettings.outputSampleRate, Is.GreaterThan(0), "native AudioSource.pitch needs Unity audio");
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("Play", source);
		Thread.Sleep(80);
		Invoke("Tick");
		source.pitch = 2f;
		Invoke("Tick");
		Thread.Sleep(80);
		Invoke("Tick");
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0.24f).Within(0.06f));
	}

	[Test]
	public void SilentClockFreezesAtPitchZero()
	{
		Assume.That(AudioSettings.outputSampleRate, Is.GreaterThan(0), "native AudioSource.pitch needs Unity audio");
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("Play", source);
		Invoke("SetTime", source, 0.2f);
		source.pitch = 0f;
		Invoke("Tick");
		Thread.Sleep(80);
		Invoke("Tick");
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0.2f).Within(0.02f));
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
		Thread.Sleep(200);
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
		Thread.Sleep(100);
		Invoke("Tick");
		Assert.That(InvokeFloat("GetTime", source), Is.GreaterThan(0f));
	}

	[Test]
	public void ListenerPauseFreezesAndResumesEveryClock()
	{
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("Play", source);
		Invoke("SetTime", source, 0.2f);
		Invoke("SetListenerPause", true);
		Thread.Sleep(80);
		Invoke("Tick");
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0.2f).Within(0.02f));
		Assert.That(InvokeBool("IsPlaying", source), Is.True);

		Invoke("SetListenerPause", false);
		Thread.Sleep(80);
		Invoke("Tick");
		Assert.That(InvokeFloat("GetTime", source), Is.GreaterThan(0.2f));
	}

	[Test]
	public void DisabledSourceStopsAndDoesNotResume()
	{
		AudioSource source = CreateSource(1f, loop: false);
		Invoke("Play", source);
		source.enabled = false;
		Assert.That(InvokeBool("IsPlaying", source), Is.False);
		Assert.That(InvokeFloat("GetTime", source), Is.EqualTo(0f).Within(0.0001f));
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
		Assert.That(InvokeFloat("GetListenerVolume"), Is.EqualTo(0.5f).Within(0.0001f));
		Invoke("SetListenerVolume", 0f);
		Assert.That(InvokeFloat("GetListenerVolume"), Is.EqualTo(0f).Within(0.0001f));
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
