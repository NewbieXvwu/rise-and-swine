using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// Minimal PlayFab client: login plus the read-only calls the game needs.
// Replacing the SDK with this class keeps the old write helpers out of the
// build, so the fork cannot upload data by accident.
public class PlayFabRest
{
	public PlayFabRest(string titleId)
	{
		this.titleId = titleId;
	}

	public string SessionTicket { get; private set; }

	public bool IsLoggedIn => !string.IsNullOrEmpty(this.SessionTicket);

	public string TitleId => this.titleId;

	public void Logout()
	{
		this.SessionTicket = null;
	}

	public IEnumerator Login(string customId, Action<LoginResult> onSuccess, Action<string> onError)
	{
		Hashtable body = new Hashtable
		{
			{ "TitleId", this.titleId },
			{ "CustomId", customId },
			{ "CreateAccount", true }
		};
		yield return this.Send("/Client/LoginWithCustomID", body, false, delegate(Hashtable data)
		{
			this.SessionTicket = GetString(data, "SessionTicket");
			onSuccess?.Invoke(new LoginResult(GetString(data, "PlayFabId")));
		}, onError);
	}

	public IEnumerator GetLeaderboard(string statisticName, int startPosition, int maxCount, Action<LeaderboardResult> onSuccess, Action<string> onError)
	{
		Hashtable body = new Hashtable
		{
			{ "StatisticName", statisticName },
			{ "StartPosition", startPosition },
			{ "MaxResultsCount", maxCount }
		};
		yield return this.Send("/Client/GetLeaderboard", body, true, delegate(Hashtable data)
		{
			onSuccess?.Invoke(ParseLeaderboard(data));
		}, onError);
	}

	public IEnumerator GetLeaderboardAroundPlayer(string statisticName, int maxCount, Action<LeaderboardResult> onSuccess, Action<string> onError)
	{
		Hashtable body = new Hashtable
		{
			{ "StatisticName", statisticName },
			{ "MaxResultsCount", maxCount }
		};
		yield return this.Send("/Client/GetLeaderboardAroundPlayer", body, true, delegate(Hashtable data)
		{
			onSuccess?.Invoke(ParseLeaderboard(data));
		}, onError);
	}

	public IEnumerator GetPlayerStatistics(List<string> statisticNames, Action<PlayerStatisticsResult> onSuccess, Action<string> onError)
	{
		Hashtable body = new Hashtable { { "StatisticNames", ToArrayList(statisticNames) } };
		yield return this.Send("/Client/GetPlayerStatistics", body, true, delegate(Hashtable data)
		{
			PlayerStatisticsResult result = new PlayerStatisticsResult();
			ArrayList statistics = data["Statistics"] as ArrayList;
			if (statistics != null)
			{
				foreach (object value in statistics)
				{
					Hashtable statistic = value as Hashtable;
					if (statistic != null)
					{
						result.Statistics.Add(new StatisticValue
						{
							StatisticName = GetString(statistic, "StatisticName"),
							Value = GetInt(statistic, "Value"),
							Version = GetInt(statistic, "Version")
						});
					}
				}
			}
			onSuccess?.Invoke(result);
		}, onError);
	}

	public IEnumerator GetUserData(string playFabId, List<string> keys, Action<Dictionary<string, string>> onSuccess, Action<string> onError)
	{
		Hashtable body = new Hashtable
		{
			{ "PlayFabId", playFabId },
			{ "Keys", ToArrayList(keys) }
		};
		yield return this.Send("/Client/GetUserData", body, true, delegate(Hashtable data)
		{
			Dictionary<string, string> result = new Dictionary<string, string>();
			Hashtable records = data["Data"] as Hashtable;
			if (records != null)
			{
				foreach (DictionaryEntry entry in records)
				{
					Hashtable record = entry.Value as Hashtable;
					if (record != null)
					{
						result[entry.Key.ToString()] = GetString(record, "Value");
					}
				}
			}
			onSuccess?.Invoke(result);
		}, onError);
	}

	// The King's Favorite seed is title data, so it is a read like the others.
	public IEnumerator GetTitleData(List<string> keys, Action<TitleDataResult> onSuccess, Action<string> onError)
	{
		Hashtable body = new Hashtable { { "Keys", ToArrayList(keys) } };
		yield return this.Send("/Client/GetTitleData", body, true, delegate(Hashtable data)
		{
			TitleDataResult result = new TitleDataResult();
			Hashtable values = data["Data"] as Hashtable;
			if (values != null)
			{
				foreach (DictionaryEntry entry in values)
				{
					result.Data[entry.Key.ToString()] = Convert.ToString(entry.Value, CultureInfo.InvariantCulture);
				}
			}
			onSuccess?.Invoke(result);
		}, onError);
	}

