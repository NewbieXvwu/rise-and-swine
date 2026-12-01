#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Real-scene crate test support. The test assembly drives this through
// reflection so the predefined assembly is not referenced by the tests.
public static class Batch1CrateTestSupport
{
	private static Runner s_runner;
	private static string s_previousProfile;
	private static bool s_previousSkipLogin;
	private static bool s_previousMute;

	public static bool Finished { get; private set; }

	public static string Failure { get; private set; }

	public static void Begin(string profileDirectory, bool inLevel)
	{
		Finished = false;
		Failure = null;
		s_previousProfile = WPFPrefs.TestProfilePath;
		WPFPrefs.TestProfilePath = Path.GetFullPath(profileDirectory);
		s_previousSkipLogin = HatchManager.SkipOnlineLoginForTests;
		HatchManager.SkipOnlineLoginForTests = true;
		s_previousMute = EditorUtility.audioMasterMute;
		EditorUtility.audioMasterMute = true;
		if (s_runner != null) UnityEngine.Object.Destroy(s_runner.gameObject);
		var host = new GameObject("Batch1 crate test");
		UnityEngine.Object.DontDestroyOnLoad(host);
		s_runner = host.AddComponent<Runner>();
		s_runner.InLevel = inLevel;
	}

	public static void End()
	{
		if (s_runner != null)
		{
			UnityEngine.Object.Destroy(s_runner.gameObject);
			s_runner = null;
		}
		Time.timeScale = 1f;
		WPFPrefs.TestProfilePath = s_previousProfile;
		HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
		EditorUtility.audioMasterMute = s_previousMute;
	}

	private sealed class Runner : MonoBehaviour
	{
		public bool InLevel;

		private void Start()
		{
			StartCoroutine(Drive());
		}

		private IEnumerator Drive()
		{
				SceneManager.LoadScene("SplashScreen", LoadSceneMode.Single);
				yield return WaitFor(() => SceneManager.GetActiveScene().name == "MainMenu" && UnityEngine.Object.FindAnyObjectByType<MainMenu>() != null, "main menu", 60f);

				if (InLevel)
				{
					Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0);
					yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, "level build screen", 60f);
					Time.timeScale = 0f;
				}

				LootCrateOpenDialog dialog = LootCrate.SpawnLootCrateOpeningDialog(LootCrateType.Wood, 1, WPFMonoBehaviour.hudCamera, null, new LootCrate.AnalyticData("batch1", "found", LootCrate.AdWatched.No));
				if (dialog == null) throw new InvalidOperationException("The real loot crate dialog did not open.");
				dialog.gameObject.SetActive(true);
				yield return WaitFor(() => dialog.gameObject.activeInHierarchy, "crate dialog active", 15f);
				LootCrateButton crate = UnityEngine.Object.FindAnyObjectByType<LootCrateButton>();
				MethodInfo onInput = typeof(LootCrateButton).GetMethod("OnInput", BindingFlags.Instance | BindingFlags.NonPublic);
				for (int tap = 0; tap < 8 && crate != null; tap++)
				{
					onInput.Invoke(crate, new object[] { new InputEvent(InputEvent.EventType.Press, Vector3.zero) });
					float wait = 0f;
					while (wait < 0.15f)
					{
						wait += GameTime.RealTimeDelta;
						yield return null;
					}
				}
				yield return WaitFor(() => CloseVisible(dialog), "crate close button", 30f);
				if (!CrateOpened(dialog)) throw new InvalidOperationException("The crate did not reach crateOpened.");
				dialog.Close();
				yield return WaitFor(() => !LootCrateOpenDialog.DialogOpen, "crate dialog close", 15f);
				Finished = true;
			}

		private static bool CloseVisible(LootCrateOpenDialog dialog)
		{
			FieldInfo field = typeof(LootCrateOpenDialog).GetField("closeButton", BindingFlags.Instance | BindingFlags.NonPublic);
			GameObject close = field != null ? field.GetValue(dialog) as GameObject : null;
			return close != null && close.activeSelf;
		}

		private static bool CrateOpened(LootCrateOpenDialog dialog)
		{
			FieldInfo field = typeof(LootCrateOpenDialog).GetField("crateOpened", BindingFlags.Instance | BindingFlags.NonPublic);
			return field != null && (bool)field.GetValue(dialog);
		}

		private static IEnumerator WaitFor(Func<bool> condition, string stage, float timeout)
		{
			float start = Time.realtimeSinceStartup;
			while (!condition())
			{
				if (Time.realtimeSinceStartup - start > timeout) throw new TimeoutException("Timed out waiting for " + stage + ".");
				yield return null;
			}
		}
	}
}
#endif
