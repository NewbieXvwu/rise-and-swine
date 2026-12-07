using System;
using System.Collections;
using RiseAndSwine.Core;
using RiseAndSwine.Replay;
using UnityEngine;
using UnityEngine.Networking;

namespace RiseAndSwine.Online
{
	public class NetworkManager : Singleton<NetworkManager>
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
			NetworkManager.SkipNetworkChecksForTests = false;
#endif
		}

#if UNITY_EDITOR || RS_PLAYER_REPLAY
		// Keeps headless test sessions from leaving live UnityWebRequests in flight across domain reloads.
		internal static bool SkipNetworkChecksForTests;
#endif

		public bool HasNetworkAccess => connected;

		// No request at all: headless Editor tests, and a SimHost, which must not
		// reach the network (ReplayFixture.Offline). Every check then answers
		// "offline", as it does when the player has no connection.
		private static bool Offline
		{
			get
			{
#if UNITY_EDITOR
				if (SkipNetworkChecksForTests)
				{
					return true;
				}
#endif
				return ReplayFixture.Offline;
			}
		}

		private void Awake()
		{
			connected = false;
			checking = false;
			lastCheck = -1f;
		}

		private void Start()
		{
			SetAsPersistant();
		}

		private void OnApplicationFocus(bool focusStatus)
		{
			if (Offline)
			{
				return;
			}
			// Returning from the background can change connectivity, so the next
			// CheckAccess must not reuse the cached result.
			if (focusStatus)
			{
				lastCheck = -1f;
				if (!checking)
				{
					StartCoroutine(CheckAccess(NetworkManager.CheckTimeout));
				}
			}
		}

		public void CheckAccess(OnCheckResponseDelegate OnResponse)
		{
			if (OnResponse == null)
			{
				return;
			}
			if (Offline)
			{
				OnResponse(false);
				return;
			}
			// lastCheck is negative until the first check has finished.
			if (lastCheck >= 0f && Time.realtimeSinceStartup - lastCheck < NetworkManager.MinimumInterval)
			{
				OnResponse(connected);
				return;
			}
			OnCheckResponse += OnResponse;
			if (!checking)
			{
				StartCoroutine(CheckAccess(NetworkManager.CheckTimeout));
			}
		}

		public void UnsubscribeFromResponse(OnCheckResponseDelegate OnResponse)
		{
			OnCheckResponse -= OnResponse;
		}

		private void Update()
		{
			if (Offline)
			{
				return;
			}
			if (!continousCheck || checking)
			{
				return;
			}
			if (lastCheck >= 0f && Time.realtimeSinceStartup - lastCheck < NetworkManager.UpdateInterval)
			{
				return;
			}
			StartCoroutine(CheckAccess(NetworkManager.CheckTimeout));
		}

		private IEnumerator CheckAccess(float timeout)
		{
			if (checking)
			{
				yield break;
			}
			checking = true;
			bool online = false;
			using (UnityWebRequest request = UnityWebRequest.Head(TitleEndpoint))
			{
				request.timeout = (int)timeout;
				yield return request.SendWebRequest();
				// An HTTP error still proves that the title endpoint is reachable;
				// only a transport failure means the player is offline.
				online = request.result != UnityWebRequest.Result.ConnectionError && request.result != UnityWebRequest.Result.DataProcessingError;
			}
			bool changed = online != connected;
			connected = online;
			lastCheck = Time.realtimeSinceStartup;
			checking = false;
			OnCheckResponseDelegate callbacks = OnCheckResponse;
			OnCheckResponse = null;
			callbacks?.Invoke(online);
			if (changed)
			{
				OnNetworkChange?.Invoke(online);
			}
		}

		private string TitleEndpoint
		{
			get
			{
				PlayFabManager manager = Singleton<PlayFabManager>.Instance;
				string titleId = (manager != null) ? manager.GetPlayFabTitleID() : (HatchManager.IsProductionBuild() ? "27DC" : "7988");
				return "https://" + titleId + ".playfabapi.com/";
			}
		}

		public OnNetworkChangedDelegate OnNetworkChange;

		private OnCheckResponseDelegate OnCheckResponse;

		private const float MinimumInterval = 10f;

		private const float UpdateInterval = 10f;

		private const float CheckTimeout = 10f;

		[SerializeField]
		private bool continousCheck;

		private bool connected;

		private bool checking;

		private float lastCheck;

		public delegate void OnNetworkChangedDelegate(bool hasNetwork);

		public delegate void OnCheckResponseDelegate(bool hasNetwork);
	}
}
