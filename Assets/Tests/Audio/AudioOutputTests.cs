using System;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

// The test assembly cannot reference Assembly-CSharp, so the layer is reached
// by reflection. These tests pin the silent clock that the replay exercises.
public sealed class AudioOutputTests
{
	private const string AudioOutputTypeName = "AudioOutput, Assembly-CSharp";
	private static readonly Type AudioOutputType = Type.GetType(AudioOutputTypeName, throwOnError: true);
	private GameObject m_gameObject;
	private bool m_previousSilentMode;

	[SetUp]
	public void SetUp()
	{
		m_previousSilentMode = (bool)AudioOutputType
			.GetProperty("SilentMode", BindingFlags.Public | BindingFlags.Static).GetValue(null);
		SetSilentMode(true);
		m_gameObject = new GameObject("AudioOutputTests");
	}

	[TearDown]
	public void TearDown()
	{
		if (m_gameObject != null)
		{
			UnityEngine.Object.DestroyImmediate(m_gameObject);
		}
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
	public void SilentClockKeepsALoopPlaying()
	{
		AudioSource source = CreateSource(0.05f, loop: true);
		Invoke("Play", source);
		Thread.Sleep(120);
		Assert.That(InvokeBool("IsPlaying", source), Is.True);
		Assert.That(InvokeFloat("GetTime", source), Is.InRange(0f, 0.05f));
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
	public void SilentModeLeavesListenerVolumeAlone()
	{
		float previous = AudioListener.volume;
		try
		{
			AudioListener.volume = 0.5f;
			Invoke("SetListenerVolume", 0f);
			Assert.That(AudioListener.volume, Is.EqualTo(0.5f).Within(0.0001f));
		}
		finally
		{
			AudioListener.volume = previous;
		}
	}

	private AudioSource CreateSource(float length, bool loop)
	{
		AudioSource source = m_gameObject.AddComponent<AudioSource>();
		source.clip = AudioClip.Create("silent-test", Mathf.Max(1, Mathf.RoundToInt(length * 44100f)), 1, 44100, false);
		source.loop = loop;
		return source;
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
		foreach (MethodInfo method in AudioOutputType.GetMethods(BindingFlags.Public | BindingFlags.Static))
		{
			if (method.Name == name && method.GetParameters().Length == arguments.Length)
			{
				return method;
			}
		}
		Assert.Fail("Missing AudioOutput." + name);
		return null;
	}
}
