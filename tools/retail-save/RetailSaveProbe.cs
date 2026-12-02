using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using CakeRace;
using UnityEngine;

// Compiled against the retail 2.3.6 assemblies and copied into the retail
// Assembly-CSharp.dll by RetailSavePatcher. It drives the same save entry
// points the game uses in normal play.
public static class RetailSaveProbe
{
	private static int s_ticks;
	private static int s_started;
	private static int s_done;
	private static StringBuilder s_report;
	private static StringBuilder s_manifest;

	public static void Boot()
	{
		Debug.Log("RETAIL_SAVE|boot");
		try
		{
			WriteMarker("retail-save-boot.txt", "boot\n");
		}
		catch
		{
		}
	}

	public static void Tick()
	{
		if (s_done != 0)
		{
			return;
		}
		if (!GameManager.Initialized || !GameProgress.Initialized)
		{
			return;
		}
		s_ticks++;
		if (s_ticks < 180 || s_started != 0)
		{
			return;
		}
		s_started = 1;
		try
		{
			Run();
			s_done = 1;
		}
		catch (Exception exception)
		{
			s_done = 2;
			Debug.LogError("RETAIL_SAVE|error|" + exception);
			try
			{
				WriteMarker("retail-save-error.txt", exception.ToString());
			}
			catch
			{
			}
		}
	}

