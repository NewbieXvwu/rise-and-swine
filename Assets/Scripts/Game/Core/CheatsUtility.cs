using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Levels;
using RiseAndSwine.Localization;
using RiseAndSwine.Menus;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace RiseAndSwine.Core
{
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
			if (textMesh != null)
			{
				textMesh.gameObject.SetActive(false);
			}
			m_document = RuntimeUi.CreateDocument(gameObject, 800);
			DefineItems();
			Build();
		}

		private void Update()
		{
			if (m_document == null)
			{
				return;
			}
			float pointScale = RuntimeUi.PointScale(360f, 300f);
			if (m_document.panelSettings.scale != pointScale)
			{
				m_document.panelSettings.scale = pointScale;
			}
			if (m_root != null)
			{
				Vector4 safeInsets = RuntimeUi.SafeInsets(pointScale);
				m_root.style.paddingLeft = safeInsets.x;
				m_root.style.paddingTop = safeInsets.y;
				m_root.style.paddingRight = safeInsets.z;
				m_root.style.paddingBottom = safeInsets.w;
				bool wide = m_root.layout.width >= 720f;
				if (wide != m_wide)
				{
					m_wide = wide;
					RuntimeUi.SetVisible(m_nav, wide);
				}
			}
			if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
			{
				if (!string.IsNullOrEmpty(m_query))
				{
					m_search.value = string.Empty;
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

			public Func<bool> Enabled;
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
			CheatsUtility.Item newItem = new CheatsUtility.Item
			{
				category = category,
				en = en,
				zh = zh,
				descEn = descEn,
				descZh = descZh
			};
			m_items.Add(newItem);
			return newItem;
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

		private static CheatsUtility.Item Danger(CheatsUtility.Item item, string en, string zh, Action action, Func<bool> enabled = null)
		{
			item.controls.Add(new CheatsUtility.Control
			{
				en = en,
				zh = zh,
				action = action,
				danger = true,
				Enabled = enabled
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

		private static bool LocalBool([SaveKey] string key, bool fallback)
		{
			return GameProgress.GetBool(key, fallback, GameProgress.Location.Local, null);
		}

		private static void SetLocalBool([SaveKey] string key, bool value)
		{
			GameProgress.SetBool(key, value, GameProgress.Location.Local);
		}

		private static void ResetKey([SaveKey] string key)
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
			m_items.Clear();
			// Progress & levels
			CheatsUtility.Toggle(Add("progress", "Unlock all levels", "解锁全部关卡", "Every level of every episode can be played", "所有章节的所有关卡都可以直接进入"), () => CheatsUtility.LocalBool(ProgressKeys.UnlockAllLevels, false), delegate (bool on)
			{
				CheatsUtility.SetLocalBool(ProgressKeys.UnlockAllLevels, on);
			});
			CheatsUtility.Toggle(Add("progress", "Unlock all free levels", "解锁全部免费关卡", null, null), () => CheatsUtility.LocalBool(ProgressKeys.UnlockAllFreeLevels, false), delegate (bool on)
			{
				CheatsUtility.SetLocalBool(ProgressKeys.UnlockAllFreeLevels, on);
			});
			CheatsUtility.Item starItem = Add("progress", "Level stars", "关卡星数", "Marks episode levels as completed with that many stars", "把章节关卡标记为已完成，并给出对应星数");
			CheatsUtility.Button(starItem, "1 star on all", "全部 1 星", delegate ()
			{
				ForAllLevels(delegate (Episode episode, int i)
				{
					SetStarsCompletion(episode.LevelInfos[i], 1);
				});
			});
			CheatsUtility.Button(starItem, "3 stars on all but one", "除一关外 3 星", delegate ()
			{
				foreach (Episode episode in WPFMonoBehaviour.gameData.m_episodeLevels)
				{
					int skipLevelIndex = UnityEngine.Random.Range(0, episode.LevelInfos.Count - 3);
					for (int levelIndex = 0; levelIndex < episode.LevelInfos.Count - 2; levelIndex++)
					{
						if (levelIndex != skipLevelIndex)
						{
							SetStarsCompletion(episode.LevelInfos[levelIndex], 3);
						}
					}
				}
			});
			CheatsUtility.Button(starItem, "3 stars on all", "全部 3 星", delegate ()
			{
				ForAllLevels(delegate (Episode episode, int i)
				{
					SetStarsCompletion(episode.LevelInfos[i], 3);
				});
			});
			CheatsUtility.Item playerLevelItem = Add("progress", "Player level", "玩家等级", null, null);
			playerLevelItem.status = (() => GameProgress.GetInt(ProgressKeys.PlayerLevel, 1, GameProgress.Location.Local, null).ToString());
			CheatsUtility.Button(playerLevelItem, "Reset to 1", "重置为 1", delegate ()
			{
				CheatsUtility.SetPlayerLevel(1);
			});
			CheatsUtility.Button(playerLevelItem, "Set to 5", "设为 5", delegate ()
			{
				CheatsUtility.SetPlayerLevel(5);
			});
			CheatsUtility.Toggle(Add("progress", "Basic mechanic", "基础机械师", "The mechanic stays available without buying it", "机械师（自动搭建）常驻可用，无需购买"), () => CheatsUtility.LocalBool(ProgressKeys.PermanentBlueprint, false), delegate (bool on)
			{
				CheatsUtility.SetLocalBool(ProgressKeys.PermanentBlueprint, on);
			});
			// Items & currency
			CheatsUtility.Item snoutCoinItem = Add("items", "Snout coins", "猪鼻币", null, null);
			snoutCoinItem.status = (() => GameProgress.SnoutCoinCount().ToString());
			CheatsUtility.Button(snoutCoinItem, "+1000", "+1000", delegate ()
			{
				GameProgress.AddSnoutCoins(1000);
			});
			CheatsUtility.Item scrapItem = Add("items", "Scrap", "废料", null, null);
			scrapItem.status = (() => GameProgress.ScrapCount().ToString());
			CheatsUtility.Button(scrapItem, "+100", "+100", delegate ()
			{
				GameProgress.AddScrap(100);
			});
			CheatsUtility.Item blueprintItem = Add("items", "Autobuilds", "自动搭建", null, null);
			blueprintItem.status = (() => GameProgress.BluePrintCount().ToString());
			CheatsUtility.Button(blueprintItem, "+10", "+10", delegate ()
			{
				GameProgress.AddBluePrints(10);
			});
			CheatsUtility.Item lootCrateItem = Add("items", "Loot crates", "宝箱", "Adds one crate of that kind", "添加一个对应的宝箱");
			CheatsUtility.Button(lootCrateItem, "Wooden", "木箱", delegate ()
			{
				GameProgress.AddLootcrate(LootCrateType.Wood, 1);
			});
			CheatsUtility.Button(lootCrateItem, "Metal", "铁箱", delegate ()
			{
				GameProgress.AddLootcrate(LootCrateType.Metal, 1);
			});
			CheatsUtility.Button(lootCrateItem, "Golden", "金箱", delegate ()
			{
				GameProgress.AddLootcrate(LootCrateType.Gold, 1);
			});
			CheatsUtility.Item powerUpItem = Add("items", "Power-ups", "道具", "Super glue, magnet, turbo charge and night vision", "超级胶水、超级磁铁、涡轮增压和夜视镜");
			powerUpItem.status = (() => string.Format("{0} / {1} / {2} / {3}", new object[]
			{
				GameProgress.SuperGlueCount(),
				GameProgress.SuperMagnetCount(),
				GameProgress.TurboChargeCount(),
				GameProgress.NightVisionCount()
			}));
			CheatsUtility.Button(powerUpItem, "+10 each", "各 +10", delegate ()
			{
				GameProgress.AddSuperGlue(10);
				GameProgress.AddSuperMagnet(10);
				GameProgress.AddTurboCharge(10);
				GameProgress.AddNightVision(10);
			});
			CheatsUtility.Button(Add("items", "Desserts", "甜点", "Adds a random handful of desserts", "随机添加若干甜点"), "Add some", "添加", delegate ()
			{
				int dessertCount = WPFMonoBehaviour.gameData.m_desserts.Count;
				int dessertAmount = UnityEngine.Random.Range(1, dessertCount);
				for (int dessertIndex = 0; dessertIndex < dessertAmount; dessertIndex++)
				{
					GameProgress.AddDesserts(WPFMonoBehaviour.gameData.m_desserts[UnityEngine.Random.Range(0, dessertCount)].name, UnityEngine.Random.Range(1, 6));
				}
			});
			CheatsUtility.Item rewardTimerItem = Add("items", "Reward timer", "奖励计时", "Reward time / reset time of the daily reward", "每日奖励的领取间隔 / 重置间隔");
			rewardTimerItem.visible = (() => Singleton<RewardSystem>.IsInstantiated());
			rewardTimerItem.status = delegate ()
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
			CheatsUtility.Button(rewardTimerItem, "Next", "切换", delegate ()
			{
				Singleton<RewardSystem>.Instance.ChangeTimerMode();
			});
			// Parts & customization
			CheatsUtility.Button(Add("parts", "Unlock all custom parts", "解锁全部自定义零件", null, null), "Unlock", "解锁", delegate ()
			{
				UnlockParts(BasePart.PartTier.Common);
				UnlockParts(BasePart.PartTier.Rare);
				UnlockParts(BasePart.PartTier.Epic);
				UnlockParts(BasePart.PartTier.Legendary);
			});
			CheatsUtility.Item tierItem = Add("parts", "Unlock parts by tier", "按稀有度解锁零件", null, null);
			CheatsUtility.Button(tierItem, "Common", "普通", delegate ()
			{
				UnlockParts(BasePart.PartTier.Common);
			});
			CheatsUtility.Button(tierItem, "Rare", "稀有", delegate ()
			{
				UnlockParts(BasePart.PartTier.Rare);
			});
			CheatsUtility.Button(tierItem, "Epic", "史诗", delegate ()
			{
				UnlockParts(BasePart.PartTier.Epic);
			});
			CheatsUtility.Button(tierItem, "Legendary", "传说", delegate ()
			{
				UnlockParts(BasePart.PartTier.Legendary);
			});
			CheatsUtility.Button(Add("parts", "Unlock all craftable items", "解锁全部可合成物品", null, null), "Unlock", "解锁", delegate ()
			{
				CustomizationManager.PartFlags flags = CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable;
				UnlockParts(BasePart.PartTier.Common, flags);
				UnlockParts(BasePart.PartTier.Rare, flags);
				UnlockParts(BasePart.PartTier.Epic, flags);
				UnlockParts(BasePart.PartTier.Legendary, flags);
			});
			CheatsUtility.Button(Add("parts", "All customizations but one", "除一件外的全部定制", "Leaves one per tier locked, to test unlocking the last one", "每个稀有度留一件不解锁，用来测试最后一件的解锁流程"), "Unlock", "解锁", delegate ()
			{
				for (int tier = 1; tier < 4; tier++)
				{
					List<BasePart> tierParts = CustomizationManager.GetAllTierParts((BasePart.PartTier)tier, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable | CustomizationManager.PartFlags.Rewardable);
					for (int partIndex = 0; partIndex < tierParts.Count - 1; partIndex++)
					{
						CustomizationManager.UnlockPart(tierParts[partIndex], "Cheat");
					}
				}
			});
			// Sandbox
			CheatsUtility.Button(Add("sandbox", "Unlock all sandboxes", "解锁全部沙盒", "Except Field of Dreams and Little Pig Adventure", "不含 Field of Dreams 和 Little Pig Adventure"), "Unlock", "解锁", delegate ()
			{
				GameProgress.UnlockButton("EpisodeButtonSandbox");
				foreach (SandboxLevels.LevelData sandboxLevel in WPFMonoBehaviour.gameData.m_sandboxLevels.Levels)
				{
					if (sandboxLevel.m_identifier != "S-F" && sandboxLevel.m_identifier != "S-M")
					{
						GameProgress.SetSandboxUnlocked(sandboxLevel.m_identifier, true);
					}
				}
			});
			CheatsUtility.Item specialSandboxItem = Add("sandbox", "Special sandboxes", "特殊沙盒", null, null);
			CheatsUtility.Button(specialSandboxItem, "Field of Dreams", "Field of Dreams", delegate ()
			{
				GameProgress.SetSandboxUnlocked("S-F", true);
			});
			CheatsUtility.Button(specialSandboxItem, "Little Pig Adventure", "Little Pig Adventure", delegate ()
			{
				GameProgress.SetSandboxUnlocked("S-M", true);
			});
			CheatsUtility.Button(Add("sandbox", "All star boxes", "全部星星箱", "Collects every star box in every sandbox", "收集所有沙盒里的全部星星箱"), "Collect", "收集", delegate ()
			{
				foreach (SandboxLevels.LevelData sandboxLevel in WPFMonoBehaviour.gameData.m_sandboxLevels.Levels)
				{
					for (int starBoxIndex = 0; starBoxIndex < sandboxLevel.m_starBoxCount; starBoxIndex++)
					{
						GameProgress.AddSandboxStar(sandboxLevel.SceneName, ((starBoxIndex >= 10) ? "StarBox" : "StarBox0") + starBoxIndex, false);
					}
				}
			});
			CheatsUtility.Button(Add("sandbox", "Unlimited sandbox parts", "无限沙盒零件", "Tops every part up to 99", "把每种零件补到 99 个"), "Fill", "补满", delegate ()
			{
				foreach (object partTypeValue in Enum.GetValues(typeof(BasePart.PartType)))
				{
					BasePart.PartType partType = (BasePart.PartType)partTypeValue;
					if (partType != BasePart.PartType.Unknown && partType != BasePart.PartType.ObsoleteWheel && partType != BasePart.PartType.JetEngine)
					{
						GameProgress.AddSandboxParts(partType, 99 - GameProgress.GetSandboxPartCount(partType), false);
					}
				}
			});
			// Cake Race
			CheatsUtility.Choice(Add("cakerace", "Game mode", "游戏模式", null, null), new string[]
			{
				CheatsUtility.T("Normal", "普通"),
				CheatsUtility.T("Cake Race preview", "蛋糕赛预览")
			}, () => Mathf.Clamp(UserSettings.GetInt(SettingsKeys.GameMode, 0), 0, 1), delegate (int i)
			{
				if (i == 0)
				{
					UserSettings.DeleteKey(SettingsKeys.GameMode);
				}
				else
				{
					UserSettings.SetInt(SettingsKeys.GameMode, i);
				}
			});
			CheatsUtility.Button(Add("cakerace", "Race levels", "竞速关卡", "Unlocks and 3-stars every race level but the last", "解锁除最后一关外的全部竞速关卡并给 3 星"), "Unlock", "解锁", delegate ()
			{
				List<RaceLevels.LevelData> raceLevels = WPFMonoBehaviour.gameData.m_raceLevels.Levels;
				for (int raceLevelIndex = 0; raceLevelIndex < raceLevels.Count - 1; raceLevelIndex++)
				{
					GameProgress.SetInt(ProgressKeys.LevelStars(raceLevels[raceLevelIndex].m_identifier), 3, GameProgress.Location.Local);
					GameProgress.SetBestTime(raceLevels[raceLevelIndex].SceneName, 10f);
					GameProgress.SetRaceLevelUnlocked(raceLevels[raceLevelIndex].m_identifier, true);
				}
			});
			CheatsUtility.Button(Add("cakerace", "Skip the Cake Race tutorial", "跳过蛋糕赛教程", null, null), "Skip", "跳过", delegate ()
			{
				if (GameProgress.GetInt(ProgressKeys.CakeRaceTotalWins, 0, GameProgress.Location.Local, null) < 7)
				{
					GameProgress.SetInt(ProgressKeys.CakeRaceTotalWins, 7, GameProgress.Location.Local);
				}
			});
			CheatsUtility.Item cupItem = Add("cakerace", "Cup", "奖杯", "Advancing sets the cup used at the next Cake Race", "提升后，下一场蛋糕赛使用新的奖杯档位");
			cupItem.status = delegate ()
			{
				string cupName = CakeRaceMenu.GetCurrentLeaderboardCup().ToString();
				if (GameProgress.HasKey(ProgressKeys.CupAdvanceCheat, GameProgress.Location.Local, null))
				{
					cupName = cupName + " → " + ((PlayFabLeaderboard.Leaderboard)GameProgress.GetInt(ProgressKeys.CupAdvanceCheat, 1, GameProgress.Location.Local, null)).ToString();
				}
				return cupName;
			};
			cupItem.controls.Add(new CheatsUtility.Control
			{
				en = "Advance",
				zh = "升到下一档",
				visible = (() => !GameProgress.HasKey(ProgressKeys.CupAdvanceCheat, GameProgress.Location.Local, null)),
				action = delegate ()
				{
					int nextCup = (int)(1 + CakeRaceMenu.GetCurrentLeaderboardCup());
					nextCup = Mathf.Clamp(nextCup, (int)PlayFabLeaderboard.LowestCup(), (int)PlayFabLeaderboard.HighestCup());
					GameProgress.SetInt(ProgressKeys.CupAdvanceCheat, nextCup, GameProgress.Location.Local);
					CheatsUtility.ResetKey(ProgressKeys.CupRankCheat);
				}
			});
			CheatsUtility.Button(cupItem, "Reset", "重置", delegate ()
			{
				CheatsUtility.ResetKey(ProgressKeys.CupAdvanceCheat);
				CheatsUtility.ResetKey(ProgressKeys.CupRankCheat);
				GameProgress.SetInt(ProgressKeys.CakeRaceCurrentCup, CakeRaceMenu.GetCupIndexFromPlayerLevel(), GameProgress.Location.Local);
			});
			CheatsUtility.Item cupRankItem = Add("cakerace", "Cup rank", "奖杯排名", "Pretends to finish the cup at this rank", "假定以这个排名结束本档奖杯");
			cupRankItem.visible = (() => GameProgress.HasKey(ProgressKeys.CupAdvanceCheat, GameProgress.Location.Local, null));
			cupRankItem.status = (() => (!GameProgress.HasKey(ProgressKeys.CupRankCheat, GameProgress.Location.Local, null)) ? CheatsUtility.T("Off", "未启用") : GameProgress.GetInt(ProgressKeys.CupRankCheat, 0, GameProgress.Location.Local, null).ToString());
			CheatsUtility.Button(cupRankItem, "Lower", "降低排名", delegate ()
			{
				GameProgress.SetInt(ProgressKeys.CupRankCheat, CheatsUtility.NextCupRank(GameProgress.GetInt(ProgressKeys.CupRankCheat, 0, GameProgress.Location.Local, null)), GameProgress.Location.Local);
			});
			CheatsUtility.Item leaderboardItem = Add("cakerace", "Test leaderboard", "测试排行榜", "Fills the leaderboard with fake entries", "用假数据填充排行榜");
			leaderboardItem.status = delegate ()
			{
				int entryCount = GameProgress.GetInt(ProgressKeys.LeaderboardTestCheat, -1, GameProgress.Location.Local, null);
				return (entryCount >= 0) ? CheatsUtility.T(entryCount + " entries", entryCount + " 条") : CheatsUtility.T("Off", "未生成");
			};
			leaderboardItem.controls.Add(new CheatsUtility.Control
			{
				en = "Generate",
				zh = "生成",
				visible = (() => GameProgress.GetInt(ProgressKeys.LeaderboardTestCheat, -1, GameProgress.Location.Local, null) < 0),
				action = delegate ()
				{
					GameProgress.SetInt(ProgressKeys.LeaderboardTestCheat, 0, GameProgress.Location.Local);
				}
			});
			leaderboardItem.controls.Add(new CheatsUtility.Control
			{
				en = "More",
				zh = "增加",
				visible = (() => GameProgress.GetInt(ProgressKeys.LeaderboardTestCheat, -1, GameProgress.Location.Local, null) >= 0),
				action = delegate ()
				{
					GameProgress.SetInt(ProgressKeys.LeaderboardTestCheat, CheatsUtility.NextLeaderboardAmount(GameProgress.GetInt(ProgressKeys.LeaderboardTestCheat, -1, GameProgress.Location.Local, null)), GameProgress.Location.Local);
				}
			});
			leaderboardItem.controls.Add(new CheatsUtility.Control
			{
				en = "Clear",
				zh = "清除",
				visible = (() => GameProgress.GetInt(ProgressKeys.LeaderboardTestCheat, -1, GameProgress.Location.Local, null) >= 0),
				action = delegate ()
				{
					GameProgress.DeleteKey(ProgressKeys.LeaderboardTestCheat, GameProgress.Location.Local);
					GameProgress.DeleteKey(ProgressKeys.LeaderboardTestLocalRankCheat, GameProgress.Location.Local);
				}
			});
			CheatsUtility.Item leaderboardRankItem = Add("cakerace", "Your test leaderboard rank", "测试排行榜中的名次", null, null);
			leaderboardRankItem.visible = (() => GameProgress.GetInt(ProgressKeys.LeaderboardTestCheat, -1, GameProgress.Location.Local, null) >= 0);
			leaderboardRankItem.status = (() => (GameProgress.GetInt(ProgressKeys.LeaderboardTestLocalRankCheat, -1, GameProgress.Location.Local, null) + 1).ToString());
			CheatsUtility.Button(leaderboardRankItem, "Next", "切换", delegate ()
			{
				GameProgress.SetInt(ProgressKeys.LeaderboardTestLocalRankCheat, CheatsUtility.NextLeaderboardRank(GameProgress.GetInt(ProgressKeys.LeaderboardTestLocalRankCheat, -1, GameProgress.Location.Local, null)), GameProgress.Location.Local);
			});
			// Tutorials & popups
			CheatsUtility.Button(Add("intros", "Workshop tutorial", "工坊教程", null, null), "Show again", "重新显示", delegate ()
			{
				GameProgress.DeleteKey(ProgressKeys.WorkshopTutorial, GameProgress.Location.Local);
			});
			CheatsUtility.Button(Add("intros", "Snout coin intro", "猪鼻币介绍", null, null), "Show again", "重新显示", delegate ()
			{
				GameProgress.SetInt(ProgressKeys.SnoutCoinIntroShowCount, 0, GameProgress.Location.Local);
			});
			CheatsUtility.Button(Add("intros", "Alien crafting machine intro", "外星合成机介绍", null, null), "Show again", "重新显示", delegate ()
			{
				CheatsUtility.ResetKey(ProgressKeys.AlienCraftingMachineShown);
			});
			CheatsUtility.Button(Add("intros", "Crate Craze sale popup", "Crate Craze 促销弹窗", null, null), "Show again", "重新显示", delegate ()
			{
				CheatsUtility.SetLocalBool(ProgressKeys.CrateCrazeSaleShown, false);
			});
			CheatsUtility.Button(Add("intros", "Cake Race unlock", "蛋糕赛解锁动画", null, null), "Show again", "重新显示", delegate ()
			{
				if (GameProgress.HasKey(ProgressKeys.CakeRaceUnlockShown, GameProgress.Location.Local, null))
				{
					CheatsUtility.SetLocalBool(ProgressKeys.CakeRaceUnlockShown, false);
				}
				if (GameProgress.HasKey(ProgressKeys.CakeRaceButtonUnlockShown, GameProgress.Location.Local, null))
				{
					CheatsUtility.SetLocalBool(ProgressKeys.CakeRaceButtonUnlockShown, false);
				}
			});
			// Performance & diagnostics
			CheatsUtility.Choice(Add("diagnostics", "Target frame rate", "目标帧率", "Application.targetFrameRate", "Application.targetFrameRate"), new string[] { "25", "60" }, delegate ()
			{
				int targetFrameRate = Application.targetFrameRate;
				return (targetFrameRate == 25) ? 0 : ((targetFrameRate != 60) ? -1 : 1);
			}, delegate (int i)
			{
				Application.targetFrameRate = ((i != 0) ? 60 : 25);
			});
			CheatsUtility.Item gcItem = Add("diagnostics", "Garbage collection", "垃圾回收", "Forces a full collection", "强制执行一次完整回收");
			gcItem.status = (() => string.Format("{0:0.0} MB", (double)GC.GetTotalMemory(false) / 1048576.0));
			CheatsUtility.Button(gcItem, "Collect", "回收", delegate ()
			{
				GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced);
			});
			// Reset & destructive
			CheatsUtility.Danger(Add("danger", "Reset progress", "重置进度", "Deletes all game progress and user settings", "删除全部游戏进度和用户设置"), "Reset", "重置", delegate ()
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
			CheatsUtility.Danger(Add("danger", "Clear PlayerPrefs", "清空 PlayerPrefs", "Deletes everything stored in PlayerPrefs, including settings (Vanilla sessions only)", "删除 PlayerPrefs 里的全部内容，包括设置（仅限原版会话）"), "Clear", "清空", delegate ()
			{
				if (!InstallId.CanClearPlayerPrefs)
				{
					return;
				}
				PlayerPrefs.DeleteAll();
			}, () => InstallId.CanClearPlayerPrefs);
			CheatsUtility.Danger(Add("danger", "Throw an exception", "抛出异常", "Throws a NullReferenceException, to test error reporting", "抛出 NullReferenceException，用来测试错误上报"), "Throw", "抛出", delegate ()
			{
				string nullText = null;
				nullText.ToString();
			});
			// Legacy (mobile-era services)
			CheatsUtility.Button(Add("legacy", "Pretend to be installed as 1.8.0", "模拟 1.8.0 安装版本", "Takes effect after restarting the game", "重启游戏后生效"), "Apply", "应用", delegate ()
			{
				GameProgress.SetString(ProgressKeys.InstallVersion, "1.8.0", GameProgress.Location.Local);
				GameProgress.DeleteKey(ProgressKeys.LastKnownVersion, GameProgress.Location.Local);
			});
			CheatsUtility.Item appUpdateItem = Add("legacy", "App update prompt", "应用更新提示", "Takes effect after restarting the game", "重启游戏后生效");
			CheatsUtility.Button(appUpdateItem, "Forced", "强制更新", delegate ()
			{
				GameProgress.SetInt(ProgressKeys.MimicOlderVersionCheat, 3, GameProgress.Location.Local);
			});
			CheatsUtility.Button(appUpdateItem, "Optional", "可选更新", delegate ()
			{
				GameProgress.SetInt(ProgressKeys.MimicOlderVersionCheat, 1, GameProgress.Location.Local);
			});
			CheatsUtility.Toggle(Add("legacy", "Fast notification schedule", "通知加速", "Schedules local notifications much sooner than in real time", "本地通知按加速后的时间表发出"), () => CheatsUtility.LocalBool(ProgressKeys.FastNotifications, false), delegate (bool on)
			{
				CheatsUtility.SetLocalBool(ProgressKeys.FastNotifications, on);
			});
			CheatsUtility.Item notificationItem = Add("legacy", "Last tapped notification", "最近点开的通知", null, null);
			notificationItem.visible = (() => GameProgress.HasKey(ProgressKeys.NotificationClicked, GameProgress.Location.Local, null));
			notificationItem.status = (() => GameProgress.GetString(ProgressKeys.NotificationClicked, "null", GameProgress.Location.Local, null));
			CheatsUtility.Item forceLocalConfigItem = Add("legacy", "Force local game configuration", "强制使用本地游戏配置", "Read-only; set elsewhere, takes effect after a restart", "只读；在别处设置，重启后生效");
			forceLocalConfigItem.status = (() => CheatsUtility.OnOff(CheatsUtility.LocalBool(ProgressKeys.ForceLocalGameConfiguration, false)));
		}

		private void ForAllLevels(Action<Episode, int> action)
		{
			foreach (Episode episode in WPFMonoBehaviour.gameData.m_episodeLevels)
			{
				for (int levelIndex = 0; levelIndex < episode.LevelInfos.Count; levelIndex++)
				{
					action(episode, levelIndex);
				}
			}
		}

		private static void SetPlayerLevel(int level)
		{
			GameProgress.SetInt(ProgressKeys.PlayerLevel, level, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.PlayerExperience, 0, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.PlayerPendingExperience, -1, GameProgress.Location.Local);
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
			UiTheme theme = Theme();
			m_theme = theme;
			VisualElement documentRoot = m_document.rootVisualElement;
			documentRoot.Clear();
			m_root = new VisualElement();
			RuntimeUi.Fill(m_root);
			m_root.style.backgroundColor = CheatsUtility.Background;
			m_root.style.unityFontDefinition = theme.font;
			documentRoot.Add(m_root);
			m_root.Add(BuildHeader(theme));
			VisualElement contentRow = RuntimeUi.Box();
			contentRow.style.flexDirection = FlexDirection.Row;
			contentRow.style.flexGrow = 1f;
			contentRow.style.flexShrink = 1f;
			contentRow.style.flexBasis = 0f;
			m_root.Add(contentRow);
			m_nav = RuntimeUi.Scroller();
			m_nav.style.flexGrow = 0f;
			m_nav.style.flexBasis = StyleKeyword.Auto;
			m_nav.style.width = 210f;
			m_nav.style.borderRightWidth = 1f;
			m_nav.style.borderRightColor = CheatsUtility.Line;
			m_nav.contentContainer.style.paddingTop = 8f;
			contentRow.Add(m_nav);
			m_list = RuntimeUi.Scroller();
			m_list.contentContainer.style.paddingLeft = 16f;
			m_list.contentContainer.style.paddingRight = 26f;
			m_list.contentContainer.style.paddingBottom = 24f;
			contentRow.Add(m_list);
			RuntimeUi.AddScrollBar(m_list, new Color(1f, 1f, 1f, 0.06f), new Color(1f, 1f, 1f, 0.32f));
			m_sections.Clear();
			foreach (string[] category in CheatsUtility.Categories)
			{
				BuildSection(theme, category[0], CheatsUtility.T(category[1], category[2]));
			}
			m_empty = RuntimeUi.Text(CheatsUtility.T("Nothing matches.", "没有匹配的项目。"), 15f, CheatsUtility.Muted);
			m_empty.style.marginTop = 40f;
			m_empty.style.alignSelf = Align.Center;
			RuntimeUi.SetVisible(m_empty, false);
			m_list.Add(m_empty);
			m_toast = RuntimeUi.Text(string.Empty, 15f, Color.white);
			m_toast.style.position = Position.Absolute;
			m_toast.style.bottom = 24f;
			m_toast.style.alignSelf = Align.Center;
			m_toast.style.backgroundColor = (Color)new Color32(46, 125, 50, 240);
			RuntimeUi.Radius(m_toast, 18f);
			RuntimeUi.Padding(m_toast, 9f, 18f);
			m_toast.style.whiteSpace = WhiteSpace.NoWrap;
			RuntimeUi.SetVisible(m_toast, false);
			m_root.Add(m_toast);
			m_wide = true;
			Refresh();
		}

		private VisualElement BuildHeader(UiTheme theme)
		{
			VisualElement header = RuntimeUi.Box();
			header.style.flexDirection = FlexDirection.Row;
			header.style.flexWrap = Wrap.Wrap;
			header.style.alignItems = Align.Center;
			header.style.backgroundColor = CheatsUtility.Surface;
			header.style.borderBottomWidth = 1f;
			header.style.borderBottomColor = CheatsUtility.Line;
			RuntimeUi.Padding(header, 10f, 16f);
			header.style.flexShrink = 0f;
			VisualElement titleBlock = RuntimeUi.Box();
			titleBlock.style.marginRight = 16f;
			titleBlock.style.flexShrink = 0f;
			Label titleLabel = RuntimeUi.Text(CheatsUtility.T("Debug menu", "调试菜单"), 20f, CheatsUtility.Text);
			titleLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
			titleBlock.Add(titleLabel);
			string versionText = string.Empty;
			if (Singleton<BuildCustomizationLoader>.IsInstantiated())
			{
				versionText = "v" + Singleton<BuildCustomizationLoader>.Instance.ApplicationVersion;
				string revision = Singleton<BuildCustomizationLoader>.Instance.SVNRevisionNumber;
				if (!string.IsNullOrEmpty(revision))
				{
					versionText = versionText + " (" + revision + ")";
				}
			}
			titleBlock.Add(RuntimeUi.Text(versionText, 12f, CheatsUtility.Muted));
			header.Add(titleBlock);
			m_search = new TextField();
			m_search.style.flexGrow = 1f;
			m_search.style.flexBasis = 200f;
			m_search.style.marginRight = 12f;
			m_search.style.marginTop = 4f;
			m_search.style.marginBottom = 4f;
			m_search.textSelection.cursorColor = CheatsUtility.Text;
			m_search.textSelection.selectionColor = new Color(0.36f, 0.61f, 1f, 0.4f);
			VisualElement searchField = m_search.Q(null, TextField.inputUssClassName) ?? m_search;
			searchField.style.backgroundColor = CheatsUtility.Background;
			RuntimeUi.Border(searchField, 1f, CheatsUtility.Line);
			RuntimeUi.Radius(searchField, 8f);
			RuntimeUi.Padding(searchField, 0f, 12f);
			searchField.style.minHeight = theme.controlHeight;
			searchField.style.justifyContent = Justify.Center;
			searchField.style.color = CheatsUtility.Text;
			searchField.style.fontSize = 15f;
			// A grey hint instead of the built-in placeholder, whose colour needs a
			// style sheet.
			Label searchHint = RuntimeUi.Text(CheatsUtility.T("Search", "搜索"), 15f, CheatsUtility.Muted);
			searchHint.style.position = Position.Absolute;
			searchHint.style.left = 13f;
			searchHint.style.top = 0f;
			searchHint.style.bottom = 0f;
			searchHint.style.unityTextAlign = TextAnchor.MiddleLeft;
			searchField.Add(searchHint);
			RuntimeUi.TrackTextInput(m_search);
			m_search.RegisterValueChangedCallback(delegate (ChangeEvent<string> e)
			{
				RuntimeUi.SetVisible(searchHint, string.IsNullOrEmpty(e.newValue));
				m_query = ((e.newValue == null) ? string.Empty : e.newValue.Trim());
				Refresh();
				RuntimeUi.ScrollTo(m_list, 0f);
			});
			header.Add(m_search);
			VisualElement backButton = FlatButton(theme, CheatsUtility.T("Back to main menu", "返回主菜单"), CheatsUtility.ButtonFace, new Action(CheatsUtility.BackToMenu));
			backButton.style.flexShrink = 0f;
			header.Add(backButton);
			return header;
		}

		private VisualElement FlatButton(UiTheme theme, string text, Color face, Action onTap)
		{
			VisualElement button = UiControls.Pill(theme, text, face, face, CheatsUtility.Text, onTap);
			RuntimeUi.Radius(button, 8f);
			RuntimeUi.Padding(button, 0f, 14f);
			button.style.marginLeft = 6f;
			button.style.marginTop = 3f;
			button.style.marginBottom = 3f;
			return button;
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
			Label sectionTitle = RuntimeUi.Text(title, 14f, (id != "danger") ? CheatsUtility.Accent : CheatsUtility.Red);
			sectionTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
			sectionTitle.style.flexGrow = 1f;
			section.header.Add(sectionTitle);
			m_list.Add(section.header);
			section.body = RuntimeUi.Box();
			m_list.Add(section.body);
			foreach (CheatsUtility.Item entry in m_items)
			{
				if (entry.category == id)
				{
					section.items.Add(entry);
					section.body.Add(BuildRow(theme, entry));
				}
			}
			if (collapsible)
			{
				Label collapseHint = RuntimeUi.Text(string.Empty, 13f, CheatsUtility.Muted);
				section.header.Add(collapseHint);
				section.header.pickingMode = PickingMode.Position;
				Action syncHint = delegate ()
				{
					collapseHint.text = ((!m_legacyOpen) ? CheatsUtility.T("Show", "展开") : CheatsUtility.T("Hide", "收起"));
				};
				section.header.AddManipulator(new Clickable(delegate ()
				{
					m_legacyOpen = !m_legacyOpen;
					syncHint();
					Refresh();
				}));
				syncHint();
			}
			section.navItem = RuntimeUi.Tappable(delegate ()
			{
				if (collapsible && !m_legacyOpen)
				{
					m_legacyOpen = true;
					Refresh();
				}
				m_list.schedule.Execute((Action)delegate ()
				{
					RuntimeUi.ScrollTo(m_list, m_list.scrollOffset.y + section.header.worldBound.y - m_list.contentViewport.worldBound.y);
				});
			});
			section.navItem.style.minHeight = 40f;
			section.navItem.style.justifyContent = Justify.Center;
			RuntimeUi.Padding(section.navItem, 0f, 16f);
			section.navItem.Add(RuntimeUi.Text(title, 14f, (id != "danger") ? CheatsUtility.Text : CheatsUtility.Red));
			UiControls.PressFeedback(section.navItem);
			m_nav.Add(section.navItem);
			m_sections.Add(section);
		}

		private VisualElement BuildRow(UiTheme theme, CheatsUtility.Item item)
		{
			VisualElement row = RuntimeUi.Box();
			row.style.flexDirection = FlexDirection.Row;
			row.style.flexWrap = Wrap.Wrap;
			row.style.alignItems = Align.Center;
			row.style.backgroundColor = CheatsUtility.Card;
			RuntimeUi.Radius(row, 10f);
			RuntimeUi.Padding(row, 8f, 14f);
			row.style.marginBottom = 6f;
			row.style.minHeight = 56f;
			row.style.flexShrink = 0f;
			VisualElement textBlock = RuntimeUi.Box();
			textBlock.style.flexGrow = 1f;
			textBlock.style.flexShrink = 1f;
			textBlock.style.flexBasis = 220f;
			textBlock.style.marginRight = 12f;
			VisualElement titleRow = RuntimeUi.Box();
			titleRow.style.flexDirection = FlexDirection.Row;
			titleRow.style.flexWrap = Wrap.Wrap;
			titleRow.style.alignItems = Align.Center;
			titleRow.Add(RuntimeUi.Text(CheatsUtility.T(item.en, item.zh), theme.titleSize, CheatsUtility.Text));
			if (item.status != null)
			{
				item.statusLabel = RuntimeUi.Text(string.Empty, 13f, CheatsUtility.Accent);
				item.statusLabel.style.marginLeft = 10f;
				item.statusLabel.style.backgroundColor = new Color(0.36f, 0.61f, 1f, 0.12f);
				RuntimeUi.Radius(item.statusLabel, 6f);
				RuntimeUi.Padding(item.statusLabel, 2f, 8f);
				titleRow.Add(item.statusLabel);
			}
			textBlock.Add(titleRow);
			string description = CheatsUtility.T(item.descEn, item.descZh);
			if (!string.IsNullOrEmpty(description))
			{
				Label descriptionLabel = RuntimeUi.Text(description, theme.descriptionSize, CheatsUtility.Muted);
				descriptionLabel.style.marginTop = 3f;
				textBlock.Add(descriptionLabel);
			}
			row.Add(textBlock);
			VisualElement controlsRow = RuntimeUi.Box();
			controlsRow.style.flexDirection = FlexDirection.Row;
			controlsRow.style.flexWrap = Wrap.Wrap;
			controlsRow.style.alignItems = Align.Center;
			controlsRow.style.flexShrink = 0f;
			foreach (CheatsUtility.Control control in item.controls)
			{
				controlsRow.Add(BuildControl(theme, item, control));
			}
			row.Add(controlsRow);
			item.row = row;
			return row;
		}

		private VisualElement BuildControl(UiTheme theme, CheatsUtility.Item item, CheatsUtility.Control control)
		{
			string entryLabel = CheatsUtility.T(item.en, item.zh);
			if (control.isOn != null)
			{
				UiControls.Switch switchControl = null;
				switchControl = new UiControls.Switch(theme, control.isOn(), delegate (bool on)
				{
					Run(entryLabel + ": " + CheatsUtility.OnOff(on), delegate
					{
						control.setOn(on);
					});
				});
				switchControl.style.marginLeft = 6f;
				item.refreshers.Add(delegate ()
				{
					switchControl.Set(control.isOn());
				});
				return switchControl;
			}
			if (control.choices != null)
			{
				UiControls.Segmented segmented = null;
				segmented = new UiControls.Segmented(theme, control.choices, control.selected(), delegate (int i)
				{
					Run(entryLabel + ": " + control.choices[i], delegate
					{
						control.select(i);
					});
				});
				segmented.style.marginLeft = 6f;
				item.refreshers.Add(delegate ()
				{
					segmented.Set(control.selected());
				});
				return segmented;
			}
			const float DisabledButtonOpacity = 0.45f;
			string controlLabel = CheatsUtility.T(control.en, control.zh);
			VisualElement controlButton = null;
			bool armedForConfirmation = false;
			controlButton = FlatButton(theme, controlLabel, (!control.danger) ? CheatsUtility.ButtonFace : CheatsUtility.DangerFace, delegate ()
			{
				if (control.Enabled != null && !control.Enabled())
				{
					return;
				}
				if (control.danger && !armedForConfirmation)
				{
					// First tap arms the button; a second tap within 3 s runs it.
					armedForConfirmation = true;
					UiControls.SetPillText(controlButton, CheatsUtility.T("Tap again to confirm", "再点一次确认"));
					controlButton.style.backgroundColor = CheatsUtility.Red;
					controlButton.schedule.Execute((Action)delegate ()
					{
						armedForConfirmation = false;
						UiControls.SetPillText(controlButton, controlLabel);
						controlButton.style.backgroundColor = CheatsUtility.DangerFace;
					}).ExecuteLater(3000L);
					return;
				}
				armedForConfirmation = false;
				UiControls.SetPillText(controlButton, controlLabel);
				if (control.danger)
				{
					controlButton.style.backgroundColor = CheatsUtility.DangerFace;
				}
				Run(entryLabel + (string.IsNullOrEmpty(controlLabel) ? string.Empty : (" · " + controlLabel)), control.action);
			});
			if (control.danger)
			{
				controlButton.Q<Label>("text").style.color = (Color)new Color32(byte.MaxValue, 180, 178, byte.MaxValue);
			}
			if (control.Enabled != null)
			{
				bool initialEnabled = control.Enabled();
				controlButton.SetEnabled(initialEnabled);
				controlButton.style.opacity = initialEnabled ? 1f : DisabledButtonOpacity;
				item.refreshers.Add(delegate ()
				{
					bool isEnabled = control.Enabled();
					controlButton.SetEnabled(isEnabled);
					controlButton.style.opacity = isEnabled ? 1f : DisabledButtonOpacity;
					if (!isEnabled && armedForConfirmation)
					{
						armedForConfirmation = false;
						UiControls.SetPillText(controlButton, controlLabel);
						controlButton.style.backgroundColor = CheatsUtility.DangerFace;
					}
				});
			}
			if (control.visible != null)
			{
				item.refreshers.Add(delegate ()
				{
					RuntimeUi.SetVisible(controlButton, control.visible());
				});
			}
			return controlButton;
		}

		// Runs an action, then shows what happened and refreshes every value.
		private void Run(string what, Action action)
		{
			try
			{
				action();
				Toast(CheatsUtility.T("Done: ", "已完成：") + what, new Color32(46, 125, 50, 240));
			}
			catch (Exception exception)
			{
				Toast(CheatsUtility.T("Failed: ", "失败：") + exception.GetType().Name, new Color32(198, 40, 40, 240));
				Refresh();
				throw;
			}
			Refresh();
		}

		private void Toast(string text, Color color)
		{
			m_toast.text = text;
			m_toast.style.backgroundColor = color;
			RuntimeUi.SetVisible(m_toast, true);
			m_toastSerial++;
			int toastSerial = m_toastSerial;
			m_toast.schedule.Execute((Action)delegate ()
			{
				if (toastSerial == m_toastSerial)
				{
					RuntimeUi.SetVisible(m_toast, false);
				}
			}).ExecuteLater(1800L);
		}

		// Applies the search, the legacy group's state and every entry's value.
		private void Refresh()
		{
			bool searching = !string.IsNullOrEmpty(m_query);
			int visibleCount = 0;
			foreach (CheatsUtility.Section section in m_sections)
			{
				bool sectionVisible = section.id != "legacy" || m_legacyOpen || searching;
				int sectionCount = 0;
				foreach (CheatsUtility.Item item in section.items)
				{
					bool entryVisible = CheatsUtility.Safe(item.visible, true) && (!searching || Matches(item));
					RuntimeUi.SetVisible(item.row, entryVisible && sectionVisible);
					if (entryVisible)
					{
						sectionCount++;
						if (item.statusLabel != null)
						{
							item.statusLabel.text = CheatsUtility.SafeText(item.status);
						}
						foreach (Action refresher in item.refreshers)
						{
							try
							{
								refresher();
							}
							catch (Exception)
							{
							}
						}
					}
				}
				RuntimeUi.SetVisible(section.header, sectionCount > 0);
				RuntimeUi.SetVisible(section.body, sectionCount > 0 && sectionVisible);
				RuntimeUi.SetVisible(section.navItem, sectionCount > 0);
				visibleCount += sectionCount;
			}
			RuntimeUi.SetVisible(m_empty, visibleCount == 0);
		}

		private bool Matches(CheatsUtility.Item item)
		{
			string[] searchFields = new string[] { item.en, item.zh, item.descEn, item.descZh };
			foreach (string searchFieldText in searchFields)
			{
				if (searchFieldText != null && searchFieldText.IndexOf(m_query, StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return true;
				}
			}
			foreach (CheatsUtility.Control control in item.controls)
			{
				if ((control.en != null && control.en.IndexOf(m_query, StringComparison.OrdinalIgnoreCase) >= 0) || (control.zh != null && control.zh.IndexOf(m_query, StringComparison.OrdinalIgnoreCase) >= 0))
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
			UnlockParts(tier, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable | CustomizationManager.PartFlags.Rewardable);
		}

		private void UnlockParts(BasePart.PartTier tier, CustomizationManager.PartFlags flags)
		{
			List<BasePart> tierParts = CustomizationManager.GetAllTierParts(tier, flags);
			if (tierParts == null)
			{
				return;
			}
			for (int partIndex = 0; partIndex < tierParts.Count; partIndex++)
			{
				CustomizationManager.UnlockPart(tierParts[partIndex], "Cheat");
			}
		}

		private void SetStarsCompletion(EpisodeLevelInfo level, int starCount)
		{
			int clampedStars = Mathf.Clamp(starCount, 0, 3);
			GameProgress.SetInt(ProgressKeys.LevelStars(level.sceneName), clampedStars, GameProgress.Location.Local);
			GameProgress.SetLevelCompleted(level.sceneName);
			for (int starIndex = 0; starIndex < clampedStars; starIndex++)
			{
				GameProgress.SetChallengeCompleted(level.sceneName, starIndex, true, true);
			}
		}

		[SerializeField]
		private TextMeshPro textMesh;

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
}
