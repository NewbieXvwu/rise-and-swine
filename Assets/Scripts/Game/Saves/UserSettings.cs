using UnityEngine;

namespace RiseAndSwine.Saves
{
	/// <summary>Reads and writes Settings.xml, the settings the player can change, and saves after every write.</summary>
	public class UserSettings : MonoBehaviour
	{
		private void Awake()
		{
			UserSettings.m_data = new SettingsData(WPFPrefs.PersistentDataPath + "/Settings.xml", false, string.Empty);
			UserSettings.m_data.Load();
			DontDestroyOnLoad(this);
		}

		// False until the persistent settings file has been loaded (UserSettings is
		// spawned as a singleton, so very early callers may run before its Awake).
		public static bool IsReady
		{
			get
			{
				return UserSettings.m_data != null;
			}
		}

		public static void SetInt([SaveKey] string key, int value)
		{
			UserSettings.m_data.SetInt(key, value);
			UserSettings.Save();
		}

		public static int GetInt([SaveKey] string key, int defaultValue = 0)
		{
			return UserSettings.m_data.GetInt(key, defaultValue);
		}

		public static void SetFloat([SaveKey] string key, float value)
		{
			UserSettings.m_data.SetFloat(key, value);
			UserSettings.Save();
		}

		public static float GetFloat([SaveKey] string key, float defaultValue = 0f)
		{
			return UserSettings.m_data.GetFloat(key, defaultValue);
		}

		public static void SetString([SaveKey] string key, string value)
		{
			UserSettings.m_data.SetString(key, value);
			UserSettings.Save();
		}

		public static string GetString([SaveKey] string key, string defaultValue = "")
		{
			return UserSettings.m_data.GetString(key, defaultValue);
		}

		public static void SetBool([SaveKey] string key, bool value)
		{
			UserSettings.m_data.SetBool(key, value);
			UserSettings.Save();
		}

		public static bool GetBool([SaveKey] string key, bool defaultValue = false)
		{
			return UserSettings.m_data.GetBool(key, defaultValue);
		}

		public static bool HasKey([SaveKey] string key)
		{
			return UserSettings.m_data.HasKey(key);
		}

		public static void DeleteKey([SaveKey] string key)
		{
			UserSettings.m_data.DeleteKey(key);
		}

		public static void DeleteAll()
		{
			UserSettings.m_data.DeleteAll();
		}

		// DeleteKey() and friends do not save by themselves; flush on quit.
		private void OnApplicationQuit()
		{
			if (UserSettings.m_data != null)
			{
				UserSettings.m_data.Save();
			}
		}

		public static void Save()
		{
			UserSettings.m_data.Save();
		}

		public static void Load()
		{
			UserSettings.m_data.Load();
		}

#if UNITY_EDITOR
		// For TestProfile.Use. Awake binds Settings.xml once, to the save folder of
		// whichever test booted the game (or the everyday folder, when nothing had
		// redirected it), and every setter saves at once; a later test would write
		// its settings there. Rebinds it to the current save folder as Awake does,
		// so a test profile starts without settings, as it starts without progress.
		// Before the game boots there is nothing to rebind: Awake reads the test's
		// folder itself.
		internal static void RebindForTests()
		{
			if (UserSettings.m_data == null)
			{
				return;
			}
			UserSettings.m_data = new SettingsData(WPFPrefs.PersistentDataPath + "/Settings.xml", false, string.Empty);
			UserSettings.m_data.Load();
		}
#endif

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			UserSettings.m_data = null;
		}

		private static SettingsData m_data;
	}
}
