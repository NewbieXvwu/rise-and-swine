using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Presentation;
using RiseAndSwine.Replay;
using RiseAndSwine.Saves;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Audio
{
	public class MusicManager : MonoBehaviour
	{
		private void Awake()
		{
			DontDestroyOnLoad(this);
			// No Disconnect: the SingletonSpawner makes one MusicManager per session
			// and it lives until the session ends, so the owner changes nothing in
			// play. It only stops a GameStateChanged sent during the final teardown
			// from reaching it after Unity has destroyed it, a call that did nothing.
			EventManager.Connect(this, new EventManager.OnEvent<LoadLevelEvent>(ReceiveLoadingLevelEvent));
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChanged));
			m_globalMusicVolume = UserSettings.GetFloat(SettingsKeys.MusicVolume, 1f);
			GraphicsOptions.Changed += HandleOptionsChanged;
		}

		private void OnDestroy()
		{
			GraphicsOptions.Changed -= HandleOptionsChanged;
		}

		// Native-player ducking (m_globalMusicVolume) times the player's music slider.
		private float MusicGain
		{
			get
			{
				return m_globalMusicVolume * GraphicsOptions.MusicVolume;
			}
		}

		private void HandleOptionsChanged()
		{
			if (m_music && m_musicPrefab && !m_fadingOutMusic)
			{
				m_music.GetComponent<AudioSource>().volume = m_musicPrefab.GetComponent<AudioSource>().volume * MusicGain;
			}
		}

		private void StartMusic(AudioSource music, float delay, float fadeInTime, MusicStartOption option = MusicManager.MusicStartOption.StartFromBeginning)
		{
			m_requestedMusic.Clear();
			m_requestedMusic.Add(new MusicChange(Time.time + delay, music, fadeInTime, option));
		}

		private void Update()
		{
			for (int i = 0; i < m_requestedMusic.Count; i++)
			{
				if (Time.time >= m_requestedMusic[i].Time)
				{
					StartMusic(m_requestedMusic[i]);
					m_requestedMusic.RemoveAt(i);
					break;
				}
			}
			if (m_fadingOutMusic && m_music)
			{
				float volume = m_music.GetComponent<AudioSource>().volume;
				volume -= Time.deltaTime * m_fadeOutSpeed;
				volume = Mathf.Clamp(volume, 0f, 1f);
				m_music.GetComponent<AudioSource>().volume = volume;
				if (volume == 0f)
				{
					m_fadingOutMusic = false;
					StopMusic();
				}
			}
		}

		private void StartMusic(MusicChange data)
		{
			m_fadingOutMusic = false;
			if (m_music != null && m_musicPrefab != data.Music.gameObject)
			{
				StopMusic();
			}
			if (m_music == null)
			{
				m_music = Singleton<AudioManager>.Instance.SpawnMusic(data.Music);
				m_musicPrefab = data.Music.gameObject;
				m_musicPrefabInstanceID = m_musicPrefab.GetEntityId();
				float resumeTime;
				// No position saved for this music: it starts from the beginning.
				if (data.Option == MusicManager.MusicStartOption.StartFromPreviousPosition && m_musicPositions.TryGetValue(m_musicPrefabInstanceID, out resumeTime))
				{
					AudioOutput.SetTime(m_music.GetComponent<AudioSource>(), resumeTime);
				}
				m_music.GetComponent<AudioSource>().volume = m_musicPrefab.GetComponent<AudioSource>().volume * MusicGain;
				AudioOutput.Play(m_music.GetComponent<AudioSource>());
			}
			else
			{
				m_music.GetComponent<AudioSource>().volume = m_musicPrefab.GetComponent<AudioSource>().volume * MusicGain;
				if (!AudioOutput.IsPlaying(m_music.GetComponent<AudioSource>()))
				{
					AudioOutput.Play(m_music.GetComponent<AudioSource>());
				}
			}
		}

		private void FadeOutMusic(float time)
		{
			if (m_music)
			{
				m_fadingOutMusic = true;
				m_fadeOutSpeed = m_music.GetComponent<AudioSource>().volume / time;
			}
		}

		private void StopMusic()
		{
			if (m_music != null)
			{
				m_musicPositions[m_musicPrefabInstanceID] = AudioOutput.GetTime(m_music.GetComponent<AudioSource>());
				m_musicPositions.Remove(m_musicPrefabInstanceID);
				Singleton<AudioManager>.Instance.RemoveMusic(m_music);
				m_music = null;
				m_musicPrefab = null;
				m_musicPrefabInstanceID = default;
				m_fadingOutMusic = false;
				// No Resources.UnloadUnusedAssets() here: music changes happen during
				// play and the unload stalls the main thread. Scene loads unload anyway.
			}
		}

		private void ReceiveLoadingLevelEvent(LoadLevelEvent data)
		{
			const float sceneMusicFadeInSeconds = 2.2f;
			const float sceneMusicFadeOutSeconds = 0.4f;
			const float sceneMusicStartDelaySeconds = 0.6f;
			const int christmasMonth = 12;
			if (data.currentGameState == GameManager.GameState.Level && data.nextGameState != GameManager.GameState.Level)
			{
				StopMusic();
			}
			switch (data.nextGameState)
			{
				case GameManager.GameState.MainMenu:
					{
						GameObject music = m_commonAudio.MusicTheme;
						StartMusic(music.GetComponent<AudioSource>(), 0f, sceneMusicFadeInSeconds, MusicManager.MusicStartOption.StartFromBeginning);
						break;
					}
				case GameManager.GameState.EpisodeSelection:
				case GameManager.GameState.LevelSelection:
				case GameManager.GameState.SandboxLevelSelection:
					{
						GameObject music = m_commonAudio.LevelSelectionMusic;
						StartMusic(music.GetComponent<AudioSource>(), 0f, sceneMusicFadeInSeconds, MusicManager.MusicStartOption.StartFromBeginning);
						break;
					}
				case GameManager.GameState.Level:
					{
						FadeOutMusic(sceneMusicFadeOutSeconds);
						GameObject music;
						if (Singleton<GameManager>.Instance.OverrideBuildMusic)
						{
							music = Singleton<GameManager>.Instance.OverriddenBuildMusic;
						}
						else
						{
							music = m_commonAudio.BuildMusic;
						}
						StartMusic(music.GetComponent<AudioSource>(), sceneMusicStartDelaySeconds, sceneMusicFadeInSeconds, MusicManager.MusicStartOption.StartFromBeginning);
						break;
					}
				case GameManager.GameState.Cutscene:
					FadeOutMusic(sceneMusicFadeOutSeconds);
					break;
				case GameManager.GameState.StarLevelCutscene:
					FadeOutMusic(sceneMusicFadeOutSeconds);
					break;
				case GameManager.GameState.KingPigFeeding:
					{
						FadeOutMusic(sceneMusicFadeOutSeconds);
						GameObject music;
						if (Singleton<TimeManager>.IsInstantiated() && Singleton<TimeManager>.Instance.Initialized && Singleton<TimeManager>.Instance.CurrentTime.Month == christmasMonth)
						{
							music = m_commonAudio.XmasThemeSong;
						}
						else
						{
							music = m_commonAudio.FeedingMusic;
						}
						StartMusic(music.GetComponent<AudioSource>(), sceneMusicStartDelaySeconds, sceneMusicFadeInSeconds, MusicManager.MusicStartOption.StartFromBeginning);
						break;
					}
				case GameManager.GameState.WorkShop:
					FadeOutMusic(sceneMusicFadeOutSeconds);
					StartMusic(m_commonAudio.craftAmbience, sceneMusicStartDelaySeconds, sceneMusicFadeInSeconds, MusicManager.MusicStartOption.StartFromBeginning);
					break;
				case GameManager.GameState.CakeRaceMenu:
					{
						FadeOutMusic(sceneMusicFadeOutSeconds);
						GameObject music = m_commonAudio.CakeRaceTheme;
						StartMusic(music.GetComponent<AudioSource>(), sceneMusicStartDelaySeconds, sceneMusicFadeInSeconds, MusicManager.MusicStartOption.StartFromBeginning);
						break;
					}
			}
		}

		private void ReceiveGameStateChanged(GameStateChanged data)
		{
			const float levelMusicFadeInSeconds = 0.2f;
			const float levelMusicFadeOutSeconds = 0.5f;
			const float buildMusicResumeDelaySeconds = 0.7f;
			LevelManager.GameState state = data.state;
			switch (state)
			{
				case LevelManager.GameState.Running:
					{
						GameObject music;
						if (Singleton<GameManager>.Instance.OverrideInFlightMusic)
						{
							music = Singleton<GameManager>.Instance.OverriddenInFlightMusic;
						}
						else
						{
							music = m_commonAudio.InFlightMusic;
						}
						StartMusic(music.GetComponent<AudioSource>(), 0f, levelMusicFadeInSeconds, MusicManager.MusicStartOption.StartFromBeginning);
						break;
					}
				default:
					if (state != LevelManager.GameState.Building)
					{
						if (state == LevelManager.GameState.CakeRaceCompleted)
						{
							FadeOutMusic(levelMusicFadeOutSeconds);
						}
					}
					else
					{
						GameObject buildMusic;
						if (Singleton<GameManager>.Instance.OverrideBuildMusic)
						{
							buildMusic = Singleton<GameManager>.Instance.OverriddenBuildMusic;
						}
						else
						{
							buildMusic = m_commonAudio.BuildMusic;
						}
						AudioSource buildMusicSource = buildMusic.GetComponent<AudioSource>();
						if (m_musicPrefab && m_musicPrefab.name != buildMusic.name)
						{
							FadeOutMusic(levelMusicFadeOutSeconds);
							StartMusic(buildMusicSource, buildMusicResumeDelaySeconds, levelMusicFadeInSeconds, MusicManager.MusicStartOption.StartFromPreviousPosition);
						}
						else
						{
							StartMusic(buildMusicSource, 0f, levelMusicFadeInSeconds, MusicManager.MusicStartOption.StartFromPreviousPosition);
						}
					}
					break;
				case LevelManager.GameState.Completed:
					FadeOutMusic(levelMusicFadeOutSeconds);
					break;
			}
			CheckNativeMusicPlayer();
		}

		private void CheckNativeMusicPlayer()
		{
			bool wasPlaying = MusicManager.s_isNativeMusicPlaying;
			MusicManager.s_isNativeMusicPlaying = MusicManager.IsNativeMusicPlaying();
			if (wasPlaying != MusicManager.s_isNativeMusicPlaying)
			{
				NativeMusicStateChanged(MusicManager.s_isNativeMusicPlaying);
			}
		}

		private void NativeMusicStateChanged(bool isPlaying)
		{
			if (isPlaying)
			{
				m_globalMusicVolume = 0f;
			}
			else
			{
				m_globalMusicVolume = 1f;
			}
			if (m_music && m_musicPrefab)
			{
				m_music.GetComponent<AudioSource>().volume = m_musicPrefab.GetComponent<AudioSource>().volume * MusicGain;
			}
		}

		private void OnApplicationPause(bool paused)
		{
			if (!paused)
			{
				CheckNativeMusicPlayer();
			}
		}

		private void OnApplicationFocus(bool focus)
		{
			if (ReplayFixture.IgnoreFocusLoss)
			{
				return;
			}
			AudioOutput.SetListenerPause(!focus);
			if (focus)
			{
				CheckNativeMusicPlayer();
			}
		}

		private static bool QueryNativeMusicPlayer()
		{
			return false;
		}

		public static bool IsNativeMusicPlaying()
		{
			return MusicManager.QueryNativeMusicPlayer();
		}

		[FormerlySerializedAs("commonAudio")]
		[SerializeField]
		private CommonAudio m_commonAudio;

		private List<MusicChange> m_requestedMusic = new List<MusicChange>();

		private GameObject m_music;

		private GameObject m_musicPrefab;

		private EntityId m_musicPrefabInstanceID;

		private Dictionary<EntityId, float> m_musicPositions = new Dictionary<EntityId, float>();

		private float m_globalMusicVolume = 1f;

		private bool m_fadingOutMusic;

		private float m_fadeOutSpeed;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			MusicManager.s_isNativeMusicPlaying = false;
		}

		private static bool s_isNativeMusicPlaying;

		public enum MusicStartOption
		{
			StartFromBeginning,
			StartFromPreviousPosition
		}

		private class MusicChange
		{
			public MusicChange(float time, AudioSource music, float fadeInTime, MusicStartOption option)
			{
				Time = time;
				Music = music;
				FadeInTime = fadeInTime;
				Option = option;
			}

			public float Time;

			public AudioSource Music;

			public float FadeInTime;

			public MusicStartOption Option;
		}
	}
}
