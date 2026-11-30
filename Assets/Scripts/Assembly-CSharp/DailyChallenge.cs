using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class DailyChallenge : Singleton<DailyChallenge>
{
	public TimeSpan DailyChallengeTimeLeft
	{
		get
		{
			if (initialized)
			{
				return new TimeSpan(0, 0, 0, Mathf.RoundToInt(Singleton<TimeManager>.Instance.TimeLeft("daily_challenge_timer")));
			}
			return default(TimeSpan);
		}
	}

	public int Count
	{
		get
		{
			return (dailyChallenges != null) ? dailyChallenges.Length : 0;
		}
	}

	public ChallengeInfo[] Challenges
	{
		get
		{
			return dailyChallenges;
		}
	}

	public bool HasChallenge
	{
		get
		{
			return dailyChallenges != null;
		}
	}

	public bool Initialized
	{
		get
		{
			return initialized;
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
			int num = 0;
			for (int i = 0; i < dailyChallenges.Length; i++)
			{
				if (!dailyChallenges[i].collected)
				{
					num++;
				}
			}
			return num;
		}
	}

	private bool FirstChallengeCollected
	{
		get
		{
			return GameProgress.GetBool("FirstChallengeCollected", false, GameProgress.Location.Local, null);
		}
		set
		{
			GameProgress.SetBool("FirstChallengeCollected", value, GameProgress.Location.Local);
		}
	}

	private void Awake()
	{
		base.SetAsPersistant();
		dailyChallengeProgram = new DailyChallengeProgram();
		base.StartCoroutine(WaitFor(new Func<bool>(CanInitialize), new Action(Initialize)));
		EventManager.Connect(new EventManager.OnEvent<GameLevelLoaded>(OnLevelLoaded));
		EventManager.Connect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
	}

	private void OnDestroy()
	{
		EventManager.Disconnect(new EventManager.OnEvent<GameLevelLoaded>(OnLevelLoaded));
		EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
	}

	private void OnLevelLoaded(GameLevelLoaded data)
	{
		LevelManager levelManager = WPFMonoBehaviour.levelManager;
		if (levelManager != null && levelManager.CurrentGameMode is BaseGameMode && !levelManager.m_sandbox && !levelManager.m_raceLevel)
		{
			int index = 0;
			if (IsDailyChallenge(data.episodeIndex, data.levelIndex, out index) && !dailyChallenges[index].collected)
			{
				DailyLevel daily = Singleton<GameManager>.instance.gameData.m_dailyChallengeData.GetDaily(dailyChallenges[index].DailyKey);
				Vector3 position;
				if (daily != null && daily.GetPosition(dailyChallenges[index].positionIndex, out position))
				{
					GameObject gameObject = WPFMonoBehaviour.gameData.m_lootCrates[(int)TodaysLootCrate(index)];
					GameObject gameObject2 = UnityEngine.Object.Instantiate<GameObject>(gameObject, position, Quaternion.identity);
					LootCrate component = gameObject2.GetComponent<LootCrate>();
					LootCrate lootCrate = component;
					lootCrate.OnCollect = (Action)Delegate.Combine(lootCrate.OnCollect, new Action(delegate ()
					{
						OnDailyRewardCollected(index);
					}));
					LootCrate lootCrate2 = component;
					lootCrate2.RewardExperience = (Func<int>)Delegate.Combine(lootCrate2.RewardExperience, new Func<int>(RewardExperience));
					component.SetAnalyticData(index, dailyChallenges[index].adRevealed);
					dailyChallenges[index].revealed = true;
					UnityEngine.Debug.LogWarning("Instantiated " + gameObject.name + " at position " + position.ToString());
				}
			}
		}
	}

	private void OnPlayerChanged(PlayerChangedEvent data)
	{
		if (!initialized)
		{
			return;
		}
		initialized = false;
		base.StartCoroutine(WaitFor(new Func<bool>(CanInitialize), new Action(Initialize)));
	}

	private bool CanInitialize()
	{
#if UNITY_EDITOR
		// Campaign replays use the shipped level layout, without wall-clock rewards.
		if (PhysicsReplay.ProfilePath != null)
		{
			return false;
		}
#endif
		return LootCrateRewards.Initialized && Singleton<TimeManager>.Instance.Initialized && Singleton<GameConfigurationManager>.Instance.HasData && dailyChallengeProgram.Initialized && Singleton<PredefinedRewards>.Instance && Singleton<PredefinedRewards>.Instance.Initialized;
	}

	private void Initialize()
	{
		if (initialized)
		{
			return;
		}
		Dictionary<string, string> values = Singleton<GameConfigurationManager>.Instance.GetValues("daily_challenge");
		if (values != null)
		{
			challengeConfigs = new ChallengeConfigs(values);
		}
		if (Singleton<TimeManager>.Instance.HasTimer("daily_challenge_timer"))
		{
			Singleton<TimeManager>.Instance.Subscribe("daily_challenge_timer", new OnTimedOut(OnDailyRewardEnded));
			dailyChallenges = LoadDailyChallenges();
		}
		else
		{
			CreateNewChallenges();
		}
		initialized = true;
		if (OnInitialize != null)
		{
			OnInitialize();
			OnInitialize = null;
		}
		base.StartCoroutine(WaitForTimeManager());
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
		if (dailyChallenges == null || index < 0 || index >= dailyChallenges.Length)
		{
			return;
		}
		if (!FirstChallengeCollected && index == 0)
		{
			FirstChallengeCollected = true;
		}
		dailyChallenges[index].collected = true;
		SaveDailyChallenge(dailyChallenges[index], index);
	}

	private int RewardExperience()
	{
		ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, true, true);
		int num = 0;
		for (int i = 0; i < dailyChallenges.Length; i++)
		{
			if (dailyChallenges[i].collected)
			{
				num++;
			}
		}
		PlayerProgress.ExperienceType experienceType = PlayerProgress.ExperienceType.DailyLootCrateCollected1st;
		if (num == 2)
		{
			experienceType = PlayerProgress.ExperienceType.DailyLootCrateCollected2nd;
		}
		else if (num == 3)
		{
			experienceType = PlayerProgress.ExperienceType.DailyLootCrateCollected3rd;
		}
		return Singleton<PlayerProgress>.Instance.AddExperience(experienceType);
	}

	private void CreateNewChallenges()
	{
		dailyChallenges = new ChallengeInfo[3];
		for (int i = 0; i < 3; i++)
		{
			dailyChallenges[i] = DailyChallenge.ChallengeInfo.Empty;
		}
		var random = new GameplayRandom(UnityEngine.Random.Range(0, int.MaxValue));
		for (int j = 0; j < 3; j++)
		{
			dailyChallenges[j] = CreateNewChallenge(TodaysLootCrate(j), 0, random);
		}
		SaveDailyChallenges(dailyChallenges);
		CreateNewTimer();
	}

	private ChallengeInfo CreateNewChallenge(LootCrateType type, int tryCount, GameplayRandom random)
	{
		if (tryCount > 100)
		{
			return default(ChallengeInfo);
		}
		float num = random.Range(0f, 100f);
		float unlockLevelChance = challengeConfigs.GetUnlockLevelChance(type);
		float num2 = unlockLevelChance + challengeConfigs.GetLockedLevelChance1(type);
		float num3 = num2 + challengeConfigs.GetLockedLevelChance2(type);
		float num4 = num3 + challengeConfigs.GetUnlockedJokerLevelChance(type);
		float num5 = num4 + challengeConfigs.GetLockedJokerLevelChanche(type);
		List<ChallengeInfo> list;
		List<ChallengeInfo> list2;
		List<ChallengeInfo> list3;
		List<ChallengeInfo> list4;
		List<ChallengeInfo> list5;
		GetPossibleLevels(type, out list, out list2, out list3, out list4, out list5);
		ChallengeInfo challengeInfo;
		if (num < unlockLevelChance && list.Count > 0)
		{
			challengeInfo = list[random.Range(0, list.Count)];
		}
		else if (num < num2 && list2.Count > 0)
		{
			challengeInfo = list2[random.Range(0, list2.Count)];
		}
		else if (num < num3 && list3.Count > 0)
		{
			challengeInfo = list3[random.Range(0, list3.Count)];
		}
		else if (num < num3 && list3.Count <= 0 && list2.Count > 0)
		{
			challengeInfo = list2[random.Range(0, list2.Count)];
		}
		else if (num < num3 && list3.Count <= 0 && list.Count > 0)
		{
			challengeInfo = list[random.Range(0, list.Count)];
		}
		else if (num < num4 && list4.Count > 0)
		{
			challengeInfo = list4[random.Range(0, list4.Count)];
		}
		else if (num <= num5 && list5.Count > 0)
		{
			challengeInfo = list5[random.Range(0, list5.Count)];
		}
		else if (num <= num5 && list5.Count <= 0 && list4.Count > 0)
		{
			challengeInfo = list4[random.Range(0, list4.Count)];
		}
		else
		{
			challengeInfo = CreateNewChallenge(type, tryCount + 1, random);
		}
		if (IsDailyChallenge(challengeInfo) && !string.IsNullOrEmpty(challengeInfo.levelName))
		{
			challengeInfo = CreateNewChallenge(type, tryCount, random);
		}
		DailyLevel daily = Singleton<GameManager>.instance.gameData.m_dailyChallengeData.GetDaily(challengeInfo.DailyKey);
		if (daily != null)
		{
			do
			{
				challengeInfo.positionIndex = random.Range(0, daily.Count);
			}
			while (!daily.ValidPositionIndex(challengeInfo.positionIndex));
		}
		return challengeInfo;
	}

	private void CreateNewTimer()
	{
		DateTime currentTime = Singleton<TimeManager>.Instance.CurrentTime;
		DateTime time = new DateTime(currentTime.Year, currentTime.Month, currentTime.Day);
		time = time.AddDays(1.0);
		if (Singleton<TimeManager>.Instance.HasTimer("daily_challenge_timer"))
		{
			Singleton<TimeManager>.Instance.RemoveTimer("daily_challenge_timer");
		}
		Singleton<TimeManager>.Instance.CreateTimer("daily_challenge_timer", time, new OnTimedOut(OnDailyRewardEnded));
	}

	private void GetPossibleLevels(LootCrateType type, out List<ChallengeInfo> unlockedLevels, out List<ChallengeInfo> lockedLevels1, out List<ChallengeInfo> lockedLevels2, out List<ChallengeInfo> unlockedJokerLevels, out List<ChallengeInfo> lockedJokerLevels)
	{
		int num = challengeConfigs.MaxUnlockDistance1(type);
		int num2 = challengeConfigs.MaxUnlockDistance2(type);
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
		for (int i = 0; i < 6; i++)
		{
			List<string> levelNames = LevelInfo.GetLevelNames(i);
			int num3 = 0;
			for (int j = 0; j < levelNames.Count; j++)
			{
				if (LevelInfo.IsStarLevel(i, j) && LevelInfo.IsLevelUnlocked(i, j))
				{
					unlockedJokerLevels.Add(new ChallengeInfo(levelNames[j], i, j));
				}
				else if (LevelInfo.IsStarLevel(i, j) && !LevelInfo.IsLevelUnlocked(i, j))
				{
					num3++;
					lockedJokerLevels.Add(new ChallengeInfo(levelNames[j], i, j));
				}
				else if (LevelInfo.IsLevelUnlocked(i, j))
				{
					unlockedLevels.Add(new ChallengeInfo(levelNames[j], i, j));
				}
				else if (num3 < num)
				{
					num3++;
					lockedLevels1.Add(new ChallengeInfo(levelNames[j], i, j));
				}
				else
				{
					num3++;
					lockedLevels2.Add(new ChallengeInfo(levelNames[j], i, j));
				}
				if (num3 >= num && num3 >= num2)
				{
					break;
				}
			}
		}
	}

	public LootCrateType TodaysLootCrate(int index)
	{
		DateTime date = DateTime.Today;
		if (Singleton<TimeManager>.IsInstantiated())
		{
			date = Singleton<TimeManager>.Instance.CurrentTime;
		}
		return (!overrideLoot) ? dailyChallengeProgram.GetLootCrateType(date, index) : lootCrate;
	}

	public LootCrateType TomorrowsLootCrate(int index)
	{
		DateTime dateTime = DateTime.Today;
		if (Singleton<TimeManager>.IsInstantiated())
		{
			dateTime = Singleton<TimeManager>.Instance.CurrentTime;
		}
		return dailyChallengeProgram.GetLootCrateType(dateTime.AddDays(1.0), index);
	}

	public bool DailyChallengeCollected(int index)
	{
		return dailyChallenges[index].collected;
	}

	public bool AllLocationsRevealed()
	{
		for (int i = 0; i < dailyChallenges.Length; i++)
		{
			if (!dailyChallenges[i].revealed)
			{
				return false;
			}
		}
		return true;
	}

	public bool IsLocationRevealed(int index)
	{
		return dailyChallenges[index].revealed;
	}

	public void SetLocationsRevealed()
	{
		for (int i = 0; i < dailyChallenges.Length; i++)
		{
			SetLocationRevealed(i);
		}
	}

	public void SetLocationRevealed(int index)
	{
		dailyChallenges[index].revealed = true;
		SaveDailyChallenge(dailyChallenges[index], index);
	}

	public void SetLocationAdRevealed(int index)
	{
		dailyChallenges[index].adRevealed = true;
		SaveDailyChallenge(dailyChallenges[index], index);
	}

	public bool IsDailyChallenge(ChallengeInfo info)
	{
		if (dailyChallenges == null)
		{
			return false;
		}
		for (int i = 0; i < dailyChallenges.Length; i++)
		{
			if (dailyChallenges[i].Equals(info))
			{
				return true;
			}
		}
		return false;
	}

	public bool IsDailyChallenge(int epIndex, int lvlIndex, int posIndex)
	{
		if (dailyChallenges == null)
		{
			return false;
		}
		for (int i = 0; i < dailyChallenges.Length; i++)
		{
			if (dailyChallenges[i].episodeIndex == epIndex && dailyChallenges[i].levelIndex == lvlIndex && dailyChallenges[i].positionIndex == posIndex)
			{
				return true;
			}
		}
		return false;
	}

	public bool IsDailyChallenge(string levelName, out int index)
	{
		index = -1;
		if (dailyChallenges == null)
		{
			return false;
		}
		for (int i = 0; i < dailyChallenges.Length; i++)
		{
			if (dailyChallenges[i].levelName == levelName)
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
		if (dailyChallenges == null)
		{
			return false;
		}
		for (int i = 0; i < dailyChallenges.Length; i++)
		{
			if (dailyChallenges[i].episodeIndex == episodeIndex && dailyChallenges[i].levelIndex == levelIndex)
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
		GameProgress.SetString(string.Format("DailyChallenge_{0}_LevelName", index), info.levelName, GameProgress.Location.Local);
		GameProgress.SetInt(string.Format("DailyChallenge_{0}_EpisodeIndex", index), info.episodeIndex, GameProgress.Location.Local);
		GameProgress.SetInt(string.Format("DailyChallenge_{0}_LevelIndex", index), info.levelIndex, GameProgress.Location.Local);
		GameProgress.SetInt(string.Format("DailyChallenge_{0}_PositionIndex", index), info.positionIndex, GameProgress.Location.Local);
		GameProgress.SetBool(string.Format("DailyChallenge_{0}_Collected", index), info.collected, GameProgress.Location.Local);
		GameProgress.SetBool(string.Format("DailyChallenge_{0}_Revealed", index), info.revealed, GameProgress.Location.Local);
		GameProgress.SetBool(string.Format("DailyChallenge_{0}_AdRevealed", index), info.adRevealed, GameProgress.Location.Local);
	}

	private ChallengeInfo[] LoadDailyChallenges()
	{
		ChallengeInfo[] array = new ChallengeInfo[3];
		for (int i = 0; i < 3; i++)
		{
			array[i] = LoadDailyChallenge(i);
		}
		return array;
	}

	private ChallengeInfo LoadDailyChallenge(int index)
	{
		return new ChallengeInfo(GameProgress.GetString(string.Format("DailyChallenge_{0}_LevelName", index), string.Empty, GameProgress.Location.Local, null), GameProgress.GetInt(string.Format("DailyChallenge_{0}_EpisodeIndex", index), -1, GameProgress.Location.Local, null), GameProgress.GetInt(string.Format("DailyChallenge_{0}_LevelIndex", index), -1, GameProgress.Location.Local, null), GameProgress.GetInt(string.Format("DailyChallenge_{0}_PositionIndex", index), -1, GameProgress.Location.Local, null), GameProgress.GetBool(string.Format("DailyChallenge_{0}_Collected", index), false, GameProgress.Location.Local, null), GameProgress.GetBool(string.Format("DailyChallenge_{0}_Revealed", index), Singleton<BuildCustomizationLoader>.Instance.IsOdyssey, GameProgress.Location.Local, null), GameProgress.GetBool(string.Format("DailyChallenge_{0}_AdRevealed", index), false, GameProgress.Location.Local, null));
	}

	private void DeleteDailyChallenges()
	{
		for (int i = 0; i < 3; i++)
		{
			DeleteDailyChallenge(i);
		}
	}

	private void DeleteDailyChallenge(int index)
	{
		GameProgress.DeleteKey(string.Format("DailyChallenge_{0}_LevelName", index), GameProgress.Location.Local);
		GameProgress.DeleteKey(string.Format("DailyChallenge_{0}_EpisodeIndex", index), GameProgress.Location.Local);
		GameProgress.DeleteKey(string.Format("DailyChallenge_{0}_LevelIndex", index), GameProgress.Location.Local);
		GameProgress.DeleteKey(string.Format("DailyChallenge_{0}_PositionIndex", index), GameProgress.Location.Local);
		GameProgress.DeleteKey(string.Format("DailyChallenge_{0}_Collected", index), GameProgress.Location.Local);
		GameProgress.DeleteKey(string.Format("DailyChallenge_{0}_Revealed", index), GameProgress.Location.Local);
		GameProgress.DeleteKey(string.Format("DailyChallenge_{0}_AdRevealed", index), GameProgress.Location.Local);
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

	public Action OnInitialize;

	public Action OnDailyChallengeChanged;

	private const int CHALLENGE_COUNT = 3;

	private const string TIMER_ID = "daily_challenge_timer";

	private const string CONFIG_ID = "daily_challenge";

	private bool initialized;

	private ChallengeInfo[] dailyChallenges;

	private DailyChallengeProgram dailyChallengeProgram;

	private ChallengeConfigs challengeConfigs;

	private bool overrideLoot;

	private LootCrateType lootCrate;

	public struct ChallengeInfo
	{
		public ChallengeInfo(string levelName, int episodeIndex, int levelIndex)
		{
			this.levelName = levelName;
			this.episodeIndex = episodeIndex;
			this.levelIndex = levelIndex;
			positionIndex = 0;
			collected = false;
			revealed = Singleton<BuildCustomizationLoader>.instance.IsOdyssey;
			adRevealed = false;
		}

		public ChallengeInfo(string levelName, int episodeIndex, int levelIndex, int positionIndex, bool collected, bool revealed, bool adRevealed)
		{
			this.levelName = levelName;
			this.episodeIndex = episodeIndex;
			this.levelIndex = levelIndex;
			this.positionIndex = positionIndex;
			this.collected = collected;
			this.revealed = revealed;
			this.adRevealed = adRevealed;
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
				return string.Format("{0}-{1}", episodeIndex, levelIndex);
			}
		}

		public string ImageKey
		{
			get
			{
				return string.Format("{0}-{1}-{2}.png", DailyChallenge.ChallengeInfo.episodes[episodeIndex], LevelCode, positionIndex);
			}
		}

		public string Location
		{
			get
			{
				return string.Format("{0}-{1}", DailyChallenge.ChallengeInfo.episodes[episodeIndex], LevelCode);
			}
		}

		private string LevelCode
		{
			get
			{
				return ((levelIndex + 1) % 5 != 0) ? (levelIndex + 1 - levelIndex / 5).ToString() : DailyChallenge.ChallengeInfo.jokerLevelNames[levelIndex / 5];
			}
		}

		public override string ToString()
		{
			return string.Format("LevelName: '{0}', EpisodeIndex: '{1}', LevelIndex: '{2}', PositionIndex: '{3}'", new object[]
			{
				levelName,
				episodeIndex,
				levelIndex,
				positionIndex
			});
		}

		public override bool Equals(object obj)
		{
			if (obj is ChallengeInfo)
			{
				ChallengeInfo challengeInfo = (ChallengeInfo)obj;
				return challengeInfo.episodeIndex == episodeIndex && challengeInfo.levelIndex == levelIndex && challengeInfo.positionIndex == positionIndex;
			}
			return false;
		}

		public override int GetHashCode()
		{
			return base.GetHashCode();
		}

		private static readonly string[] jokerLevelNames = new string[]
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

		private static readonly int[] episodes = new int[]
		{
			1,
			3,
			4,
			2,
			5,
			6
		};

		public string levelName;

		public int episodeIndex;

		public int levelIndex;

		public int positionIndex;

		public bool collected;

		public bool revealed;

		public bool adRevealed;
	}

	public struct ChallengeConfigs
	{
		public ChallengeConfigs(Dictionary<string, string> data)
		{
			unlockedLevelChance = new Dictionary<LootCrateType, float>();
			unlockedLevelChance.Add(LootCrateType.Wood, (!data.ContainsKey("unlocked_chance_wood")) ? 0f : float.Parse(data["unlocked_chance_wood"]));
			unlockedLevelChance.Add(LootCrateType.Metal, (!data.ContainsKey("unlocked_chance_metal")) ? 0f : float.Parse(data["unlocked_chance_metal"]));
			unlockedLevelChance.Add(LootCrateType.Gold, (!data.ContainsKey("unlocked_chance_gold")) ? 0f : float.Parse(data["unlocked_chance_gold"]));
			lockedLevelChance1 = new Dictionary<LootCrateType, float>();
			lockedLevelChance1.Add(LootCrateType.Wood, (!data.ContainsKey("1_locked_chance_wood")) ? 0f : float.Parse(data["1_locked_chance_wood"]));
			lockedLevelChance1.Add(LootCrateType.Metal, (!data.ContainsKey("1_locked_chance_metal")) ? 0f : float.Parse(data["1_locked_chance_metal"]));
			lockedLevelChance1.Add(LootCrateType.Gold, (!data.ContainsKey("1_locked_chance_gold")) ? 0f : float.Parse(data["1_locked_chance_gold"]));
			lockedLevelChance2 = new Dictionary<LootCrateType, float>();
			lockedLevelChance2.Add(LootCrateType.Wood, (!data.ContainsKey("2_locked_chance_wood")) ? 0f : float.Parse(data["2_locked_chance_wood"]));
			lockedLevelChance2.Add(LootCrateType.Metal, (!data.ContainsKey("2_locked_chance_metal")) ? 0f : float.Parse(data["2_locked_chance_metal"]));
			lockedLevelChance2.Add(LootCrateType.Gold, (!data.ContainsKey("2_locked_chance_gold")) ? 0f : float.Parse(data["2_locked_chance_gold"]));
			unlockedJokerLevelChance = new Dictionary<LootCrateType, float>();
			unlockedJokerLevelChance.Add(LootCrateType.Wood, (!data.ContainsKey("unlocked_joker_level_wood")) ? 0f : float.Parse(data["unlocked_joker_level_wood"]));
			unlockedJokerLevelChance.Add(LootCrateType.Metal, (!data.ContainsKey("unlocked_joker_level_metal")) ? 0f : float.Parse(data["unlocked_joker_level_metal"]));
			unlockedJokerLevelChance.Add(LootCrateType.Gold, (!data.ContainsKey("unlocked_joker_level_gold")) ? 0f : float.Parse(data["unlocked_joker_level_gold"]));
			lockedJokerLevelChance = new Dictionary<LootCrateType, float>();
			lockedJokerLevelChance.Add(LootCrateType.Wood, (!data.ContainsKey("locked_joker_level_wood")) ? 0f : float.Parse(data["locked_joker_level_wood"]));
			lockedJokerLevelChance.Add(LootCrateType.Metal, (!data.ContainsKey("locked_joker_level_metal")) ? 0f : float.Parse(data["locked_joker_level_metal"]));
			lockedJokerLevelChance.Add(LootCrateType.Gold, (!data.ContainsKey("locked_joker_level_gold")) ? 0f : float.Parse(data["locked_joker_level_gold"]));
			maxUnlockDistance1 = new Dictionary<LootCrateType, int>();
			maxUnlockDistance1.Add(LootCrateType.Wood, (!data.ContainsKey("1_max_unlock_distance_wood")) ? 0 : int.Parse(data["1_max_unlock_distance_wood"]));
			maxUnlockDistance1.Add(LootCrateType.Metal, (!data.ContainsKey("1_max_unlock_distance_metal")) ? 0 : int.Parse(data["1_max_unlock_distance_metal"]));
			maxUnlockDistance1.Add(LootCrateType.Gold, (!data.ContainsKey("1_max_unlock_distance_gold")) ? 0 : int.Parse(data["1_max_unlock_distance_gold"]));
			maxUnlockDistance2 = new Dictionary<LootCrateType, int>();
			maxUnlockDistance2.Add(LootCrateType.Wood, (!data.ContainsKey("2_max_unlock_distance_wood")) ? 0 : int.Parse(data["2_max_unlock_distance_wood"]));
			maxUnlockDistance2.Add(LootCrateType.Metal, (!data.ContainsKey("2_max_unlock_distance_metal")) ? 0 : int.Parse(data["2_max_unlock_distance_metal"]));
			maxUnlockDistance2.Add(LootCrateType.Gold, (!data.ContainsKey("2_max_unlock_distance_gold")) ? 0 : int.Parse(data["2_max_unlock_distance_gold"]));
		}

		public float GetUnlockLevelChance(LootCrateType type)
		{
			switch (type)
			{
				case LootCrateType.Wood:
				case LootCrateType.Bronze:
					return unlockedLevelChance[LootCrateType.Metal];
				case LootCrateType.Metal:
				case LootCrateType.Gold:
				case LootCrateType.Marble:
					return unlockedLevelChance[LootCrateType.Gold];
				default:
					return unlockedLevelChance[LootCrateType.Wood];
			}
		}

		public float GetLockedLevelChance1(LootCrateType type)
		{
			switch (type)
			{
				case LootCrateType.Wood:
				case LootCrateType.Bronze:
					return lockedLevelChance1[LootCrateType.Metal];
				case LootCrateType.Metal:
				case LootCrateType.Gold:
				case LootCrateType.Marble:
					return lockedLevelChance1[LootCrateType.Gold];
				default:
					return lockedLevelChance1[LootCrateType.Wood];
			}
		}

		public float GetLockedLevelChance2(LootCrateType type)
		{
			switch (type)
			{
				case LootCrateType.Wood:
				case LootCrateType.Bronze:
					return lockedLevelChance2[LootCrateType.Metal];
				case LootCrateType.Metal:
				case LootCrateType.Gold:
				case LootCrateType.Marble:
					return lockedLevelChance2[LootCrateType.Gold];
				default:
					return lockedLevelChance2[LootCrateType.Wood];
			}
		}

		public float GetUnlockedJokerLevelChance(LootCrateType type)
		{
			switch (type)
			{
				case LootCrateType.Wood:
				case LootCrateType.Bronze:
					return unlockedJokerLevelChance[LootCrateType.Metal];
				case LootCrateType.Metal:
				case LootCrateType.Gold:
				case LootCrateType.Marble:
					return unlockedJokerLevelChance[LootCrateType.Gold];
				default:
					return unlockedJokerLevelChance[LootCrateType.Wood];
			}
		}

		public float GetLockedJokerLevelChanche(LootCrateType type)
		{
			switch (type)
			{
				case LootCrateType.Wood:
				case LootCrateType.Bronze:
					return lockedJokerLevelChance[LootCrateType.Metal];
				case LootCrateType.Metal:
				case LootCrateType.Gold:
				case LootCrateType.Marble:
					return lockedJokerLevelChance[LootCrateType.Gold];
				default:
					return lockedJokerLevelChance[LootCrateType.Wood];
			}
		}

		public int MaxUnlockDistance1(LootCrateType type)
		{
			switch (type)
			{
				case LootCrateType.Wood:
				case LootCrateType.Bronze:
					return maxUnlockDistance1[LootCrateType.Metal];
				case LootCrateType.Metal:
				case LootCrateType.Gold:
				case LootCrateType.Marble:
					return maxUnlockDistance1[LootCrateType.Gold];
				default:
					return maxUnlockDistance1[LootCrateType.Wood];
			}
		}

		public int MaxUnlockDistance2(LootCrateType type)
		{
			switch (type)
			{
				case LootCrateType.Wood:
				case LootCrateType.Bronze:
					return maxUnlockDistance2[LootCrateType.Metal];
				case LootCrateType.Metal:
				case LootCrateType.Gold:
				case LootCrateType.Marble:
					return maxUnlockDistance2[LootCrateType.Gold];
				default:
					return maxUnlockDistance2[LootCrateType.Wood];
			}
		}

		private const string CFG_LOOT_CRATE_INTERVAL = "loot_crate_interval";

		private const string CFG_UNLOCKED_LEVEL_WOOD = "unlocked_chance_wood";

		private const string CFG_1_LOCKED_LEVEL_WOOD = "1_locked_chance_wood";

		private const string CFG_2_LOCKED_LEVEL_WOOD = "2_locked_chance_wood";

		private const string CFG_UNLOCKED_JOKER_LEVEL_WOOD = "unlocked_joker_level_wood";

		private const string CFG_LOCKED_JOKER_LEVEL_WOOD = "locked_joker_level_wood";

		private const string CFG_1_MAX_UNLOCK_DISTANCE_WOOD = "1_max_unlock_distance_wood";

		private const string CFG_2_MAX_UNLOCK_DISTANCE_WOOD = "2_max_unlock_distance_wood";

		private const string CFG_UNLOCKED_LEVEL_METAL = "unlocked_chance_metal";

		private const string CFG_1_LOCKED_LEVEL_METAL = "1_locked_chance_metal";

		private const string CFG_2_LOCKED_LEVEL_METAL = "2_locked_chance_metal";

		private const string CFG_1_MAX_UNLOCK_DISTANCE_METAL = "1_max_unlock_distance_metal";

		private const string CFG_2_MAX_UNLOCK_DISTANCE_METAL = "2_max_unlock_distance_metal";

		private const string CFG_UNLOCKED_JOKER_LEVEL_METAL = "unlocked_joker_level_metal";

		private const string CFG_LOCKED_JOKER_LEVEL_METAL = "locked_joker_level_metal";

		private const string CFG_UNLOCKED_LEVEL_GOLD = "unlocked_chance_gold";

		private const string CFG_1_LOCKED_LEVEL_GOLD = "1_locked_chance_gold";

		private const string CFG_2_LOCKED_LEVEL_GOLD = "2_locked_chance_gold";

		private const string CFG_1_MAX_UNLOCK_DISTANCE_GOLD = "1_max_unlock_distance_gold";

		private const string CFG_2_MAX_UNLOCK_DISTANCE_GOLD = "2_max_unlock_distance_gold";

		private const string CFG_UNLOCKED_JOKER_LEVEL_GOLD = "unlocked_joker_level_gold";

		private const string CFG_LOCKED_JOKER_LEVEL_GOLD = "locked_joker_level_gold";

		private Dictionary<LootCrateType, float> unlockedLevelChance;

		private Dictionary<LootCrateType, float> lockedLevelChance1;

		private Dictionary<LootCrateType, float> lockedLevelChance2;

		private Dictionary<LootCrateType, float> unlockedJokerLevelChance;

		private Dictionary<LootCrateType, float> lockedJokerLevelChance;

		private Dictionary<LootCrateType, int> maxUnlockDistance1;

		private Dictionary<LootCrateType, int> maxUnlockDistance2;
	}
}
