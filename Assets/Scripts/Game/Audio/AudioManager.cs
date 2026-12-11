using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using RiseAndSwine.Replay;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Audio
{
	public class AudioManager : Singleton<AudioManager>
	{
		// At most this many one-shot sounds play at once.
		private const int MaxOneShotSounds = 20;

		// A clip plays again only after this many seconds.
		private const float RepeatLimitSeconds = 0.15f;

		// Audio housekeeping runs one cleanup pass per frame, wrapping after
		// this many frames; the 2D one-shot pass is the third.
		private const int FrameCounterWrap = 10;
		private const int ThirdCleanupFrame = 3;

		// A combined looping effect picks the nearest source, weighting distance
		// by volume and adding its neighbours' volume within a falloff radius.
		private const float NoNearestDistance = 10000f;
		private const float DistanceVolumeOffset = 0.25f;
		private const float NeighbourVolumeFactor = 0.7f;
		private const float NeighbourFalloffRadius = 4f;
		private const float MaxVolumeScale = 1.75f;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
			AudioManager.ReplayDeterministicAudioClock = false;
#endif
			AudioManager.AudioMuteChanged = null;
		}

#if UNITY_EDITOR || RS_PLAYER_REPLAY
		// Used by PhysicsReplay so per-clip 0.15 s rate limiting depends on the
		// attempt's deterministic game clock rather than wall-clock timing.
		internal static bool ReplayDeterministicAudioClock { get; set; }

		internal void ResetForReplay()
		{
			StopAllCoroutines();
			m_previousPlayTimes.Clear();
			ClearActiveSources(m_activeLoopingSounds);
			ClearActiveSources(m_active3dOneShotSounds);
			ClearActiveSources(m_active2dOneShotSounds);
			foreach (CombinedLoopingEffect combined in m_combinedLoops.Values)
			{
				if (combined.ActiveSound)
				{
					AudioSource source = combined.ActiveSound.GetComponent<AudioSource>();
					if (source)
					{
						AudioOutput.Stop(source);
					}
					DestroyImmediate(combined.ActiveSound);
				}
				foreach (GameObject loop in combined.Sources)
				{
					if (loop)
					{
						AudioSource source = loop.GetComponent<AudioSource>();
						if (source)
						{
							AudioOutput.Stop(source);
						}
						DestroyImmediate(loop);
					}
				}
			}
			m_combinedLoops.Clear();
			m_combinedLoopValues = m_combinedLoops.Values.GetEnumerator();
			m_frameCounter = 0;
			m_paused = false;
		}

		private static void ClearActiveSources(List<AudioSource> sources)
		{
			foreach (AudioSource source in sources)
			{
				if (source)
				{
					AudioOutput.Stop(source);
					DestroyImmediate(source.gameObject);
				}
			}
			sources.Clear();
		}
#endif

		public static event OnAudioMuted AudioMuteChanged;

		public bool AudioMuted
		{
			get
			{
				return m_audioMuted;
			}
		}

		public bool Paused
		{
			get
			{
				return m_paused;
			}
		}

		public List<AudioSource> GetActiveLoopingSounds()
		{
			return m_activeLoopingSounds;
		}

		public List<AudioSource> GetActive3dOneShotSounds()
		{
			return m_active3dOneShotSounds;
		}

		public List<AudioSource> GetActive2dOneShotSounds()
		{
			return m_active2dOneShotSounds;
		}

		private void OnApplicationPause(bool pause)
		{
			m_applicationPaused = pause;
		}

		public void Play2dEffect(AudioClip effectClip)
		{
			if (!AudioMuted && CheckRepeatLimit(ref effectClip))
			{
				AudioOutput.PlayClipAtPoint(effectClip, Vector3.zero);
			}
		}

		public AudioSource Play2dEffect(AudioSource effectSource)
		{
			return Spawn2dOneShotEffect(effectSource);
		}

		public AudioSource SpawnOneShotEffect(AudioSource[] effectSources, Vector3 soundPosition)
		{
			if (CheckRepeatLimit(ref effectSources[0]))
			{
				int index = UnityEngine.Random.Range(0, effectSources.Length);
				return SpawnOneShotEffect(effectSources[index], soundPosition);
			}
			return null;
		}

		public AudioSource SpawnOneShotEffect(AudioSource[] effectSources, Transform sourceParent)
		{
			if (CheckRepeatLimit(ref effectSources[0]))
			{
				int index = UnityEngine.Random.Range(0, effectSources.Length);
				return SpawnOneShotEffect(effectSources[index], sourceParent);
			}
			return null;
		}

		public void PlayLoopingEffect(ref AudioSource effectSource)
		{
			StartLoopingEffect(effectSource, null);
		}

		public AudioSource Spawn2dOneShotEffect(AudioSource effectSource)
		{
			if (gameObject.activeInHierarchy && !AudioMuted && m_active2dOneShotSounds.Count < MaxOneShotSounds)
			{
				AudioSource audioSource = InstantiateSource(effectSource);
				audioSource.gameObject.name = "AudioOneShot -" + effectSource.name;
				audioSource.gameObject.transform.parent = transform;
				AudioOutput.Play(audioSource);
				m_active2dOneShotSounds.Add(audioSource);
				StartCoroutine(DestroyAfterPlaying2d(audioSource));
				return audioSource;
			}
			return null;
		}

		public AudioSource SpawnOneShotEffect(AudioSource effectSource, Vector3 soundPosition)
		{
			if (gameObject.activeInHierarchy && m_active3dOneShotSounds.Count < MaxOneShotSounds)
			{
				AudioSource audioSource = InstantiateSource(effectSource);
				audioSource.mute = AudioMuted;
				audioSource.transform.position = soundPosition;
				audioSource.gameObject.name = "AudioOneShot -" + effectSource.name;
				audioSource.gameObject.transform.parent = transform;
				AudioOutput.Play(audioSource);
				m_active3dOneShotSounds.Add(audioSource);
				StartCoroutine(DestroyAfterPlaying3d(audioSource));
				return audioSource;
			}
			return null;
		}

		public AudioSource SpawnOneShotEffect(AudioSource effectSource, Transform sourceParent)
		{
			if (gameObject.activeInHierarchy && m_active3dOneShotSounds.Count < MaxOneShotSounds && effectSource != null)
			{
				AudioSource audioSource = InstantiateSource(effectSource);
				audioSource.mute = AudioMuted;
				audioSource.transform.parent = sourceParent;
				audioSource.transform.localPosition = Vector3.zero;
				audioSource.gameObject.name = "AudioOneShot -" + effectSource.name;
				AudioOutput.Play(audioSource);
				m_active3dOneShotSounds.Add(audioSource);
				StartCoroutine(DestroyAfterPlaying3d(audioSource));
				return audioSource;
			}
			return null;
		}

		private IEnumerator DestroyAfterPlaying2d(AudioSource audioSource)
		{
			yield return new WaitForSeconds(audioSource.clip.length);
			if (audioSource != null)
			{
				m_active2dOneShotSounds.Remove(audioSource);
				Destroy(audioSource.gameObject);
			}
			yield break;
		}

		private IEnumerator DestroyAfterPlaying3d(AudioSource audioSource)
		{
			yield return new WaitForSeconds(audioSource.clip.length);
			if (audioSource != null)
			{
				m_active3dOneShotSounds.Remove(audioSource);
				Destroy(audioSource.gameObject);
			}
			yield break;
		}

		public GameObject SpawnLoopingEffect(AudioSource effectSource, Transform soundHost)
		{
			Transform existingLoop = soundHost.Find("LoopingSound-" + effectSource.GetComponent<AudioSource>().clip.name);
			AudioSource loopingSource;
			// The host has no loop of this clip yet: one is made.
			if (existingLoop == null)
			{
				loopingSource = InstantiateSource(effectSource);
			}
			else
			{
				loopingSource = existingLoop.GetComponent<AudioSource>();
			}
			loopingSource.gameObject.name = "LoopingSound-" + loopingSource.GetComponent<AudioSource>().clip.name;
			StartLoopingEffect(loopingSource, soundHost);
			return loopingSource.gameObject;
		}

		public void StopLoopingEffect(AudioSource loopingEffect)
		{
			if (loopingEffect && AudioOutput.IsPlaying(loopingEffect))
			{
				m_activeLoopingSounds.Remove(loopingEffect);
				AudioVolumeFader fader = loopingEffect.gameObject.GetComponent<AudioVolumeFader>();
				if (fader && gameObject.activeInHierarchy)
				{
					float delay = fader.FadeOut();
					StartCoroutine(DelayedStop(loopingEffect, delay));
				}
				else
				{
					AudioOutput.Stop(loopingEffect);
				}
			}
		}

		public GameObject SpawnCombinedLoopingEffect(AudioSource effectSource, Transform soundHost)
		{
			CombinedLoopingEffect combinedLoopingEffect;
			if (!m_combinedLoops.TryGetValue(effectSource, out combinedLoopingEffect))
			{
				combinedLoopingEffect = new CombinedLoopingEffect(effectSource);
				m_combinedLoops[effectSource] = combinedLoopingEffect;
				m_combinedLoopValues = m_combinedLoops.Values.GetEnumerator();
			}
			return combinedLoopingEffect.AddLoop(soundHost);
		}

		public void RemoveCombinedLoopingEffect(AudioSource prefab, GameObject loopingEffect)
		{
			CombinedLoopingEffect combinedLoopingEffect;
			// A prefab whose loops were never combined has nothing to remove.
			if (m_combinedLoops.TryGetValue(prefab, out combinedLoopingEffect))
			{
				combinedLoopingEffect.RemoveLoop(loopingEffect);
			}
		}

		private IEnumerator DelayedStop(AudioSource stoppingSource, float delay)
		{
			yield return new WaitForSeconds(delay);
			if (stoppingSource != null)
			{
				AudioOutput.Stop(stoppingSource);
			}
			yield break;
		}

		public void RemoveLoopingEffect(ref GameObject loopingEffect)
		{
			if (loopingEffect && loopingEffect.GetComponent<AudioSource>())
			{
				AudioOutput.Stop(loopingEffect.GetComponent<AudioSource>());
				m_activeLoopingSounds.Remove(loopingEffect.GetComponent<AudioSource>());
				loopingEffect = null;
			}
		}

		// The replay fixture and the SimHost start every attempt from the same
		// audio state: sources left by an earlier attempt, the sound repeat table
		// and the cleanup counter must not reach the next attempt.
		internal void ResetForAttempt()
		{
			StopAndDestroy(m_activeLoopingSounds);
			StopAndDestroy(m_active3dOneShotSounds);
			StopAndDestroy(m_active2dOneShotSounds);
			m_activeLoopingSounds.Clear();
			m_active3dOneShotSounds.Clear();
			m_active2dOneShotSounds.Clear();
			m_previousPlayTimes.Clear();
			m_combinedLoops.Clear();
			m_combinedLoopValues = m_combinedLoops.Values.GetEnumerator();
			m_frameCounter = 0;
		}

		private static void StopAndDestroy(List<AudioSource> sounds)
		{
			foreach (AudioSource audioSource in sounds)
			{
				if (audioSource)
				{
					audioSource.mute = true;
					AudioOutput.Stop(audioSource);
					UnityEngine.Object.Destroy(audioSource.gameObject);
				}
			}
		}

		public void MuteSounds(List<AudioSource> sounds, bool mute)
		{
			foreach (AudioSource audioSource in sounds)
			{
				if (audioSource)
				{
					audioSource.mute = mute;
				}
			}
		}

		public void PauseSounds(List<AudioSource> sounds, bool pause)
		{
			foreach (AudioSource audioSource in sounds)
			{
				if (audioSource)
				{
					if (pause && AudioOutput.IsPlaying(audioSource))
					{
						AudioOutput.Pause(audioSource);
					}
					else if (!pause && !AudioOutput.IsPlaying(audioSource) && audioSource.gameObject.activeInHierarchy && audioSource.enabled)
					{
						AudioOutput.Play(audioSource);
					}
				}
			}
		}

		public void AbortSounds(List<AudioSource> sounds, bool pause)
		{
			if (pause)
			{
				foreach (AudioSource audioSource in sounds)
				{
					if (audioSource)
					{
						audioSource.mute = true;
						AudioOutput.Stop(audioSource);
					}
				}
			}
		}

		// Silent mode must not let Unity start a play-on-awake prefab natively
		// before the stand-in clock exists. Suppress it only for the instantiate
		// call; real mode keeps the prefab and its playOnAwake untouched.
		private static AudioSource InstantiateSource(AudioSource prefab)
		{
			if (!AudioOutput.SilentMode)
			{
				return Instantiate<AudioSource>(prefab);
			}
			bool playOnAwake = prefab.playOnAwake;
			if (playOnAwake)
			{
				prefab.playOnAwake = false;
			}
			try
			{
				return Instantiate<AudioSource>(prefab);
			}
			finally
			{
				if (playOnAwake)
				{
					prefab.playOnAwake = true;
				}
			}
		}

		private static GameObject InstantiateMusic(GameObject prefab)
		{
			AudioSource source = prefab.GetComponent<AudioSource>();
			if (!AudioOutput.SilentMode || source == null || !source.playOnAwake)
			{
				return Instantiate<GameObject>(prefab);
			}
			source.playOnAwake = false;
			try
			{
				return Instantiate<GameObject>(prefab);
			}
			finally
			{
				source.playOnAwake = true;
			}
		}

		public GameObject SpawnMusic(AudioSource musicPrefab)
		{
			GameObject music = InstantiateMusic(musicPrefab.gameObject);
			music.GetComponent<AudioSource>().mute = m_audioMuted;
			// AudioListener.volume carries the sound-effects slider; music has its
			// own slider (MusicManager), so it must not be scaled by the listener.
			music.GetComponent<AudioSource>().ignoreListenerVolume = true;
			DontDestroyOnLoad(music);
			m_activeMusic.Add(music.GetComponent<AudioSource>());
			return music;
		}

		public void RemoveMusic(GameObject music)
		{
			if (AudioOutput.IsPlaying(music.GetComponent<AudioSource>()))
			{
				AudioOutput.Stop(music.GetComponent<AudioSource>());
			}
			m_activeMusic.Remove(music.GetComponent<AudioSource>());
			DestroyImmediate(music);
		}

		private void Awake()
		{
			SetAsPersistant();
			m_combinedLoopValues = m_combinedLoops.Values.GetEnumerator();
			LoadAudioParams();
			GraphicsOptions.Changed += ApplyListenerVolume;
			EventManager.Connect(this, new EventManager.OnEvent<GameTimePaused>(ReceiveGameTimePaused));
			EventManager.Connect(this, new EventManager.OnEvent<LevelLoadedEvent>(OnLevelLoaded));
		}

		private void OnDestroy()
		{
			GraphicsOptions.Changed -= ApplyListenerVolume;
			EventManager.Disconnect(new EventManager.OnEvent<GameTimePaused>(ReceiveGameTimePaused));
			EventManager.Disconnect(new EventManager.OnEvent<LevelLoadedEvent>(OnLevelLoaded));
		}

		private void OnEnable()
		{
			KeyListener.keyPressed += HandleKeyPressed;
		}

		private void OnDisable()
		{
			KeyListener.keyPressed -= HandleKeyPressed;
		}

		private void OnLevelLoaded(LevelLoadedEvent e)
		{
			AbortSounds(m_active2dOneShotSounds, true);
			AbortSounds(m_active3dOneShotSounds, true);
		}

		private void HandleKeyPressed(KeyCode obj)
		{
			if (obj == KeyCode.S)
			{
				ToggleMute();
			}
		}

		private void StartLoopingEffect(AudioSource loopingSource, Transform optionalSoundHost)
		{
			loopingSource.loop = true;
			if (optionalSoundHost)
			{
				loopingSource.transform.parent = optionalSoundHost;
				loopingSource.transform.localPosition = Vector3.zero;
			}
			if (loopingSource.enabled)
			{
				AudioVolumeFader fader = loopingSource.gameObject.GetComponent<AudioVolumeFader>();
				if (fader)
				{
					fader.FadeIn();
				}
				AudioOutput.Play(loopingSource);
			}
			loopingSource.mute = m_audioMuted;
			m_activeLoopingSounds.Add(loopingSource);
		}

		private static float AudioClock
		{
			get
			{
				if (ReplayFixture.HasRealTime)
				{
					return ReplayFixture.RealTimeSinceStartup;
				}
#if UNITY_EDITOR || RS_PLAYER_REPLAY
				return ReplayDeterministicAudioClock ? Time.time : Time.realtimeSinceStartup;
#else
				return Time.realtimeSinceStartup;
#endif
			}
		}

		private bool CheckRepeatLimit(ref AudioClip audioClip)
		{
			EntityId clipId = audioClip.GetEntityId();
			float now = AudioClock;
			if (!m_previousPlayTimes.ContainsKey(clipId))
			{
				m_previousPlayTimes[clipId] = now;
				return true;
			}
			if (m_previousPlayTimes[clipId] < now - RepeatLimitSeconds)
			{
				m_previousPlayTimes[clipId] = now;
				return true;
			}
			return false;
		}

		private bool CheckRepeatLimit(ref AudioSource audioSource)
		{
			EntityId clipId = audioSource.clip.GetEntityId();
			float now = AudioClock;
			if (!m_previousPlayTimes.ContainsKey(clipId))
			{
				m_previousPlayTimes[clipId] = now;
				return true;
			}
			if (m_previousPlayTimes[clipId] < now - RepeatLimitSeconds)
			{
				m_previousPlayTimes[clipId] = now;
				return true;
			}
			return false;
		}

		private void LoadAudioParams()
		{
			m_audioMuted = UserSettings.GetBool(SettingsKeys.AudioMuted, false);
			ApplyListenerVolume();
		}

		// Everything except music goes through AudioListener.volume, which therefore
		// is the sound-effects volume (0 while muted).
		private void ApplyListenerVolume()
		{
			AudioOutput.SetListenerVolume((!m_audioMuted) ? GraphicsOptions.SfxVolume : 0f);
		}

		private void SaveAudioParams()
		{
			UserSettings.SetBool(SettingsKeys.AudioMuted, m_audioMuted);
			UserSettings.Save();
		}

		public void ToggleMute()
		{
			m_audioMuted = !m_audioMuted;
			ApplyListenerVolume();
			MuteSounds(m_activeLoopingSounds, m_audioMuted);
			MuteSounds(m_active3dOneShotSounds, m_audioMuted);
			MuteSounds(m_activeMusic, m_audioMuted);
			SaveAudioParams();
			if (AudioManager.AudioMuteChanged != null)
			{
				AudioManager.AudioMuteChanged(m_audioMuted);
			}
		}

		private void ReceiveGameTimePaused(GameTimePaused data)
		{
			m_paused = data.paused;
			PauseSounds(m_activeLoopingSounds, data.paused);
			PauseSounds(m_activeMusic, data.paused);
			PauseSounds(m_active3dOneShotSounds, data.paused);
			AbortSounds(m_active2dOneShotSounds, data.paused);
		}

		private void Update()
		{
			if (m_applicationPaused)
			{
				return;
			}
			m_frameCounter++;
			if (m_frameCounter > FrameCounterWrap)
			{
				m_frameCounter = 0;
			}
			if (m_frameCounter == 1)
			{
				for (int i = 0; i < m_activeLoopingSounds.Count; i++)
				{
					if (!m_activeLoopingSounds[i])
					{
						m_activeLoopingSounds.RemoveAt(i);
						break;
					}
				}
			}
			if (m_frameCounter == 2)
			{
				for (int j = 0; j < m_active3dOneShotSounds.Count; j++)
				{
					if (!m_active3dOneShotSounds[j])
					{
						m_active3dOneShotSounds.RemoveAt(j);
						break;
					}
				}
			}
			if (m_frameCounter == ThirdCleanupFrame)
			{
				for (int k = 0; k < m_active2dOneShotSounds.Count; k++)
				{
					if (!m_active2dOneShotSounds[k])
					{
						m_active2dOneShotSounds.RemoveAt(k);
						break;
					}
				}
			}
			m_combinedLoopValues.Reset();
			while (m_combinedLoopValues.MoveNext())
			{
				m_combinedLoopValues.Current.Update();
			}
		}

		private bool m_audioMuted;

		private Dictionary<EntityId, float> m_previousPlayTimes = new Dictionary<EntityId, float>();

		private List<AudioSource> m_activeLoopingSounds = new List<AudioSource>();

		private List<AudioSource> m_active3dOneShotSounds = new List<AudioSource>();

		private List<AudioSource> m_active2dOneShotSounds = new List<AudioSource>();

		private Dictionary<AudioSource, CombinedLoopingEffect> m_combinedLoops = new Dictionary<AudioSource, CombinedLoopingEffect>();

		private IEnumerator<CombinedLoopingEffect> m_combinedLoopValues;

		private List<AudioSource> m_activeMusic = new List<AudioSource>();

		private int m_frameCounter;

		private bool m_paused;

		private bool m_applicationPaused;

		public delegate void OnAudioMuted(bool muted);

		public enum AudioMaterial
		{
			None,
			Wood,
			Metal
		}

		private class CombinedLoopingEffect
		{
			public CombinedLoopingEffect(AudioSource prefab)
			{
				Prefab = prefab;
			}

			public GameObject AddLoop(Transform soundHost)
			{
				GameObject loop = Singleton<AudioManager>.Instance.SpawnLoopingEffect(Prefab, soundHost);
				AudioOutput.Stop(loop.GetComponent<AudioSource>());
				loop.GetComponent<AudioSource>().enabled = false;
				Sources.Add(loop);
				Update();
				return loop;
			}

			public void RemoveLoop(GameObject effect)
			{
				Sources.Remove(effect);
				Singleton<AudioManager>.Instance.RemoveLoopingEffect(ref effect);
				Update();
			}

			public void Update()
			{
				GameObject nearest = null;
				float nearestDistance = NoNearestDistance;
				GameObject mainCamera = GameObject.FindGameObjectWithTag("MainCamera");
				if (mainCamera == null)
				{
					return;
				}
				Vector3 cameraPosition = mainCamera.transform.position;
				bool hasMissingSource = false;
				for (int i = 0; i < Sources.Count; i++)
				{
					GameObject source = Sources[i];
					if (source)
					{
						float distance = Vector3.Distance(source.transform.position, cameraPosition) / (DistanceVolumeOffset + source.GetComponent<AudioSource>().volume);
						if (distance < nearestDistance)
						{
							nearestDistance = distance;
							nearest = source;
						}
					}
					else
					{
						hasMissingSource = true;
					}
				}
				if (ActiveSound)
				{
					float neighbourVolume = 0f;
					if (nearest)
					{
						for (int j = 0; j < Sources.Count; j++)
						{
							GameObject neighbour = Sources[j];
							if (neighbour != null && neighbour != nearest)
							{
								neighbourVolume += NeighbourVolumeFactor * neighbour.GetComponent<AudioSource>().volume * (NeighbourFalloffRadius / (NeighbourFalloffRadius + Vector3.Distance(nearest.transform.position, neighbour.transform.position)));
							}
						}
						float maxVolume = Mathf.Min(MaxVolumeScale * Prefab.GetComponent<AudioSource>().volume, 1f);
						ActiveSound.GetComponent<AudioSource>().volume = Mathf.Clamp(nearest.GetComponent<AudioSource>().volume + neighbourVolume, 0f, maxVolume);
					}
				}
				if (!nearest)
				{
					if (ActiveSound)
					{
						Singleton<AudioManager>.Instance.StopLoopingEffect(ActiveSound.GetComponent<AudioSource>());
					}
				}
				else if (!ActiveSound)
				{
					ActiveSound = InstantiateSource(Prefab).gameObject;
					ActiveSound.gameObject.name = "LoopingSoundCombined-" + Prefab.GetComponent<AudioSource>().clip.name;
					NoiseLevel noiseLevel = ActiveSound.GetComponent<NoiseLevel>();
					if (noiseLevel)
					{
						Destroy(noiseLevel);
					}
					Singleton<AudioManager>.Instance.StartLoopingEffect(ActiveSound.GetComponent<AudioSource>(), nearest.transform.parent);
				}
				else if (!AudioOutput.IsPlaying(ActiveSound.GetComponent<AudioSource>()) && !Singleton<AudioManager>.Instance.Paused && ActiveSound.activeInHierarchy && ActiveSound.GetComponent<AudioSource>().enabled)
				{
					Singleton<AudioManager>.Instance.StartLoopingEffect(ActiveSound.GetComponent<AudioSource>(), nearest.transform.parent);
				}
				if (nearest && ActiveSound && ActiveSound.transform.parent != nearest.transform.parent)
				{
					ActiveSound.transform.parent = nearest.transform.parent;
					ActiveSound.transform.localPosition = Vector3.zero;
				}
				if (hasMissingSource)
				{
					for (int k = 0; k < Sources.Count; k++)
					{
						if (!Sources[k])
						{
							Sources.RemoveAt(k);
							break;
						}
					}
				}
			}

			public AudioSource Prefab;

			public List<GameObject> Sources = new List<GameObject>();

			public GameObject ActiveSound;
		}
	}
}
