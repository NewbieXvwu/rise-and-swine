using System.Runtime.CompilerServices;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// The one place where game code asks for sound. Real mode forwards to Unity.
// Silent mode keeps the same observable playback state without starting the
// audio device: a stand-in clock per source answers isPlaying/time/timeSamples
// from the clip length, pitch, loop flag and pause/stop calls. AudioSource
// volumes, clips, pitch and the active-sound lists stay real so Bird and the
// AudioManager bookkeeping see exactly what they saw before.
public static class AudioOutput
{
#if UNITY_EDITOR
	private const string SilentModeKey = "RiseAndSwine.SilentAudioMode";
	private static bool s_silentMode = SessionState.GetBool(SilentModeKey, Application.isBatchMode);

	public static bool SilentMode
	{
		get
		{
			return s_silentMode;
		}
		set
		{
			s_silentMode = value;
			SessionState.SetBool(SilentModeKey, value);
		}
	}
#else
	public static bool SilentMode { get; set; }
#endif

	public static void Play(AudioSource source)
	{
		if (source == null)
		{
			return;
		}
		if (!SilentMode)
		{
			source.Play();
			return;
		}
		Playback playback = GetPlayback(source);
		playback.Playing = true;
		playback.Paused = false;
		playback.StartedAt = Now;
	}

	public static void Stop(AudioSource source)
	{
		if (source == null)
		{
			return;
		}
		if (!SilentMode)
		{
			source.Stop();
			return;
		}
		Playback playback = GetPlayback(source);
		playback.Playing = false;
		playback.Paused = false;
		playback.Offset = 0f;
	}

	public static void Pause(AudioSource source)
	{
		if (source == null)
		{
			return;
		}
		if (!SilentMode)
		{
			source.Pause();
			return;
		}
		Playback playback = GetPlayback(source);
		if (!playback.Playing)
		{
			return;
		}
		playback.Offset = (float)Position(source, playback);
		playback.Playing = false;
		playback.Paused = true;
	}

	public static void UnPause(AudioSource source)
	{
		if (source == null)
		{
			return;
		}
		if (!SilentMode)
		{
			source.UnPause();
			return;
		}
		Playback playback = GetPlayback(source);
		if (!playback.Paused)
		{
			return;
		}
		playback.StartedAt = Now;
		playback.Playing = true;
		playback.Paused = false;
	}

	public static bool IsPlaying(AudioSource source)
	{
		if (source == null)
		{
			return false;
		}
		if (!SilentMode)
		{
			return source.isPlaying;
		}
		Playback playback = GetPlayback(source);
		if (!playback.Playing)
		{
			return false;
		}
		float length = Length(source);
		if (length <= 0f)
		{
			playback.Playing = false;
			return false;
		}
		if (source.loop)
		{
			return true;
		}
		if (Position(source, playback) >= length)
		{
			playback.Offset = 0f;
			playback.Playing = false;
			return false;
		}
		return true;
	}

	public static float GetTime(AudioSource source)
	{
		if (source == null)
		{
			return 0f;
		}
		if (!SilentMode)
		{
			return source.time;
		}
		Playback playback = GetPlayback(source);
		if (!playback.Playing && !playback.Paused)
		{
			return playback.Offset;
		}
		return (float)Position(source, playback);
	}

	public static void SetTime(AudioSource source, float time)
	{
		if (source == null)
		{
			return;
		}
		if (!SilentMode)
		{
			source.time = time;
			return;
		}
		Playback playback = GetPlayback(source);
		playback.Offset = Mathf.Max(0f, time);
		if (playback.Playing)
		{
			playback.StartedAt = Now;
		}
	}

	public static int GetTimeSamples(AudioSource source)
	{
		if (source == null)
		{
			return 0;
		}
		if (!SilentMode)
		{
			return source.timeSamples;
		}
		AudioClip clip = source.clip;
		return clip == null ? 0 : Mathf.RoundToInt(GetTime(source) * clip.frequency);
	}

	public static void SetTimeSamples(AudioSource source, int timeSamples)
	{
		if (source == null)
		{
			return;
		}
		if (!SilentMode)
		{
			source.timeSamples = timeSamples;
			return;
		}
		AudioClip clip = source.clip;
		SetTime(source, clip == null || clip.frequency <= 0 ? 0f : (float)timeSamples / clip.frequency);
	}

	public static void PlayOneShot(AudioSource source, AudioClip clip, float volumeScale = 1f)
	{
		if (source == null || clip == null)
		{
			return;
		}
		if (!SilentMode)
		{
			source.PlayOneShot(clip, volumeScale);
		}
	}

	public static void PlayDelayed(AudioSource source, float delay)
	{
		if (source == null)
		{
			return;
		}
		if (!SilentMode)
		{
			source.PlayDelayed(delay);
			return;
		}
		Playback playback = GetPlayback(source);
		playback.Playing = true;
		playback.Paused = false;
		playback.Offset = 0f;
		playback.StartedAt = Now + delay;
	}

	public static void PlayScheduled(AudioSource source, double time)
	{
		if (source == null)
		{
			return;
		}
		if (!SilentMode)
		{
			source.PlayScheduled(time);
		}
	}

	public static void PlayClipAtPoint(AudioClip clip, Vector3 position)
	{
		if (!SilentMode && clip != null)
		{
			AudioSource.PlayClipAtPoint(clip, position);
		}
	}

	public static void SetListenerVolume(float volume)
	{
		if (!SilentMode)
		{
			AudioListener.volume = volume;
		}
	}

	public static void SetListenerPause(bool paused)
	{
		if (!SilentMode)
		{
			AudioListener.pause = paused;
		}
	}

	private static double Now
	{
		get
		{
			return Time.realtimeSinceStartupAsDouble;
		}
	}

	private static float Length(AudioSource source)
	{
		return source.clip == null ? 0f : source.clip.length;
	}

	private static double Rate(AudioSource source)
	{
		float pitch = source.pitch;
		return pitch == 0f ? 0.0001 : Mathf.Abs(pitch);
	}

	private static double Position(AudioSource source, Playback playback)
	{
		if (!playback.Playing)
		{
			return playback.Offset;
		}
		double elapsed = Now - playback.StartedAt;
		if (elapsed < 0.0)
		{
			elapsed = 0.0;
		}
		double position = playback.Offset + elapsed * Rate(source);
		float length = Length(source);
		if (source.loop && length > 0f)
		{
			position %= length;
		}
		return position;
	}

	private static Playback GetPlayback(AudioSource source)
	{
		return s_playback.GetValue(source, _ => new Playback());
	}

	private static readonly ConditionalWeakTable<AudioSource, Playback> s_playback =
		new ConditionalWeakTable<AudioSource, Playback>();

	private sealed class Playback
	{
		public bool Playing;
		public bool Paused;
		public double StartedAt;
		public float Offset;
	}
}
