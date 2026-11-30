using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace CakeRace
{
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

		public CakeRaceReplay(string jsonString) : this(jsonString, JsonValue.DecodeObject)
		{
		}

		// Reads with the given decoder, so the MiniJSON and Newtonsoft readers
		// can be compared on the same replays (F4 step 3).
		internal CakeRaceReplay(string jsonString, Func<string, Dictionary<string, object>> decode)
		{
			try
			{
				bool flag = false;
				Dictionary<string, object> data = decode(jsonString);
				if (data != null)
				{
					object value;
					if (data.TryGetValue("uniqueIdentifier", out value))
					{
						uniqueIdentifier = (string)value;
					}
					else
					{
						flag = true;
					}
					if (data.TryGetValue("playerName", out value))
					{
						playerName = (string)value;
					}
					else
					{
						flag = true;
					}
					if (data.TryGetValue("playerLevel", out value))
					{
						int num;
						if (int.TryParse((string)value, out num))
						{
							playerLevel = num;
						}
					}
					else
					{
						flag = true;
					}
					int num2;
					if (data.TryGetValue("kingsFavorite", out value) && int.TryParse((string)value, out num2))
					{
						kingsFavoriteUsed = (num2 != 0);
					}
					collectTimes = new Dictionary<int, int>();
					if (data.TryGetValue("collectTimes", out value) && value is Dictionary<string, object>)
					{
						foreach (KeyValuePair<string, object> pair in (Dictionary<string, object>)value)
						{
							int key;
							int collectTime;
							if (int.TryParse(pair.Key, out key) && int.TryParse((string)pair.Value, out collectTime))
							{
								collectTimes.Add(key, collectTime);
							}
						}
					}
					else
					{
						flag = true;
					}
				}
				else
				{
					flag = true;
				}
				IsValid = !flag;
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
				int count = 0;
				foreach (KeyValuePair<int, int> value in collectTimes)
				{
					if (value.Key >= 0)
					{
						count++;
					}
				}
				return count;
			}
		}

		public void SetPlayerLevel(int level)
		{
			playerLevel = level;
		}

		public string GetPlayerName()
		{
			string result = "guest";
			if (!string.IsNullOrEmpty(playerName))
			{
				if (playerName.Contains("|"))
				{
					string[] array = PlayerName.Split(new char[]
					{
						'|'
					});
					result = array[0];
				}
				else
				{
					result = playerName;
				}
			}
			return result;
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
			int num = 0;
			foreach (KeyValuePair<int, int> keyValuePair in replay.GetAllCakeCollectedTimes())
			{
				num += CakeRaceReplay.CalculateCakeScore(keyValuePair.Key < 0, keyValuePair.Value, replay.PlayerLevel, replay.HasKingsFavoritePart);
			}
			return num;
		}

		public static int CalculateCakeScore(bool explosion, int collectTime, int playerLevel, bool kingsFavoritePartUsed = false)
		{
			float num = Singleton<GameConfigurationManager>.Instance.GetValue<float>("cake_race", "kings_favorite_bonus");
			num = Mathf.Clamp(num, 1f, float.MaxValue);
			return Mathf.FloorToInt(((!explosion) ? 1f : 0.1f) * (float)collectTime * (float)Mathf.Clamp(playerLevel, 1, 30) * ((!kingsFavoritePartUsed) ? 1f : num));
		}

		public string TrimmedString()
		{
			int count = collectTimes.Count;
			int num = 0;
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("{");
			stringBuilder.Append("\"uniqueIdentifier\":\"" + uniqueIdentifier + "\",");
			stringBuilder.Append("\"playerName\":\"" + playerName + "\",");
			stringBuilder.Append("\"playerLevel\":\"" + playerLevel.ToString() + "\",");
			stringBuilder.Append("\"kingsFavorite\":\"" + ((!kingsFavoriteUsed) ? "0" : "1") + "\",");
			stringBuilder.Append("\"collectTimes\":{");
			foreach (KeyValuePair<int, int> keyValuePair in collectTimes)
			{
				stringBuilder.Append(string.Concat(new string[]
				{
					"\"",
					keyValuePair.Key.ToString(),
					"\":\"",
					keyValuePair.Value.ToString(),
					"\""
				}));
				if (num < count - 1)
				{
					stringBuilder.Append(",");
				}
				num++;
			}
			stringBuilder.Append("}}");
			return stringBuilder.ToString();
		}

		public override string ToString()
		{
			int num = (collectTimes != null) ? collectTimes.Count : 0;
			int num2 = 0;
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("{");
			stringBuilder.AppendLine("    \"uniqueIdentifier\":\"" + uniqueIdentifier + "\",");
			stringBuilder.AppendLine("    \"playerName\":\"" + playerName + "\",");
			stringBuilder.AppendLine("    \"playerLevel\":\"" + playerLevel.ToString() + "\",");
			stringBuilder.AppendLine("    \"kingsFavorite\":\"" + ((!kingsFavoriteUsed) ? "0" : "1") + "\",");
			stringBuilder.AppendLine("    \"collectTimes\": {");
			foreach (KeyValuePair<int, int> keyValuePair in collectTimes)
			{
				stringBuilder.Append(string.Concat(new string[]
				{
					"        \"",
					keyValuePair.Key.ToString(),
					"\":\"",
					keyValuePair.Value.ToString(),
					"\""
				}));
				if (num2 < num - 1)
				{
					stringBuilder.AppendLine(",");
				}
				num2++;
			}
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("    }");
			stringBuilder.AppendLine("}");
			return stringBuilder.ToString();
		}

		private string uniqueIdentifier;

		private string playerName;

		private int playerLevel;

		private bool kingsFavoriteUsed;

		private bool isValid;

		private Dictionary<int, int> collectTimes;
	}
}