	private static void Run()
	{
		s_report = new StringBuilder();
		s_manifest = new StringBuilder();
		ManifestLine("probe", "version", "String", "retail-save-v1");
		AddLine("probe=retail-save-v1");
		AddLine("unity=" + Application.unityVersion);
		AddLine("version=" + Application.version);
		AddLine("persistentDataPath=" + Application.persistentDataPath);

		GameData data = GameManager.Instance.gameData;
		string[] levels = new string[4];
		int[] stars = new int[4];
		stars[0] = 3;
		stars[1] = 2;
		stars[2] = 1;
		stars[3] = 3;
		float[] times = new float[4];
		times[0] = 12.34f;
		times[1] = 45.67f;
		times[2] = 78.9f;
		times[3] = 123.45f;
		int[] episodeIndices = new int[4];
		episodeIndices[0] = 0;
		episodeIndices[1] = 1;
		episodeIndices[2] = 3;
		episodeIndices[3] = 5;
		for (int i = 0; i < levels.Length; i++)
		{
			levels[i] = PickLevel(data, episodeIndices[i], i);
			AddLine("level." + i + ".scene=" + levels[i]);
			AddLine("level." + i + ".stars=" + stars[i]);
			AddLine("level." + i + ".time=" + FormatFloat(times[i]));
			AddLine("level." + i + ".challenge0=1");
			AddLine("level." + i + ".challenge1=" + ((i % 2 == 0) ? 2 : 1));

			GameProgress.SetLevelCompleted(levels[i]);
			GameProgress.SetInt(levels[i] + "_stars", stars[i], GameProgress.Location.Local);
			GameProgress.SetBestTime(levels[i], times[i]);
			GameProgress.SetChallengeCompleted(levels[i], 0, true, false);
			GameProgress.SetChallengeCompleted(levels[i], 1, true, i % 2 == 0);

			ManifestLine("progress", levels[i] + "_completed", "Int32", "1");
			ManifestLine("progress", levels[i] + "_stars", "Int32", stars[i].ToString(CultureInfo.InvariantCulture));
			ManifestLine("progress", levels[i] + "_time", "Single", FormatFloat(times[i]));
			ManifestLine("progress", levels[i] + "_challenge_0", "Int32", "1");
			ManifestLine("progress", levels[i] + "_challenge_1", "Int32", (i % 2 == 0) ? "2" : "1");
		}

		string firstEpisode = PickEpisodeName(data, 0);
		if (!string.IsNullOrEmpty(firstEpisode))
		{
			GameProgress.SetEpisodeThreeStarred(firstEpisode, true);
			AddLine("episode.0.threeStarred=" + firstEpisode);
			ManifestLine("progress", firstEpisode + "_3starred", "Boolean", "True");
		}

		GameProgress.SetSnoutCoinCount(1234);
		GameProgress.SetScrapCount(567);
		GameProgress.SetBluePrintCount(4);
		GameProgress.SetSuperGlueCount(2);
		GameProgress.SetSuperMagnetCount(3);
		GameProgress.SetTurboChargeCount(1);
		GameProgress.SetNightVisionCount(2);
		GameProgress.AddSecretSkull();
		GameProgress.AddSecretSkull();
		GameProgress.AddSecretStatue();
		AddLine("snoutCoins=" + GameProgress.SnoutCoinCount());
		AddLine("scrap=" + GameProgress.ScrapCount());
		AddLine("blueprints=" + GameProgress.BluePrintCount());
		AddLine("superGlue=" + GameProgress.SuperGlueCount());
		AddLine("superMagnet=" + GameProgress.SuperMagnetCount());
		AddLine("turbo=" + GameProgress.TurboChargeCount());
		AddLine("nightVision=" + GameProgress.NightVisionCount());
		AddLine("skulls=" + GameProgress.SecretSkullCount());
		AddLine("statues=" + GameProgress.SecretStatueCount());
		ManifestLine("progress", "SnoutCoins", "Int32", "1284");
		ManifestLine("progress", "Scrap", "Int32", "592");
		ManifestLine("progress", "Blueprints_Available", "Int32", "4");
		ManifestLine("progress", "SuperGlue_Available", "Int32", "2");
		ManifestLine("progress", "SuperMagnet_Available", "Int32", "4");
		ManifestLine("progress", "TurboCharge_Available", "Int32", "1");
		ManifestLine("progress", "NightVisions_Available", "Int32", "2");
		ManifestLine("progress", "SkullsCollected", "Int32", "2");
		ManifestLine("progress", "StatuesFound", "Int32", "1");

		GameProgress.SetSandboxUnlocked("S-1", true);
		GameProgress.AddSandboxStar("S-1", "star_1", true);
		GameProgress.AddSandboxStar("S-1", "star_2", false);
		GameProgress.AddPartBox("S-1", "box_1");
		GameProgress.AddSandboxParts(BasePart.PartType.Engine, 2, true);
		GameProgress.AddSandboxParts(BasePart.PartType.CartWheel, 4, true);
		GameProgress.AddSandboxParts(BasePart.PartType.Balloon, 3, false);
		AddLine("sandbox.S-1.unlocked=" + GameProgress.GetSandboxUnlocked("S-1"));
		AddLine("sandbox.S-1.stars=" + GameProgress.SandboxStarCount("S-1"));
		AddLine("sandbox.S-1.partBox=" + GameProgress.HasPartBox("S-1", "box_1"));
		AddLine("sandbox.Engine=" + GameProgress.GetSandboxPartCount(BasePart.PartType.Engine));
		AddLine("sandbox.CartWheel=" + GameProgress.GetSandboxPartCount(BasePart.PartType.CartWheel));
		AddLine("sandbox.Balloon=" + GameProgress.GetSandboxPartCount(BasePart.PartType.Balloon));
		ManifestLine("progress", "sandbox_unlocked_S-1", "Boolean", "True");
		ManifestLine("progress", "S-1_stars", "Int32", "2");
		ManifestLine("progress", "S-1_star_star_1", "Int32", "2");
		ManifestLine("progress", "S-1_star_star_2", "Int32", "1");
		ManifestLine("progress", "S-1_part_box_1", "Int32", "1");
		ManifestLine("progress", "part_Engine", "Int32", "2");
		ManifestLine("progress", "part_CartWheel", "Int32", "4");
		ManifestLine("progress", "part_Balloon", "Int32", "3");

		GameProgress.SetRaceLevelUnlocked("R-1", true);
		GameProgress.SetRaceLevelUnlockedStars(12);
		GameProgress.SetBestTime("R-1", 88.8f);
		AddLine("race.R-1.unlocked=" + GameProgress.GetRaceLevelUnlocked("R-1"));
		AddLine("race.R-1.stars=" + GameProgress.GetRaceLevelUnlockedStars());
		AddLine("race.R-1.time=" + FormatFloat(GameProgress.GetBestTime("R-1")));
		ManifestLine("progress", "race_level_unlocked_R-1", "Boolean", "True");
		ManifestLine("progress", "race_level_unlocked_stars", "Int32", "12");
		ManifestLine("progress", "R-1_time", "Single", "88.8");

		GameProgress.AddLootcrate(LootCrateType.Wood, 2);
		GameProgress.RemoveLootcrate(LootCrateType.Wood);
		GameProgress.AddScrap(25);
		GameProgress.AddSuperMagnet(1);
		GameProgress.SetSnoutCoinCount(GameProgress.SnoutCoinCount() + 50);
		AddLine("crate.Wood.remaining=" + GameProgress.GetLootcrateAmount(LootCrateType.Wood));
		AddLine("crate.award.scrap=25");
		AddLine("crate.award.magnet=1");
		AddLine("crate.award.coins=50");
		AddLine("final.SnoutCoins=" + GameProgress.SnoutCoinCount());
		AddLine("final.Scrap=" + GameProgress.ScrapCount());
		AddLine("final.SuperMagnet=" + GameProgress.SuperMagnetCount());
		ManifestLine("progress", "Crate_amount_Wood", "Int32", "1");

		WritePersonalBest();
		WriteSettings();
		WriteContraption(levels[0]);

		GameProgress.Save();
		UserSettings.Save();
		// Unity 2017 has no PlayerPrefs.Save(); the SharedPreferences editor
		// writes the file itself. This key proves the file was written.
		PlayerPrefs.SetString("retail_save_probe", "1");

		AddLine("done=1");
		string report = s_report.ToString();
		WriteMarker("retail-save-probe.txt", report);
		WriteMarker("retail-save-manifest.txt", s_manifest.ToString());
		WriteMarker("retail-save-done.txt", "done\n");
	}

