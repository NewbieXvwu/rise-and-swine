using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	// Local replacement for the PlayFab week and opponent calls. The week comes
	// from the ISO week of the local date, online or offline, so an offline
	// season still advances. Opponents come from Assets/Resources/cakerace:
	// one real-ish run per level whose sparse cake indices are kept, with a
	// small System.Random perturbation per attempt. UnityEngine.Random is never
	// used here because it shares its sequence with physics.
	public static class OfflineCakeRace
	{
		// ISO 8601: Thursday is day 4 of the week, January 4 is always in week 1
		// and a week has seven days.
		private const int ThursdayIsoDay = 4;
		private const int JanuaryFourthDay = 4;
		private const int DaysPerWeek = 7;

		// A week key packs the week-year and the week as year * 100 + week.
		private const int WeekKeyYearScale = 100;

		// A player level of 30 is the top of the 0..1 skill range; the handicap
		// runs from -20 to 20 and moves the skill by at most 0.5.
		private const float LevelSkillRange = 29f;
		private const int MaxHandicap = 20;
		private const float HandicapRange = 40f;
		private const float BaseSkill = 0.25f;

		// The baseline's finish fraction is jittered, shifted by skill and
		// clamped, then stored in hundredths of a second.
		private const float FinishJitter = 0.02f;
		private const float SkillFinishFactor = 0.08f;
		private const float MinFinishFraction = 0.02f;
		private const float MaxFinishFraction = 0.9f;
		private const float HundredthsPerSecond = 100f;
		private const int TimeUnitsPerSecond = 100;

		// Keep a baseline's cake unless enough others remain and the random skip
		// fires; the cake's fraction is jittered by skill and clamped too.
		private const int MinCakesBeforeSkip = 3;
		private const double SkipChance = 0.12;
		private const float CakeJitter = 0.05f;
		private const float SkillCakeFactor = 0.12f;
		private const float MinCakeFraction = 0.03f;
		private const float MaxCakeFraction = 0.97f;

		// FNV-1a's 32-bit basis and prime, and the multiplier the week key hash
		// mixes each part with.
		private const int FnvOffsetBasis = unchecked((int)2166136261);
		private const int FnvPrime = 16777619;
		private const int WeekHashPrime = 31;

		// Opponent levels are clamped to the same 1..30 range as player levels.
		private const int MaxOpponentLevel = 30;

		// A level whose data has no baseline gets this fallback time limit and
		// finish fraction.
		private const int FallbackTimeLimitSeconds = 60;
		private const float GenericFinishFraction = 0.36f;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			OfflineCakeRace.Active = false;
			OfflineCakeRace.CurrentWeek = 0;
			OfflineCakeRace.CurrentWeekYear = 0;
			OfflineCakeRace.baselines = null;
			OfflineCakeRace.baselineLoadFailed = false;
			OfflineCakeRace.attempts.Clear();
		}

		public static bool Active { get; private set; }

		public static int CurrentWeek { get; private set; }

		// ISO week-year of the derived week. The season ID uses it so a week that
		// starts in the previous calendar year keeps its ISO week-year.
		public static int CurrentWeekYear { get; private set; }

		public static bool EnterOfflineMode()
		{
			int weekYear;
			OfflineCakeRace.CurrentWeek = OfflineCakeRace.ResolveWeek(out weekYear);
			OfflineCakeRace.CurrentWeekYear = weekYear;
			OfflineCakeRace.Active = true;
			return OfflineCakeRace.CurrentWeek > 0;
		}

		public static void LeaveOfflineMode()
		{
			OfflineCakeRace.Active = false;
			OfflineCakeRace.CurrentWeek = 0;
			OfflineCakeRace.CurrentWeekYear = 0;
		}

		private static int ResolveWeek(out int weekYear)
		{
			// Always the local calendar week: reusing the last saved online week
			// kept an offline player in the same week for as long as they stayed
			// offline, so their wins never completed a season.
			DateTime now = OfflineCakeRace.LocalNow();
			// Real ISO 8601 week and week-year. Calendar.GetWeekOfYear with
			// FirstFourDayWeek gets the week number wrong around New Year
			// (2024-12-30 belongs to ISO week 1 of 2025, not week 53).
			int week;
			OfflineCakeRace.GetIsoWeek(now, out week, out weekYear);
			return Math.Max(1, week);
		}

		// The same week as one sortable value, year * 100 + week. Season keys
		// store this so the tally does not restart at the ISO year boundary.
		public static int LocalWeekKey()
		{
			DateTime now = OfflineCakeRace.LocalNow();
			int week;
			int weekYear;
			OfflineCakeRace.GetIsoWeek(now, out week, out weekYear);
			return weekYear * WeekKeyYearScale + Math.Max(1, week);
		}

		private static DateTime LocalNow()
		{
			if (Singleton<TimeManager>.IsInstantiated())
			{
				return Singleton<TimeManager>.Instance.ServerTime;
			}
			return DateTime.Now;
		}

		private static void GetIsoWeek(DateTime date, out int week, out int year)
		{
			date = date.Date;
			int isoDay = (date.DayOfWeek == DayOfWeek.Sunday) ? DaysPerWeek : (int)date.DayOfWeek;
			DateTime thursday = date.AddDays(ThursdayIsoDay - isoDay);
			year = thursday.Year;
			DateTime januaryFourth = new DateTime(year, 1, JanuaryFourthDay);
			int januaryFourthIsoDay = (januaryFourth.DayOfWeek == DayOfWeek.Sunday) ? DaysPerWeek : (int)januaryFourth.DayOfWeek;
			DateTime firstThursday = januaryFourth.AddDays(ThursdayIsoDay - januaryFourthIsoDay);
			week = 1 + (thursday - firstThursday).Days / DaysPerWeek;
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
			System.Random random = new System.Random(OfflineCakeRace.NextSeed(info.UniqueIdentifier));
			float levelSkill = Mathf.Clamp01((float)(playerLevel - 1) / LevelSkillRange);
			float handicapSkill = Mathf.Clamp(handicap, -MaxHandicap, MaxHandicap) / HandicapRange;
			float skill = Mathf.Clamp01(BaseSkill + 0.5f * levelSkill + handicapSkill);

			float finishFraction = baseline.Finish + OfflineCakeRace.Jitter(random, FinishJitter) + (skill - 0.5f) * SkillFinishFactor;
			finishFraction = Mathf.Clamp(finishFraction, MinFinishFraction, MaxFinishFraction);
			int finishTime = Mathf.RoundToInt(finishFraction * (float)timeLimit * HundredthsPerSecond);

			Dictionary<int, int> sparseTimes = new Dictionary<int, int>();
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
				if (baseline.Cakes.Count >= MinCakesBeforeSkip && skipped == 0 && random.NextDouble() < SkipChance)
				{
					skipped++;
					continue;
				}
				float fraction = cake.Value + OfflineCakeRace.Jitter(random, CakeJitter) + (skill - 0.5f) * SkillCakeFactor;
				fraction = Mathf.Clamp(fraction, MinCakeFraction, MaxCakeFraction);
				int time = Mathf.RoundToInt(fraction * (float)timeLimit * HundredthsPerSecond);
				time = Math.Max(time, finishTime + 1);
				time = Math.Min(time, timeLimit * TimeUnitsPerSecond - 1);
				sparseTimes[cake.Key] = time;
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
						int time = Mathf.RoundToInt(cake.Value * (float)timeLimit * HundredthsPerSecond);
						sparseTimes[cake.Key] = Math.Max(time, finishTime + 1);
						break;
					}
				}
			}
			// The HUD walks indices 0..Count-1, so a sparse index (4, for
			// example) would never be shown live even though EndRace scores it.
			// The online path keeps its sparse indices; offline replays are
			// reindexed densely in collection order (largest remaining time
			// first). The HUD only uses the index as "the next cake", so the
			// same times are shown and scored.
			Dictionary<int, int> collectTimes = OfflineCakeRace.Densify(sparseTimes);
			collectTimes[-1] = finishTime;

			int opponentLevel = Mathf.Clamp(playerLevel + random.Next(-1, 2), 1, MaxOpponentLevel);
			CakeRaceReplay replay = new CakeRaceReplay(info.UniqueIdentifier, OfflineCakeRace.OpponentNameKey, opponentLevel, false, collectTimes);
			replay.SetLocallyGenerated();
			UnityEngine.Debug.Log("[OfflineCakeRace] Generated opponent for " + info.UniqueIdentifier + " with " + collectTimes.Count + " entries.");
			return replay;
		}

		private static float Jitter(System.Random random, float amount)
		{
			return (float)(random.NextDouble() * 2.0 - 1.0) * amount;
		}

		private static Dictionary<int, int> Densify(Dictionary<int, int> sparseTimes)
		{
			List<KeyValuePair<int, int>> ordered = new List<KeyValuePair<int, int>>(sparseTimes);
			ordered.Sort(delegate (KeyValuePair<int, int> left, KeyValuePair<int, int> right)
			{
				int byTime = right.Value.CompareTo(left.Value);
				return (byTime != 0) ? byTime : left.Key.CompareTo(right.Key);
			});
			Dictionary<int, int> dense = new Dictionary<int, int>();
			for (int i = 0; i < ordered.Count; i++)
			{
				dense[i] = ordered[i].Value;
			}
			return dense;
		}

		private static int NextSeed(string uniqueIdentifier)
		{
			// Deterministic for (week, week-year, track, attempt). The per-track
			// attempt counters are in memory only and reset on restart; leaving
			// them out of GameProgress keeps the save format unchanged.
			int week = (OfflineCakeRace.CurrentWeek > 0) ? OfflineCakeRace.CurrentWeek : CakeRaceMenu.CurrentCakeRaceWeek();
			int weekYear = OfflineCakeRace.CurrentWeekYear;
			string key = string.Format(CultureInfo.InvariantCulture, "{0}:{1}:{2}", week, weekYear, uniqueIdentifier);
			int attempt;
			if (!OfflineCakeRace.attempts.TryGetValue(key, out attempt))
			{
				// The first attempt at this race this week.
				attempt = 0;
			}
			OfflineCakeRace.attempts[key] = attempt + 1;
			unchecked
			{
				int hash = FnvOffsetBasis;
				for (int i = 0; i < uniqueIdentifier.Length; i++)
				{
					hash = (hash ^ (int)uniqueIdentifier[i]) * FnvPrime;
				}
				hash = hash * WeekHashPrime + week;
				hash = hash * WeekHashPrime + weekYear;
				hash = hash * WeekHashPrime + attempt;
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
			return OfflineCakeRace.GenericBaseline((timeLimit > 0) ? timeLimit : FallbackTimeLimitSeconds);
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
			return new Baseline(timeLimit, GenericFinishFraction, cakes);
		}

		private sealed class Baseline
		{
			public Baseline(int timeLimit, float finish, Dictionary<int, float> cakes)
			{
				TimeLimit = timeLimit;
				Finish = finish;
				Cakes = cakes;
			}

			public int TimeLimit { get; private set; }

			public float Finish { get; private set; }

			public Dictionary<int, float> Cakes { get; private set; }
		}

		public const string OpponentNameKey = "CAKE_RACE_OFFLINE_OPPONENT";

		private static Dictionary<string, Baseline> baselines;

		private static bool baselineLoadFailed;

		private static readonly Dictionary<string, int> attempts = new Dictionary<string, int>();
	}
}
