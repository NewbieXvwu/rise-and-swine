using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Levels;
using RiseAndSwine.Localization;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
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
	// for mobile-era behaviour (the install version) sit in a collapsed
	// "Legacy" group.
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
					BackToMenu();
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

			public List<Control> controls = new List<Control>();

			// Built views.
			public VisualElement row;

			public Label statusLabel;

			public List<Action> refreshers = new List<Action>();
		}

		private Item Add(string category, string en, string zh, string descEn, string descZh)
		{
			Item newItem = new Item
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

		private static Item Button(Item item, string en, string zh, Action action)
		{
			item.controls.Add(new Control
			{
				en = en,
				zh = zh,
				action = action
			});
			return item;
		}

		private static Item Danger(Item item, string en, string zh, Action action, Func<bool> enabled = null)
		{
			item.controls.Add(new Control
			{
				en = en,
				zh = zh,
				action = action,
				danger = true,
				Enabled = enabled
			});
			return item;
		}

		private static Item Toggle(Item item, Func<bool> isOn, Action<bool> setOn)
		{
			item.controls.Add(new Control
			{
				isOn = isOn,
				setOn = setOn
			});
			return item;
		}

		private static Item Choice(Item item, string[] choices, Func<int> selected, Action<int> select)
		{
			item.controls.Add(new Control
			{
				choices = choices,
				selected = selected,
				select = select
			});
			return item;
		}

		private static string T(string en, string zh)
		{
			return (!UseChinese) ? en : zh;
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
			return (!on) ? T("Off", "关") : T("On", "开");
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
			Toggle(Add("progress", "Unlock all levels", "解锁全部关卡", "Every level of every episode can be played", "所有章节的所有关卡都可以直接进入"), () => LocalBool(ProgressKeys.UnlockAllLevels, false), delegate (bool on)
			{
				SetLocalBool(ProgressKeys.UnlockAllLevels, on);
			});
			Toggle(Add("progress", "Unlock all free levels", "解锁全部免费关卡", null, null), () => LocalBool(ProgressKeys.UnlockAllFreeLevels, false), delegate (bool on)
			{
				SetLocalBool(ProgressKeys.UnlockAllFreeLevels, on);
			});
			Item starItem = Add("progress", "Level stars", "关卡星数", "Marks episode levels as completed with that many stars", "把章节关卡标记为已完成，并给出对应星数");
			Button(starItem, "1 star on all", "全部 1 星", delegate ()
			{
				ForAllLevels(delegate (IReadOnlyList<LevelDefinition> levels, int i)
				{
					SetStarsCompletion(levels[i], 1);
				});
			});
			Button(starItem, "3 stars on all but one", "除一关外 3 星", delegate ()
			{
				foreach (EpisodeDefinition episode in LevelRegistry.MainEpisodes)
				{
					IReadOnlyList<LevelDefinition> levels = LevelRegistry.LevelsOf(episode);
					int skipLevelIndex = UnityEngine.Random.Range(0, levels.Count - 3);
					for (int levelIndex = 0; levelIndex < levels.Count - 2; levelIndex++)
					{
						if (levelIndex != skipLevelIndex)
						{
							SetStarsCompletion(levels[levelIndex], 3);
						}
					}
				}
			});
			Button(starItem, "3 stars on all", "全部 3 星", delegate ()
			{
				ForAllLevels(delegate (IReadOnlyList<LevelDefinition> levels, int i)
				{
					SetStarsCompletion(levels[i], 3);
				});
			});
			Item playerLevelItem = Add("progress", "Player level", "玩家等级", null, null);
			playerLevelItem.status = (() => GameProgress.GetInt(ProgressKeys.PlayerLevel, 1, GameProgress.Location.Local, null).ToString());
			Button(playerLevelItem, "Reset to 1", "重置为 1", delegate ()
			{
				SetPlayerLevel(1);
			});
			Button(playerLevelItem, "Set to 5", "设为 5", delegate ()
			{
				SetPlayerLevel(5);
			});
			Toggle(Add("progress", "Basic mechanic", "基础机械师", "The mechanic stays available without buying it", "机械师（自动搭建）常驻可用，无需购买"), () => LocalBool(ProgressKeys.PermanentBlueprint, false), delegate (bool on)
			{
				SetLocalBool(ProgressKeys.PermanentBlueprint, on);
			});
			// Items & currency
			Item snoutCoinItem = Add("items", "Snout coins", "猪鼻币", null, null);
			snoutCoinItem.status = (() => GameProgress.SnoutCoinCount().ToString());
			Button(snoutCoinItem, "+1000", "+1000", delegate ()
			{
				GameProgress.AddSnoutCoins(1000);
			});
			Item scrapItem = Add("items", "Scrap", "废料", null, null);
			scrapItem.status = (() => GameProgress.ScrapCount().ToString());
			Button(scrapItem, "+100", "+100", delegate ()
			{
				GameProgress.AddScrap(100);
			});
			Item blueprintItem = Add("items", "Autobuilds", "自动搭建", null, null);
			blueprintItem.status = (() => GameProgress.BluePrintCount().ToString());
			Button(blueprintItem, "+10", "+10", delegate ()
			{
				GameProgress.AddBluePrints(10);
			});
			Item lootCrateItem = Add("items", "Loot crates", "宝箱", "Adds one crate of that kind", "添加一个对应的宝箱");
			Button(lootCrateItem, "Wooden", "木箱", delegate ()
			{
				GameProgress.AddLootcrate(LootCrateType.Wood, 1);
			});
			Button(lootCrateItem, "Metal", "铁箱", delegate ()
			{
				GameProgress.AddLootcrate(LootCrateType.Metal, 1);
			});
			Button(lootCrateItem, "Golden", "金箱", delegate ()
			{
				GameProgress.AddLootcrate(LootCrateType.Gold, 1);
			});
			Item powerUpItem = Add("items", "Power-ups", "道具", "Super glue, magnet, turbo charge and night vision", "超级胶水、超级磁铁、涡轮增压和夜视镜");
			powerUpItem.status = (() => string.Format("{0} / {1} / {2} / {3}", new object[]
			{
				GameProgress.SuperGlueCount(),
				GameProgress.SuperMagnetCount(),
				GameProgress.TurboChargeCount(),
				GameProgress.NightVisionCount()
			}));
			Button(powerUpItem, "+10 each", "各 +10", delegate ()
			{
				GameProgress.AddSuperGlue(10);
				GameProgress.AddSuperMagnet(10);
				GameProgress.AddTurboCharge(10);
				GameProgress.AddNightVision(10);
			});
			Button(Add("items", "Desserts", "甜点", "Adds a random handful of desserts", "随机添加若干甜点"), "Add some", "添加", delegate ()
			{
				int dessertCount = WPFMonoBehaviour.gameData.m_desserts.Count;
				int dessertAmount = UnityEngine.Random.Range(1, dessertCount);
				for (int dessertIndex = 0; dessertIndex < dessertAmount; dessertIndex++)
				{
					GameProgress.AddDesserts(WPFMonoBehaviour.gameData.m_desserts[UnityEngine.Random.Range(0, dessertCount)].name, UnityEngine.Random.Range(1, 6));
				}
			});
			Item rewardTimerItem = Add("items", "Reward timer", "奖励计时", "Reward time / reset time of the daily reward", "每日奖励的领取间隔 / 重置间隔");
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
			Button(rewardTimerItem, "Next", "切换", delegate ()
			{
				Singleton<RewardSystem>.Instance.ChangeTimerMode();
			});
			// Parts & customization
			Button(Add("parts", "Unlock all custom parts", "解锁全部自定义零件", null, null), "Unlock", "解锁", delegate ()
			{
				UnlockParts(BasePart.PartTier.Common);
				UnlockParts(BasePart.PartTier.Rare);
				UnlockParts(BasePart.PartTier.Epic);
				UnlockParts(BasePart.PartTier.Legendary);
			});
			Item tierItem = Add("parts", "Unlock parts by tier", "按稀有度解锁零件", null, null);
			Button(tierItem, "Common", "普通", delegate ()
			{
				UnlockParts(BasePart.PartTier.Common);
			});
			Button(tierItem, "Rare", "稀有", delegate ()
			{
				UnlockParts(BasePart.PartTier.Rare);
			});
			Button(tierItem, "Epic", "史诗", delegate ()
			{
				UnlockParts(BasePart.PartTier.Epic);
			});
			Button(tierItem, "Legendary", "传说", delegate ()
			{
				UnlockParts(BasePart.PartTier.Legendary);
			});
			Button(Add("parts", "Unlock all craftable items", "解锁全部可合成物品", null, null), "Unlock", "解锁", delegate ()
			{
				CustomizationManager.PartFlags flags = CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable;
				UnlockParts(BasePart.PartTier.Common, flags);
				UnlockParts(BasePart.PartTier.Rare, flags);
				UnlockParts(BasePart.PartTier.Epic, flags);
				UnlockParts(BasePart.PartTier.Legendary, flags);
			});
			Button(Add("parts", "All customizations but one", "除一件外的全部定制", "Leaves one per tier locked, to test unlocking the last one", "每个稀有度留一件不解锁，用来测试最后一件的解锁流程"), "Unlock", "解锁", delegate ()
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
			Button(Add("sandbox", "Unlock all sandboxes", "解锁全部沙盒", "Except Field of Dreams and Little Pig Adventure", "不含 Field of Dreams 和 Little Pig Adventure"), "Unlock", "解锁", delegate ()
			{
				GameProgress.UnlockButton("EpisodeButtonSandbox");
				foreach (LevelDefinition sandboxLevel in LevelRegistry.LevelsOf(LevelRegistry.Sandbox))
				{
					if (sandboxLevel.Identifier() != "S-F" && sandboxLevel.Identifier() != "S-M")
					{
						GameProgress.SetSandboxUnlocked(sandboxLevel.Identifier(), true);
					}
				}
			});
			Item specialSandboxItem = Add("sandbox", "Special sandboxes", "特殊沙盒", null, null);
			Button(specialSandboxItem, "Field of Dreams", "Field of Dreams", delegate ()
			{
				GameProgress.SetSandboxUnlocked("S-F", true);
			});
			Button(specialSandboxItem, "Little Pig Adventure", "Little Pig Adventure", delegate ()
			{
				GameProgress.SetSandboxUnlocked("S-M", true);
			});
			Button(Add("sandbox", "All star boxes", "全部星星箱", "Collects every star box in every sandbox", "收集所有沙盒里的全部星星箱"), "Collect", "收集", delegate ()
			{
				foreach (LevelDefinition sandboxLevel in LevelRegistry.LevelsOf(LevelRegistry.Sandbox))
				{
					for (int starBoxIndex = 0; starBoxIndex < sandboxLevel.StarBoxCount; starBoxIndex++)
					{
						GameProgress.AddSandboxStar(sandboxLevel.SceneName(), ((starBoxIndex >= 10) ? "StarBox" : "StarBox0") + starBoxIndex, false);
					}
				}
			});
			Button(Add("sandbox", "Unlimited sandbox parts", "无限沙盒零件", "Tops every part up to 99", "把每种零件补到 99 个"), "Fill", "补满", delegate ()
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
			Choice(Add("cakerace", "Game mode", "游戏模式", null, null), new string[]
			{
				T("Normal", "普通"),
				T("Cake Race preview", "蛋糕赛预览")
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
			Button(Add("cakerace", "Race levels", "竞速关卡", "Unlocks and 3-stars every race level but the last", "解锁除最后一关外的全部竞速关卡并给 3 星"), "Unlock", "解锁", delegate ()
			{
				IReadOnlyList<LevelDefinition> raceLevels = LevelRegistry.LevelsOf(LevelRegistry.Race);
				for (int raceLevelIndex = 0; raceLevelIndex < raceLevels.Count - 1; raceLevelIndex++)
				{
					GameProgress.SetInt(ProgressKeys.LevelStars(raceLevels[raceLevelIndex].Identifier()), 3, GameProgress.Location.Local);
					GameProgress.SetBestTime(raceLevels[raceLevelIndex].SceneName(), 10f);
					GameProgress.SetRaceLevelUnlocked(raceLevels[raceLevelIndex].Identifier(), true);
				}
			});
			Button(Add("cakerace", "Skip the Cake Race tutorial", "跳过蛋糕赛教程", null, null), "Skip", "跳过", delegate ()
			{
				if (GameProgress.GetInt(ProgressKeys.CakeRaceTotalWins, 0, GameProgress.Location.Local, null) < 7)
				{
					GameProgress.SetInt(ProgressKeys.CakeRaceTotalWins, 7, GameProgress.Location.Local);
				}
			});
			Item cupItem = Add("cakerace", "Cup", "奖杯", null, null);
			cupItem.status = (() => CakeRaceMenu.GetCurrentLeaderboardCup().ToString());
			Button(cupItem, "Reset", "重置", delegate ()
			{
				GameProgress.SetInt(ProgressKeys.CakeRaceCurrentCup, CakeRaceMenu.GetCupIndexFromPlayerLevel(), GameProgress.Location.Local);
			});
			// Tutorials & popups
			Button(Add("intros", "Workshop tutorial", "工坊教程", null, null), "Show again", "重新显示", delegate ()
			{
				GameProgress.DeleteKey(ProgressKeys.WorkshopTutorial, GameProgress.Location.Local);
			});
			Button(Add("intros", "Alien crafting machine intro", "外星合成机介绍", null, null), "Show again", "重新显示", delegate ()
			{
				ResetKey(ProgressKeys.AlienCraftingMachineShown);
			});
			Button(Add("intros", "Cake Race unlock", "蛋糕赛解锁动画", null, null), "Show again", "重新显示", delegate ()
			{
				if (GameProgress.HasKey(ProgressKeys.CakeRaceUnlockShown, GameProgress.Location.Local, null))
				{
					SetLocalBool(ProgressKeys.CakeRaceUnlockShown, false);
				}
				if (GameProgress.HasKey(ProgressKeys.CakeRaceButtonUnlockShown, GameProgress.Location.Local, null))
				{
					SetLocalBool(ProgressKeys.CakeRaceButtonUnlockShown, false);
				}
			});
			// Performance & diagnostics
			Choice(Add("diagnostics", "Target frame rate", "目标帧率", "Application.targetFrameRate", "Application.targetFrameRate"), new string[] { "25", "60" }, delegate ()
			{
				int targetFrameRate = Application.targetFrameRate;
				return (targetFrameRate == 25) ? 0 : ((targetFrameRate != 60) ? -1 : 1);
			}, delegate (int i)
			{
				Application.targetFrameRate = ((i != 0) ? 60 : 25);
			});
			Item gcItem = Add("diagnostics", "Garbage collection", "垃圾回收", "Forces a full collection", "强制执行一次完整回收");
			gcItem.status = (() => string.Format("{0:0.0} MB", (double)GC.GetTotalMemory(false) / 1048576.0));
			Button(gcItem, "Collect", "回收", delegate ()
			{
				GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced);
			});
			// Reset & destructive
			Danger(Add("danger", "Reset progress", "重置进度", "Deletes all game progress and user settings", "删除全部游戏进度和用户设置"), "Reset", "重置", delegate ()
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
			Danger(Add("danger", "Clear PlayerPrefs", "清空 PlayerPrefs", "Deletes everything stored in PlayerPrefs, including settings (Vanilla sessions only)", "删除 PlayerPrefs 里的全部内容，包括设置（仅限原版会话）"), "Clear", "清空", delegate ()
			{
				if (!InstallId.CanClearPlayerPrefs)
				{
					return;
				}
				PlayerPrefs.DeleteAll();
			}, () => InstallId.CanClearPlayerPrefs);
			Danger(Add("danger", "Throw an exception", "抛出异常", "Throws a NullReferenceException, to test error reporting", "抛出 NullReferenceException，用来测试错误上报"), "Throw", "抛出", delegate ()
			{
				string nullText = null;
				nullText.ToString();
			});
			// Legacy (mobile-era services)
			Button(Add("legacy", "Pretend to be installed as 1.8.0", "模拟 1.8.0 安装版本", "Takes effect after restarting the game", "重启游戏后生效"), "Apply", "应用", delegate ()
			{
				GameProgress.SetString(ProgressKeys.InstallVersion, "1.8.0", GameProgress.Location.Local);
				GameProgress.DeleteKey(ProgressKeys.LastKnownVersion, GameProgress.Location.Local);
			});
		}

		private void ForAllLevels(Action<IReadOnlyList<LevelDefinition>, int> action)
		{
			foreach (EpisodeDefinition episode in LevelRegistry.MainEpisodes)
			{
				IReadOnlyList<LevelDefinition> levels = LevelRegistry.LevelsOf(episode);
				for (int levelIndex = 0; levelIndex < levels.Count; levelIndex++)
				{
					action(levels, levelIndex);
				}
			}
		}

		private static void SetPlayerLevel(int level)
		{
			GameProgress.SetInt(ProgressKeys.PlayerLevel, level, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.PlayerExperience, 0, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.PlayerPendingExperience, -1, GameProgress.Location.Local);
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
				text = Text,
				subtext = Muted,
				card = Card,
				cardRadius = 10f,
				accent = Accent,
				accentEdge = Accent,
				accentText = Color.white,
				track = new Color32(18, 21, 26, byte.MaxValue),
				trackText = Muted,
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
			m_root.style.backgroundColor = Background;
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
			m_nav.style.borderRightColor = Line;
			m_nav.contentContainer.style.paddingTop = 8f;
			contentRow.Add(m_nav);
			m_list = RuntimeUi.Scroller();
			m_list.contentContainer.style.paddingLeft = 16f;
			m_list.contentContainer.style.paddingRight = 26f;
			m_list.contentContainer.style.paddingBottom = 24f;
			contentRow.Add(m_list);
			RuntimeUi.AddScrollBar(m_list, new Color(1f, 1f, 1f, 0.06f), new Color(1f, 1f, 1f, 0.32f));
			m_sections.Clear();
			foreach (string[] category in Categories)
			{
				BuildSection(theme, category[0], T(category[1], category[2]));
			}
			m_empty = RuntimeUi.Text(T("Nothing matches.", "没有匹配的项目。"), 15f, Muted);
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
			header.style.backgroundColor = Surface;
			header.style.borderBottomWidth = 1f;
			header.style.borderBottomColor = Line;
			RuntimeUi.Padding(header, 10f, 16f);
			header.style.flexShrink = 0f;
			VisualElement titleBlock = RuntimeUi.Box();
			titleBlock.style.marginRight = 16f;
			titleBlock.style.flexShrink = 0f;
			Label titleLabel = RuntimeUi.Text(T("Debug menu", "调试菜单"), 20f, Text);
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
			if (ModLoader.ModLoaderRuntime.Session.IsProfile)
			{
				versionText += " modded";
			}
			titleBlock.Add(RuntimeUi.Text(versionText, 12f, Muted));
			header.Add(titleBlock);
			m_search = new TextField();
			m_search.style.flexGrow = 1f;
			m_search.style.flexBasis = 200f;
			m_search.style.marginRight = 12f;
			m_search.style.marginTop = 4f;
			m_search.style.marginBottom = 4f;
			m_search.textSelection.cursorColor = Text;
			m_search.textSelection.selectionColor = new Color(0.36f, 0.61f, 1f, 0.4f);
			VisualElement searchField = m_search.Q(null, TextField.inputUssClassName) ?? m_search;
			searchField.style.backgroundColor = Background;
			RuntimeUi.Border(searchField, 1f, Line);
			RuntimeUi.Radius(searchField, 8f);
			RuntimeUi.Padding(searchField, 0f, 12f);
			searchField.style.minHeight = theme.controlHeight;
			searchField.style.justifyContent = Justify.Center;
			searchField.style.color = Text;
			searchField.style.fontSize = 15f;
			// A grey hint instead of the built-in placeholder, whose colour needs a
			// style sheet.
			Label searchHint = RuntimeUi.Text(T("Search", "搜索"), 15f, Muted);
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
			VisualElement backButton = FlatButton(theme, T("Back to main menu", "返回主菜单"), ButtonFace, new Action(BackToMenu));
			backButton.style.flexShrink = 0f;
			header.Add(backButton);
			return header;
		}

		private VisualElement FlatButton(UiTheme theme, string text, Color face, Action onTap)
		{
			VisualElement button = UiControls.Pill(theme, text, face, face, Text, onTap);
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

			public List<Item> items = new List<Item>();
		}

		private void BuildSection(UiTheme theme, string id, string title)
		{
			Section section = new Section();
			section.id = id;
			bool collapsible = id == "legacy";
			section.header = RuntimeUi.Box();
			section.header.style.flexDirection = FlexDirection.Row;
			section.header.style.alignItems = Align.Center;
			section.header.style.marginTop = 18f;
			section.header.style.marginBottom = 8f;
			section.header.style.minHeight = 28f;
			Label sectionTitle = RuntimeUi.Text(title, 14f, (id != "danger") ? Accent : Red);
			sectionTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
			sectionTitle.style.flexGrow = 1f;
			section.header.Add(sectionTitle);
			m_list.Add(section.header);
			section.body = RuntimeUi.Box();
			m_list.Add(section.body);
			foreach (Item entry in m_items)
			{
				if (entry.category == id)
				{
					section.items.Add(entry);
					section.body.Add(BuildRow(theme, entry));
				}
			}
			if (collapsible)
			{
				Label collapseHint = RuntimeUi.Text(string.Empty, 13f, Muted);
				section.header.Add(collapseHint);
				section.header.pickingMode = PickingMode.Position;
				Action syncHint = delegate ()
				{
					collapseHint.text = ((!m_legacyOpen) ? T("Show", "展开") : T("Hide", "收起"));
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
			section.navItem.Add(RuntimeUi.Text(title, 14f, (id != "danger") ? Text : Red));
			UiControls.PressFeedback(section.navItem);
			m_nav.Add(section.navItem);
			m_sections.Add(section);
		}

		private VisualElement BuildRow(UiTheme theme, Item item)
		{
			VisualElement row = RuntimeUi.Box();
			row.style.flexDirection = FlexDirection.Row;
			row.style.flexWrap = Wrap.Wrap;
			row.style.alignItems = Align.Center;
			row.style.backgroundColor = Card;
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
			titleRow.Add(RuntimeUi.Text(T(item.en, item.zh), theme.titleSize, Text));
			if (item.status != null)
			{
				item.statusLabel = RuntimeUi.Text(string.Empty, 13f, Accent);
				item.statusLabel.style.marginLeft = 10f;
				item.statusLabel.style.backgroundColor = new Color(0.36f, 0.61f, 1f, 0.12f);
				RuntimeUi.Radius(item.statusLabel, 6f);
				RuntimeUi.Padding(item.statusLabel, 2f, 8f);
				titleRow.Add(item.statusLabel);
			}
			textBlock.Add(titleRow);
			string description = T(item.descEn, item.descZh);
			if (!string.IsNullOrEmpty(description))
			{
				Label descriptionLabel = RuntimeUi.Text(description, theme.descriptionSize, Muted);
				descriptionLabel.style.marginTop = 3f;
				textBlock.Add(descriptionLabel);
			}
			row.Add(textBlock);
			VisualElement controlsRow = RuntimeUi.Box();
			controlsRow.style.flexDirection = FlexDirection.Row;
			controlsRow.style.flexWrap = Wrap.Wrap;
			controlsRow.style.alignItems = Align.Center;
			controlsRow.style.flexShrink = 0f;
			foreach (Control control in item.controls)
			{
				controlsRow.Add(BuildControl(theme, item, control));
			}
			row.Add(controlsRow);
			item.row = row;
			return row;
		}

		private VisualElement BuildControl(UiTheme theme, Item item, Control control)
		{
			string entryLabel = T(item.en, item.zh);
			if (control.isOn != null)
			{
				UiControls.Switch switchControl = null;
				switchControl = new UiControls.Switch(theme, control.isOn(), delegate (bool on)
				{
					Run(entryLabel + ": " + OnOff(on), delegate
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
			string controlLabel = T(control.en, control.zh);
			VisualElement controlButton = null;
			bool armedForConfirmation = false;
			controlButton = FlatButton(theme, controlLabel, (!control.danger) ? ButtonFace : DangerFace, delegate ()
			{
				if (control.Enabled != null && !control.Enabled())
				{
					return;
				}
				if (control.danger && !armedForConfirmation)
				{
					// First tap arms the button; a second tap within 3 s runs it.
					armedForConfirmation = true;
					UiControls.SetPillText(controlButton, T("Tap again to confirm", "再点一次确认"));
					controlButton.style.backgroundColor = Red;
					controlButton.schedule.Execute((Action)delegate ()
					{
						armedForConfirmation = false;
						UiControls.SetPillText(controlButton, controlLabel);
						controlButton.style.backgroundColor = DangerFace;
					}).ExecuteLater(3000L);
					return;
				}
				armedForConfirmation = false;
				UiControls.SetPillText(controlButton, controlLabel);
				if (control.danger)
				{
					controlButton.style.backgroundColor = DangerFace;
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
						controlButton.style.backgroundColor = DangerFace;
					}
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
				Toast(T("Done: ", "已完成：") + what, new Color32(46, 125, 50, 240));
			}
			catch (Exception exception)
			{
				Toast(T("Failed: ", "失败：") + exception.GetType().Name, new Color32(198, 40, 40, 240));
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
			foreach (Section section in m_sections)
			{
				bool sectionVisible = section.id != "legacy" || m_legacyOpen || searching;
				int sectionCount = 0;
				foreach (Item item in section.items)
				{
					bool entryVisible = Safe(item.visible, true) && (!searching || Matches(item));
					RuntimeUi.SetVisible(item.row, entryVisible && sectionVisible);
					if (entryVisible)
					{
						sectionCount++;
						if (item.statusLabel != null)
						{
							item.statusLabel.text = SafeText(item.status);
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

		private bool Matches(Item item)
		{
			string[] searchFields = new string[] { item.en, item.zh, item.descEn, item.descZh };
			foreach (string searchFieldText in searchFields)
			{
				if (searchFieldText != null && searchFieldText.IndexOf(m_query, StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return true;
				}
			}
			foreach (Control control in item.controls)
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

		private void SetStarsCompletion(LevelDefinition level, int starCount)
		{
			int clampedStars = Mathf.Clamp(starCount, 0, 3);
			GameProgress.SetInt(ProgressKeys.LevelStars(level.SceneName()), clampedStars, GameProgress.Location.Local);
			GameProgress.SetLevelCompleted(level.SceneName());
			for (int starIndex = 0; starIndex < clampedStars; starIndex++)
			{
				GameProgress.SetChallengeCompleted(level.SceneName(), starIndex, true, true);
			}
		}

		[SerializeField]
		private TextMeshPro textMesh;

		private readonly List<Item> m_items = new List<Item>();

		private readonly List<Section> m_sections = new List<Section>();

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
