using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

// The debug menu (CheatsPanel scene). Built with UI Toolkit in code: entries
// grouped by topic, a search box, each entry's current value, two taps for
// destructive actions and a short confirmation after each action. Entries
// for mobile-era services (IAP, app updates, notifications) sit in a
// collapsed "Legacy" group.
public class CheatsUtility : WPFMonoBehaviour
{
	private void Start()
	{
		// The scene's own greeting text sits behind the menu; hide it.
		if (this.textMesh != null)
		{
			this.textMesh.gameObject.SetActive(false);
		}
		this.m_document = RuntimeUi.CreateDocument(base.gameObject, 800);
		this.DefineItems();
		this.Build();
	}

	private void Update()
	{
		if (this.m_document == null)
		{
			return;
		}
		float num = RuntimeUi.PointScale(360f, 300f);
		if (this.m_document.panelSettings.scale != num)
		{
			this.m_document.panelSettings.scale = num;
		}
		if (this.m_root != null)
		{
			Vector4 vector = RuntimeUi.SafeInsets(num);
			this.m_root.style.paddingLeft = vector.x;
			this.m_root.style.paddingTop = vector.y;
			this.m_root.style.paddingRight = vector.z;
			this.m_root.style.paddingBottom = vector.w;
			bool flag = this.m_root.layout.width >= 720f;
			if (flag != this.m_wide)
			{
				this.m_wide = flag;
				RuntimeUi.SetVisible(this.m_nav, flag);
			}
		}
		if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
		{
			if (!string.IsNullOrEmpty(this.m_query))
			{
				this.m_search.value = string.Empty;
			}
			else
			{
				CheatsUtility.BackToMenu();
			}
		}
	}

	private static void BackToMenu()
	{
		Singleton<GameManager>.Instance.LoadMainMenu(false);
	}

	// --- model -----------------------------------------------------------------

	private sealed class Control
	{
		public string en;

		public string zh;

		public Action action;

		public bool danger;

		public Func<bool> visible;

		// For toggles and choices.
		public Func<bool> isOn;

		public Action<bool> setOn;

		public string[] choices;

		public Func<int> selected;

		public Action<int> select;
	}

	private sealed class Item
	{
		public string category;

		public string en;

		public string zh;

		public string descEn;

		public string descZh;

		public Func<string> status;

		public Func<bool> visible;

		public List<CheatsUtility.Control> controls = new List<CheatsUtility.Control>();

		// Built views.
		public VisualElement row;

		public Label statusLabel;

		public List<Action> refreshers = new List<Action>();
	}

	private CheatsUtility.Item Add(string category, string en, string zh, string descEn, string descZh)
	{
		CheatsUtility.Item item = new CheatsUtility.Item
		{
			category = category,
			en = en,
			zh = zh,
			descEn = descEn,
			descZh = descZh
		};
		this.m_items.Add(item);
		return item;
	}

	private static CheatsUtility.Item Button(CheatsUtility.Item item, string en, string zh, Action action)
	{
		item.controls.Add(new CheatsUtility.Control
		{
			en = en,
			zh = zh,
			action = action
		});
		return item;
	}

	private static CheatsUtility.Item Danger(CheatsUtility.Item item, string en, string zh, Action action)
	{
		item.controls.Add(new CheatsUtility.Control
		{
			en = en,
			zh = zh,
			action = action,
			danger = true
		});
		return item;
	}

	private static CheatsUtility.Item Toggle(CheatsUtility.Item item, Func<bool> isOn, Action<bool> setOn)
	{
		item.controls.Add(new CheatsUtility.Control
		{
			isOn = isOn,
			setOn = setOn
		});
		return item;
	}

	private static CheatsUtility.Item Choice(CheatsUtility.Item item, string[] choices, Func<int> selected, Action<int> select)
	{
		item.controls.Add(new CheatsUtility.Control
		{
			choices = choices,
			selected = selected,
			select = select
		});
		return item;
	}

	private static string T(string en, string zh)
	{
		return (!CheatsUtility.UseChinese) ? en : zh;
	}

	private static bool UseChinese
	{
		get
		{
			if (Singleton<Localizer>.IsInstantiated())
			{
				return Singleton<Localizer>.Instance.CurrentLocale.StartsWith("zh");
			}
			SystemLanguage systemLanguage = Application.systemLanguage;
			return systemLanguage == SystemLanguage.Chinese || systemLanguage == SystemLanguage.ChineseSimplified || systemLanguage == SystemLanguage.ChineseTraditional;
		}
	}

	private static string OnOff(bool on)
	{
		return (!on) ? CheatsUtility.T("Off", "关") : CheatsUtility.T("On", "开");
	}

	private static bool LocalBool(string key, bool fallback)
	{
		return GameProgress.GetBool(key, fallback, GameProgress.Location.Local, null);
	}

	private static void SetLocalBool(string key, bool value)
	{
		GameProgress.SetBool(key, value, GameProgress.Location.Local);
	}

	private static void ResetKey(string key)
	{
		if (GameProgress.HasKey(key, GameProgress.Location.Local, null))
		{
			GameProgress.DeleteKey(key, GameProgress.Location.Local);
		}
	}

	private static readonly string[][] Categories = new string[][]
	{
		new string[] { "progress", "Progress & levels", "进度与关卡" },
		new string[] { "items", "Items & currency", "物品与货币" },
		new string[] { "parts", "Parts & customization", "零件与定制" },
		new string[] { "sandbox", "Sandbox", "沙盒" },
		new string[] { "cakerace", "Cake Race", "蛋糕赛" },
		new string[] { "intros", "Tutorials & popups", "引导与弹窗" },
		new string[] { "diagnostics", "Performance & diagnostics", "性能与诊断" },
		new string[] { "danger", "Reset & destructive", "重置与危险操作" },
		new string[] { "legacy", "Legacy", "旧版遗留" }
	};

