using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;

// The tests cannot reference Assembly-CSharp, so every call into the game's
// save code goes through the editor-only SaveCompatTestSupport class.
public static class SaveCompatFixture
{
	public const string ProgressKey = "56SA%FG42Dv5#4aG67f2";
	public const string PlayerKey = "player-1z9dD2wS2,h";
	public const string AchievementKey = "fHHg5#%3RRfnJi78&%lP?65";
	public const string ContraptionKey = "3b91A049Ca7HvSjhxT35";

	private const string SupportTypeName = "SaveCompatTestSupport, Assembly-CSharp";
	private static readonly Type SupportType = Type.GetType(SupportTypeName, throwOnError: true);
	private static readonly string FixtureDirectory = Path.Combine(Application.dataPath, "Tests", "SaveCompat", "Fixtures");

	public static byte[] ReadFixture(string name)
	{
		string path = Path.Combine(FixtureDirectory, name);
		Assert.That(File.Exists(path), Is.True, "Missing save compatibility fixture: " + path);
		return File.ReadAllBytes(path);
	}

	public static void AssertSha1Prefix(byte[] fileBytes)
	{
		Assert.That(fileBytes.Length, Is.GreaterThan(20), "Encrypted save file is too short to contain a SHA1 prefix.");
		var expected = new byte[20];
		Array.Copy(fileBytes, expected, expected.Length);
		using (SHA1 sha1 = SHA1.Create())
		{
			byte[] actual = sha1.ComputeHash(fileBytes, 20, fileBytes.Length - 20);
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

	public static byte[] WriteAchievements(string path)
	{
		return (byte[])Invoke("WriteAchievements", path);
	}

	public static byte[] LoadAndSaveAchievements(string sourcePath, string destinationPath)
	{
		return (byte[])Invoke("LoadAndSaveAchievements", sourcePath, destinationPath);
	}

	public static string ContraptionFileName()
	{
		return (string)Invoke("ContraptionFileName");
	}

	public static byte[] WriteContraption(string directory)
	{
		return (byte[])Invoke("WriteContraption", directory);
	}

	public static byte[] LoadAndSaveContraption(string sourceDirectory, string destinationDirectory)
	{
		return (byte[])Invoke("LoadAndSaveContraption", sourceDirectory, destinationDirectory);
	}

	public static string[] ReadContraption(string directory)
	{
		return (string[])Invoke("ReadContraption", directory);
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

	public static void WithInvariantCulture(Action action)
	{
		WithCulture(string.Empty, action);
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
