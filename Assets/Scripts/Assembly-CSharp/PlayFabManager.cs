using System;
using System.Collections.Generic;
using UnityEngine;

public class PlayFabManager : Singleton<PlayFabManager>
{
	public PlayFabLeaderboard Leaderboard { get; private set; }

	public PlayFabMatchMaking MatchMaking { get; private set; }

	public PlayFabUserHandling Users { get; private set; }

	public PlayFabRest Rest { get; private set; }

	public bool Initialized
	{
		get
		{
			return this.Rest != null && this.Rest.IsLoggedIn;
		}
	}

	private void Awake()
	{
		base.SetAsPersistant();
		this.Rest = new PlayFabRest(this.GetPlayFabTitleID());
		this.Leaderboard = base.gameObject.AddComponent<PlayFabLeaderboard>();
		this.MatchMaking = base.gameObject.AddComponent<PlayFabMatchMaking>();
		this.Users = base.gameObject.AddComponent<PlayFabUserHandling>();
		HatchManager.onLogout = (Action)Delegate.Combine(HatchManager.onLogout, new Action(this.Logout));
	}

	public string GetPlayFabTitleID()
	{
		if (HatchManager.IsProductionBuild())
		{
			return this.productionTitleID;
		}
		return this.devTitleID;
	}

	public void Login(HatchManager.HatchPlayer player)
	{
		base.StartCoroutine(this.Rest.Login(player.HatchID, new Action<PlayFabRest.LoginResult>(this.OnLoginSuccess), new Action<string>(this.OnLoginError)));
	}

	private void OnLoginSuccess(PlayFabRest.LoginResult result)
	{
		if (this.OnLogin != null)
		{
			this.OnLogin(result.PlayFabId, string.Empty);
		}
	}

	private void OnLoginError(string error)
	{
		UnityEngine.Debug.LogWarning("[PlayFabManager] Login failed: " + error);
		if (this.Rest != null)
		{
			this.Rest.Logout();
		}
		if (this.OnLogin != null)
		{
			this.OnLogin(string.Empty, string.Empty);
		}
	}

	public void Logout()
	{
		if (this.Rest != null)
		{
			this.Rest.Logout();
		}
	}

	public void GetTitleData(List<string> keys, Action<PlayFabRest.TitleDataResult> cb, Action<string> errorCb)
	{
		base.StartCoroutine(this.Rest.GetTitleData(keys, cb, errorCb));
	}

	[SerializeField]
	private string productionTitleID = "27DC";

	[SerializeField]
	private string devTitleID = "7988";

	public Action<string, string> OnLogin;
}
