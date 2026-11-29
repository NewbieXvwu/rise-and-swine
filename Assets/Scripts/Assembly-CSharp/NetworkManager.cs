using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

public class NetworkManager : Singleton<NetworkManager>
{
	public bool HasNetworkAccess => this.connected;

	private void Awake()
	{
		this.connected = false;
		this.checking = false;
		this.lastCheck = -1f;
	}

	private void Start()
	{
		base.SetAsPersistant();
	}

	private void OnApplicationFocus(bool focusStatus)
	{
		// Returning from the background can change connectivity, so the next
		// CheckAccess must not reuse the cached result.
		if (focusStatus)
		{
			this.lastCheck = -1f;
			if (!this.checking)
			{
				base.StartCoroutine(this.CheckAccess(NetworkManager.CheckTimeout));
			}
		}
	}

	public void CheckAccess(OnCheckResponseDelegate OnResponse)
	{
		if (OnResponse == null)
		{
			return;
		}
		// lastCheck is negative until the first check has finished.
		if (this.lastCheck >= 0f && Time.realtimeSinceStartup - this.lastCheck < NetworkManager.MinimumInterval)
		{
			OnResponse(this.connected);
			return;
		}
		this.OnCheckResponse = (OnCheckResponseDelegate)Delegate.Combine(this.OnCheckResponse, OnResponse);
		if (!this.checking)
		{
			base.StartCoroutine(this.CheckAccess(NetworkManager.CheckTimeout));
		}
	}

	public void UnsubscribeFromResponse(OnCheckResponseDelegate OnResponse)
	{
		this.OnCheckResponse = (OnCheckResponseDelegate)Delegate.Remove(this.OnCheckResponse, OnResponse);
	}

	private void Update()
	{
		if (!this.continousCheck || this.checking)
		{
			return;
		}
		if (this.lastCheck >= 0f && Time.realtimeSinceStartup - this.lastCheck < NetworkManager.UpdateInterval)
		{
			return;
		}
		base.StartCoroutine(this.CheckAccess(NetworkManager.CheckTimeout));
	}

	private IEnumerator CheckAccess(float timeout)
	{
		if (this.checking)
		{
			yield break;
		}
		this.checking = true;
		bool online = false;
		using (UnityWebRequest request = UnityWebRequest.Head(this.TitleEndpoint))
		{
			request.timeout = (int)timeout;
			yield return request.SendWebRequest();
			// An HTTP error still proves that the title endpoint is reachable;
			// only a transport failure means the player is offline.
			online = request.result != UnityWebRequest.Result.ConnectionError && request.result != UnityWebRequest.Result.DataProcessingError;
		}
		bool changed = online != this.connected;
		this.connected = online;
		this.lastCheck = Time.realtimeSinceStartup;
		this.checking = false;
		OnCheckResponseDelegate callbacks = this.OnCheckResponse;
		this.OnCheckResponse = null;
		callbacks?.Invoke(online);
		if (changed)
		{
			this.OnNetworkChange?.Invoke(online);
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
