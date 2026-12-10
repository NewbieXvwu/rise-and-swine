using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Audio
{
	/// <summary>In silent mode, moves sources that play on awake to AudioOutput's stand-in clock.</summary>
	// Play-on-awake is native Unity behaviour: it starts before any game script can
	// call AudioOutput.Play. The AudioManager suppresses it for the prefabs it
	// instantiates. This watcher covers sources that come from a scene or from a
	// prefab instantiated elsewhere; it only runs in silent mode and only moves a
	// source from native play-on-awake to the stand-in clock.
	public sealed class SilentAudioWatcher : MonoBehaviour
	{
		// The silence check runs once every this many frames.
		private const int CheckIntervalFrames = 15;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_instance = null;
		}

		private static SilentAudioWatcher s_instance;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void InstallIfSilent()
		{
			if (AudioOutput.SilentMode)
			{
				EnsureInstalled();
			}
		}

		internal static void EnsureInstalled()
		{
			if (!Application.isPlaying || s_instance != null)
			{
				return;
			}
			var host = new GameObject("Silent audio watcher");
			DontDestroyOnLoad(host);
			s_instance = host.AddComponent<SilentAudioWatcher>();
		}

		private void Awake()
		{
			if (s_instance != null && s_instance != this)
			{
				Destroy(gameObject);
				return;
			}
			s_instance = this;
		}

		private void OnEnable()
		{
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		private void OnDisable()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
		}

		private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
		{
			Register(Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude));
		}

		private void Update()
		{
			if (!AudioOutput.SilentMode)
			{
				return;
			}
			AudioOutput.Tick();
			if (Time.frameCount % CheckIntervalFrames != 0)
			{
				return;
			}
			Register(Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude));
		}

		private static void Register(AudioSource[] sources)
		{
			foreach (AudioSource source in sources)
			{
				AudioOutput.PlayOnAwake(source);
			}
		}
	}
}