	public IEnumerator ExecuteCloudScript(string functionName, Hashtable parameters, Action<Hashtable> onSuccess, Action<string> onError)
	{
		Hashtable body = new Hashtable { { "FunctionName", functionName } };
		if (parameters != null)
		{
			body["FunctionParameter"] = parameters;
		}
		yield return this.Send("/Client/ExecuteCloudScript", body, true, delegate(Hashtable data)
		{
			onSuccess?.Invoke(data["FunctionResult"] as Hashtable);
		}, onError);
	}

	private IEnumerator Send(string endpoint, Hashtable body, bool authorized, Action<Hashtable> onSuccess, Action<string> onError)
	{
		string json = (body == null) ? "{}" : MiniJSON.jsonEncode(body);
		using (UnityWebRequest request = new UnityWebRequest(this.BaseUrl + endpoint, "POST"))
		{
			request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
			request.downloadHandler = new DownloadHandlerBuffer();
			request.SetRequestHeader("Content-Type", "application/json");
			if (authorized)
			{
				if (!this.IsLoggedIn)
				{
					this.Fail(endpoint, "not logged in", onError);
					yield break;
				}
				request.SetRequestHeader("X-Authorization", this.SessionTicket);
			}
			request.timeout = PlayFabRest.RequestTimeoutSeconds;
			yield return request.SendWebRequest();
			if (request.result != UnityWebRequest.Result.Success)
			{
				this.Fail(endpoint, GetErrorMessage(request), onError);
				yield break;
			}
			Hashtable response = MiniJSON.jsonDecode(request.downloadHandler.text) as Hashtable;
			Hashtable data = (response == null) ? null : response["data"] as Hashtable;
			if (data == null)
			{
				this.Fail(endpoint, "malformed response", onError);
				yield break;
			}
			onSuccess?.Invoke(data);
		}
	}

	private void Fail(string endpoint, string message, Action<string> onError)
	{
		UnityEngine.Debug.LogWarning("[PlayFab] " + endpoint + " failed: " + message);
		onError?.Invoke(message);
	}

	private static string GetErrorMessage(UnityWebRequest request)
	{
		Hashtable response = null;
		if (request.downloadHandler != null && !string.IsNullOrEmpty(request.downloadHandler.text))
		{
			response = MiniJSON.jsonDecode(request.downloadHandler.text) as Hashtable;
		}
		string message = (response == null) ? null : GetString(response, "errorMessage");
		return string.IsNullOrEmpty(message) ? (request.error ?? "request failed") : message;
	}

	private static LeaderboardResult ParseLeaderboard(Hashtable data)
	{
		LeaderboardResult result = new LeaderboardResult();
		ArrayList entries = data["Leaderboard"] as ArrayList;
		if (entries != null)
		{
			foreach (object value in entries)
			{
				Hashtable entry = value as Hashtable;
				if (entry != null)
				{
					result.Leaderboard.Add(new LeaderboardEntry
					{
						PlayFabId = GetString(entry, "PlayFabId"),
						DisplayName = GetString(entry, "DisplayName"),
						StatValue = GetInt(entry, "StatValue"),
						Position = GetInt(entry, "Position")
					});
				}
			}
		}
		return result;
	}

	private static ArrayList ToArrayList(List<string> values)
	{
		ArrayList result = new ArrayList();
		if (values != null)
		{
			foreach (string value in values)
			{
				result.Add(value);
			}
		}
		return result;
	}

	private static string GetString(Hashtable table, string key)
	{
		object value = (table == null) ? null : table[key];
		return (value == null) ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
	}

	private static int GetInt(Hashtable table, string key)
	{
		object value = (table == null) ? null : table[key];
		if (value == null)
		{
			return 0;
		}
		try
		{
			return Convert.ToInt32(value, CultureInfo.InvariantCulture);
		}
		catch
		{
			return 0;
		}
	}

	private string BaseUrl => "https://" + this.titleId + ".playfabapi.com";

	private const int RequestTimeoutSeconds = 10;

	private readonly string titleId;

	public class LoginResult
	{
		public LoginResult(string playFabId)
		{
			this.PlayFabId = playFabId;
		}

		public string PlayFabId { get; private set; }
	}

	public class LeaderboardEntry
	{
		public string PlayFabId { get; set; }

		public string DisplayName { get; set; }

		public int StatValue { get; set; }

		public int Position { get; set; }
	}

	public class LeaderboardResult
	{
		public List<LeaderboardEntry> Leaderboard { get; private set; } = new List<LeaderboardEntry>();
	}

	public class StatisticValue
	{
		public string StatisticName { get; set; }

		public int Value { get; set; }

		public int Version { get; set; }
	}

	public class PlayerStatisticsResult
	{
		public List<StatisticValue> Statistics { get; private set; } = new List<StatisticValue>();
	}

	public class TitleDataResult
	{
		public Dictionary<string, string> Data { get; private set; } = new Dictionary<string, string>();
	}
}
