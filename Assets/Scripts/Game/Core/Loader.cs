using System.Collections;
using RiseAndSwine.Levels;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Core
{
	/// <summary>Loads scenes: shows the loading screen, saves the progress, loads the level's AssetBundle first and then the scene, and sends the load events.</summary>
	public class Loader : Singleton<Loader>
	{
		public string LastLoadedString
		{
			get
			{
				return m_lastLoadedLevel;
			}
		}

		public void LoadLevel(string levelName, GameManager.GameState nextState, bool showLoadingScreen, bool enableGUIAfterLoad = true)
		{
			Loader.isLoadingLevel = true;
			m_lastLoadedLevel = levelName;
			if (showLoadingScreen)
			{
				Show();
			}
			else
			{
				gameObject.SetActive(true);
			}
			GameProgress.Save();
			CoroutineRunner.Instance.StartCoroutine(LoadLevelAsync(levelName, nextState, enableGUIAfterLoad));
		}

		private IEnumerator LoadLevelAsync(string levelName, GameManager.GameState nextState, bool enableGUIAfterLoad = true)
		{
			Singleton<GuiManager>.Instance.IsEnabled = false;
			yield return null;
			if (!levelName.Equals("DailyChallenge") && !levelName.Equals("CakeRaceIntro") && (levelName.Equals("LevelStub") || nextState == GameManager.GameState.Cutscene || nextState == GameManager.GameState.StarLevelCutscene))
			{
				// The bundle comes from the level's definition; the loader is
				// loaded only when LevelStub instantiates it.
				string bundleId = Singleton<GameManager>.instance.CurrentLevelBundle();
				if (!string.IsNullOrEmpty(bundleId) && Bundle.HasBundle(bundleId))
				{
					Bundle.LoadBundleAsync(bundleId, null);
					while (!Bundle.IsBundleLoaded(bundleId))
					{
						yield return null;
					}
				}
			}
			CoroutineRunner.Instance.StartCoroutine(DelayLoadLevelEvent(Singleton<GameManager>.Instance.GetGameState(), nextState, levelName));
			Singleton<GameManager>.Instance.SetLoadingLevelGameState(nextState);
			AsyncOperation async = SceneManager.LoadSceneAsync(levelName);
			yield return async;
			if (Singleton<GameManager>.Instance.GetGameState() == GameManager.GameState.LevelSelection || Singleton<GameManager>.Instance.GetGameState() == GameManager.GameState.SandboxLevelSelection || Singleton<GameManager>.Instance.GetGameState() == GameManager.GameState.EpisodeSelection)
			{
				GameTime.Pause(false);
			}
			Singleton<GuiManager>.Instance.IsEnabled = enableGUIAfterLoad;
			Loader.isLoadingLevel = false;
			yield break;
		}

		private void Awake()
		{
			SetAsPersistant();
			originalPosition = transform.position;
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		private void OnDestroy()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
		}

		private void Start()
		{
			Hide();
		}

		private void Show()
		{
			RepositionToNearplane();
			gameObject.SetActive(true);
		}

		private void Hide()
		{
			gameObject.SetActive(false);
		}

		private void RepositionToNearplane()
		{
			Camera hudCamera = WPFMonoBehaviour.hudCamera;
			if (hudCamera)
			{
				float z = hudCamera.transform.position.z + hudCamera.nearClipPlane * 2f;
				transform.position = new Vector3(originalPosition.x, originalPosition.y - hudCamera.transform.InverseTransformPoint(0f, 0f, 0f).y, z);
			}
		}

		private void OnSceneLoaded(Scene scene, LoadSceneMode loadSceneMode)
		{
			Singleton<GuiManager>.Instance.IsEnabled = true;
			Hide();
			RepositionToNearplane();
			DisableScreenSleep(Singleton<GameManager>.Instance.IsInGame());
			EventManager.SendOnNextUpdate(CoroutineRunner.Instance, new LevelLoadedEvent(Singleton<GameManager>.Instance.GetGameState()));
		}

		private IEnumerator DelayLoadLevelEvent(GameManager.GameState currentState, GameManager.GameState nextState, string levelName)
		{
			yield return new WaitForEndOfFrame();
			EventManager.Send(new LoadLevelEvent(currentState, nextState, levelName));
			yield break;
		}

		private void DisableScreenSleep(bool disable)
		{
			Screen.sleepTimeout = ((!disable) ? SleepTimeout.SystemSetting : SleepTimeout.NeverSleep);
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			Loader.isLoadingLevel = false;
		}

		public static bool isLoadingLevel;

		private Vector3 originalPosition = Vector3.zero;

		private string m_lastLoadedLevel = string.Empty;
	}
}
