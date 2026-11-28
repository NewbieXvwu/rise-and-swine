using System.Collections.Generic;
using UnityEngine;

// Chinese labels for the debug / cheats screens (CheatsUtility, the "Open
// Cheats" button). Those labels are hard-coded English IMGUI strings, not
// localisation ids, so they are translated here: exact matches first, then
// the fixed fragments of labels that are built at run time.
public static class DebugText
{
	public static bool UseChinese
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

	public static string T(string english)
	{
		if (string.IsNullOrEmpty(english) || !DebugText.UseChinese)
		{
			return english;
		}
		string result;
		if (DebugText.Exact.TryGetValue(english, out result))
		{
			return result;
		}
		string text = english;
		for (int i = 0; i < DebugText.Fragments.Length; i += 2)
		{
			text = text.Replace(DebugText.Fragments[i], DebugText.Fragments[i + 1]);
		}
		return text;
	}

	private static readonly Dictionary<string, string> Exact = new Dictionary<string, string>
	{
		{ "Reset progress", "重置进度" },
		{ "1-star all levels", "所有关卡一星" },
		{ "3-stars all but one", "除一关外全部三星" },
		{ "3-stars all", "所有关卡三星" },
		{ "Sandbox all starboxes", "沙盒星星箱全部收集" },
		{ "Unlimited Sandbox Parts", "沙盒零件无限" },
		{ "Set low target FPS", "目标帧率设为低（25）" },
		{ "Set default target FPS", "目标帧率恢复默认（60）" },
		{ "Unlock all levels", "解锁全部关卡" },
		{ "Restore IAPs", "恢复内购" },
		{ "Reset IAPs", "重置内购" },
		{ "Add 10 Autobuilds", "增加 10 次自动建造" },
		{ "Add Wooden crate", "添加木箱" },
		{ "Add Metal crate", "添加铁箱" },
		{ "Add Golden crate", "添加金箱" },
		{ "Add 10 Glue, Magnet, Turbo and NightVision", "胶水、磁铁、涡轮、夜视镜各加 10 个" },
		{ "Unlock all sandboxes", "解锁全部沙盒" },
		{ "Unlock Field of Dreams", "解锁「梦想之地」" },
		{ "Unlock Little Pig Adventure", "解锁「小猪大冒险」" },
		{ "Unlock iOS Full version", "解锁 iOS 完整版" },
		{ "Mimic 1.8.0 install version. Game needs to be restarted.", "模拟 1.8.0 安装版本（需重启游戏）" },
		{ "Unlock & 3-star Race Levels except for last", "解锁赛道关卡并三星（最后一关除外）" },
		{ "Add some desserts", "添加一些甜点" },
		{ "Enable basic mechanic", "启用基础机械师" },
		{ "Test Force Update. You must relaunch the app manually", "测试强制更新（需手动重启游戏）" },
		{ "Test Optional Update. You must relaunch the app manually", "测试可选更新（需手动重启游戏）" },
		{ "Unlock All Free Levels", "解锁全部免费关卡" },
		{ "Reset snout intro", "重置猪鼻币介绍" },
		{ "Add 1000 snout coins", "增加 1000 猪鼻币" },
		{ "Add 100 scrap", "增加 100 废料" },
		{ "Unlock all custom parts", "解锁全部定制零件" },
		{ "Unlock all Common parts", "解锁全部普通零件" },
		{ "Unlock all Rare parts", "解锁全部稀有零件" },
		{ "Unlock all Epic parts", "解锁全部史诗零件" },
		{ "Unlock all Legendary parts", "解锁全部传说零件" },
		{ "Unlock all craftable items", "解锁全部可制作物品" },
		{ "Reset Workshop Tutorial", "重置工坊教程" },
		{ "Reset Crate Craze popup", "重置宝箱狂欢弹窗" },
		{ "Don't process purchases", "不处理购买" },
		{ "Do process purchases", "处理购买" },
		{ "CRASH CLIENT", "让客户端崩溃" },
		{ "Force Garbage Collection", "强制垃圾回收" },
		{ "Use faster notification schedule", "使用加速通知计划" },
		{ "Use realtime notification schedule", "使用实时通知计划" },
		{ "Clear PlayerPrefs", "清空 PlayerPrefs" },
		{ "Get all but one customizations", "获得除一个外的全部外观" },
		{ "Reset level to 1", "等级重置为 1" },
		{ "Set level to 5", "等级设为 5" },
		{ "Enable rank cheat", "启用排名作弊" },
		{ "Reset cup cheats", "重置奖杯作弊" },
		{ "Generate test leaderboard", "生成测试排行榜" },
		{ "Clear test leaderboard", "清除测试排行榜" },
		{ "Reset alien machine", "重置外星机器" },
		{ "Reset Cake Race unlock", "重置蛋糕赛解锁" },
		{ "Skip cake race tutorial", "跳过蛋糕赛教程" },
		{ "Back to Main Menu", "返回主菜单" },
		{ "Open Cheats", "打开作弊菜单" },
		{ "sir", "阁下" }
	};

	// Pairs of (English fragment, Chinese) for labels assembled at run time.
	private static readonly string[] Fragments = new string[]
	{
		"Toggle game mode:", "切换游戏模式：",
		"Cake Race\nPreview Mode", "蛋糕赛\n预览模式",
		"None", "无",
		"Force local game configuration", "强制使用本地游戏配置",
		"(requires restart)", "（需重启）",
		"Reward Timer Toggle", "奖励计时切换",
		"Reward time / Reset time", "奖励时间 / 重置时间",
		"Current cup:", "当前奖杯：",
		"Next cup:", "下一个奖杯：",
		"Current Rank:", "当前排名：",
		"Lower rank?", "降低排名？",
		"Advance to next Cup", "晋级到下一个奖杯",
		"Test leaderboard amount:", "测试排行榜人数：",
		"Cheat player rank: ", "作弊玩家排名：",
		"Jolly good day, ", "祝您日安，",
		"Debug ", "调试 "
	};
}