	private static string PickLevel(GameData data, int episodeIndex, int fallbackIndex)
	{
		if (data != null && data.m_episodeLevels != null && data.m_episodeLevels.Count > 0)
		{
			int index = episodeIndex;
			if (index >= data.m_episodeLevels.Count)
			{
				index = fallbackIndex % data.m_episodeLevels.Count;
			}
			Episode episode = data.m_episodeLevels[index];
			if (episode != null && episode.LevelInfos != null && episode.LevelInfos.Count > 0)
			{
				return episode.LevelInfos[0].sceneName;
			}
		}
		return "retail_probe_level_" + fallbackIndex;
	}

	private static string PickEpisodeName(GameData data, int index)
	{
		if (data != null && data.m_episodeLevels != null && data.m_episodeLevels.Count > index && data.m_episodeLevels[index] != null)
		{
			return data.m_episodeLevels[index].Name;
		}
		return string.Empty;
	}

	private static void WritePersonalBest()
	{
		Dictionary<int, int> collectTimes = new Dictionary<int, int>();
		collectTimes.Add(-1, 560);
		collectTimes.Add(0, 120);
		collectTimes.Add(1, 340);
		CakeRaceReplay replay = new CakeRaceReplay("probe-track-0", "RetailProbe", 7, false, collectTimes);
		string json = replay.TrimmedString();
		MethodInfo method = typeof(CakeRaceMode).GetMethod("SavePersonalBest", BindingFlags.NonPublic | BindingFlags.Instance);
		if (method != null)
		{
			object mode = FormatterServices.GetUninitializedObject(typeof(CakeRaceMode));
			method.Invoke(mode, new object[] { 0, json });
			AddLine("cake.track0.method=SavePersonalBest");
		}
		else
		{
			GameProgress.SetString("cake_race_track_0_pb_replay", json, GameProgress.Location.Local);
			AddLine("cake.track0.method=fallback-key");
		}
		AddLine("cake.track0.pb=true");
		AddLine("cake.track0.json=" + json);
		ManifestLine("cake", "0", json);
	}

	private static void WriteSettings()
	{
		if (Singleton<AudioManager>.IsInstantiated())
		{
			AudioManager audio = Singleton<AudioManager>.Instance;
			if (!audio.AudioMuted)
			{
				audio.ToggleMute();
			}
			AddLine("settings.AudioMuted=" + audio.AudioMuted);
		}
		UserSettings.SetBool("AudioMuted", true);
		UserSettings.SetFloat("MusicVolume", 0.25f);
		// Retail 2.3.6 follows the system language and has no persisted
		// language field. This key records the requested override through the
		// same SettingsData wrapper a settings screen would use.
		UserSettings.SetString("locale", "de-DE");
		UserSettings.Save();
		AddLine("settings.MusicVolume=" + FormatFloat(UserSettings.GetFloat("MusicVolume", 0f)));
		AddLine("settings.locale=" + UserSettings.GetString("locale", string.Empty));
		ManifestLine("settings", "AudioMuted", "Boolean", "True");
		ManifestLine("settings", "MusicVolume", "Single", "0.25");
		ManifestLine("settings", "locale", "String", "de-DE");
	}

	private static void WriteContraption(string levelName)
	{
		ContraptionDataset contraption = new ContraptionDataset();
		contraption.AddPart(0, 0, (int)BasePart.PartType.Pig, 0, BasePart.GridRotation.Deg_0, false);
		contraption.AddPart(1, 0, (int)BasePart.PartType.WoodenFrame, 0, BasePart.GridRotation.Deg_0, false);
		contraption.AddPart(2, 0, (int)BasePart.PartType.CartWheel, 0, BasePart.GridRotation.Deg_0, false);
		contraption.AddPart(0, 1, (int)BasePart.PartType.Balloon, 0, BasePart.GridRotation.Deg_0, false);
		contraption.AddPart(-1, 1, (int)BasePart.PartType.Engine, 0, BasePart.GridRotation.Deg_90, true);
		WPFPrefs.SaveContraptionDataset(levelName, contraption);
		AddLine("contraption.level=" + levelName);
		AddLine("contraption.file=" + WPFPrefs.ContraptionFileName(levelName));
		AddLine("contraption.parts=" + contraption.ContraptionDatasetList.Count);
		ManifestLine("contraption", levelName, WPFPrefs.ContraptionFileName(levelName), contraption.ContraptionDatasetList.Count.ToString(CultureInfo.InvariantCulture));
	}

	private static void ManifestLine(string section, params string[] parts)
	{
		if (s_manifest == null)
		{
			s_manifest = new StringBuilder();
		}
		s_manifest.Append(section);
		for (int i = 0; i < parts.Length; i++)
		{
			s_manifest.Append('|');
			s_manifest.Append(parts[i]);
		}
		s_manifest.Append('\n');
	}

	private static void AddLine(string line)
	{
		if (s_report == null)
		{
			s_report = new StringBuilder();
		}
		s_report.Append(line);
		s_report.Append('\n');
		Debug.Log("RETAIL_SAVE|" + line);
	}

	private static string FormatFloat(float value)
	{
		return value.ToString("R", CultureInfo.InvariantCulture);
	}

	private static void WriteMarker(string fileName, string contents)
	{
		File.WriteAllText(Path.Combine(Application.persistentDataPath, fileName), contents);
	}
}
