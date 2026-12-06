using System;
using Newtonsoft.Json.Linq;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class PlayFabMatchMaking : MonoBehaviour
	{
		public void FindOpponentReplay(int trackIndex, int playerLevel, int handiCap, Action<string> callback)
		{
			if (!Singleton<PlayFabManager>.Instance.Initialized)
			{
				CakeRaceMenu.UseDefaultReplay = true;
				if (callback != null)
				{
					callback(string.Empty);
				}
				return;
			}
			JObject parameters = new JObject
			{
				{ "trackIndex", trackIndex },
				{ "playerLevel", playerLevel },
				{ "handicap", handiCap }
			};
			StartCoroutine(Singleton<PlayFabManager>.Instance.Rest.ExecuteCloudScript("fetchOpponentReplay", parameters, delegate (JObject functionResult)
			{
				string replay = string.Empty;
				JObject replayObject = functionResult["replay"] as JObject;
				if (replayObject != null)
				{
					replay = GetString(replayObject, "Value");
				}
				else
				{
					CakeRaceMenu.UseDefaultReplay = true;
				}
				if (callback != null)
				{
					callback(replay);
				}
			}, delegate (string error)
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
				if (callback != null)
				{
					callback(string.Empty, string.Empty);
				}
				return;
			}
			StartCoroutine(Singleton<PlayFabManager>.Instance.Rest.ExecuteCloudScript("fetchCakeRaceWeek", null, delegate (JObject functionResult)
			{
				string week = GetString(functionResult, "week");
				string daysLeft = GetString(functionResult, "daysleft");
				if (callback != null)
				{
					callback(week, daysLeft);
				}
			}, delegate (string error)
			{
				if (callback != null)
				{
					callback(string.Empty, string.Empty);
				}
			}));
		}

		private static string GetString(JObject table, string key)
		{
			if (table == null)
			{
				return string.Empty;
			}
			JToken value = table[key];
			return (value == null) ? string.Empty : value.ToString();
		}
	}
}
