using System;
using System.Collections;
using UnityEngine;

public class PlayFabMatchMaking : MonoBehaviour
{
	public void FindOpponentReplay(int trackIndex, int playerLevel, int handiCap, Action<string> callback)
	{
		if (!Singleton<PlayFabManager>.Instance.Initialized)
		{
			return;
		}
		Hashtable parameters = new Hashtable();
		parameters["trackIndex"] = trackIndex;
		parameters["playerLevel"] = playerLevel;
		parameters["handicap"] = handiCap;
		base.StartCoroutine(Singleton<PlayFabManager>.Instance.Rest.ExecuteCloudScript("fetchOpponentReplay", parameters, delegate(Hashtable functionResult)
		{
			string replay = string.Empty;
			Hashtable replayObject = (functionResult == null) ? null : functionResult["replay"] as Hashtable;
			if (replayObject != null && replayObject["Value"] != null)
			{
				replay = replayObject["Value"].ToString();
			}
			else if (functionResult != null)
			{
				CakeRaceMenu.UseDefaultReplay = true;
			}
			if (callback != null)
			{
				callback(replay);
			}
		}, delegate(string error)
		{
			CakeRaceMenu.UseDefaultReplay = true;
			if (callback != null)
			{
				callback(string.Empty);
			}
		}));
	}

	public void GetCakeRaceWeek(Action<string, string> callback)
	{
		if (!Singleton<PlayFabManager>.Instance.Initialized)
		{
			return;
		}
		base.StartCoroutine(Singleton<PlayFabManager>.Instance.Rest.ExecuteCloudScript("fetchCakeRaceWeek", null, delegate(Hashtable functionResult)
		{
			string week = GetString(functionResult, "week");
			string daysLeft = GetString(functionResult, "daysleft");
			if (callback != null)
			{
				callback(week, daysLeft);
			}
		}, delegate(string error)
		{
			if (callback != null)
			{
				callback(string.Empty, string.Empty);
			}
		}));
	}

	private static string GetString(Hashtable table, string key)
	{
		object value = (table == null) ? null : table[key];
		return (value == null) ? string.Empty : value.ToString();
	}
}
