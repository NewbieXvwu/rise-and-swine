using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RiseAndSwine.Replay;
using UnityEngine;
using UnityEngine.Networking;

namespace RiseAndSwine.Online
{
	// Minimal PlayFab client: login plus the read-only calls the game needs.
	// Newtonsoft's JSON parser is locale-independent and handles Unicode
	// surrogate pairs, unlike the old MiniJSON parser. Replacing the SDK with
	// this class keeps the old write helpers out of the build, so the fork
	// cannot upload data by accident.
	public class PlayFabRest
	{
		public PlayFabRest(string titleId)
		{
			this.titleId = titleId;
		}

		public string SessionTicket { get; private set; }

		public bool IsLoggedIn => !string.IsNullOrEmpty(SessionTicket);

		public string TitleId => titleId;

		public void Logout()
		{
			SessionTicket = null;
		}

		public IEnumerator Login(string customId, Action<LoginResult> onSuccess, Action<string> onError)
		{
			JObject body = new JObject
			{
				{ "TitleId", titleId },
				{ "CustomId", customId },
				{ "CreateAccount", true }
			};
			yield return Send("/Client/LoginWithCustomID", body, false, delegate (JObject data)
			{
				string ticket = GetRequiredString(data, "SessionTicket");
				string playFabId = GetRequiredString(data, "PlayFabId");
				SessionTicket = ticket;
				onSuccess?.Invoke(new LoginResult(playFabId));
			}, onError);
		}

		public IEnumerator GetLeaderboard(string statisticName, int startPosition, int maxCount, Action<LeaderboardResult> onSuccess, Action<string> onError)
		{
			JObject body = new JObject
			{
				{ "StatisticName", statisticName },
				{ "StartPosition", startPosition },
				{ "MaxResultsCount", maxCount }
			};
			yield return Send("/Client/GetLeaderboard", body, true, delegate (JObject data)
			{
				onSuccess?.Invoke(ParseLeaderboard(data));
			}, onError);
		}

		public IEnumerator GetLeaderboardAroundPlayer(string statisticName, int maxCount, Action<LeaderboardResult> onSuccess, Action<string> onError)
		{
			JObject body = new JObject
			{
				{ "StatisticName", statisticName },
				{ "MaxResultsCount", maxCount }
			};
			yield return Send("/Client/GetLeaderboardAroundPlayer", body, true, delegate (JObject data)
			{
				onSuccess?.Invoke(ParseLeaderboard(data));
			}, onError);
		}

		public IEnumerator GetPlayerStatistics(List<string> statisticNames, Action<PlayerStatisticsResult> onSuccess, Action<string> onError)
		{
			JObject body = new JObject { { "StatisticNames", ToJArray(statisticNames) } };
			yield return Send("/Client/GetPlayerStatistics", body, true, delegate (JObject data)
			{
				JArray statistics = data["Statistics"] as JArray;
				if (statistics == null)
				{
					throw new FormatException("GetPlayerStatistics response is missing Statistics.");
				}
				PlayerStatisticsResult result = new PlayerStatisticsResult();
				foreach (JToken token in statistics)
				{
					JObject statistic = token as JObject;
					if (statistic == null)
					{
						throw new FormatException("GetPlayerStatistics returned an invalid entry.");
					}
					result.Statistics.Add(new StatisticValue
					{
						StatisticName = GetRequiredString(statistic, "StatisticName"),
						Value = GetInt(statistic, "Value"),
						Version = GetInt(statistic, "Version")
					});
				}
				onSuccess?.Invoke(result);
			}, onError);
		}

		public IEnumerator GetUserData(string playFabId, List<string> keys, Action<Dictionary<string, string>> onSuccess, Action<string> onError)
		{
			JObject body = new JObject
			{
				{ "PlayFabId", playFabId },
				{ "Keys", ToJArray(keys) }
			};
			yield return Send("/Client/GetUserData", body, true, delegate (JObject data)
			{
				JObject records = data["Data"] as JObject;
				if (records == null)
				{
					throw new FormatException("GetUserData response is missing Data.");
				}
				Dictionary<string, string> result = new Dictionary<string, string>();
				foreach (JProperty property in records.Properties())
				{
					JObject record = property.Value as JObject;
					if (record == null)
					{
						throw new FormatException("GetUserData returned an invalid record for " + property.Name + ".");
					}
					result[property.Name] = GetRequiredString(record, "Value");
				}
				onSuccess?.Invoke(result);
			}, onError);
		}

		// The King's Favorite seed is title data, so it is a read like the others.
		public IEnumerator GetTitleData(List<string> keys, Action<TitleDataResult> onSuccess, Action<string> onError)
		{
			JObject body = new JObject { { "Keys", ToJArray(keys) } };
			yield return Send("/Client/GetTitleData", body, true, delegate (JObject data)
			{
				JObject values = data["Data"] as JObject;
				if (values == null)
				{
					throw new FormatException("GetTitleData response is missing Data.");
				}
				TitleDataResult result = new TitleDataResult();
				foreach (JProperty property in values.Properties())
				{
					result.Data[property.Name] = GetString(property.Value) ?? string.Empty;
				}
				onSuccess?.Invoke(result);
			}, onError);
		}

