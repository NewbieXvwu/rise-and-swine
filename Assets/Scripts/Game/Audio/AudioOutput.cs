using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RiseAndSwine.Core;
using RiseAndSwine.Replay;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace RiseAndSwine.Audio
{
	/// <summary>Where game code asks for sound.</summary>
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
				if (value)
				{
					SilentAudioWatcher.EnsureInstalled();
				}
			}
		}
#else
		private static bool s_silentMode;

		public static bool SilentMode
		{
			get
			{
				return s_silentMode;
			}
			set
			{
				s_silentMode = value;
				if (value)
				{
					SilentAudioWatcher.EnsureInstalled();
				}
			}
		}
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
			if (!source.isActiveAndEnabled)
			{
				Clear(source);
				return;
			}
			if (source.clip == null || source.clip.length <= 0f)
			{
				Clear(source);
				return;
			}
			Playback playback = GetPlayback(source);
			if (playback.Playing)
			{
				playback.Offset = 0f;
				playback.RemainingDelay = 0.0;
			}
			playback.Playing = true;
			playback.Paused = false;
			playback.StartedAt = playback.RemainingDelay > 0.0 ? Now + playback.RemainingDelay : Now;
			playback.RemainingDelay = 0.0;
			playback.Pitch = source.pitch;
			ResumeOneShots(playback);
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
			Clear(source);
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
			if (!source.isActiveAndEnabled)
			{
				Clear(source);
				return;
			}
			Playback playback = GetPlayback(source);
			if (playback.Playing)
			{
				if (playback.StartedAt > Now)
				{
					playback.RemainingDelay = playback.StartedAt - Now;
					playback.StartedAt = Now;
				}
				else
				{
					playback.Offset = (float)Position(source, playback);
				}
				playback.Playing = false;
				playback.Paused = true;
			}
			foreach (OneShot shot in playback.OneShots)
			{
				if (shot.Playing)
				{
					shot.Offset = (float)ShotPosition(shot);
					shot.Playing = false;
					shot.Paused = true;
				}
			}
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
			bool oneShotPaused = playback.OneShots.Exists(shot => shot.Paused);
			if (!playback.Paused && !oneShotPaused)
			{
				return;
			}
			if (playback.Paused)
			{
				playback.StartedAt = playback.RemainingDelay > 0.0 ? Now + playback.RemainingDelay : Now;
				playback.RemainingDelay = 0.0;
				playback.Pitch = source.pitch;
				playback.Playing = true;
				playback.Paused = false;
			}
			ResumeOneShots(playback);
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
			if (!source.isActiveAndEnabled)
			{
				Clear(source);
				return false;
			}
			Playback playback = GetPlayback(source);
			if (playback.Playing)
			{
				if (source.clip == null || source.clip.length <= 0f)
				{
					// Only the main clip is gone; one-shots already playing on the
					// source keep playing, as they do on a real AudioSource.
					playback.Playing = false;
					playback.Paused = false;
					playback.Offset = 0f;
				}
				else
				{
					Position(source, playback);
				}
			}
			bool oneShot = HasActiveOneShot(playback);
			return playback.Playing || oneShot;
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
			if (!source.isActiveAndEnabled)
			{
				Clear(source);
				return 0f;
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
			if (!source.isActiveAndEnabled)
			{
				Clear(source);
				return;
			}
			Playback playback = GetPlayback(source);
			playback.Offset = Mathf.Max(0f, time);
			playback.Pitch = source.pitch;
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

		// Called once per frame by SilentAudioWatcher so pitch changes and clip
		// ends are observed even when no game code reads the source.
		public static void Tick()
		{
			if (!SilentMode || s_listenerPaused)
			{
				return;
			}
			foreach (Playback playback in AllPlaybacks())
			{
				AudioSource source = playback.Source;
				if (source == null)
				{
					continue;
				}
				if (!source.isActiveAndEnabled)
				{
					Clear(source);
					continue;
				}
				Position(source, playback);
				HasActiveOneShot(playback);
			}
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
				return;
			}
			if (!source.isActiveAndEnabled)
			{
				Clear(source);
				return;
			}
			if (clip.length <= 0f)
			{
				return;
			}
			GetPlayback(source).OneShots.Add(new OneShot
			{
				Playing = true,
				StartedAt = Now,
				Length = clip.length,
				Pitch = source.pitch
			});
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
			if (!source.isActiveAndEnabled)
			{
				Clear(source);
				return;
			}
			if (source.clip == null || source.clip.length <= 0f)
			{
				Clear(source);
				return;
			}
			Playback playback = GetPlayback(source);
			playback.Playing = true;
			playback.Paused = false;
			playback.Offset = 0f;
			playback.RemainingDelay = 0.0;
			playback.StartedAt = Now + delay;
			playback.Pitch = source.pitch;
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
				return;
			}
			if (!source.isActiveAndEnabled)
			{
				Clear(source);
				return;
			}
			if (source.clip == null || source.clip.length <= 0f)
			{
				Clear(source);
				return;
			}
			Playback playback = GetPlayback(source);
			playback.Playing = true;
			playback.Paused = false;
			playback.Offset = 0f;
			playback.RemainingDelay = 0.0;
			playback.StartedAt = Now + Math.Max(0.0, time - AudioSettings.dspTime);
			playback.Pitch = source.pitch;
		}

		public static void PlayClipAtPoint(AudioClip clip, Vector3 position)
		{
			if (!SilentMode && clip != null)
			{
				AudioSource.PlayClipAtPoint(clip, position);
			}
		}

		// A play-on-awake source was already started natively before we can call
		// Play(). Stop it and hand its state to the stand-in clock. The watcher and
		// AudioManager call this only in silent mode.
		public static void PlayOnAwake(AudioSource source)
		{
			if (!SilentMode || source == null || !source.isActiveAndEnabled || !source.playOnAwake)
			{
				return;
			}
			bool nativePlaying = source.isPlaying;
			float nativeTime = nativePlaying ? source.time : 0f;
			source.playOnAwake = false;
			GetPlayback(source).TookOverPlayOnAwake = true;
			source.Stop();
			if (source.clip == null)
			{
				Clear(source);
				return;
			}
			Play(source);
			if (nativePlaying && nativeTime > 0f)
			{
				SetTime(source, nativeTime);
			}
		}

		// Whether PlayOnAwake handed this source to the stand-in clock, clearing
		// its playOnAwake: the level source check (LevelSceneSnapshot) compares
		// the flag as it was.
		internal static bool TookOverPlayOnAwake(AudioSource source)
		{
			return s_playback.TryGetValue(source, out Playback playback) && playback.TookOverPlayOnAwake;
		}

		public static float GetListenerVolume()
		{
			return SilentMode ? s_listenerVolume : AudioListener.volume;
		}

		public static void SetListenerVolume(float volume)
		{
			s_listenerVolume = volume;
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
				return;
			}
			if (s_listenerPaused == paused)
			{
				return;
			}
			if (paused)
			{
				foreach (Playback playback in AllPlaybacks())
				{
					AudioSource source = playback.Source;
					if (source == null || !source.isActiveAndEnabled)
					{
						continue;
					}
					if (playback.Playing)
					{
						if (playback.StartedAt > Now)
						{
							playback.RemainingDelay = playback.StartedAt - Now;
							playback.StartedAt = Now;
						}
						else
						{
							playback.Offset = (float)Position(source, playback);
							playback.StartedAt = Now;
						}
					}
					foreach (OneShot shot in playback.OneShots)
					{
						if (shot.Playing)
						{
							shot.Offset = (float)ShotPosition(shot);
							shot.StartedAt = Now;
						}
					}
				}
				s_listenerPaused = true;
				return;
			}
			s_listenerPaused = false;
			foreach (Playback playback in AllPlaybacks())
			{
				AudioSource source = playback.Source;
				if (source == null || !source.isActiveAndEnabled)
				{
					continue;
				}
				if (playback.Playing)
				{
					playback.StartedAt = Now + playback.RemainingDelay;
					playback.RemainingDelay = 0.0;
				}
				foreach (OneShot shot in playback.OneShots)
				{
					if (shot.Playing)
					{
						shot.StartedAt = Now;
					}
				}
			}
		}

		// Without a domain reload, put back what the type initializer set. The
		// SessionState read in s_silentMode's initializer must not run before
		// the game first uses audio, so the reset is registered once the type
		// is initialized instead of run from a reset method of this class.
		static AudioOutput()
		{
			StaticState.ResetOnPlay(() =>
			{
				s_listenerPaused = false;
				s_listenerVolume = 1f;
				s_playback.Clear();
				s_allPlaybacks.Clear();
			});
		}

		private static bool s_listenerPaused;

		// Unity returns 1 from AudioListener.volume when audio is disabled. Keep
		// the value ourselves so game code that reads it sees the real-mode value.
		private static float s_listenerVolume = 1f;

		private static double Now
		{
			get
			{
				return ReplayFixture.RealTime ?? Time.realtimeSinceStartupAsDouble;
			}
		}

		private static float Length(AudioSource source)
		{
			return source.clip == null ? 0f : source.clip.length;
		}

		private static double Position(AudioSource source, Playback playback)
		{
			if (!playback.Playing)
			{
				return playback.Offset;
			}
			if (s_listenerPaused)
			{
				return playback.Offset;
			}
			double now = Now;
			double elapsed = now - playback.StartedAt;
			if (elapsed < 0.0)
			{
				return playback.Offset;
			}
			float pitch = source.pitch;
			playback.Offset += (float)(elapsed * playback.Pitch);
			playback.StartedAt = now;
			playback.Pitch = pitch;
			double position = playback.Offset;
			float length = Length(source);
			if (source.loop && length > 0f)
			{
				position %= length;
				if (position < 0.0)
				{
					position += length;
				}
			}
			else if (length > 0f)
			{
				if (position >= length || (pitch < 0f && position <= 0.0))
				{
					playback.Offset = 0f;
					playback.Playing = false;
					return 0.0;
				}
			}
			return position;
		}

		private static bool HasActiveOneShot(Playback playback)
		{
			for (int i = 0; i < playback.OneShots.Count; i++)
			{
				OneShot shot = playback.OneShots[i];
				if (!shot.Playing)
				{
					continue;
				}
				if (s_listenerPaused)
				{
					return true;
				}
				if (shot.Length <= 0f || ShotPosition(shot) >= shot.Length)
				{
					shot.Playing = false;
					continue;
				}
				return true;
			}
			return false;
		}

		private static double ShotPosition(OneShot shot)
		{
			if (s_listenerPaused)
			{
				return shot.Offset;
			}
			double elapsed = Now - shot.StartedAt;
			if (elapsed < 0.0)
			{
				elapsed = 0.0;
			}
			return shot.Offset + elapsed * Mathf.Abs(shot.Pitch);
		}

		private static void ResumeOneShots(Playback playback)
		{
			foreach (OneShot shot in playback.OneShots)
			{
				if (shot.Paused)
				{
					shot.StartedAt = Now;
					shot.Playing = true;
					shot.Paused = false;
				}
			}
		}

		private static void Clear(AudioSource source)
		{
			Playback playback = GetPlayback(source);
			playback.Playing = false;
			playback.Paused = false;
			playback.Offset = 0f;
			playback.OneShots.Clear();
		}

		private static Playback GetPlayback(AudioSource source)
		{
			Playback playback;
			if (s_playback.TryGetValue(source, out playback))
			{
				return playback;
			}
			playback = new Playback { Source = source };
			s_playback.Add(source, playback);
			s_allPlaybacks.Add(new WeakReference<Playback>(playback));
			return playback;
		}

		private static IEnumerable<Playback> AllPlaybacks()
		{
			for (int i = s_allPlaybacks.Count - 1; i >= 0; i--)
			{
				Playback playback;
				if (s_allPlaybacks[i].TryGetTarget(out playback))
				{
					yield return playback;
				}
				else
				{
					s_allPlaybacks.RemoveAt(i);
				}
			}
		}

		private static readonly ConditionalWeakTable<AudioSource, Playback> s_playback =
			new ConditionalWeakTable<AudioSource, Playback>();

		private static readonly List<WeakReference<Playback>> s_allPlaybacks =
			new List<WeakReference<Playback>>();

		private sealed class Playback
		{
			public AudioSource Source;
			public bool Playing;
			public bool Paused;
			public double StartedAt;
			public double RemainingDelay;
			public float Offset;
			public float Pitch;
			public bool TookOverPlayOnAwake;
			public readonly List<OneShot> OneShots = new List<OneShot>();
		}

		private sealed class OneShot
		{
			public bool Playing;
			public bool Paused;
			public double StartedAt;
			public float Offset;
			public float Length;
			public float Pitch;
		}
	}
}
