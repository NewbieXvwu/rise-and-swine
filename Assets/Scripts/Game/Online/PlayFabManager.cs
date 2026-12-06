using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Online
{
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
				return Rest != null && Rest.IsLoggedIn;
			}
		}

		private void Awake()
		{
			SetAsPersistant();
			Rest = new PlayFabRest(GetPlayFabTitleID());
			Leaderboard = gameObject.AddComponent<PlayFabLeaderboard>();
			MatchMaking = gameObject.AddComponent<PlayFabMatchMaking>();
			Users = gameObject.AddComponent<PlayFabUserHandling>();
			HatchManager.onLogout += new Action(Logout);
		}

		public string GetPlayFabTitleID()
		{
			if (HatchManager.IsProductionBuild())
			{
				return productionTitleID;
			}
			return devTitleID;
		}

		public void Login(HatchManager.HatchPlayer player)
		{
			StartCoroutine(Rest.Login(player.HatchID, new Action<PlayFabRest.LoginResult>(OnLoginSuccess), new Action<string>(OnLoginError)));
		}

		private void OnLoginSuccess(PlayFabRest.LoginResult result)
		{
			if (OnLogin != null)
			{
				OnLogin(result.PlayFabId, string.Empty);
			}
		}

		private void OnLoginError(string error)
		{
			UnityEngine.Debug.LogWarning("[PlayFabManager] Login failed: " + error);
			if (Rest != null)
			{
				Rest.Logout();
			}
			if (OnLogin != null)
			{
				OnLogin(string.Empty, string.Empty);
			}
		}

		public void Logout()
		{
			if (Rest != null)
			{
				Rest.Logout();
			}
		}

		public void GetTitleData(List<string> keys, Action<PlayFabRest.TitleDataResult> cb, Action<string> errorCb)
		{
			StartCoroutine(Rest.GetTitleData(keys, cb, errorCb));
		}

		[SerializeField]
		private string productionTitleID = "27DC";

		[SerializeField]
		private string devTitleID = "7988";

		public Action<string, string> OnLogin;
	}
}