		public IEnumerator ExecuteCloudScript(string functionName, JObject parameters, Action<JObject> onSuccess, Action<string> onError)
		{
			JObject body = new JObject { { "FunctionName", functionName } };
			if (parameters != null)
			{
				body["FunctionParameter"] = parameters;
			}
			yield return Send("/Client/ExecuteCloudScript", body, true, delegate (JObject data)
			{
				// PlayFab reports script failures inside an HTTP 200 with an Error
				// object and no FunctionResult. Treating that as success made the
				// cake race fall back to week 0 while the leaderboard used the
				// saved week.
				JToken error = data["Error"];
				if (error != null && error.Type != JTokenType.Null)
				{
					JObject errorObject = error as JObject;
					string message = (errorObject == null) ? GetString(error) : GetString(errorObject, "Message");
					throw new InvalidOperationException(string.IsNullOrEmpty(message) ? "Cloud script failed." : message);
				}
				JObject functionResult = data["FunctionResult"] as JObject;
				if (functionResult == null)
				{
					throw new InvalidOperationException("Cloud script returned no result.");
				}
				onSuccess?.Invoke(functionResult);
			}, onError);
		}

		private IEnumerator Send(string endpoint, JObject body, bool authorized, Action<JObject> onSuccess, Action<string> onError)
		{
			// A SimHost must not reach the network (ReplayFixture.Offline): the
			// call fails as it does when PlayFab cannot be reached, unsent.
			if (ReplayFixture.Offline)
			{
				Fail(endpoint, "the SimHost is offline", onError);
				yield break;
			}
			string json = (body == null) ? "{}" : body.ToString(Formatting.None);
			using (UnityWebRequest request = new UnityWebRequest(BaseUrl + endpoint, "POST"))
			{
				request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
				request.downloadHandler = new DownloadHandlerBuffer();
				request.SetRequestHeader("Content-Type", "application/json");
				if (authorized)
				{
					if (!IsLoggedIn)
					{
						Fail(endpoint, "not logged in", onError);
						yield break;
					}
					request.SetRequestHeader("X-Authorization", SessionTicket);
				}
				request.timeout = PlayFabRest.RequestTimeoutSeconds;
				yield return request.SendWebRequest();
				if (request.result != UnityWebRequest.Result.Success)
				{
					Fail(endpoint, GetErrorMessage(request), onError);
					yield break;
				}
				JObject response;
				try
				{
					response = JObject.Parse(request.downloadHandler.text);
				}
				catch (Exception exception)
				{
					Fail(endpoint, "malformed response: " + exception.Message, onError);
					yield break;
				}
				JObject data = response["data"] as JObject;
				if (data == null)
				{
					Fail(endpoint, "response is missing data", onError);
					yield break;
				}
				try
				{
					onSuccess?.Invoke(data);
				}
				catch (Exception exception)
				{
					Fail(endpoint, exception.Message, onError);
				}
			}
		}

		private void Fail(string endpoint, string message, Action<string> onError)
		{
			UnityEngine.Debug.LogWarning("[PlayFab] " + endpoint + " failed: " + message);
			onError?.Invoke(message);
		}

		private static string GetErrorMessage(UnityWebRequest request)
		{
			string text = (request.downloadHandler == null) ? null : request.downloadHandler.text;
			if (!string.IsNullOrEmpty(text))
			{
				try
				{
					JObject response = JObject.Parse(text);
					string message = GetString(response, "errorMessage");
					if (!string.IsNullOrEmpty(message))
					{
						return message;
					}
				}
				catch
				{
				}
			}
			return string.IsNullOrEmpty(request.error) ? "request failed" : request.error;
		}

		private static LeaderboardResult ParseLeaderboard(JObject data)
		{
			JArray entries = data["Leaderboard"] as JArray;
			if (entries == null)
			{
				throw new FormatException("leaderboard response is missing Leaderboard");
			}
			LeaderboardResult result = new LeaderboardResult();
			foreach (JToken token in entries)
			{
				JObject entry = token as JObject;
				if (entry == null)
				{
					throw new FormatException("leaderboard response has an invalid entry");
				}
				result.Leaderboard.Add(new LeaderboardEntry
				{
					PlayFabId = GetRequiredString(entry, "PlayFabId"),
					DisplayName = GetString(entry, "DisplayName"),
					StatValue = GetInt(entry, "StatValue"),
					Position = GetInt(entry, "Position")
				});
			}
			return result;
		}

		private static JArray ToJArray(List<string> values)
		{
			JArray result = new JArray();
			if (values != null)
			{
				foreach (string value in values)
				{
					result.Add(value);
				}
			}
			return result;
		}

		private static string GetString(JObject table, string key)
		{
			return (table == null) ? null : GetString(table[key]);
		}

		private static string GetString(JToken value)
		{
			if (value == null || value.Type == JTokenType.Null || value.Type == JTokenType.Undefined)
			{
				return null;
			}
			if (value.Type == JTokenType.String)
			{
				return (string)value;
			}
			JValue scalar = value as JValue;
			if (scalar == null)
			{
				return value.ToString(Formatting.None);
			}
			return Convert.ToString(scalar.Value, CultureInfo.InvariantCulture);
		}

		private static string GetRequiredString(JObject table, string key)
		{
			string value = GetString(table, key);
			if (string.IsNullOrEmpty(value))
			{
				throw new FormatException("response is missing " + key);
			}
			return value;
		}

		private static int GetInt(JObject table, string key)
		{
			JToken value = (table == null) ? null : table[key];
			if (value == null || value.Type == JTokenType.Null || value.Type == JTokenType.Undefined)
			{
				throw new FormatException("response is missing " + key);
			}
			JValue scalar = value as JValue;
			if (scalar == null)
			{
				throw new FormatException("response has an invalid " + key);
			}
			try
			{
				return Convert.ToInt32(scalar.Value, CultureInfo.InvariantCulture);
			}
			catch (Exception exception)
			{
				throw new FormatException("response has an invalid " + key + ": " + exception.Message);
			}
		}

		private string BaseUrl => "https://" + titleId + ".playfabapi.com";

		private const int RequestTimeoutSeconds = 10;

		private readonly string titleId;

		public class LoginResult
		{
			public LoginResult(string playFabId)
			{
				PlayFabId = playFabId;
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
}
