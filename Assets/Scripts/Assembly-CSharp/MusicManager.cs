using System.Collections.Generic;
using UnityEngine;

public class MusicManager : MonoBehaviour
{
	private void Awake()
	{
		UnityEngine.Object.DontDestroyOnLoad(this);
		EventManager.Connect(new EventManager.OnEvent<LoadLevelEvent>(ReceiveLoadingLevelEvent));
		EventManager.Connect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChanged));
		m_globalMusicVolume = UserSettings.GetFloat("MusicVolume", 1f);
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
			if (Time.time >= m_requestedMusic[i].time)
			{
				StartMusic(m_requestedMusic[i]);
				m_requestedMusic.RemoveAt(i);
				break;
			}
		}
		if (m_fadingOutMusic && m_music)
		{
			float num = m_music.GetComponent<AudioSource>().volume;
			num -= Time.deltaTime * m_fadeOutSpeed;
			num = Mathf.Clamp(num, 0f, 1f);
			m_music.GetComponent<AudioSource>().volume = num;
			if (num == 0f)
			{
				m_fadingOutMusic = false;
				StopMusic();
			}
		}
	}

	private void StartMusic(MusicChange data)
	{
		m_fadingOutMusic = false;
		if (m_music != null && m_musicPrefab != data.music.gameObject)
		{
			StopMusic();
		}
		if (m_music == null)
		{
			m_music = Singleton<AudioManager>.Instance.SpawnMusic(data.music);
			m_musicPrefab = data.music.gameObject;
			m_musicPrefabInstanceID = m_musicPrefab.GetEntityId();
			float time;
			if (data.option == MusicManager.MusicStartOption.StartFromPreviousPosition && m_musicPositions.TryGetValue(m_musicPrefabInstanceID, out time))
			{
				m_music.GetComponent<AudioSource>().time = time;
			}
			m_music.GetComponent<AudioSource>().volume = m_musicPrefab.GetComponent<AudioSource>().volume * MusicGain;
			m_music.GetComponent<AudioSource>().Play();
		}
		else
		{
			m_music.GetComponent<AudioSource>().volume = m_musicPrefab.GetComponent<AudioSource>().volume * MusicGain;
			if (!m_music.GetComponent<AudioSource>().isPlaying)
			{
				m_music.GetComponent<AudioSource>().Play();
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
			m_musicPositions[m_musicPrefabInstanceID] = m_music.GetComponent<AudioSource>().time;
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
		if (data.currentGameState == GameManager.GameState.Level && data.nextGameState != GameManager.GameState.Level)
		{
			StopMusic();
		}
		switch (data.nextGameState)
		{
			case GameManager.GameState.MainMenu:
				{
					GameObject gameObject = commonAudio.MusicTheme;
					StartMusic(gameObject.GetComponent<AudioSource>(), 0f, 2.2f, MusicManager.MusicStartOption.StartFromBeginning);
					break;
				}
			case GameManager.GameState.EpisodeSelection:
			case GameManager.GameState.LevelSelection:
			case GameManager.GameState.SandboxLevelSelection:
				{
					GameObject gameObject = commonAudio.LevelSelectionMusic;
					StartMusic(gameObject.GetComponent<AudioSource>(), 0f, 2.2f, MusicManager.MusicStartOption.StartFromBeginning);
					break;
				}
			case GameManager.GameState.Level:
				{
					FadeOutMusic(0.4f);
					GameObject gameObject;
					if (Singleton<GameManager>.Instance.OverrideBuildMusic)
					{
						gameObject = Singleton<GameManager>.Instance.OverriddenBuildMusic;
					}
					else
					{
						gameObject = commonAudio.BuildMusic;
					}
					StartMusic(gameObject.GetComponent<AudioSource>(), 0.6f, 2.2f, MusicManager.MusicStartOption.StartFromBeginning);
					break;
				}
			case GameManager.GameState.Cutscene:
				FadeOutMusic(0.4f);
				break;
			case GameManager.GameState.StarLevelCutscene:
				FadeOutMusic(0.4f);
				break;
			case GameManager.GameState.KingPigFeeding:
				{
					FadeOutMusic(0.4f);
					GameObject gameObject;
					if (Singleton<TimeManager>.IsInstantiated() && Singleton<TimeManager>.Instance.Initialized && Singleton<TimeManager>.Instance.CurrentTime.Month == 12)
					{
						gameObject = commonAudio.XmasThemeSong;
					}
					else
					{
						gameObject = commonAudio.FeedingMusic;
					}
					StartMusic(gameObject.GetComponent<AudioSource>(), 0.6f, 2.2f, MusicManager.MusicStartOption.StartFromBeginning);
					break;
				}
			case GameManager.GameState.WorkShop:
				FadeOutMusic(0.4f);
				StartMusic(commonAudio.craftAmbience, 0.6f, 2.2f, MusicManager.MusicStartOption.StartFromBeginning);
				break;
			case GameManager.GameState.CakeRaceMenu:
				{
					FadeOutMusic(0.4f);
					GameObject gameObject = commonAudio.CakeRaceTheme;
					StartMusic(gameObject.GetComponent<AudioSource>(), 0.6f, 2.2f, MusicManager.MusicStartOption.StartFromBeginning);
					break;
				}
		}
	}

	private void ReceiveGameStateChanged(GameStateChanged data)
	{
		LevelManager.GameState state = data.state;
		switch (state)
		{
			case LevelManager.GameState.Running:
				{
					GameObject gameObject;
					if (Singleton<GameManager>.Instance.OverrideInFlightMusic)
					{
						gameObject = Singleton<GameManager>.Instance.OverriddenInFlightMusic;
					}
					else
					{
						gameObject = commonAudio.InFlightMusic;
					}
					StartMusic(gameObject.GetComponent<AudioSource>(), 0f, 0.2f, MusicManager.MusicStartOption.StartFromBeginning);
					break;
				}
			default:
				if (state != LevelManager.GameState.Building)
				{
					if (state == LevelManager.GameState.CakeRaceCompleted)
					{
						FadeOutMusic(0.5f);
					}
				}
				else
				{
					GameObject gameObject2;
					if (Singleton<GameManager>.Instance.OverrideBuildMusic)
					{
						gameObject2 = Singleton<GameManager>.Instance.OverriddenBuildMusic;
					}
					else
					{
						gameObject2 = commonAudio.BuildMusic;
					}
					AudioSource component = gameObject2.GetComponent<AudioSource>();
					if (m_musicPrefab && m_musicPrefab.name != gameObject2.name)
					{
						FadeOutMusic(0.5f);
						StartMusic(component, 0.7f, 0.2f, MusicManager.MusicStartOption.StartFromPreviousPosition);
					}
					else
					{
						StartMusic(component, 0f, 0.2f, MusicManager.MusicStartOption.StartFromPreviousPosition);
					}
				}
				break;
			case LevelManager.GameState.Completed:
				FadeOutMusic(0.5f);
				break;
		}
		CheckNativeMusicPlayer();
	}

	private void CheckNativeMusicPlayer()
	{
		bool flag = MusicManager.isNativeMusicPlaying;
		MusicManager.isNativeMusicPlaying = MusicManager.IsNativeMusicPlaying();
		if (flag != MusicManager.isNativeMusicPlaying)
		{
			NativeMusicStateChanged(MusicManager.isNativeMusicPlaying);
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
		AudioListener.pause = !focus;
		if (focus)
		{
			CheckNativeMusicPlayer();
		}
	}

	private static bool _IsMusicPlaying()
	{
		return false;
	}

	public static bool IsNativeMusicPlaying()
	{
		return MusicManager._IsMusicPlaying();
	}

	[SerializeField]
	private CommonAudio commonAudio;

	private List<MusicChange> m_requestedMusic = new List<MusicChange>();

	private GameObject m_music;

	private GameObject m_musicPrefab;

	private EntityId m_musicPrefabInstanceID;

	private Dictionary<EntityId, float> m_musicPositions = new Dictionary<EntityId, float>();

	private float m_globalMusicVolume = 1f;

	private bool m_fadingOutMusic;

	private float m_fadeOutSpeed;

	private static bool isNativeMusicPlaying;

	public enum MusicStartOption
	{
		StartFromBeginning,
		StartFromPreviousPosition
	}

	private class MusicChange
	{
		public MusicChange(float time, AudioSource music, float fadeInTime, MusicStartOption option)
		{
			this.time = time;
			this.music = music;
			this.fadeInTime = fadeInTime;
			this.option = option;
		}

		public float time;

		public AudioSource music;

		public float fadeInTime;

		public MusicStartOption option;
	}
}
