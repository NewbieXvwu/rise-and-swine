using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CakeRace
{
	// Local replacement for the PlayFab week and opponent calls. The menu uses
	// the saved week when there is one; a fresh install falls back to the ISO
	// week of the local date. Opponents come from Assets/Resources/cakerace:
	// one real-ish run per level whose sparse cake indices are kept, with a
	// small System.Random perturbation per attempt. UnityEngine.Random is never
	// used here because it shares its sequence with physics.
	public static class OfflineCakeRace
	{
		public static bool Active { get; private set; }

		public static int CurrentWeek { get; private set; }

		public static bool EnterOfflineMode()
		{
			OfflineCakeRace.Active = true;
			OfflineCakeRace.CurrentWeek = OfflineCakeRace.ResolveWeek();
			return OfflineCakeRace.CurrentWeek > 0;
		}

		public static void LeaveOfflineMode()
		{
			OfflineCakeRace.Active = false;
			OfflineCakeRace.CurrentWeek = 0;
		}

		private static int ResolveWeek()
		{
			int savedWeek = GameProgress.GetInt(CakeRaceMenu.GAMEPROGRESS_CAKE_RACE_WEEK_KEY, 0, GameProgress.Location.Local, null);
			if (savedWeek > 0)
			{
				return savedWeek;
			}
			DateTime now = DateTime.Now;
			if (Singleton<TimeManager>.IsInstantiated())
			{
				now = Singleton<TimeManager>.Instance.ServerTime;
			}
			// ISO week (Monday first, first four-day week) is stable for a
			// given local date and needs no save key of its own. Writing it to
			// cake_race_current_week would make the next online week look like
			// a season change and trigger the season reward.
			int week = CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(now, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
			return Math.Max(1, week);
		}

		public static CakeRaceReplay CreateReplay(CakeRaceInfo info, int playerLevel, int handicap)
		{
			Baseline baseline = OfflineCakeRace.GetBaseline(info.UniqueIdentifier, info.TimeLimit);
			if (baseline == null)
			{
				return null;
			}
			int timeLimit = (info.TimeLimit > 0) ? info.TimeLimit : baseline.TimeLimit;
			if (timeLimit <= 0)
			{
				UnityEngine.Debug.LogError("[OfflineCakeRace] Invalid time limit for " + info.UniqueIdentifier);
				return null;
			}
			if (baseline.TimeLimit != info.TimeLimit)
			{
				UnityEngine.Debug.LogWarning(string.Concat(new object[]
				{
					"[OfflineCakeRace] Baseline time limit ",
					baseline.TimeLimit,
					" does not match level ",
					info.UniqueIdentifier,
					" (",
					info.TimeLimit,
					")"
				}));
			}

			int cakeCount = (info.CakeLocations != null) ? info.CakeLocations.Length : 0;
			System.Random random = new System.Random(OfflineCakeRace.NextSeed(info.UniqueIdentifier, playerLevel, handicap));
			float levelSkill = Mathf.Clamp01((float)(playerLevel - 1) / 29f);
			float handicapSkill = Mathf.Clamp(handicap, -20, 20) / 40f;
			float skill = Mathf.Clamp01(0.25f + 0.5f * levelSkill + handicapSkill);

			float finishFraction = baseline.Finish + OfflineCakeRace.Jitter(random, 0.02f) + (skill - 0.5f) * 0.08f;
			finishFraction = Mathf.Clamp(finishFraction, 0.02f, 0.9f);
			int finishTime = Mathf.RoundToInt(finishFraction * (float)timeLimit * 100f);

			Dictionary<int, int> collectTimes = new Dictionary<int, int>();
			int collected = 0;
			int skipped = 0;
			foreach (KeyValuePair<int, float> cake in baseline.Cakes)
			{
				if (cake.Key < 0 || cake.Key >= cakeCount)
				{
					continue;
				}
				// Keep most of the baseline's cakes, but vary the odd attempt
				// so a retry does not look like the same run again. Only drop
				// a cake when enough others remain.
				if (baseline.Cakes.Count >= 3 && skipped == 0 && random.NextDouble() < 0.12)
				{
					skipped++;
					continue;
				}
				float fraction = cake.Value + OfflineCakeRace.Jitter(random, 0.05f) + (skill - 0.5f) * 0.12f;
				fraction = Mathf.Clamp(fraction, 0.03f, 0.97f);
				int time = Mathf.RoundToInt(fraction * (float)timeLimit * 100f);
				time = Math.Max(time, finishTime + 1);
				time = Math.Min(time, timeLimit * 100 - 1);
				collectTimes[cake.Key] = time;
				collected++;
			}
			if (collected == 0 && baseline.Cakes.Count > 0 && cakeCount > 0)
			{
				// Never produce a replay with no cakes just because the random
				// skip fired on a one-cake baseline.
				foreach (KeyValuePair<int, float> cake in baseline.Cakes)
				{
					if (cake.Key >= 0 && cake.Key < cakeCount)
					{
						int time = Mathf.RoundToInt(cake.Value * (float)timeLimit * 100f);
						collectTimes[cake.Key] = Math.Max(time, finishTime + 1);
						break;
					}
				}
			}
			collectTimes[-1] = finishTime;

			int opponentLevel = Mathf.Clamp(playerLevel + random.Next(-1, 2), 1, 30);
			CakeRaceReplay replay = new CakeRaceReplay(info.UniqueIdentifier, OfflineCakeRace.OpponentNameKey, opponentLevel, false, collectTimes);
			replay.SetLocallyGenerated();
			UnityEngine.Debug.Log("[OfflineCakeRace] Generated opponent for " + info.UniqueIdentifier + " with " + collectTimes.Count + " entries.");
			return replay;
		}

		private static float Jitter(System.Random random, float amount)
		{
			return (float)(random.NextDouble() * 2.0 - 1.0) * amount;
		}

		private static int NextSeed(string uniqueIdentifier, int playerLevel, int handicap)
		{
			unchecked
			{
				int hash = (int)2166136261;
				for (int i = 0; i < uniqueIdentifier.Length; i++)
				{
					hash = (hash ^ (int)uniqueIdentifier[i]) * 16777619;
				}
				DateTime today = DateTime.Now.Date;
				hash = hash * 31 + today.Year;
				hash = hash * 31 + today.DayOfYear;
				hash = hash * 31 + playerLevel;
				hash = hash * 31 + handicap;
				hash = hash * 31 + ++OfflineCakeRace.attempt;
				return hash;
			}
		}

		private static Baseline GetBaseline(string uniqueIdentifier, int timeLimit)
		{
			Dictionary<string, Baseline> baselines = OfflineCakeRace.LoadBaselines();
			Baseline baseline;
			if (baselines != null && !string.IsNullOrEmpty(uniqueIdentifier) && baselines.TryGetValue(uniqueIdentifier, out baseline))
			{
				return baseline;
			}
			UnityEngine.Debug.LogError("[OfflineCakeRace] No offline baseline for " + uniqueIdentifier);
			return OfflineCakeRace.GenericBaseline((timeLimit > 0) ? timeLimit : 60);
		}

		private static Dictionary<string, Baseline> LoadBaselines()
		{
			if (OfflineCakeRace.baselines != null)
			{
				return OfflineCakeRace.baselines;
			}
			if (OfflineCakeRace.baselineLoadFailed)
			{
				return null;
			}
			TextAsset asset = Resources.Load<TextAsset>("cakerace/offline_baseline");
			if (asset == null)
			{
				UnityEngine.Debug.LogError("[OfflineCakeRace] Assets/Resources/cakerace/offline_baseline.json is missing");
				OfflineCakeRace.baselineLoadFailed = true;
				return null;
			}
			try
			{
				JObject root = JObject.Parse(asset.text);
				JObject levels = root["levels"] as JObject;
				if (levels == null)
				{
					throw new FormatException("missing levels table");
				}
				Dictionary<string, Baseline> parsed = new Dictionary<string, Baseline>();
				foreach (JProperty property in levels.Properties())
				{
					JObject level = property.Value as JObject;
					if (level == null)
					{
						throw new FormatException("invalid level " + property.Name);
					}
					int timeLimit = (int)level["timeLimit"];
					float finish = (float)level["finish"];
					JObject cakes = level["cakes"] as JObject;
					if (timeLimit <= 0 || cakes == null)
					{
						throw new FormatException("invalid level " + property.Name);
					}
					Dictionary<int, float> fractions = new Dictionary<int, float>();
					foreach (JProperty cake in cakes.Properties())
					{
						int index = int.Parse(cake.Name, CultureInfo.InvariantCulture);
						float fraction = (float)cake.Value;
						if (index < 0 || fraction < 0f || fraction > 1f)
						{
							throw new FormatException("invalid cake " + property.Name + "/" + cake.Name);
						}
						fractions[index] = fraction;
					}
					parsed[property.Name] = new Baseline(timeLimit, finish, fractions);
				}
				OfflineCakeRace.baselines = parsed;
				return parsed;
			}
			catch (Exception exception)
			{
				UnityEngine.Debug.LogError("[OfflineCakeRace] Cannot parse the offline baseline: " + exception.Message);
				OfflineCakeRace.baselineLoadFailed = true;
				return null;
			}
		}

		private static Baseline GenericBaseline(int timeLimit)
		{
			Dictionary<int, float> cakes = new Dictionary<int, float>
			{
				{ 0, 0.86f },
				{ 1, 0.76f },
				{ 2, 0.66f },
				{ 3, 0.56f },
				{ 4, 0.46f }
			};
			return new Baseline(timeLimit, 0.36f, cakes);
		}

		private sealed class Baseline
		{
			public Baseline(int timeLimit, float finish, Dictionary<int, float> cakes)
			{
				this.TimeLimit = timeLimit;
				this.Finish = finish;
				this.Cakes = cakes;
			}

			public int TimeLimit { get; private set; }

			public float Finish { get; private set; }

			public Dictionary<int, float> Cakes { get; private set; }
		}

		public const string OpponentNameKey = "CAKE_RACE_OFFLINE_OPPONENT";

		private static Dictionary<string, Baseline> baselines;

		private static bool baselineLoadFailed;

		private static int attempt;
	}
}
