using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Replay;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class DailyChallenge : Singleton<DailyChallenge>
	{
		// Three daily challenges are handed out each day.
		private const int ChallengeCount = 3;

		// A new challenge is rolled again when the roll picks an empty level
		// list; after this many tries it gives up and returns an empty one.
		private const int MaxChallengeTries = 100;

		// The chance roll runs from 0 to 100, as the configured chances are
		// percentages.
		private const float ChanceRollRange = 100f;

		// Number of episodes challenge levels are picked from.
		private const int EpisodeCount = 6;

		public TimeSpan DailyChallengeTimeLeft
		{
			get
			{
				if (m_initialized)
				{
					return new TimeSpan(0, 0, 0, Mathf.RoundToInt(Singleton<TimeManager>.Instance.TimeLeft(ProgressTimerIds.DailyChallenge)));
				}
				return default(TimeSpan);
			}
		}

		public int Count
		{
			get
			{
				return (m_dailyChallenges != null) ? m_dailyChallenges.Length : 0;
			}
		}

		public ChallengeInfo[] Challenges
		{
			get
			{
				return m_dailyChallenges;
			}
		}

		public bool HasChallenge
		{
			get
			{
				return m_dailyChallenges != null;
			}
		}

		public bool Initialized
		{
			get
			{
				return m_initialized;
			}
		}

		public int Left
		{
			get
			{
				if (!HasChallenge)
				{
					return 0;
				}
				int uncollectedCount = 0;
				for (int i = 0; i < m_dailyChallenges.Length; i++)
				{
					if (!m_dailyChallenges[i].Collected)
					{
						uncollectedCount++;
					}
				}
				return uncollectedCount;
			}
		}

		private bool FirstChallengeCollected
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.FirstChallengeCollected, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.FirstChallengeCollected, value, GameProgress.Location.Local);
			}
		}

		private void Awake()
		{
			SetAsPersistant();
			m_dailyChallengeProgram = new DailyChallengeProgram();
			StartCoroutine(WaitFor(new Func<bool>(CanInitialize), new Action(Initialize)));
			EventManager.Connect(this, new EventManager.OnEvent<GameLevelLoaded>(OnLevelLoaded));
			EventManager.Connect(this, new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameLevelLoaded>(OnLevelLoaded));
			EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		private void OnLevelLoaded(GameLevelLoaded data)
		{
			LevelManager levelManager = WPFMonoBehaviour.levelManager;
			if (levelManager != null && levelManager.CurrentGameMode is BaseGameMode && !levelManager.IsSandbox && !levelManager.IsRaceLevel)
			{
				int index = 0;
				if (IsDailyChallenge(data.episodeIndex, data.levelIndex, out index) && !m_dailyChallenges[index].Collected)
				{
					DailyLevel daily = Singleton<GameManager>.instance.gameData.m_dailyChallengeData.GetDaily(m_dailyChallenges[index].DailyKey);
					Vector3 position;
					if (daily != null && daily.GetPosition(m_dailyChallenges[index].PositionIndex, out position))
					{
						GameObject cratePrefab = WPFMonoBehaviour.gameData.m_lootCrates[(int)TodaysLootCrate(index)];
						GameObject crateObject = Instantiate<GameObject>(cratePrefab, position, Quaternion.identity);
						LootCrate crate = crateObject.GetComponent<LootCrate>();
						LootCrate collectCrate = crate;
						collectCrate.OnCollect += new Action(delegate ()
						{
							OnDailyRewardCollected(index);
						});
						LootCrate experienceCrate = crate;
						experienceCrate.RewardExperience += new Func<int>(RewardExperience);
						crate.SetAnalyticData(index, m_dailyChallenges[index].AdRevealed);
						m_dailyChallenges[index].Revealed = true;
						UnityEngine.Debug.LogWarning("Instantiated " + cratePrefab.name + " at position " + position.ToString());
					}
				}
			}
		}

		private void OnPlayerChanged(PlayerChangedEvent data)
		{
			if (!m_initialized)
			{
				return;
			}
			m_initialized = false;
			StartCoroutine(WaitFor(new Func<bool>(CanInitialize), new Action(Initialize)));
		}

		private bool CanInitialize()
		{
			// Campaign replays use the shipped level layout, without wall-clock rewards.
			if (ReplayFixture.ProfilePath != null)
			{
				return false;
			}
			return LootCrateRewards.Initialized && Singleton<TimeManager>.Instance.Initialized && Singleton<GameConfigurationManager>.Instance.HasData && m_dailyChallengeProgram.Initialized && Singleton<PredefinedRewards>.Instance && Singleton<PredefinedRewards>.Instance.Initialized;
		}

		private void Initialize()
		{
			if (m_initialized)
			{
				return;
			}
			Dictionary<string, string> configValues = Singleton<GameConfigurationManager>.Instance.GetValues("daily_challenge");
			if (configValues != null)
			{
				m_challengeConfigs = new ChallengeConfigs(configValues);
			}
			if (Singleton<TimeManager>.Instance.HasTimer(ProgressTimerIds.DailyChallenge))
			{
				Singleton<TimeManager>.Instance.Subscribe(ProgressTimerIds.DailyChallenge, new OnTimedOut(OnDailyRewardEnded));
				m_dailyChallenges = LoadDailyChallenges();
			}
			else
			{
				CreateNewChallenges();
			}
			m_initialized = true;
			if (OnInitialize != null)
			{
				OnInitialize();
				OnInitialize = null;
			}
			StartCoroutine(WaitForTimeManager());
		}

		private IEnumerator WaitForTimeManager()
		{
			while (!Singleton<TimeManager>.IsInstantiated())
			{
				yield return null;
			}
			if (Singleton<TimeManager>.Instance.Initialized)
			{
				AddNotifications();
			}
			else
			{
				Singleton<TimeManager>.Instance.OnInitialize += AddNotifications;
			}
			yield break;
		}

		private void AddNotifications()
		{
			Singleton<TimeManager>.Instance.OnInitialize -= AddNotifications;
		}

		private void OnDailyRewardEnded(int secondsAgo)
		{
			CreateNewChallenges();
			if (OnDailyChallengeChanged != null)
			{
				OnDailyChallengeChanged();
			}
		}

		private void OnDailyRewardCollected(int index)
		{
			if (m_dailyChallenges == null || index < 0 || index >= m_dailyChallenges.Length)
			{
				return;
			}
			if (!FirstChallengeCollected && index == 0)
			{
				FirstChallengeCollected = true;
			}
			m_dailyChallenges[index].Collected = true;
			SaveDailyChallenge(m_dailyChallenges[index], index);
		}

		private int RewardExperience()
		{
			ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, true, true);
			int collectedCount = 0;
			for (int i = 0; i < m_dailyChallenges.Length; i++)
			{
				if (m_dailyChallenges[i].Collected)
				{
					collectedCount++;
				}
			}
			PlayerProgress.ExperienceType experienceType = PlayerProgress.ExperienceType.DailyLootCrateCollected1st;
			if (collectedCount == 2)
			{
				experienceType = PlayerProgress.ExperienceType.DailyLootCrateCollected2nd;
			}
			else if (collectedCount == ChallengeCount)
			{
				experienceType = PlayerProgress.ExperienceType.DailyLootCrateCollected3rd;
			}
			return Singleton<PlayerProgress>.Instance.AddExperience(experienceType);
		}

		private void CreateNewChallenges()
		{
			m_dailyChallenges = new ChallengeInfo[ChallengeCount];
			for (int i = 0; i < ChallengeCount; i++)
			{
				m_dailyChallenges[i] = DailyChallenge.ChallengeInfo.Empty;
			}
			var random = new GameplayRandom(UnityEngine.Random.Range(0, int.MaxValue));
			for (int j = 0; j < ChallengeCount; j++)
			{
				m_dailyChallenges[j] = CreateNewChallenge(TodaysLootCrate(j), 0, random);
			}
			SaveDailyChallenges(m_dailyChallenges);
			CreateNewTimer();
		}

		private ChallengeInfo CreateNewChallenge(LootCrateType type, int tryCount, GameplayRandom random)
		{
			if (tryCount > MaxChallengeTries)
			{
				return default(ChallengeInfo);
			}
			float roll = random.Range(0f, ChanceRollRange);
			float unlockLevelChance = m_challengeConfigs.GetUnlockLevelChance(type);
			float lockedLevel1Chance = unlockLevelChance + m_challengeConfigs.GetLockedLevelChance1(type);
			float lockedLevel2Chance = lockedLevel1Chance + m_challengeConfigs.GetLockedLevelChance2(type);
			float unlockedJokerChance = lockedLevel2Chance + m_challengeConfigs.GetUnlockedJokerLevelChance(type);
			float lockedJokerChance = unlockedJokerChance + m_challengeConfigs.GetLockedJokerLevelChanche(type);
			List<ChallengeInfo> unlockedLevels;
			List<ChallengeInfo> lockedLevels1;
			List<ChallengeInfo> lockedLevels2;
			List<ChallengeInfo> unlockedJokerLevels;
			List<ChallengeInfo> lockedJokerLevels;
			GetPossibleLevels(type, out unlockedLevels, out lockedLevels1, out lockedLevels2, out unlockedJokerLevels, out lockedJokerLevels);
			ChallengeInfo challengeInfo;
			if (roll < unlockLevelChance && unlockedLevels.Count > 0)
			{
				challengeInfo = unlockedLevels[random.Range(0, unlockedLevels.Count)];
			}
			else if (roll < lockedLevel1Chance && lockedLevels1.Count > 0)
			{
				challengeInfo = lockedLevels1[random.Range(0, lockedLevels1.Count)];
			}
			else if (roll < lockedLevel2Chance && lockedLevels2.Count > 0)
			{
				challengeInfo = lockedLevels2[random.Range(0, lockedLevels2.Count)];
			}
			else if (roll < lockedLevel2Chance && lockedLevels2.Count <= 0 && lockedLevels1.Count > 0)
			{
				challengeInfo = lockedLevels1[random.Range(0, lockedLevels1.Count)];
			}
			else if (roll < lockedLevel2Chance && lockedLevels2.Count <= 0 && unlockedLevels.Count > 0)
			{
				challengeInfo = unlockedLevels[random.Range(0, unlockedLevels.Count)];
			}
			else if (roll < unlockedJokerChance && unlockedJokerLevels.Count > 0)
			{
				challengeInfo = unlockedJokerLevels[random.Range(0, unlockedJokerLevels.Count)];
			}
			else if (roll <= lockedJokerChance && lockedJokerLevels.Count > 0)
			{
				challengeInfo = lockedJokerLevels[random.Range(0, lockedJokerLevels.Count)];
			}
			else if (roll <= lockedJokerChance && lockedJokerLevels.Count <= 0 && unlockedJokerLevels.Count > 0)
			{
				challengeInfo = unlockedJokerLevels[random.Range(0, unlockedJokerLevels.Count)];
			}
			else
			{
				challengeInfo = CreateNewChallenge(type, tryCount + 1, random);
			}
			if (IsDailyChallenge(challengeInfo) && !string.IsNullOrEmpty(challengeInfo.LevelName))
			{
				challengeInfo = CreateNewChallenge(type, tryCount, random);
			}
			DailyLevel daily = Singleton<GameManager>.instance.gameData.m_dailyChallengeData.GetDaily(challengeInfo.DailyKey);
			if (daily != null)
			{
				do
				{
					challengeInfo.PositionIndex = random.Range(0, daily.Count);
				}
				while (!daily.ValidPositionIndex(challengeInfo.PositionIndex));
			}
			return challengeInfo;
		}

		private void CreateNewTimer()
		{
			DateTime now = Singleton<TimeManager>.Instance.CurrentTime;
			DateTime tomorrow = new DateTime(now.Year, now.Month, now.Day);
			tomorrow = tomorrow.AddDays(1.0);
			if (Singleton<TimeManager>.Instance.HasTimer(ProgressTimerIds.DailyChallenge))
			{
				Singleton<TimeManager>.Instance.RemoveTimer(ProgressTimerIds.DailyChallenge);
			}
			Singleton<TimeManager>.Instance.CreateTimer(ProgressTimerIds.DailyChallenge, tomorrow, new OnTimedOut(OnDailyRewardEnded));
		}

		private void GetPossibleLevels(LootCrateType type, out List<ChallengeInfo> unlockedLevels, out List<ChallengeInfo> lockedLevels1, out List<ChallengeInfo> lockedLevels2, out List<ChallengeInfo> unlockedJokerLevels, out List<ChallengeInfo> lockedJokerLevels)
		{
			int maxUnlockDistance1 = m_challengeConfigs.MaxUnlockDistance1(type);
			int maxUnlockDistance2 = m_challengeConfigs.MaxUnlockDistance2(type);
			unlockedLevels = new List<ChallengeInfo>();
			lockedLevels1 = new List<ChallengeInfo>();
			lockedLevels2 = new List<ChallengeInfo>();
			unlockedJokerLevels = new List<ChallengeInfo>();
			lockedJokerLevels = new List<ChallengeInfo>();
			if (!FirstChallengeCollected && !IsDailyChallenge(0, 0, 0))
			{
				unlockedLevels.Add(new ChallengeInfo(LevelInfo.GetLevelNames(0)[0], 0, 0));
				return;
			}
			for (int i = 0; i < EpisodeCount; i++)
			{
				List<string> levelNames = LevelInfo.GetLevelNames(i);
				int lockedDistance = 0;
				for (int j = 0; j < levelNames.Count; j++)
				{
					if (LevelInfo.IsStarLevel(i, j) && LevelInfo.IsLevelUnlocked(i, j))
					{
						unlockedJokerLevels.Add(new ChallengeInfo(levelNames[j], i, j));
					}
					else if (LevelInfo.IsStarLevel(i, j) && !LevelInfo.IsLevelUnlocked(i, j))
					{
						lockedDistance++;
						lockedJokerLevels.Add(new ChallengeInfo(levelNames[j], i, j));
					}
					else if (LevelInfo.IsLevelUnlocked(i, j))
					{
						unlockedLevels.Add(new ChallengeInfo(levelNames[j], i, j));
					}
					else if (lockedDistance < maxUnlockDistance1)
					{
						lockedDistance++;
						lockedLevels1.Add(new ChallengeInfo(levelNames[j], i, j));
					}
					else
					{
						lockedDistance++;
						lockedLevels2.Add(new ChallengeInfo(levelNames[j], i, j));
					}
					if (lockedDistance >= maxUnlockDistance1 && lockedDistance >= maxUnlockDistance2)
					{
						break;
					}
				}
			}
		}

		public LootCrateType TodaysLootCrate(int index)
		{
			DateTime today = DateTime.Today;
			if (Singleton<TimeManager>.IsInstantiated())
			{
				today = Singleton<TimeManager>.Instance.CurrentTime;
			}
			return (!m_overrideLoot) ? m_dailyChallengeProgram.GetLootCrateType(today, index) : m_lootCrate;
		}

		public LootCrateType TomorrowsLootCrate(int index)
		{
			DateTime today = DateTime.Today;
			if (Singleton<TimeManager>.IsInstantiated())
			{
				today = Singleton<TimeManager>.Instance.CurrentTime;
			}
			return m_dailyChallengeProgram.GetLootCrateType(today.AddDays(1.0), index);
		}

		public bool DailyChallengeCollected(int index)
		{
			return m_dailyChallenges[index].Collected;
		}

		public bool AllLocationsRevealed()
		{
			for (int i = 0; i < m_dailyChallenges.Length; i++)
			{
				if (!m_dailyChallenges[i].Revealed)
				{
					return false;
				}
			}
			return true;
		}

		public bool IsLocationRevealed(int index)
		{
			return m_dailyChallenges[index].Revealed;
		}

		public void SetLocationsRevealed()
		{
			for (int i = 0; i < m_dailyChallenges.Length; i++)
			{
				SetLocationRevealed(i);
			}
		}

		public void SetLocationRevealed(int index)
		{
			m_dailyChallenges[index].Revealed = true;
			SaveDailyChallenge(m_dailyChallenges[index], index);
		}

		public void SetLocationAdRevealed(int index)
		{
			m_dailyChallenges[index].AdRevealed = true;
			SaveDailyChallenge(m_dailyChallenges[index], index);
		}

		public bool IsDailyChallenge(ChallengeInfo info)
		{
			if (m_dailyChallenges == null)
			{
				return false;
			}
			for (int i = 0; i < m_dailyChallenges.Length; i++)
			{
				if (m_dailyChallenges[i].Equals(info))
				{
					return true;
				}
			}
			return false;
		}

		public bool IsDailyChallenge(int epIndex, int lvlIndex, int posIndex)
		{
			if (m_dailyChallenges == null)
			{
				return false;
			}
			for (int i = 0; i < m_dailyChallenges.Length; i++)
			{
				if (m_dailyChallenges[i].EpisodeIndex == epIndex && m_dailyChallenges[i].LevelIndex == lvlIndex && m_dailyChallenges[i].PositionIndex == posIndex)
				{
					return true;
				}
			}
			return false;
		}

		public bool IsDailyChallenge(string levelName, out int index)
		{
			index = -1;
			if (m_dailyChallenges == null)
			{
				return false;
			}
			for (int i = 0; i < m_dailyChallenges.Length; i++)
			{
				if (m_dailyChallenges[i].LevelName == levelName)
				{
					index = i;
					return true;
				}
			}
			return false;
		}

		public bool IsDailyChallenge(int episodeIndex, int levelIndex, out int index)
		{
			index = -1;
			if (m_dailyChallenges == null)
			{
				return false;
			}
			for (int i = 0; i < m_dailyChallenges.Length; i++)
			{
				if (m_dailyChallenges[i].EpisodeIndex == episodeIndex && m_dailyChallenges[i].LevelIndex == levelIndex)
				{
					index = i;
					return true;
				}
			}
			return false;
		}

		private void SaveDailyChallenges(ChallengeInfo[] infos)
		{
			if (infos == null)
			{
				return;
			}
			for (int i = 0; i < infos.Length; i++)
			{
				SaveDailyChallenge(infos[i], i);
			}
		}

		private void SaveDailyChallenge(ChallengeInfo info, int index)
		{
			GameProgress.SetString(ProgressKeys.DailyChallengeLevelName(index), info.LevelName, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.DailyChallengeEpisodeIndex(index), info.EpisodeIndex, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.DailyChallengeLevelIndex(index), info.LevelIndex, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.DailyChallengePositionIndex(index), info.PositionIndex, GameProgress.Location.Local);
			GameProgress.SetBool(ProgressKeys.DailyChallengeCollected(index), info.Collected, GameProgress.Location.Local);
			GameProgress.SetBool(ProgressKeys.DailyChallengeRevealed(index), info.Revealed, GameProgress.Location.Local);
			GameProgress.SetBool(ProgressKeys.DailyChallengeAdRevealed(index), info.AdRevealed, GameProgress.Location.Local);
		}

		private ChallengeInfo[] LoadDailyChallenges()
		{
			ChallengeInfo[] challenges = new ChallengeInfo[ChallengeCount];
			for (int i = 0; i < ChallengeCount; i++)
			{
				challenges[i] = LoadDailyChallenge(i);
			}
			return challenges;
		}

		private ChallengeInfo LoadDailyChallenge(int index)
		{
			return new ChallengeInfo(GameProgress.GetString(ProgressKeys.DailyChallengeLevelName(index), string.Empty, GameProgress.Location.Local, null), GameProgress.GetInt(ProgressKeys.DailyChallengeEpisodeIndex(index), -1, GameProgress.Location.Local, null), GameProgress.GetInt(ProgressKeys.DailyChallengeLevelIndex(index), -1, GameProgress.Location.Local, null), GameProgress.GetInt(ProgressKeys.DailyChallengePositionIndex(index), -1, GameProgress.Location.Local, null), GameProgress.GetBool(ProgressKeys.DailyChallengeCollected(index), false, GameProgress.Location.Local, null), GameProgress.GetBool(ProgressKeys.DailyChallengeRevealed(index), Singleton<BuildCustomizationLoader>.Instance.IsOdyssey, GameProgress.Location.Local, null), GameProgress.GetBool(ProgressKeys.DailyChallengeAdRevealed(index), false, GameProgress.Location.Local, null));
		}

		private void DeleteDailyChallenge(int index)
		{
			GameProgress.DeleteKey(ProgressKeys.DailyChallengeLevelName(index), GameProgress.Location.Local);
			GameProgress.DeleteKey(ProgressKeys.DailyChallengeEpisodeIndex(index), GameProgress.Location.Local);
			GameProgress.DeleteKey(ProgressKeys.DailyChallengeLevelIndex(index), GameProgress.Location.Local);
			GameProgress.DeleteKey(ProgressKeys.DailyChallengePositionIndex(index), GameProgress.Location.Local);
			GameProgress.DeleteKey(ProgressKeys.DailyChallengeCollected(index), GameProgress.Location.Local);
			GameProgress.DeleteKey(ProgressKeys.DailyChallengeRevealed(index), GameProgress.Location.Local);
			GameProgress.DeleteKey(ProgressKeys.DailyChallengeAdRevealed(index), GameProgress.Location.Local);
		}

		public void SetDailyChallenge(int challengeIndex, int episodeIndex, int levelIndex)
		{
		}

		public void SetDailyLootCrate(LootCrateType type)
		{
		}

		public void ForceNewChallenge()
		{
		}

		private IEnumerator WaitFor(Func<bool> function, Action OnFinish)
		{
			while (!function())
			{
				yield return null;
			}
			if (OnFinish != null)
			{
				OnFinish();
			}
			yield break;
		}

		public Action OnInitialize { get; set; }

		public Action OnDailyChallengeChanged { get; set; }

		private bool m_initialized;

		private ChallengeInfo[] m_dailyChallenges;

		private DailyChallengeProgram m_dailyChallengeProgram;

		private ChallengeConfigs m_challengeConfigs;

		private bool m_overrideLoot;

		private LootCrateType m_lootCrate;

		public struct ChallengeInfo
		{
			// Every fifth level of an episode is a joker level, named with a
			// roman numeral; the others are numbered without the joker levels.
			private const int LevelsPerJokerLevel = 5;

			public ChallengeInfo(string levelName, int episodeIndex, int levelIndex)
			{
				this.LevelName = levelName;
				this.EpisodeIndex = episodeIndex;
				this.LevelIndex = levelIndex;
				PositionIndex = 0;
				Collected = false;
				Revealed = Singleton<BuildCustomizationLoader>.instance.IsOdyssey;
				AdRevealed = false;
			}

			public ChallengeInfo(string levelName, int episodeIndex, int levelIndex, int positionIndex, bool collected, bool revealed, bool adRevealed)
			{
				this.LevelName = levelName;
				this.EpisodeIndex = episodeIndex;
				this.LevelIndex = levelIndex;
				this.PositionIndex = positionIndex;
				this.Collected = collected;
				this.Revealed = revealed;
				this.AdRevealed = adRevealed;
			}

			public static ChallengeInfo Empty
			{
				get
				{
					return new ChallengeInfo(null, -1, -1);
				}
			}

			public string DailyKey
			{
				get
				{
					return string.Format("{0}-{1}", EpisodeIndex, LevelIndex);
				}
			}

			public string ImageKey
			{
				get
				{
					return string.Format("{0}-{1}-{2}.png", DailyChallenge.ChallengeInfo.s_episodes[EpisodeIndex], LevelCode, PositionIndex);
				}
			}

			public string Location
			{
				get
				{
					return string.Format("{0}-{1}", DailyChallenge.ChallengeInfo.s_episodes[EpisodeIndex], LevelCode);
				}
			}

			private string LevelCode
			{
				get
				{
					return ((LevelIndex + 1) % LevelsPerJokerLevel != 0) ? (LevelIndex + 1 - LevelIndex / LevelsPerJokerLevel).ToString() : DailyChallenge.ChallengeInfo.s_jokerLevelNames[LevelIndex / LevelsPerJokerLevel];
				}
			}

			public override string ToString()
			{
				return string.Format("LevelName: '{0}', EpisodeIndex: '{1}', LevelIndex: '{2}', PositionIndex: '{3}'", new object[]
				{
					LevelName,
					EpisodeIndex,
					LevelIndex,
					PositionIndex
				});
			}

			public override bool Equals(object obj)
			{
				if (obj is ChallengeInfo)
				{
					ChallengeInfo other = (ChallengeInfo)obj;
					return other.EpisodeIndex == EpisodeIndex && other.LevelIndex == LevelIndex && other.PositionIndex == PositionIndex;
				}
				return false;
			}

			public override int GetHashCode()
			{
				return base.GetHashCode();
			}

			private static readonly string[] s_jokerLevelNames = new string[]
			{
				"I",
				"II",
				"III",
				"IV",
				"V",
				"VI",
				"VII",
				"VIII",
				"IX"
			};

			private static readonly int[] s_episodes = new int[]
			{
				1,
				3,
				4,
				2,
				5,
				6
			};

			public string LevelName;

			public int EpisodeIndex;

			public int LevelIndex;

			public int PositionIndex;

			public bool Collected;

			public bool Revealed;

			public bool AdRevealed;
		}

		public struct ChallengeConfigs
		{
			public ChallengeConfigs(Dictionary<string, string> data)
			{
				m_unlockedLevelChance = new Dictionary<LootCrateType, float>();
				m_unlockedLevelChance.Add(LootCrateType.Wood, (!data.ContainsKey("unlocked_chance_wood")) ? 0f : float.Parse(data["unlocked_chance_wood"]));
				m_unlockedLevelChance.Add(LootCrateType.Metal, (!data.ContainsKey("unlocked_chance_metal")) ? 0f : float.Parse(data["unlocked_chance_metal"]));
				m_unlockedLevelChance.Add(LootCrateType.Gold, (!data.ContainsKey("unlocked_chance_gold")) ? 0f : float.Parse(data["unlocked_chance_gold"]));
				m_lockedLevelChance1 = new Dictionary<LootCrateType, float>();
				m_lockedLevelChance1.Add(LootCrateType.Wood, (!data.ContainsKey("1_locked_chance_wood")) ? 0f : float.Parse(data["1_locked_chance_wood"]));
				m_lockedLevelChance1.Add(LootCrateType.Metal, (!data.ContainsKey("1_locked_chance_metal")) ? 0f : float.Parse(data["1_locked_chance_metal"]));
				m_lockedLevelChance1.Add(LootCrateType.Gold, (!data.ContainsKey("1_locked_chance_gold")) ? 0f : float.Parse(data["1_locked_chance_gold"]));
				m_lockedLevelChance2 = new Dictionary<LootCrateType, float>();
				m_lockedLevelChance2.Add(LootCrateType.Wood, (!data.ContainsKey("2_locked_chance_wood")) ? 0f : float.Parse(data["2_locked_chance_wood"]));
				m_lockedLevelChance2.Add(LootCrateType.Metal, (!data.ContainsKey("2_locked_chance_metal")) ? 0f : float.Parse(data["2_locked_chance_metal"]));
				m_lockedLevelChance2.Add(LootCrateType.Gold, (!data.ContainsKey("2_locked_chance_gold")) ? 0f : float.Parse(data["2_locked_chance_gold"]));
				m_unlockedJokerLevelChance = new Dictionary<LootCrateType, float>();
				m_unlockedJokerLevelChance.Add(LootCrateType.Wood, (!data.ContainsKey("unlocked_joker_level_wood")) ? 0f : float.Parse(data["unlocked_joker_level_wood"]));
				m_unlockedJokerLevelChance.Add(LootCrateType.Metal, (!data.ContainsKey("unlocked_joker_level_metal")) ? 0f : float.Parse(data["unlocked_joker_level_metal"]));
				m_unlockedJokerLevelChance.Add(LootCrateType.Gold, (!data.ContainsKey("unlocked_joker_level_gold")) ? 0f : float.Parse(data["unlocked_joker_level_gold"]));
				m_lockedJokerLevelChance = new Dictionary<LootCrateType, float>();
				m_lockedJokerLevelChance.Add(LootCrateType.Wood, (!data.ContainsKey("locked_joker_level_wood")) ? 0f : float.Parse(data["locked_joker_level_wood"]));
				m_lockedJokerLevelChance.Add(LootCrateType.Metal, (!data.ContainsKey("locked_joker_level_metal")) ? 0f : float.Parse(data["locked_joker_level_metal"]));
				m_lockedJokerLevelChance.Add(LootCrateType.Gold, (!data.ContainsKey("locked_joker_level_gold")) ? 0f : float.Parse(data["locked_joker_level_gold"]));
				m_maxUnlockDistance1 = new Dictionary<LootCrateType, int>();
				m_maxUnlockDistance1.Add(LootCrateType.Wood, (!data.ContainsKey("1_max_unlock_distance_wood")) ? 0 : int.Parse(data["1_max_unlock_distance_wood"]));
				m_maxUnlockDistance1.Add(LootCrateType.Metal, (!data.ContainsKey("1_max_unlock_distance_metal")) ? 0 : int.Parse(data["1_max_unlock_distance_metal"]));
				m_maxUnlockDistance1.Add(LootCrateType.Gold, (!data.ContainsKey("1_max_unlock_distance_gold")) ? 0 : int.Parse(data["1_max_unlock_distance_gold"]));
				m_maxUnlockDistance2 = new Dictionary<LootCrateType, int>();
				m_maxUnlockDistance2.Add(LootCrateType.Wood, (!data.ContainsKey("2_max_unlock_distance_wood")) ? 0 : int.Parse(data["2_max_unlock_distance_wood"]));
				m_maxUnlockDistance2.Add(LootCrateType.Metal, (!data.ContainsKey("2_max_unlock_distance_metal")) ? 0 : int.Parse(data["2_max_unlock_distance_metal"]));
				m_maxUnlockDistance2.Add(LootCrateType.Gold, (!data.ContainsKey("2_max_unlock_distance_gold")) ? 0 : int.Parse(data["2_max_unlock_distance_gold"]));
			}

			public float GetUnlockLevelChance(LootCrateType type)
			{
				switch (type)
				{
					case LootCrateType.Wood:
					case LootCrateType.Bronze:
						return m_unlockedLevelChance[LootCrateType.Metal];
					case LootCrateType.Metal:
					case LootCrateType.Gold:
					case LootCrateType.Marble:
						return m_unlockedLevelChance[LootCrateType.Gold];
					default:
						return m_unlockedLevelChance[LootCrateType.Wood];
				}
			}

			public float GetLockedLevelChance1(LootCrateType type)
			{
				switch (type)
				{
					case LootCrateType.Wood:
					case LootCrateType.Bronze:
						return m_lockedLevelChance1[LootCrateType.Metal];
					case LootCrateType.Metal:
					case LootCrateType.Gold:
					case LootCrateType.Marble:
						return m_lockedLevelChance1[LootCrateType.Gold];
					default:
						return m_lockedLevelChance1[LootCrateType.Wood];
				}
			}

			public float GetLockedLevelChance2(LootCrateType type)
			{
				switch (type)
				{
					case LootCrateType.Wood:
					case LootCrateType.Bronze:
						return m_lockedLevelChance2[LootCrateType.Metal];
					case LootCrateType.Metal:
					case LootCrateType.Gold:
					case LootCrateType.Marble:
						return m_lockedLevelChance2[LootCrateType.Gold];
					default:
						return m_lockedLevelChance2[LootCrateType.Wood];
				}
			}

			public float GetUnlockedJokerLevelChance(LootCrateType type)
			{
				switch (type)
				{
					case LootCrateType.Wood:
					case LootCrateType.Bronze:
						return m_unlockedJokerLevelChance[LootCrateType.Metal];
					case LootCrateType.Metal:
					case LootCrateType.Gold:
					case LootCrateType.Marble:
						return m_unlockedJokerLevelChance[LootCrateType.Gold];
					default:
						return m_unlockedJokerLevelChance[LootCrateType.Wood];
				}
			}

			public float GetLockedJokerLevelChanche(LootCrateType type)
			{
				switch (type)
				{
					case LootCrateType.Wood:
					case LootCrateType.Bronze:
						return m_lockedJokerLevelChance[LootCrateType.Metal];
					case LootCrateType.Metal:
					case LootCrateType.Gold:
					case LootCrateType.Marble:
						return m_lockedJokerLevelChance[LootCrateType.Gold];
					default:
						return m_lockedJokerLevelChance[LootCrateType.Wood];
				}
			}

			public int MaxUnlockDistance1(LootCrateType type)
			{
				switch (type)
				{
					case LootCrateType.Wood:
					case LootCrateType.Bronze:
						return m_maxUnlockDistance1[LootCrateType.Metal];
					case LootCrateType.Metal:
					case LootCrateType.Gold:
					case LootCrateType.Marble:
						return m_maxUnlockDistance1[LootCrateType.Gold];
					default:
						return m_maxUnlockDistance1[LootCrateType.Wood];
				}
			}

			public int MaxUnlockDistance2(LootCrateType type)
			{
				switch (type)
				{
					case LootCrateType.Wood:
					case LootCrateType.Bronze:
						return m_maxUnlockDistance2[LootCrateType.Metal];
					case LootCrateType.Metal:
					case LootCrateType.Gold:
					case LootCrateType.Marble:
						return m_maxUnlockDistance2[LootCrateType.Gold];
					default:
						return m_maxUnlockDistance2[LootCrateType.Wood];
				}
			}

			private Dictionary<LootCrateType, float> m_unlockedLevelChance;

			private Dictionary<LootCrateType, float> m_lockedLevelChance1;

			private Dictionary<LootCrateType, float> m_lockedLevelChance2;

			private Dictionary<LootCrateType, float> m_unlockedJokerLevelChance;

			private Dictionary<LootCrateType, float> m_lockedJokerLevelChance;

			private Dictionary<LootCrateType, int> m_maxUnlockDistance1;

			private Dictionary<LootCrateType, int> m_maxUnlockDistance2;
		}
	}
}
