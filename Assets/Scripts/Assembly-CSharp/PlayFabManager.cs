using PlayFab;
using PlayFab.ClientModels;
using PlayFab.Json;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public class PlayFabManager : Singleton<PlayFabManager>
{
	public PlayFabLeaderboard Leaderboard { get; private set; }

	public PlayFabMatchMaking MatchMaking { get; private set; }

	public PlayFabUserHandling Users { get; private set; }

	public bool Initialized
	{
		get
		{
			return this.initialized;
		}
	}

	public string SessionTicket { get; private set; }

	private void Awake()
	{
		base.SetAsPersistant();
		this.initialized = false;
		PlayFabSettings.TitleId = this.GetPlayFabTitleID();
		this.Leaderboard = base.gameObject.AddComponent<PlayFabLeaderboard>();
		this.MatchMaking = base.gameObject.AddComponent<PlayFabMatchMaking>();
		this.Users = base.gameObject.AddComponent<PlayFabUserHandling>();
		HatchManager.onLogout = (Action)Delegate.Combine(HatchManager.onLogout, new Action(this.Logout));
	}

	private string GetPlayFabTitleID()
	{
		if (HatchManager.IsProductionBuild())
		{
			return this.productionTitleID;
		}
		return this.devTitleID;
	}

	private void ResetCakeRacePersonalBests()
	{
		for (int i = 0; i < 7; i++)
		{
			string key = string.Format("cake_race_track_{0}_pb", i);
			if (GameProgress.HasKey(key, GameProgress.Location.Local, null))
			{
				GameProgress.DeleteKey(key, GameProgress.Location.Local);
			}
		}
	}

	private bool HasCakeRacePersonalBests()
	{
		for (int i = 0; i < 7; i++)
		{
			string key = string.Format("cake_race_track_{0}_pb", i);
			if (GameProgress.HasKey(key, GameProgress.Location.Local, null))
			{
				return true;
			}
		}
		return false;
	}

	public void Login(HatchManager.HatchPlayer player)
	{
		GetPlayerCombinedInfoRequestParams infoRequestParameters = new GetPlayerCombinedInfoRequestParams
		{
			GetUserAccountInfo = true,
			GetPlayerStatistics = true
		};
		LoginWithCustomIDRequest request2 = new LoginWithCustomIDRequest
		{
			TitleId = this.GetPlayFabTitleID(),
			CustomId = player.HatchID,
			CreateAccount = new bool?(true),
			InfoRequestParameters = infoRequestParameters
		};
		PlayFabClientAPI.LoginWithCustomID(request2, new Action<LoginResult>(this.OnLoginSuccess), new Action<PlayFabError>(this.OnLoginError), null, null);
	}

	private void OnLoginSuccess(LoginResult result)
	{
		string arg = string.Empty;
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("[PlayFabManager] - OnLoginSuccessfull!\n");
		stringBuilder.AppendFormat("SessionTicket: {0}\n", result.SessionTicket);
		stringBuilder.AppendFormat("PlayFabId: {0}\n", result.PlayFabId);
		stringBuilder.AppendFormat("NewlyCreated: {0}\n", result.NewlyCreated);
		stringBuilder.AppendFormat("LastLoginTime: {0}\n", result.LastLoginTime);
		if (result.CustomData != null && result.CustomData is JsonObject)
		{
			stringBuilder.AppendLine("CustomData: " + JsonWrapper.SerializeObject(result.CustomData));
		}
		bool flag = this.HasCakeRacePersonalBests();
		GameProgress.DeleteKey("Statistics_" + PlayFabLeaderboard.Leaderboard.CakeRaceWins.ToString(), GameProgress.Location.Local);
		GameProgress.DeleteKey("Statistics_" + PlayFabLeaderboard.Leaderboard.CakeRaceWins.ToString() + "_Version", GameProgress.Location.Local);
		if (result.InfoResultPayload != null)
		{
			stringBuilder.Append("InfoResultPayload.AccountInfo:\n");
			UserAccountInfo accountInfo = result.InfoResultPayload.AccountInfo;
			if (accountInfo != null && accountInfo.TitleInfo != null)
			{
				stringBuilder.AppendFormat("DisplayName: {0}\n", accountInfo.TitleInfo.DisplayName);
				// This fork never sets a title display name, so keep the locally
				// generated one as the fallback instead of overwriting it with null.
				if (!string.IsNullOrEmpty(accountInfo.TitleInfo.DisplayName))
				{
					HatchManager.CurrentPlayer.AddPlayFabDisplayName(accountInfo.TitleInfo.DisplayName);
				}
			}
			if (accountInfo != null && accountInfo.FacebookInfo != null)
			{
				arg = accountInfo.FacebookInfo.FacebookId;
			}
			stringBuilder.Append("InfoResultPayload.PlayerStatistics:\n");
			List<StatisticValue> playerStatistics = result.InfoResultPayload.PlayerStatistics;
			if (playerStatistics != null)
			{
				foreach (StatisticValue statisticValue in playerStatistics)
				{
					stringBuilder.AppendFormat("{0}: {1}\n", statisticValue.StatisticName, statisticValue.Value);
					GameProgress.SetInt("Statistics_" + statisticValue.StatisticName, statisticValue.Value, GameProgress.Location.Local);
					GameProgress.SetInt("Statistics_" + statisticValue.StatisticName + "_Version", (int)statisticValue.Version, GameProgress.Location.Local);
					if (statisticValue.StatisticName == PlayFabLeaderboard.Leaderboard.CakeRaceWins.ToString() && flag && statisticValue.Value <= 0)
					{
						this.ResetCakeRacePersonalBests();
					}
				}
			}
		}
		stringBuilder.AppendLine("result.Request: " + result.Request.ToString());
		this.SessionTicket = result.SessionTicket;
		this.initialized = true;
		if (this.OnLogin != null)
		{
			this.OnLogin(result.PlayFabId, arg);
		}
	}

	private void OnLoginError(PlayFabError error)
	{
		if (this.OnLogin != null)
		{
			this.OnLogin(string.Empty, string.Empty);
		}
	}

	public void Logout()
	{
		this.initialized = false;
	}

	public void GetTitleData(List<string> keys, Action<GetTitleDataResult> cb, Action<PlayFabError> errorCb)
	{
		GetTitleDataRequest request = new GetTitleDataRequest
		{
			Keys = keys
		};
		PlayFabClientAPI.GetTitleData(request, cb, errorCb, null, null);
	}

	[SerializeField]
	private string productionTitleID = "27DC";

	[SerializeField]
	private string devTitleID = "7988";

	private bool initialized;

	public Action<string, string> OnLogin;
}
