using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;

/// <summary>The save tests' entry point into the game's save code.</summary>
// The tests cannot reference Assembly-CSharp, so every call into the game's
// save code goes through the editor-only SaveCompatTestSupport class.
public static class SaveCompatFixture
{
	// The encrypted save starts with a SHA-1 hash of the ciphertext.
	private const int HashLength = 20;

	public const string ProgressKey = "56SA%FG42Dv5#4aG67f2";
	public const string PlayerKey = "player-1z9dD2wS2,h";
	public const string ContraptionKey = "3b91A049Ca7HvSjhxT35";

	private const string SupportTypeName = "RiseAndSwine.TestSupport.SaveCompatTestSupport, Assembly-CSharp";
	private static readonly Type SupportType = Type.GetType(SupportTypeName, throwOnError: true);
	private static readonly string FixtureDirectory = Path.Combine(Application.dataPath, "Tests", "SaveCompat", "Fixtures");

	public static byte[] ReadFixture(string name)
	{
		string path = Path.Combine(FixtureDirectory, name);
		Assert.That(File.Exists(path), Is.True, "Missing save compatibility fixture: " + path);
		return File.ReadAllBytes(path);
	}

	public static string ReadFixtureText(string name)
	{
		return Encoding.UTF8.GetString(ReadFixture(name));
	}