	private void DefineItems()
	{
		this.m_items.Clear();
		// Progress & levels
		CheatsUtility.Toggle(this.Add("progress", "Unlock all levels", "解锁全部关卡", "Every level of every episode can be played", "所有章节的所有关卡都可以直接进入"), () => CheatsUtility.LocalBool("UnlockAllLevels", false), delegate(bool on)
		{
			CheatsUtility.SetLocalBool("UnlockAllLevels", on);
		});
		CheatsUtility.Toggle(this.Add("progress", "Unlock all free levels", "解锁全部免费关卡", null, null), () => CheatsUtility.LocalBool("UnlockAllFreeLevels", false), delegate(bool on)
		{
			CheatsUtility.SetLocalBool("UnlockAllFreeLevels", on);
		});
		CheatsUtility.Item item = this.Add("progress", "Level stars", "关卡星数", "Marks episode levels as completed with that many stars", "把章节关卡标记为已完成，并给出对应星数");
		CheatsUtility.Button(item, "1 star on all", "全部 1 星", delegate()
		{
			this.ForAllLevels(delegate(Episode episode, int i)
			{
				this.SetStarsCompletion(episode.LevelInfos[i], 1);
			});
		});
		CheatsUtility.Button(item, "3 stars on all but one", "除一关外 3 星", delegate()
		{
			foreach (Episode episode in WPFMonoBehaviour.gameData.m_episodeLevels)
			{
				int num = UnityEngine.Random.Range(0, episode.LevelInfos.Count - 3);
				for (int j = 0; j < episode.LevelInfos.Count - 2; j++)
				{
					if (j != num)
					{
						this.SetStarsCompletion(episode.LevelInfos[j], 3);
					}
				}
			}
		});
		CheatsUtility.Button(item, "3 stars on all", "全部 3 星", delegate()
		{
			this.ForAllLevels(delegate(Episode episode, int i)
			{
				this.SetStarsCompletion(episode.LevelInfos[i], 3);
			});
		});
		CheatsUtility.Item item2 = this.Add("progress", "Player level", "玩家等级", null, null);
		item2.status = (() => GameProgress.GetInt("player_level", 1, GameProgress.Location.Local, null).ToString());
		CheatsUtility.Button(item2, "Reset to 1", "重置为 1", delegate()
		{
			CheatsUtility.SetPlayerLevel(1);
		});
		CheatsUtility.Button(item2, "Set to 5", "设为 5", delegate()
		{
			CheatsUtility.SetPlayerLevel(5);
		});
		CheatsUtility.Toggle(this.Add("progress", "Basic mechanic", "基础机械师", "The mechanic stays available without buying it", "机械师（自动搭建）常驻可用，无需购买"), () => CheatsUtility.LocalBool("PermanentBlueprint", false), delegate(bool on)
		{
			CheatsUtility.SetLocalBool("PermanentBlueprint", on);
		});
		// Items & currency
		CheatsUtility.Item item3 = this.Add("items", "Snout coins", "猪鼻币", null, null);
		item3.status = (() => GameProgress.SnoutCoinCount().ToString());
		CheatsUtility.Button(item3, "+1000", "+1000", delegate()
		{
			GameProgress.AddSnoutCoins(1000);
		});
		CheatsUtility.Item item4 = this.Add("items", "Scrap", "废料", null, null);
		item4.status = (() => GameProgress.ScrapCount().ToString());
		CheatsUtility.Button(item4, "+100", "+100", delegate()
		{
			GameProgress.AddScrap(100);
		});
		CheatsUtility.Item item5 = this.Add("items", "Autobuilds", "自动搭建", null, null);
		item5.status = (() => GameProgress.BluePrintCount().ToString());
		CheatsUtility.Button(item5, "+10", "+10", delegate()
		{
			GameProgress.AddBluePrints(10);
		});
		CheatsUtility.Item item6 = this.Add("items", "Loot crates", "宝箱", "Adds one crate of that kind", "添加一个对应的宝箱");
		CheatsUtility.Button(item6, "Wooden", "木箱", delegate()
		{
			GameProgress.AddLootcrate(LootCrateType.Wood, 1);
		});
		CheatsUtility.Button(item6, "Metal", "铁箱", delegate()
		{
			GameProgress.AddLootcrate(LootCrateType.Metal, 1);
		});
		CheatsUtility.Button(item6, "Golden", "金箱", delegate()
		{
			GameProgress.AddLootcrate(LootCrateType.Gold, 1);
		});
		CheatsUtility.Item item7 = this.Add("items", "Power-ups", "道具", "Super glue, magnet, turbo charge and night vision", "超级胶水、超级磁铁、涡轮增压和夜视镜");
		item7.status = (() => string.Format("{0} / {1} / {2} / {3}", new object[]
		{
			GameProgress.SuperGlueCount(),
			GameProgress.SuperMagnetCount(),
			GameProgress.TurboChargeCount(),
			GameProgress.NightVisionCount()
		}));
		CheatsUtility.Button(item7, "+10 each", "各 +10", delegate()
		{
			GameProgress.AddSuperGlue(10);
			GameProgress.AddSuperMagnet(10);
			GameProgress.AddTurboCharge(10);
			GameProgress.AddNightVision(10);
		});
		CheatsUtility.Button(this.Add("items", "Desserts", "甜点", "Adds a random handful of desserts", "随机添加若干甜点"), "Add some", "添加", delegate()
		{
			int count = WPFMonoBehaviour.gameData.m_desserts.Count;
			int num = UnityEngine.Random.Range(1, count);
			for (int j = 0; j < num; j++)
			{
				GameProgress.AddDesserts(WPFMonoBehaviour.gameData.m_desserts[UnityEngine.Random.Range(0, count)].name, UnityEngine.Random.Range(1, 6));
			}
		});
		CheatsUtility.Item item8 = this.Add("items", "Reward timer", "奖励计时", "Reward time / reset time of the daily reward", "每日奖励的领取间隔 / 重置间隔");
		item8.visible = (() => Singleton<RewardSystem>.IsInstantiated());
		item8.status = delegate()
		{
			switch (Singleton<RewardSystem>.Instance.GetTimerMode())
			{
			case 0:
				return "24h / 48h";
			case 1:
				return "15m / 30m";
			case 2:
				return "5m / 15m";
			case 3:
				return "1m / 1m 15s";
			case 4:
				return "5s / 10s";
			default:
				return "?";
			}
		};
		CheatsUtility.Button(item8, "Next", "切换", delegate()
		{
			Singleton<RewardSystem>.Instance.ChangeTimerMode();
		});
		// Parts & customization
		CheatsUtility.Button(this.Add("parts", "Unlock all custom parts", "解锁全部自定义零件", null, null), "Unlock", "解锁", delegate()
		{
			this.UnlockParts(BasePart.PartTier.Common);
			this.UnlockParts(BasePart.PartTier.Rare);
			this.UnlockParts(BasePart.PartTier.Epic);
			this.UnlockParts(BasePart.PartTier.Legendary);
		});
		CheatsUtility.Item item9 = this.Add("parts", "Unlock parts by tier", "按稀有度解锁零件", null, null);
		CheatsUtility.Button(item9, "Common", "普通", delegate()
		{
			this.UnlockParts(BasePart.PartTier.Common);
		});
		CheatsUtility.Button(item9, "Rare", "稀有", delegate()
		{
			this.UnlockParts(BasePart.PartTier.Rare);
		});
		CheatsUtility.Button(item9, "Epic", "史诗", delegate()
		{
			this.UnlockParts(BasePart.PartTier.Epic);
		});
		CheatsUtility.Button(item9, "Legendary", "传说", delegate()
		{
			this.UnlockParts(BasePart.PartTier.Legendary);
		});
		CheatsUtility.Button(this.Add("parts", "Unlock all craftable items", "解锁全部可合成物品", null, null), "Unlock", "解锁", delegate()
		{
			CustomizationManager.PartFlags flags = CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable;
			this.UnlockParts(BasePart.PartTier.Common, flags);
			this.UnlockParts(BasePart.PartTier.Rare, flags);
			this.UnlockParts(BasePart.PartTier.Epic, flags);
			this.UnlockParts(BasePart.PartTier.Legendary, flags);
		});
		CheatsUtility.Button(this.Add("parts", "All customizations but one", "除一件外的全部定制", "Leaves one per tier locked, to test unlocking the last one", "每个稀有度留一件不解锁，用来测试最后一件的解锁流程"), "Unlock", "解锁", delegate()
		{
			for (int j = 1; j < 4; j++)
			{
				List<BasePart> allTierParts = CustomizationManager.GetAllTierParts((BasePart.PartTier)j, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable | CustomizationManager.PartFlags.Rewardable);
				for (int k = 0; k < allTierParts.Count - 1; k++)
				{
					CustomizationManager.UnlockPart(allTierParts[k], "Cheat");
				}
			}
		});
		// Sandbox
		CheatsUtility.Button(this.Add("sandbox", "Unlock all sandboxes", "解锁全部沙盒", "Except Field of Dreams and Little Pig Adventure", "不含 Field of Dreams 和 Little Pig Adventure"), "Unlock", "解锁", delegate()
		{
			GameProgress.UnlockButton("EpisodeButtonSandbox");
			foreach (SandboxLevels.LevelData levelData in WPFMonoBehaviour.gameData.m_sandboxLevels.Levels)
			{
				if (levelData.m_identifier != "S-F" && levelData.m_identifier != "S-M")
				{
					GameProgress.SetSandboxUnlocked(levelData.m_identifier, true);
				}
			}
		});
		CheatsUtility.Item item10 = this.Add("sandbox", "Special sandboxes", "特殊沙盒", null, null);
		CheatsUtility.Button(item10, "Field of Dreams", "Field of Dreams", delegate()
		{
			GameProgress.SetSandboxUnlocked("S-F", true);
		});
		CheatsUtility.Button(item10, "Little Pig Adventure", "Little Pig Adventure", delegate()
		{
			GameProgress.SetSandboxUnlocked("S-M", true);
		});
		CheatsUtility.Button(this.Add("sandbox", "All star boxes", "全部星星箱", "Collects every star box in every sandbox", "收集所有沙盒里的全部星星箱"), "Collect", "收集", delegate()
		{
			foreach (SandboxLevels.LevelData levelData in WPFMonoBehaviour.gameData.m_sandboxLevels.Levels)
			{
				for (int j = 0; j < levelData.m_starBoxCount; j++)
				{
					GameProgress.AddSandboxStar(levelData.SceneName, ((j >= 10) ? "StarBox" : "StarBox0") + j, false);
				}
			}
		});
		CheatsUtility.Button(this.Add("sandbox", "Unlimited sandbox parts", "无限沙盒零件", "Tops every part up to 99", "把每种零件补到 99 个"), "Fill", "补满", delegate()
		{
			foreach (object obj in Enum.GetValues(typeof(BasePart.PartType)))
			{
				BasePart.PartType partType = (BasePart.PartType)obj;
				if (partType != BasePart.PartType.Unknown && partType != BasePart.PartType.ObsoleteWheel && partType != BasePart.PartType.JetEngine)
				{
					GameProgress.AddSandboxParts(partType, 99 - GameProgress.GetSandboxPartCount(partType), false);
				}
			}
		});
		// Cake Race
		CheatsUtility.Choice(this.Add("cakerace", "Game mode", "游戏模式", null, null), new string[]
		{
			CheatsUtility.T("Normal", "普通"),
			CheatsUtility.T("Cake Race preview", "蛋糕赛预览")
		}, () => Mathf.Clamp(UserSettings.GetInt("game_mode", 0), 0, 1), delegate(int i)
		{
			if (i == 0)
			{
				UserSettings.DeleteKey("game_mode");
			}
			else
			{
				UserSettings.SetInt("game_mode", i);
			}
		});
		CheatsUtility.Button(this.Add("cakerace", "Race levels", "竞速关卡", "Unlocks and 3-stars every race level but the last", "解锁除最后一关外的全部竞速关卡并给 3 星"), "Unlock", "解锁", delegate()
		{
			List<RaceLevels.LevelData> levels = WPFMonoBehaviour.gameData.m_raceLevels.Levels;
			for (int j = 0; j < levels.Count - 1; j++)
			{
				GameProgress.SetInt(levels[j].m_identifier + "_stars", 3, GameProgress.Location.Local);
				GameProgress.SetBestTime(levels[j].SceneName, 10f);
				GameProgress.SetRaceLevelUnlocked(levels[j].m_identifier, true);
			}
		});
		CheatsUtility.Button(this.Add("cakerace", "Skip the Cake Race tutorial", "跳过蛋糕赛教程", null, null), "Skip", "跳过", delegate()
		{
			if (GameProgress.GetInt("cake_race_total_wins", 0, GameProgress.Location.Local, null) < 7)
			{
				GameProgress.SetInt("cake_race_total_wins", 7, GameProgress.Location.Local);
			}
		});
		CheatsUtility.Item item11 = this.Add("cakerace", "Cup", "奖杯", "Advancing sets the cup used at the next Cake Race", "提升后，下一场蛋糕赛使用新的奖杯档位");
		item11.status = delegate()
		{
			string text = CakeRaceMenu.GetCurrentLeaderboardCup().ToString();
			if (GameProgress.HasKey("cup_advance_cheat", GameProgress.Location.Local, null))
			{
				text = text + " → " + ((PlayFabLeaderboard.Leaderboard)GameProgress.GetInt("cup_advance_cheat", 1, GameProgress.Location.Local, null)).ToString();
			}
			return text;
		};
		item11.controls.Add(new CheatsUtility.Control
		{
			en = "Advance",
			zh = "升到下一档",
			visible = (() => !GameProgress.HasKey("cup_advance_cheat", GameProgress.Location.Local, null)),
			action = delegate()
			{
				int value = (int)(1 + CakeRaceMenu.GetCurrentLeaderboardCup());
				value = Mathf.Clamp(value, (int)PlayFabLeaderboard.LowestCup(), (int)PlayFabLeaderboard.HighestCup());
				GameProgress.SetInt("cup_advance_cheat", value, GameProgress.Location.Local);
				CheatsUtility.ResetKey("cup_rank_cheat");
			}
		});
		CheatsUtility.Button(item11, "Reset", "重置", delegate()
		{
			CheatsUtility.ResetKey("cup_advance_cheat");
			CheatsUtility.ResetKey("cup_rank_cheat");
			GameProgress.SetInt("cake_race_current_cup", CakeRaceMenu.GetCupIndexFromPlayerLevel(), GameProgress.Location.Local);
		});
		CheatsUtility.Item item12 = this.Add("cakerace", "Cup rank", "奖杯排名", "Pretends to finish the cup at this rank", "假定以这个排名结束本档奖杯");
		item12.visible = (() => GameProgress.HasKey("cup_advance_cheat", GameProgress.Location.Local, null));
		item12.status = (() => (!GameProgress.HasKey("cup_rank_cheat", GameProgress.Location.Local, null)) ? CheatsUtility.T("Off", "未启用") : GameProgress.GetInt("cup_rank_cheat", 0, GameProgress.Location.Local, null).ToString());
		CheatsUtility.Button(item12, "Lower", "降低排名", delegate()
		{
			GameProgress.SetInt("cup_rank_cheat", CheatsUtility.NextCupRank(GameProgress.GetInt("cup_rank_cheat", 0, GameProgress.Location.Local, null)), GameProgress.Location.Local);
		});
		CheatsUtility.Item item13 = this.Add("cakerace", "Test leaderboard", "测试排行榜", "Fills the leaderboard with fake entries", "用假数据填充排行榜");
		item13.status = delegate()
		{
			int @int = GameProgress.GetInt("cheat_leaderboard_test", -1, GameProgress.Location.Local, null);
			return (@int >= 0) ? CheatsUtility.T(@int + " entries", @int + " 条") : CheatsUtility.T("Off", "未生成");
		};
		item13.controls.Add(new CheatsUtility.Control
		{
			en = "Generate",
			zh = "生成",
			visible = (() => GameProgress.GetInt("cheat_leaderboard_test", -1, GameProgress.Location.Local, null) < 0),
			action = delegate()
			{
				GameProgress.SetInt("cheat_leaderboard_test", 0, GameProgress.Location.Local);
			}
		});
		item13.controls.Add(new CheatsUtility.Control
		{
			en = "More",
			zh = "增加",
			visible = (() => GameProgress.GetInt("cheat_leaderboard_test", -1, GameProgress.Location.Local, null) >= 0),
			action = delegate()
			{
				GameProgress.SetInt("cheat_leaderboard_test", CheatsUtility.NextLeaderboardAmount(GameProgress.GetInt("cheat_leaderboard_test", -1, GameProgress.Location.Local, null)), GameProgress.Location.Local);
			}
		});
		item13.controls.Add(new CheatsUtility.Control
		{
			en = "Clear",
			zh = "清除",
			visible = (() => GameProgress.GetInt("cheat_leaderboard_test", -1, GameProgress.Location.Local, null) >= 0),
			action = delegate()
			{
				GameProgress.DeleteKey("cheat_leaderboard_test", GameProgress.Location.Local);
				GameProgress.DeleteKey("cheat_leaderboard_test_local_rank", GameProgress.Location.Local);
			}
		});
		CheatsUtility.Item item14 = this.Add("cakerace", "Your test leaderboard rank", "测试排行榜中的名次", null, null);
		item14.visible = (() => GameProgress.GetInt("cheat_leaderboard_test", -1, GameProgress.Location.Local, null) >= 0);
		item14.status = (() => (GameProgress.GetInt("cheat_leaderboard_test_local_rank", -1, GameProgress.Location.Local, null) + 1).ToString());
		CheatsUtility.Button(item14, "Next", "切换", delegate()
		{
			GameProgress.SetInt("cheat_leaderboard_test_local_rank", CheatsUtility.NextLeaderboardRank(GameProgress.GetInt("cheat_leaderboard_test_local_rank", -1, GameProgress.Location.Local, null)), GameProgress.Location.Local);
		});
		// Tutorials & popups
		CheatsUtility.Button(this.Add("intros", "Workshop tutorial", "工坊教程", null, null), "Show again", "重新显示", delegate()
		{
			GameProgress.DeleteKey("Workshop_Tutorial", GameProgress.Location.Local);
		});
		CheatsUtility.Button(this.Add("intros", "Snout coin intro", "猪鼻币介绍", null, null), "Show again", "重新显示", delegate()
		{
			GameProgress.SetInt("show_count_snout_intro", 0, GameProgress.Location.Local);
		});
		CheatsUtility.Button(this.Add("intros", "Alien crafting machine intro", "外星合成机介绍", null, null), "Show again", "重新显示", delegate()
		{
			CheatsUtility.ResetKey("AlienCraftingMachineShown");
		});
		CheatsUtility.Button(this.Add("intros", "Crate Craze sale popup", "Crate Craze 促销弹窗", null, null), "Show again", "重新显示", delegate()
		{
			CheatsUtility.SetLocalBool("CrateCrazeSale_shown", false);
		});
		CheatsUtility.Button(this.Add("intros", "Cake Race unlock", "蛋糕赛解锁动画", null, null), "Show again", "重新显示", delegate()
		{
			if (GameProgress.HasKey("CakeRaceUnlockShown", GameProgress.Location.Local, null))
			{
				CheatsUtility.SetLocalBool("CakeRaceUnlockShown", false);
			}
			if (GameProgress.HasKey("UnlockShown_CakeRaceButton", GameProgress.Location.Local, null))
			{
				CheatsUtility.SetLocalBool("UnlockShown_CakeRaceButton", false);
			}
		});
		// Performance & diagnostics
		CheatsUtility.Choice(this.Add("diagnostics", "Target frame rate", "目标帧率", "Application.targetFrameRate", "Application.targetFrameRate"), new string[] { "25", "60" }, delegate()
		{
			int targetFrameRate = Application.targetFrameRate;
			return (targetFrameRate == 25) ? 0 : ((targetFrameRate != 60) ? -1 : 1);
		}, delegate(int i)
		{
			Application.targetFrameRate = ((i != 0) ? 60 : 25);
		});
		CheatsUtility.Item item15 = this.Add("diagnostics", "Garbage collection", "垃圾回收", "Forces a full collection", "强制执行一次完整回收");
		item15.status = (() => string.Format("{0:0.0} MB", (double)GC.GetTotalMemory(false) / 1048576.0));
		CheatsUtility.Button(item15, "Collect", "回收", delegate()
		{
			GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced);
		});
		// Reset & destructive
		CheatsUtility.Danger(this.Add("danger", "Reset progress", "重置进度", "Deletes all game progress and user settings", "删除全部游戏进度和用户设置"), "Reset", "重置", delegate()
		{
			GameProgress.DeleteAll();
			GameProgress.InitializeGameProgressData();
			GameProgress.Save();
			UserSettings.DeleteAll();
			UserSettings.Save();
			if (Singleton<DailyChallenge>.IsInstantiated() && Singleton<DailyChallenge>.Instance.Initialized)
			{
				Singleton<DailyChallenge>.Instance.ForceNewChallenge();
			}
		});
		CheatsUtility.Danger(this.Add("danger", "Clear PlayerPrefs", "清空 PlayerPrefs", "Deletes everything stored in PlayerPrefs, including settings", "删除 PlayerPrefs 里的全部内容，包括设置"), "Clear", "清空", delegate()
		{
			PlayerPrefs.DeleteAll();
		});
		CheatsUtility.Danger(this.Add("danger", "Throw an exception", "抛出异常", "Throws a NullReferenceException, to test error reporting", "抛出 NullReferenceException，用来测试错误上报"), "Throw", "抛出", delegate()
		{
			string text = null;
			text.ToString();
		});
		// Legacy (mobile-era services)
		CheatsUtility.Button(this.Add("legacy", "Restore in-app purchases", "恢复内购", null, null), "Restore", "恢复", delegate()
		{
			Singleton<IapManager>.Instance.RestorePurchasedItems();
		});
		CheatsUtility.Button(this.Add("legacy", "Reset in-app purchases", "重置内购", "Takes effect on the next launch", "下次启动时生效"), "Reset", "重置", delegate()
		{
			CheatsUtility.SetLocalBool("ResetIAPs", true);
		});
		CheatsUtility.Toggle(this.Add("legacy", "Process purchases", "处理购买", null, null), () => CheatsUtility.LocalBool("Process_purchases", true), delegate(bool on)
		{
			CheatsUtility.SetLocalBool("Process_purchases", on);
		});
		CheatsUtility.Button(this.Add("legacy", "Unlock the iOS full version", "解锁 iOS 完整版", null, null), "Unlock", "解锁", delegate()
		{
			GameProgress.SetFullVersionUnlocked(true);
		});
		CheatsUtility.Button(this.Add("legacy", "Pretend to be installed as 1.8.0", "模拟 1.8.0 安装版本", "Takes effect after restarting the game", "重启游戏后生效"), "Apply", "应用", delegate()
		{
			GameProgress.SetString("InstallVersion", "1.8.0", GameProgress.Location.Local);
			GameProgress.DeleteKey("LastKnownVersion", GameProgress.Location.Local);
		});
		CheatsUtility.Item item16 = this.Add("legacy", "App update prompt", "应用更新提示", "Takes effect after restarting the game", "重启游戏后生效");
		CheatsUtility.Button(item16, "Forced", "强制更新", delegate()
		{
			GameProgress.SetInt(CheatsUtility.versionStatusCheat, 3, GameProgress.Location.Local);
		});
		CheatsUtility.Button(item16, "Optional", "可选更新", delegate()
		{
			GameProgress.SetInt(CheatsUtility.versionStatusCheat, 1, GameProgress.Location.Local);
		});
		CheatsUtility.Toggle(this.Add("legacy", "Fast notification schedule", "通知加速", "Schedules local notifications much sooner than in real time", "本地通知按加速后的时间表发出"), () => CheatsUtility.LocalBool("fast_notifications", false), delegate(bool on)
		{
			CheatsUtility.SetLocalBool("fast_notifications", on);
		});
		CheatsUtility.Item item17 = this.Add("legacy", "Last tapped notification", "最近点开的通知", null, null);
		item17.visible = (() => GameProgress.HasKey("notification_clicked", GameProgress.Location.Local, null));
		item17.status = (() => GameProgress.GetString("notification_clicked", "null", GameProgress.Location.Local, null));
		CheatsUtility.Item item18 = this.Add("legacy", "Force local game configuration", "强制使用本地游戏配置", "Read-only; set elsewhere, takes effect after a restart", "只读；在别处设置，重启后生效");
		item18.status = (() => CheatsUtility.OnOff(CheatsUtility.LocalBool("ForceLocalGameConfiguration", false)));
	}

	private void ForAllLevels(Action<Episode, int> action)
	{
		foreach (Episode episode in WPFMonoBehaviour.gameData.m_episodeLevels)
		{
			for (int i = 0; i < episode.LevelInfos.Count; i++)
			{
				action(episode, i);
			}
		}
	}

	private static void SetPlayerLevel(int level)
	{
		GameProgress.SetInt("player_level", level, GameProgress.Location.Local);
		GameProgress.SetInt("player_experience", 0, GameProgress.Location.Local);
		GameProgress.SetInt("player_pending_experience", -1, GameProgress.Location.Local);
	}

	// The same sequences the old buttons stepped through.
	private static int NextCupRank(int rank)
	{
		switch (rank)
		{
		case 3:
			return 5;
		case 5:
			return 10;
		case 10:
			return 50;
		case 50:
			return 100;
		case 100:
			return 250;
		case 250:
			return 500;
		case 1:
		case 2:
		case 500:
			return rank + 1;
		}
		return 1;
	}

	private static int NextLeaderboardAmount(int amount)
	{
		if (amount >= 0 && amount <= 4)
		{
			return amount + 1;
		}
		if (amount >= 500 && amount <= 502)
		{
			return amount + 1;
		}
		switch (amount)
		{
		case 5:
			return 8;
		case 8:
			return 10;
		case 10:
			return 25;
		case 25:
			return 50;
		case 50:
			return 75;
		case 75:
			return 100;
		case 100:
			return 175;
		case 175:
			return 250;
		case 250:
			return 425;
		case 425:
			return 500;
		}
		return 0;
	}

	private static int NextLeaderboardRank(int rank)
	{
		switch (rank + 1)
		{
		case 0:
			return 0;
		case 1:
			return 1;
		case 2:
			return 2;
		case 3:
			return 3;
		case 4:
			return 4;
		case 5:
			return 9;
		case 10:
			return 24;
		}
		switch (rank)
		{
		case 24:
			return 49;
		case 49:
			return 149;
		case 149:
			return 499;
		case 499:
			return 999;
		case 999:
			return 9999;
		case 9999:
			return 99999;
		case 99999:
			return -1;
		}
		return rank;
	}

	// --- look ------------------------------------------------------------------

	private static readonly Color Background = new Color32(15, 17, 21, byte.MaxValue);

	private static readonly Color Surface = new Color32(24, 27, 33, byte.MaxValue);

	private static readonly Color Card = new Color32(30, 34, 42, byte.MaxValue);

	private static readonly Color Line = new Color32(44, 50, 61, byte.MaxValue);

	private static readonly Color Text = new Color32(232, 234, 237, byte.MaxValue);

	private static readonly Color Muted = new Color32(150, 160, 174, byte.MaxValue);

	private static readonly Color Accent = new Color32(92, 156, byte.MaxValue, byte.MaxValue);

	private static readonly Color ButtonFace = new Color32(44, 51, 64, byte.MaxValue);

	private static readonly Color Red = new Color32(239, 83, 80, byte.MaxValue);

	private static readonly Color DangerFace = new Color32(74, 30, 34, byte.MaxValue);

	private UiTheme Theme()
	{
		return new UiTheme
		{
			font = RuntimeUi.PlainFont(RuntimeUi.CurrentLocale),
			text = CheatsUtility.Text,
			subtext = CheatsUtility.Muted,
			card = CheatsUtility.Card,
			cardRadius = 10f,
			accent = CheatsUtility.Accent,
			accentEdge = CheatsUtility.Accent,
			accentText = Color.white,
			track = new Color32(18, 21, 26, byte.MaxValue),
			trackText = CheatsUtility.Muted,
			knob = Color.white,
			controlHeight = 38f,
			titleSize = 16f,
			descriptionSize = 13f,
			controlTextSize = 14f,
			lip = 0f
		};
	}

	// --- building ----------------------------------------------------------------

	private void Build()
	{
		UiTheme uitheme = this.Theme();
		this.m_theme = uitheme;
		VisualElement rootVisualElement = this.m_document.rootVisualElement;
		rootVisualElement.Clear();
		this.m_root = new VisualElement();
		RuntimeUi.Fill(this.m_root);
		this.m_root.style.backgroundColor = CheatsUtility.Background;
		this.m_root.style.unityFontDefinition = uitheme.font;
		rootVisualElement.Add(this.m_root);
		this.m_root.Add(this.BuildHeader(uitheme));
		VisualElement visualElement = RuntimeUi.Box();
		visualElement.style.flexDirection = FlexDirection.Row;
		visualElement.style.flexGrow = 1f;
		visualElement.style.flexShrink = 1f;
		visualElement.style.flexBasis = 0f;
		this.m_root.Add(visualElement);
		this.m_nav = RuntimeUi.Scroller();
		this.m_nav.style.flexGrow = 0f;
		this.m_nav.style.flexBasis = StyleKeyword.Auto;
		this.m_nav.style.width = 210f;
		this.m_nav.style.borderRightWidth = 1f;
		this.m_nav.style.borderRightColor = CheatsUtility.Line;
		this.m_nav.contentContainer.style.paddingTop = 8f;
		visualElement.Add(this.m_nav);
		this.m_list = RuntimeUi.Scroller();
		this.m_list.contentContainer.style.paddingLeft = 16f;
		this.m_list.contentContainer.style.paddingRight = 26f;
		this.m_list.contentContainer.style.paddingBottom = 24f;
		visualElement.Add(this.m_list);
		RuntimeUi.AddScrollBar(this.m_list, new Color(1f, 1f, 1f, 0.06f), new Color(1f, 1f, 1f, 0.32f));
		this.m_sections.Clear();
		foreach (string[] array in CheatsUtility.Categories)
		{
			this.BuildSection(uitheme, array[0], CheatsUtility.T(array[1], array[2]));
		}
		this.m_empty = RuntimeUi.Text(CheatsUtility.T("Nothing matches.", "没有匹配的项目。"), 15f, CheatsUtility.Muted);
		this.m_empty.style.marginTop = 40f;
		this.m_empty.style.alignSelf = Align.Center;
		RuntimeUi.SetVisible(this.m_empty, false);
		this.m_list.Add(this.m_empty);
		this.m_toast = RuntimeUi.Text(string.Empty, 15f, Color.white);
		this.m_toast.style.position = Position.Absolute;
		this.m_toast.style.bottom = 24f;
		this.m_toast.style.alignSelf = Align.Center;
		this.m_toast.style.backgroundColor = (Color)new Color32(46, 125, 50, 240);
		RuntimeUi.Radius(this.m_toast, 18f);
		RuntimeUi.Padding(this.m_toast, 9f, 18f);
		this.m_toast.style.whiteSpace = WhiteSpace.NoWrap;
		RuntimeUi.SetVisible(this.m_toast, false);
		this.m_root.Add(this.m_toast);
		this.m_wide = true;
		this.Refresh();
	}

	private VisualElement BuildHeader(UiTheme theme)
	{
		VisualElement visualElement = RuntimeUi.Box();
		visualElement.style.flexDirection = FlexDirection.Row;
		visualElement.style.flexWrap = Wrap.Wrap;
		visualElement.style.alignItems = Align.Center;
		visualElement.style.backgroundColor = CheatsUtility.Surface;
		visualElement.style.borderBottomWidth = 1f;
		visualElement.style.borderBottomColor = CheatsUtility.Line;
		RuntimeUi.Padding(visualElement, 10f, 16f);
		visualElement.style.flexShrink = 0f;
		VisualElement visualElement2 = RuntimeUi.Box();
		visualElement2.style.marginRight = 16f;
		visualElement2.style.flexShrink = 0f;
		Label label = RuntimeUi.Text(CheatsUtility.T("Debug menu", "调试菜单"), 20f, CheatsUtility.Text);
		label.style.unityFontStyleAndWeight = FontStyle.Bold;
		visualElement2.Add(label);
		string text = string.Empty;
		if (Singleton<BuildCustomizationLoader>.IsInstantiated())
		{
			text = "v" + Singleton<BuildCustomizationLoader>.Instance.ApplicationVersion;
			string svnrevisionNumber = Singleton<BuildCustomizationLoader>.Instance.SVNRevisionNumber;
			if (!string.IsNullOrEmpty(svnrevisionNumber))
			{
				text = text + " (" + svnrevisionNumber + ")";
			}
		}
		visualElement2.Add(RuntimeUi.Text(text, 12f, CheatsUtility.Muted));
		visualElement.Add(visualElement2);
		this.m_search = new TextField();
		this.m_search.style.flexGrow = 1f;
		this.m_search.style.flexBasis = 200f;
		this.m_search.style.marginRight = 12f;
		this.m_search.style.marginTop = 4f;
		this.m_search.style.marginBottom = 4f;
		this.m_search.textSelection.cursorColor = CheatsUtility.Text;
		this.m_search.textSelection.selectionColor = new Color(0.36f, 0.61f, 1f, 0.4f);
		VisualElement visualElement3 = this.m_search.Q(null, TextField.inputUssClassName) ?? this.m_search;
		visualElement3.style.backgroundColor = CheatsUtility.Background;
		RuntimeUi.Border(visualElement3, 1f, CheatsUtility.Line);
		RuntimeUi.Radius(visualElement3, 8f);
		RuntimeUi.Padding(visualElement3, 0f, 12f);
		visualElement3.style.minHeight = theme.controlHeight;
		visualElement3.style.justifyContent = Justify.Center;
		visualElement3.style.color = CheatsUtility.Text;
		visualElement3.style.fontSize = 15f;
		// A grey hint instead of the built-in placeholder, whose colour needs a
		// style sheet.
		Label hint = RuntimeUi.Text(CheatsUtility.T("Search", "搜索"), 15f, CheatsUtility.Muted);
		hint.style.position = Position.Absolute;
		hint.style.left = 13f;
		hint.style.top = 0f;
		hint.style.bottom = 0f;
		hint.style.unityTextAlign = TextAnchor.MiddleLeft;
		visualElement3.Add(hint);
		RuntimeUi.TrackTextInput(this.m_search);
		this.m_search.RegisterValueChangedCallback(delegate(ChangeEvent<string> e)
		{
			RuntimeUi.SetVisible(hint, string.IsNullOrEmpty(e.newValue));
			this.m_query = ((e.newValue == null) ? string.Empty : e.newValue.Trim());
			this.Refresh();
			RuntimeUi.ScrollTo(this.m_list, 0f);
		});
		visualElement.Add(this.m_search);
		VisualElement visualElement4 = this.FlatButton(theme, CheatsUtility.T("Back to main menu", "返回主菜单"), CheatsUtility.ButtonFace, new Action(CheatsUtility.BackToMenu));
		visualElement4.style.flexShrink = 0f;
		visualElement.Add(visualElement4);
		return visualElement;
	}

	private VisualElement FlatButton(UiTheme theme, string text, Color face, Action onTap)
	{
		VisualElement visualElement = UiControls.Pill(theme, text, face, face, CheatsUtility.Text, onTap);
		RuntimeUi.Radius(visualElement, 8f);
		RuntimeUi.Padding(visualElement, 0f, 14f);
		visualElement.style.marginLeft = 6f;
		visualElement.style.marginTop = 3f;
		visualElement.style.marginBottom = 3f;
		return visualElement;
	}

	private sealed class Section
	{
		public string id;

		public VisualElement header;

		public VisualElement body;

		public VisualElement navItem;

		public List<CheatsUtility.Item> items = new List<CheatsUtility.Item>();
	}

	private void BuildSection(UiTheme theme, string id, string title)
	{
		CheatsUtility.Section section = new CheatsUtility.Section();
		section.id = id;
		bool collapsible = id == "legacy";
		section.header = RuntimeUi.Box();
		section.header.style.flexDirection = FlexDirection.Row;
		section.header.style.alignItems = Align.Center;
		section.header.style.marginTop = 18f;
		section.header.style.marginBottom = 8f;
		section.header.style.minHeight = 28f;
		Label label = RuntimeUi.Text(title, 14f, (id != "danger") ? CheatsUtility.Accent : CheatsUtility.Red);
		label.style.unityFontStyleAndWeight = FontStyle.Bold;
		label.style.flexGrow = 1f;
		section.header.Add(label);
		this.m_list.Add(section.header);
		section.body = RuntimeUi.Box();
		this.m_list.Add(section.body);
		foreach (CheatsUtility.Item item in this.m_items)
		{
			if (item.category == id)
			{
				section.items.Add(item);
				section.body.Add(this.BuildRow(theme, item));
			}
		}
		if (collapsible)
		{
			Label hint = RuntimeUi.Text(string.Empty, 13f, CheatsUtility.Muted);
			section.header.Add(hint);
			section.header.pickingMode = PickingMode.Position;
			Action sync = delegate()
			{
				hint.text = ((!this.m_legacyOpen) ? CheatsUtility.T("Show", "展开") : CheatsUtility.T("Hide", "收起"));
			};
			section.header.AddManipulator(new Clickable(delegate()
			{
				this.m_legacyOpen = !this.m_legacyOpen;
				sync();
				this.Refresh();
			}));
			sync();
		}
		section.navItem = RuntimeUi.Tappable(delegate()
		{
			if (collapsible && !this.m_legacyOpen)
			{
				this.m_legacyOpen = true;
				this.Refresh();
			}
			this.m_list.schedule.Execute((Action)delegate()
			{
				RuntimeUi.ScrollTo(this.m_list, this.m_list.scrollOffset.y + section.header.worldBound.y - this.m_list.contentViewport.worldBound.y);
			});
		});
		section.navItem.style.minHeight = 40f;
		section.navItem.style.justifyContent = Justify.Center;
		RuntimeUi.Padding(section.navItem, 0f, 16f);
		section.navItem.Add(RuntimeUi.Text(title, 14f, (id != "danger") ? CheatsUtility.Text : CheatsUtility.Red));
		UiControls.PressFeedback(section.navItem);
		this.m_nav.Add(section.navItem);
		this.m_sections.Add(section);
	}

	private VisualElement BuildRow(UiTheme theme, CheatsUtility.Item item)
	{
		VisualElement visualElement = RuntimeUi.Box();
		visualElement.style.flexDirection = FlexDirection.Row;
		visualElement.style.flexWrap = Wrap.Wrap;
		visualElement.style.alignItems = Align.Center;
		visualElement.style.backgroundColor = CheatsUtility.Card;
		RuntimeUi.Radius(visualElement, 10f);
		RuntimeUi.Padding(visualElement, 8f, 14f);
		visualElement.style.marginBottom = 6f;
		visualElement.style.minHeight = 56f;
		visualElement.style.flexShrink = 0f;
		VisualElement visualElement2 = RuntimeUi.Box();
		visualElement2.style.flexGrow = 1f;
		visualElement2.style.flexShrink = 1f;
		visualElement2.style.flexBasis = 220f;
		visualElement2.style.marginRight = 12f;
		VisualElement visualElement3 = RuntimeUi.Box();
		visualElement3.style.flexDirection = FlexDirection.Row;
		visualElement3.style.flexWrap = Wrap.Wrap;
		visualElement3.style.alignItems = Align.Center;
		visualElement3.Add(RuntimeUi.Text(CheatsUtility.T(item.en, item.zh), theme.titleSize, CheatsUtility.Text));
		if (item.status != null)
		{
			item.statusLabel = RuntimeUi.Text(string.Empty, 13f, CheatsUtility.Accent);
			item.statusLabel.style.marginLeft = 10f;
			item.statusLabel.style.backgroundColor = new Color(0.36f, 0.61f, 1f, 0.12f);
			RuntimeUi.Radius(item.statusLabel, 6f);
			RuntimeUi.Padding(item.statusLabel, 2f, 8f);
			visualElement3.Add(item.statusLabel);
		}
		visualElement2.Add(visualElement3);
		string text = CheatsUtility.T(item.descEn, item.descZh);
		if (!string.IsNullOrEmpty(text))
		{
			Label label = RuntimeUi.Text(text, theme.descriptionSize, CheatsUtility.Muted);
			label.style.marginTop = 3f;
			visualElement2.Add(label);
		}
		visualElement.Add(visualElement2);
		VisualElement visualElement4 = RuntimeUi.Box();
		visualElement4.style.flexDirection = FlexDirection.Row;
		visualElement4.style.flexWrap = Wrap.Wrap;
		visualElement4.style.alignItems = Align.Center;
		visualElement4.style.flexShrink = 0f;
		foreach (CheatsUtility.Control control in item.controls)
		{
			visualElement4.Add(this.BuildControl(theme, item, control));
		}
		visualElement.Add(visualElement4);
		item.row = visualElement;
		return visualElement;
	}

	private VisualElement BuildControl(UiTheme theme, CheatsUtility.Item item, CheatsUtility.Control control)
	{
		string label = CheatsUtility.T(item.en, item.zh);
		if (control.isOn != null)
		{
			UiControls.Switch toggle = null;
			toggle = new UiControls.Switch(theme, control.isOn(), delegate(bool on)
			{
				this.Run(label + ": " + CheatsUtility.OnOff(on), delegate
				{
					control.setOn(on);
				});
			});
			toggle.style.marginLeft = 6f;
			item.refreshers.Add(delegate()
			{
				toggle.Set(control.isOn());
			});
			return toggle;
		}
		if (control.choices != null)
		{
			UiControls.Segmented segmented = null;
			segmented = new UiControls.Segmented(theme, control.choices, control.selected(), delegate(int i)
			{
				this.Run(label + ": " + control.choices[i], delegate
				{
					control.select(i);
				});
			});
			segmented.style.marginLeft = 6f;
			item.refreshers.Add(delegate()
			{
				segmented.Set(control.selected());
			});
			return segmented;
		}
		string text = CheatsUtility.T(control.en, control.zh);
		VisualElement button = null;
		bool armed = false;
		button = this.FlatButton(theme, text, (!control.danger) ? CheatsUtility.ButtonFace : CheatsUtility.DangerFace, delegate()
		{
			if (control.danger && !armed)
			{
				// First tap arms the button; a second tap within 3 s runs it.
				armed = true;
				UiControls.SetPillText(button, CheatsUtility.T("Tap again to confirm", "再点一次确认"));
				button.style.backgroundColor = CheatsUtility.Red;
				button.schedule.Execute((Action)delegate()
				{
					armed = false;
					UiControls.SetPillText(button, text);
					button.style.backgroundColor = CheatsUtility.DangerFace;
				}).ExecuteLater(3000L);
				return;
			}
			armed = false;
			UiControls.SetPillText(button, text);
			if (control.danger)
			{
				button.style.backgroundColor = CheatsUtility.DangerFace;
			}
			this.Run(label + (string.IsNullOrEmpty(text) ? string.Empty : (" · " + text)), control.action);
		});
		if (control.danger)
		{
			button.Q<Label>("text").style.color = (Color)new Color32(byte.MaxValue, 180, 178, byte.MaxValue);
		}
		if (control.visible != null)
		{
			item.refreshers.Add(delegate()
			{
				RuntimeUi.SetVisible(button, control.visible());
			});
		}
		return button;
	}

	// Runs an action, then shows what happened and refreshes every value.
	private void Run(string what, Action action)
	{
		try
		{
			action();
			this.Toast(CheatsUtility.T("Done: ", "已完成：") + what, new Color32(46, 125, 50, 240));
		}
		catch (Exception ex)
		{
			this.Toast(CheatsUtility.T("Failed: ", "失败：") + ex.GetType().Name, new Color32(198, 40, 40, 240));
			this.Refresh();
			throw;
		}
		this.Refresh();
	}

	private void Toast(string text, Color color)
	{
		this.m_toast.text = text;
		this.m_toast.style.backgroundColor = color;
		RuntimeUi.SetVisible(this.m_toast, true);
		this.m_toastSerial++;
		int serial = this.m_toastSerial;
		this.m_toast.schedule.Execute((Action)delegate()
		{
			if (serial == this.m_toastSerial)
			{
				RuntimeUi.SetVisible(this.m_toast, false);
			}
		}).ExecuteLater(1800L);
	}

	// Applies the search, the legacy group's state and every entry's value.
	private void Refresh()
	{
		bool flag = !string.IsNullOrEmpty(this.m_query);
		int num = 0;
		foreach (CheatsUtility.Section section in this.m_sections)
		{
			bool flag2 = section.id != "legacy" || this.m_legacyOpen || flag;
			int num2 = 0;
			foreach (CheatsUtility.Item item in section.items)
			{
				bool flag3 = CheatsUtility.Safe(item.visible, true) && (!flag || this.Matches(item));
				RuntimeUi.SetVisible(item.row, flag3 && flag2);
				if (flag3)
				{
					num2++;
					if (item.statusLabel != null)
					{
						item.statusLabel.text = CheatsUtility.SafeText(item.status);
					}
					foreach (Action action in item.refreshers)
					{
						try
						{
							action();
						}
						catch (Exception)
						{
						}
					}
				}
			}
			RuntimeUi.SetVisible(section.header, num2 > 0);
			RuntimeUi.SetVisible(section.body, num2 > 0 && flag2);
			RuntimeUi.SetVisible(section.navItem, num2 > 0);
			num += num2;
		}
		RuntimeUi.SetVisible(this.m_empty, num == 0);
	}

	private bool Matches(CheatsUtility.Item item)
	{
		string[] array = new string[] { item.en, item.zh, item.descEn, item.descZh };
		foreach (string text in array)
		{
			if (text != null && text.IndexOf(this.m_query, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
		}
		foreach (CheatsUtility.Control control in item.controls)
		{
			if ((control.en != null && control.en.IndexOf(this.m_query, StringComparison.OrdinalIgnoreCase) >= 0) || (control.zh != null && control.zh.IndexOf(this.m_query, StringComparison.OrdinalIgnoreCase) >= 0))
			{
				return true;
			}
		}
		return false;
	}

	private static bool Safe(Func<bool> f, bool fallback)
	{
		if (f == null)
		{
			return fallback;
		}
		try
		{
			return f();
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static string SafeText(Func<string> f)
	{
		try
		{
			return f();
		}
		catch (Exception)
		{
			return "-";
		}
	}

	private void UnlockParts(BasePart.PartTier tier)
	{
		this.UnlockParts(tier, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable | CustomizationManager.PartFlags.Rewardable);
	}

	private void UnlockParts(BasePart.PartTier tier, CustomizationManager.PartFlags flags)
	{
		List<BasePart> allTierParts = CustomizationManager.GetAllTierParts(tier, flags);
		if (allTierParts == null)
		{
			return;
		}
		for (int i = 0; i < allTierParts.Count; i++)
		{
			CustomizationManager.UnlockPart(allTierParts[i], "Cheat");
		}
	}

	private void SetStarsCompletion(EpisodeLevelInfo level, int starCount)
	{
		int num = Mathf.Clamp(starCount, 0, 3);
		GameProgress.SetInt(level.sceneName + "_stars", num, GameProgress.Location.Local);
		GameProgress.SetLevelCompleted(level.sceneName);
		for (int i = 0; i < num; i++)
		{
			GameProgress.SetChallengeCompleted(level.sceneName, i, true, true);
		}
	}

	[SerializeField]
	private TextMesh textMesh;

	public static string versionStatusCheat = "cheatMimicOlderVersion";

	private readonly List<CheatsUtility.Item> m_items = new List<CheatsUtility.Item>();

	private readonly List<CheatsUtility.Section> m_sections = new List<CheatsUtility.Section>();

	private UIDocument m_document;

	private UiTheme m_theme;

	private VisualElement m_root;

	private ScrollView m_nav;

	private ScrollView m_list;

	private TextField m_search;

	private Label m_empty;

	private Label m_toast;

	private string m_query = string.Empty;

	private bool m_legacyOpen;

	private bool m_wide;

	private int m_toastSerial;
}
