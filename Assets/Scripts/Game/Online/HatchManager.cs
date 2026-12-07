using System;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class HatchManager : Singleton<HatchManager>
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
			HatchManager.SkipOnlineLoginForTests = false;
#endif
			HatchManager.CurrentPlayer = null;
			HatchManager.m_initialized = false;
			HatchManager.m_isLoggedIn = false;
			HatchManager.m_hasLoginError = false;
			HatchManager.onLoginSuccess = null;
			HatchManager.onLoginFailed = null;
			HatchManager.onLogout = null;
			HatchManager.onPlayFabLoginSuccess = null;
		}

#if UNITY_EDITOR || RS_PLAYER_REPLAY
		// The PlayMode smoke test must never touch the network. It sets this before
		// the splash screen creates the manager, so Start takes the offline path.
		internal static bool SkipOnlineLoginForTests;
#endif

		public static bool IsInitialized
		{
			get
			{
				return Singleton<HatchManager>.instance != null && HatchManager.m_initialized;
			}
		}

		public static bool IsLoggedIn
		{
			get
			{
				return Singleton<HatchManager>.instance != null && HatchManager.m_isLoggedIn;
			}
		}

		public static HatchPlayer CurrentPlayer { get; private set; }

		public static bool HasLoginError
		{
			get
			{
				return Singleton<HatchManager>.instance == null || HatchManager.m_hasLoginError;
			}
		}

		private void Awake()
		{
			if (Singleton<HatchManager>.IsInstantiated() || HatchManager.m_initialized)
			{
				Destroy(gameObject);
				return;
			}
			SetAsPersistant();
			HatchManager.m_initialized = true;
		}

		private void Start()
		{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
			if (SkipOnlineLoginForTests)
			{
				OnLoginError();
				return;
			}
#endif
			Singleton<NetworkManager>.Instance.CheckAccess(new NetworkManager.OnCheckResponseDelegate(OnNetworkAccessChecked));
		}

		private void OnNetworkAccessChecked(bool hasNetwork)
		{
			if (hasNetwork)
			{
				LoginAuto();
			}
			else
			{
				OnLoginError();
			}
		}

		public static bool IsProductionBuild()
		{
			// The fork only ships the production PlayFab backend. The Skynest
			// build switch that used to choose between production and dev is gone.
			return true;
		}

		private void LoginAuto()
		{
			HatchManager.m_isLoggedIn = false;
			InitPlayer(true);
		}

		private void OnLoginError()
		{
			InitPlayer(false);
			if (HatchManager.onLoginFailed != null)
			{
				HatchManager.onLoginFailed();
			}
			HatchManager.m_hasLoginError = true;
		}

		private void InitPlayer(bool online)
		{
			if (HatchManager.CurrentPlayer == null)
			{
				string installId = PlayerPrefs.GetString(HatchManager.InstallIdKey, string.Empty);
				if (string.IsNullOrEmpty(installId))
				{
					installId = Guid.NewGuid().ToString("N");
					PlayerPrefs.SetString(HatchManager.InstallIdKey, installId);
					PlayerPrefs.Save();
				}
				HatchManager.CurrentPlayer = new HatchPlayer(installId, installId);
				HatchManager.CurrentPlayer.AddPlayFabDisplayName(string.Format("guest-{0}", installId.Substring(0, 6)));
			}
			if (online)
			{
				Singleton<PlayFabManager>.Instance.Logout();
				LoginToPlayFab();
			}
		}

		private void PlayerIsReady()
		{
			// offline_game_progress has no writer in this fork, so there is no
			// alternate offline save to switch to. Do not call ChangePlayer here:
			// it would re-read Progress.dat from disk and could discard progress
			// earned since start-up that the auto-save has not flushed yet.
			HatchManager.m_isLoggedIn = true;
			if (HatchManager.onLoginSuccess != null)
			{
				HatchManager.onLoginSuccess();
			}
		}

		private void LoginToPlayFab()
		{
			PlayFabManager instance = Singleton<PlayFabManager>.Instance;
			instance.OnLogin += new Action<string, string>(OnPlayFabLogin);
			Singleton<PlayFabManager>.Instance.Login(HatchManager.CurrentPlayer);
		}

		private void OnPlayFabLogin(string playFabId, string facebookId)
		{
			PlayFabManager instance = Singleton<PlayFabManager>.Instance;
			instance.OnLogin -= new Action<string, string>(OnPlayFabLogin);
			if (!string.IsNullOrEmpty(playFabId))
			{
				if (HatchManager.onPlayFabLoginSuccess != null)
				{
					HatchManager.onPlayFabLoginSuccess();
				}
				HatchManager.CurrentPlayer.AddPlayFabID(playFabId);
				PlayerIsReady();
			}
			else
			{
				OnLoginError();
			}
		}

		// Per-install PlayFab CustomId. PlayerPrefs already holds the per-install
		// offline progress key, so it is the natural place for this value.
		// Internal for ScreenshotCapture's offline runs.
		internal const string InstallIdKey = "hatch_install_id";

		private static bool m_initialized;

		private static bool m_isLoggedIn;

		private static bool m_hasLoginError;

		public static Action onLoginSuccess;

		public static Action onLoginFailed;

		public static Action onLogout;

		public static Action onPlayFabLoginSuccess;

		public class HatchPlayer
		{
			public HatchPlayer(string hatchID, string hatchCustomerID)
			{
				HatchID = hatchID;
				HatchCustomerID = hatchCustomerID;
			}

			public string HatchID { get; private set; }

			public string HatchCustomerID { get; private set; }

			public string PlayFabID { get; private set; }

			public string PlayFabDisplayName { get; private set; }

			public string FacebookToken { get; private set; }

			public string FacebookID { get; private set; }

			public void AddPlayFabID(string playFabID)
			{
				PlayFabID = playFabID;
			}

			public void AddPlayFabDisplayName(string playFabDisplayName)
			{
				PlayFabDisplayName = playFabDisplayName;
			}
		}
	}
}