	public static string Sha256Hex(byte[] bytes)
	{
		using (SHA256 sha256 = SHA256.Create())
		{
			return BitConverter.ToString(sha256.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
		}
	}

	public static void AssertSha1Prefix(byte[] fileBytes)
	{
		Assert.That(fileBytes.Length, Is.GreaterThan(HashLength), "Encrypted save file is too short to contain a SHA1 prefix.");
		var expected = new byte[HashLength];
		Array.Copy(fileBytes, expected, expected.Length);
		using (SHA1 sha1 = SHA1.Create())
		{
			byte[] actual = sha1.ComputeHash(fileBytes, HashLength, fileBytes.Length - HashLength);
			Assert.That(expected, Is.EqualTo(actual), "The SHA1 check prefix does not match the ciphertext.");
		}
	}

	public static byte[] Encrypt(string key, byte[] plainText, bool prefixHash)
	{
		return (byte[])Invoke("Encrypt", key, plainText, prefixHash);
	}

	public static byte[] Decrypt(string key, byte[] fileBytes, int offset)
	{
		return (byte[])Invoke("Decrypt", key, fileBytes, offset);
	}

	public static byte[] WriteProgressSettings(string path, string key)
	{
		return (byte[])Invoke("WriteProgressSettings", path, key);
	}

	public static byte[] WriteProgressXml(string path)
	{
		return (byte[])Invoke("WriteProgressXml", path);
	}

	public static byte[] LoadAndSaveProgress(string sourcePath, string destinationPath, string key)
	{
		return (byte[])Invoke("LoadAndSaveProgress", sourcePath, destinationPath, key);
	}

	public static byte[] WriteSettingsXml(string path)
	{
		return (byte[])Invoke("WriteSettingsXml", path);
	}

	public static byte[] LoadAndSaveSettingsXml(string sourcePath, string destinationPath)
	{
		return (byte[])Invoke("LoadAndSaveSettingsXml", sourcePath, destinationPath);
	}

	public static string ContraptionFileName()
	{
		return (string)Invoke("ContraptionFileName");
	}

	public static byte[] WriteContraption(string directory)
	{
		return (byte[])Invoke("WriteContraption", directory);
	}

	public static string ContraptionFileName(string levelName)
	{
		return (string)Invoke("ContraptionFileName", levelName);
	}

	public static byte[] LoadAndSaveContraption(string sourceDirectory, string destinationDirectory)
	{
		return (byte[])Invoke("LoadAndSaveContraption", sourceDirectory, destinationDirectory);
	}

	public static byte[] LoadAndSaveContraption(string sourceDirectory, string destinationDirectory, string levelName)
	{
		return (byte[])Invoke("LoadAndSaveContraption", sourceDirectory, destinationDirectory, levelName);
	}

	public static string[] ReadContraption(string directory)
	{
		return (string[])Invoke("ReadContraption", directory);
	}

	public static string[] ReadContraption(string directory, string levelName)
	{
		return (string[])Invoke("ReadContraption", directory, levelName);
	}

	public static string[] ReadContraptionPartTypeNames(string directory, string levelName)
	{
		return (string[])Invoke("ReadContraptionPartTypeNames", directory, levelName);
	}

	public static object LoadProgressForTest(string path)
	{
		return Invoke("LoadProgressForTest", path);
	}

	public static void RestoreProgress(object previous)
	{
		Invoke("RestoreProgress", previous);
	}

	public static object[] WriteTimerProgressXml(string path, string firstTimerId, int firstDate, string secondTimerId, int secondDate, string missingTimerId)
	{
		return (object[])Invoke("WriteTimerProgressXml", path, firstTimerId, firstDate, secondTimerId, secondDate, missingTimerId);
	}

	public static int ProgressInt(string key, int fallback)
	{
		return (int)Invoke("ProgressInt", key, fallback);
	}

	public static float ProgressFloat(string key, float fallback)
	{
		return (float)Invoke("ProgressFloat", key, fallback);
	}

	public static string ProgressString(string key, string fallback)
	{
		return (string)Invoke("ProgressString", key, fallback);
	}

	public static bool ProgressBool(string key, bool fallback)
	{
		return (bool)Invoke("ProgressBool", key, fallback);
	}

	public static int ProgressSnoutCoins()
	{
		return (int)Invoke("ProgressSnoutCoins");
	}

	public static int ProgressScrap()
	{
		return (int)Invoke("ProgressScrap");
	}

	public static int ProgressBlueprints()
	{
		return (int)Invoke("ProgressBlueprints");
	}

	public static int ProgressSuperGlue()
	{
		return (int)Invoke("ProgressSuperGlue");
	}

	public static int ProgressSuperMagnet()
	{
		return (int)Invoke("ProgressSuperMagnet");
	}

	public static int ProgressTurboCharge()
	{
		return (int)Invoke("ProgressTurboCharge");
	}

	public static int ProgressNightVision()
	{
		return (int)Invoke("ProgressNightVision");
	}

	public static int ProgressSkulls()
	{
		return (int)Invoke("ProgressSkulls");
	}

	public static int ProgressStatues()
	{
		return (int)Invoke("ProgressStatues");
	}

	public static bool ProgressLevelCompleted(string levelName)
	{
		return (bool)Invoke("ProgressLevelCompleted", levelName);
	}

	public static bool ProgressChallengeCompleted(string levelName, int challengeNumber)
	{
		return (bool)Invoke("ProgressChallengeCompleted", levelName, challengeNumber);
	}

	public static bool ProgressCollectedSnoutCoins(string levelName, int challengeNumber)
	{
		return (bool)Invoke("ProgressCollectedSnoutCoins", levelName, challengeNumber);
	}

	public static bool ProgressEpisodeThreeStarred(string episode)
	{
		return (bool)Invoke("ProgressEpisodeThreeStarred", episode);
	}

	public static float ProgressBestTime(string levelName)
	{
		return (float)Invoke("ProgressBestTime", levelName);
	}

	public static int ProgressSandboxStarCount(string levelName)
	{
		return (int)Invoke("ProgressSandboxStarCount", levelName);
	}

	public static int ProgressSandboxStarCollectCount(string levelName, string starName)
	{
		return (int)Invoke("ProgressSandboxStarCollectCount", levelName, starName);
	}

	public static bool ProgressHasPartBox(string levelName, string partBoxName)
	{
		return (bool)Invoke("ProgressHasPartBox", levelName, partBoxName);
	}

	public static int ProgressSandboxPartCount(string partTypeName)
	{
		return (int)Invoke("ProgressSandboxPartCount", partTypeName);
	}

	public static bool ProgressRaceLevelUnlocked(string identifier)
	{
		return (bool)Invoke("ProgressRaceLevelUnlocked", identifier);
	}

	public static int ProgressRaceLevelUnlockedStars()
	{
		return (int)Invoke("ProgressRaceLevelUnlockedStars");
	}

	public static int ProgressLootcrateAmount(string crateTypeName)
	{
		return (int)Invoke("ProgressLootcrateAmount", crateTypeName);
	}

	public static bool SettingsBool(string path, string key, bool fallback)
	{
		return (bool)Invoke("SettingsBool", path, key, fallback);
	}

	public static float SettingsFloat(string path, string key, float fallback)
	{
		return (float)Invoke("SettingsFloat", path, key, fallback);
	}

	public static string SettingsString(string path, string key, string fallback)
	{
		return (string)Invoke("SettingsString", path, key, fallback);
	}

	public static string CreateTempDirectory()
	{
		string path = Path.Combine(
			Path.GetTempPath(),
			"rise-and-swine-savecompat-tests-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(path);
		return path;
	}

	public static void DeleteTempDirectory(string path)
	{
		if (Directory.Exists(path))
		{
			Directory.Delete(path, true);
		}
	}

	public static void WithCulture(string cultureName, Action action)
	{
		CultureInfo previousCulture = CultureInfo.CurrentCulture;
		CultureInfo previousUiCulture = CultureInfo.CurrentUICulture;
		try
		{
			CultureInfo culture = new CultureInfo(cultureName);
			CultureInfo.CurrentCulture = culture;
			CultureInfo.CurrentUICulture = culture;
			action();
		}
		finally
		{
			CultureInfo.CurrentCulture = previousCulture;
			CultureInfo.CurrentUICulture = previousUiCulture;
		}
	}

	private static object Invoke(string methodName, params object[] arguments)
	{
		MethodInfo method = null;
		foreach (MethodInfo candidate in SupportType.GetMethods(BindingFlags.Public | BindingFlags.Static))
		{
			if (candidate.Name == methodName && candidate.GetParameters().Length == arguments.Length)
			{
				method = candidate;
				break;
			}
		}
		Assert.That(method, Is.Not.Null, "Missing SaveCompatTestSupport." + methodName);
		try
		{
			return method.Invoke(null, arguments);
		}
		catch (TargetInvocationException exception) when (exception.InnerException != null)
		{
			ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
			throw;
		}
	}
}
