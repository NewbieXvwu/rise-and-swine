using System;
using System.Collections.Generic;
using System.Text;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>An opponent's run in a cake race: who it was and when they collected each cake. It is read from the server's JSON or built for the offline opponent.</summary>
	public class CakeRaceReplay
	{
		public CakeRaceReplay(string uniqueIdentifier, string playerName, int playerLevel, bool kingsFavoriteUsed, Dictionary<int, int> collectTimes)
		{
			this.uniqueIdentifier = uniqueIdentifier;
			this.playerName = playerName;
			this.playerLevel = playerLevel;
			this.kingsFavoriteUsed = kingsFavoriteUsed;
			this.collectTimes = collectTimes;
			IsValid = true;
		}

		public CakeRaceReplay(string jsonString)
		{
			try
			{
				bool parseFailed = false;
				Dictionary<string, object> jsonObject = JsonValue.DecodeObject(jsonString);
				if (jsonObject != null)
				{
					object rawValue;
					// A missing field makes the replay invalid; CakeRaceMenu reports an invalid replay and races the default one.
					if (jsonObject.TryGetValue("uniqueIdentifier", out rawValue))
					{
						uniqueIdentifier = (string)rawValue;
					}
					else
					{
						parseFailed = true;
					}
					// A missing field makes the replay invalid; CakeRaceMenu reports an invalid replay and races the default one.
					if (jsonObject.TryGetValue("playerName", out rawValue))
					{
						playerName = (string)rawValue;
					}
					else
					{
						parseFailed = true;
					}
					// A missing field makes the replay invalid; CakeRaceMenu reports an invalid replay and races the default one.
					if (jsonObject.TryGetValue("playerLevel", out rawValue))
					{
						int parsedLevel;
						if (int.TryParse((string)rawValue, out parsedLevel))
						{
							playerLevel = parsedLevel;
						}
					}
					else
					{
						parseFailed = true;
					}
					int parsedKingsFavorite;
					// Optional: a replay without the field did not use the King's favorite.
					if (jsonObject.TryGetValue("kingsFavorite", out rawValue) && int.TryParse((string)rawValue, out parsedKingsFavorite))
					{
						kingsFavoriteUsed = (parsedKingsFavorite != 0);
					}
					collectTimes = new Dictionary<int, int>();
					// A missing field makes the replay invalid; CakeRaceMenu reports an invalid replay and races the default one.
					if (jsonObject.TryGetValue("collectTimes", out rawValue) && rawValue is Dictionary<string, object>)
					{
						foreach (KeyValuePair<string, object> collectTimeEntry in (Dictionary<string, object>)rawValue)
						{
							int cakeIndex;
							int collectTime;
							if (int.TryParse(collectTimeEntry.Key, out cakeIndex) && int.TryParse((string)collectTimeEntry.Value, out collectTime))
							{
								collectTimes.Add(cakeIndex, collectTime);
							}
						}
					}
					else
					{
						parseFailed = true;
					}
				}
				else
				{
					parseFailed = true;
				}
				IsValid = !parseFailed;
			}
			catch
			{
				IsValid = false;
			}
		}

		public string UniqueIdentifier
		{
			get
			{
				return uniqueIdentifier;
			}
		}

		public string PlayerName
		{
			get
			{
				return playerName;
			}
		}

		public int PlayerLevel
		{
			get
			{
				return playerLevel;
			}
		}

		public bool HasKingsFavoritePart
		{
			get
			{
				return kingsFavoriteUsed;
			}
		}

		public bool IsValid { get; private set; }

		// True for the replay built by OfflineCakeRace. The HUD uses it to
		// localise the opponent name; online replays keep the player's name.
		public bool IsLocallyGenerated { get; private set; }

		public int CakesCollected
		{
			get
			{
				int collectedCount = 0;
				foreach (KeyValuePair<int, int> collectTimeEntry in collectTimes)
				{
					if (collectTimeEntry.Key >= 0)
					{
						collectedCount++;
					}
				}
				return collectedCount;
			}
		}

		public void SetPlayerLevel(int level)
		{
			playerLevel = level;
		}

		public string GetPlayerName()
		{
			string name = "guest";
			if (!string.IsNullOrEmpty(playerName))
			{
				if (playerName.Contains("|"))
				{
					string[] nameParts = PlayerName.Split(new char[]
					{
						'|'
					});
					name = nameParts[0];
				}
				else
				{
					name = playerName;
				}
			}
			return name;
		}

		public int GetCollectedCakeCount()
		{
			if (collectTimes != null)
			{
				return collectTimes.Count;
			}
			return 0;
		}

		public int GetCakeCollectTime(int index)
		{
			if (collectTimes.ContainsKey(index))
			{
				return collectTimes[index];
			}
			return -1;
		}

		public Dictionary<int, int> GetAllCakeCollectedTimes()
		{
			return collectTimes;
		}

		public void SetPlayerName(string playerName)
		{
			this.playerName = playerName;
		}

		public void SetLocallyGenerated()
		{
			IsLocallyGenerated = true;
		}

		public void SetCollectedCake(int cakeIndex, int collectTime)
		{
			if (collectTimes == null)
			{
				collectTimes = new Dictionary<int, int>();
			}
			if (collectTimes.ContainsKey(cakeIndex))
			{
				collectTimes[cakeIndex] = collectTime;
			}
			else
			{
				collectTimes.Add(cakeIndex, collectTime);
			}
		}

		public void SetKingsFavoritePartUsed(bool newState = true)
		{
			kingsFavoriteUsed = newState;
		}

		public static int TotalScore(CakeRaceReplay replay)
		{
			if (replay == null)
			{
				return 0;
			}
			int totalScore = 0;
			foreach (KeyValuePair<int, int> collectTimeEntry in replay.GetAllCakeCollectedTimes())
			{
				totalScore += CalculateCakeScore(collectTimeEntry.Key < 0, collectTimeEntry.Value, replay.PlayerLevel, replay.HasKingsFavoritePart);
			}
			return totalScore;
		}

		public static int CalculateCakeScore(bool explosion, int collectTime, int playerLevel, bool kingsFavoritePartUsed = false)
		{
			float kingsFavoriteBonus = Singleton<GameConfigurationManager>.Instance.GetValue<float>("cake_race", "kings_favorite_bonus");
			kingsFavoriteBonus = Mathf.Clamp(kingsFavoriteBonus, 1f, float.MaxValue);
			return Mathf.FloorToInt(((!explosion) ? 1f : 0.1f) * (float)collectTime * (float)Mathf.Clamp(playerLevel, 1, 30) * ((!kingsFavoritePartUsed) ? 1f : kingsFavoriteBonus));
		}

		public string TrimmedString()
		{
			int collectTimeCount = collectTimes.Count;
			int writtenCount = 0;
			StringBuilder builder = new StringBuilder();
			builder.Append("{");
			builder.Append("\"uniqueIdentifier\":\"" + uniqueIdentifier + "\",");
			builder.Append("\"playerName\":\"" + playerName + "\",");
			builder.Append("\"playerLevel\":\"" + playerLevel.ToString() + "\",");
			builder.Append("\"kingsFavorite\":\"" + ((!kingsFavoriteUsed) ? "0" : "1") + "\",");
			builder.Append("\"collectTimes\":{");
			foreach (KeyValuePair<int, int> collectTimeEntry in collectTimes)
			{
				builder.Append(string.Concat(new string[]
				{
					"\"",
					collectTimeEntry.Key.ToString(),
					"\":\"",
					collectTimeEntry.Value.ToString(),
					"\""
				}));
				if (writtenCount < collectTimeCount - 1)
				{
					builder.Append(",");
				}
				writtenCount++;
			}
			builder.Append("}}");
			return builder.ToString();
		}

		public override string ToString()
		{
			int collectTimeCount = (collectTimes != null) ? collectTimes.Count : 0;
			int writtenCount = 0;
			StringBuilder builder = new StringBuilder();
			builder.AppendLine("{");
			builder.AppendLine("    \"uniqueIdentifier\":\"" + uniqueIdentifier + "\",");
			builder.AppendLine("    \"playerName\":\"" + playerName + "\",");
			builder.AppendLine("    \"playerLevel\":\"" + playerLevel.ToString() + "\",");
			builder.AppendLine("    \"kingsFavorite\":\"" + ((!kingsFavoriteUsed) ? "0" : "1") + "\",");
			builder.AppendLine("    \"collectTimes\": {");
			foreach (KeyValuePair<int, int> collectTimeEntry in collectTimes)
			{
				builder.Append(string.Concat(new string[]
				{
					"        \"",
					collectTimeEntry.Key.ToString(),
					"\":\"",
					collectTimeEntry.Value.ToString(),
					"\""
				}));
				if (writtenCount < collectTimeCount - 1)
				{
					builder.AppendLine(",");
				}
				writtenCount++;
			}
			builder.AppendLine();
			builder.AppendLine("    }");
			builder.AppendLine("}");
			return builder.ToString();
		}

		private string uniqueIdentifier;

		private string playerName;

		private int playerLevel;

		private bool kingsFavoriteUsed;

		private Dictionary<int, int> collectTimes;
	}
}
