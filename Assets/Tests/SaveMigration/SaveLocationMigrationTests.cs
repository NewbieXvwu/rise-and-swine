using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

// SaveLocationMigration on temporary folders only; the real save folders and
// PlayerPrefs are never touched (Run, which writes PlayerPrefs, is not called).
public sealed class SaveLocationMigrationTests
{
	private const string StartupTypeName = "SaveLocationStartup, Assembly-CSharp";

	private string m_root;
	private string m_old;
	private string m_new;

	[SetUp]
	public void SetUp()
	{
		m_root = Path.Combine(Path.GetTempPath(), "rise-and-swine-migration-tests-" + Guid.NewGuid().ToString("N"));
		m_old = Path.Combine(m_root, "old");
		m_new = Path.Combine(m_root, "new");
		Directory.CreateDirectory(m_root);
	}

	[TearDown]
	public void TearDown()
	{
		if (Directory.Exists(m_root))
		{
			Directory.Delete(m_root, true);
		}
	}

	[Test]
	public void ProjectSettingsUseTheNamesTheMigrationExpects()
	{
		// The migration only runs when the player has these names, and derives
		// the old Windows and Linux folders from them.
		Assert.That(PlayerSettings.companyName, Is.EqualTo(SaveLocationMigration.CompanyName));
		Assert.That(PlayerSettings.productName, Is.EqualTo(SaveLocationMigration.ProductName));
	}

	[Test]
	public void OldSaveIsCopiedWhenOnlyTheOldLocationHasOne()
	{
		Write(m_old, "Progress.dat", "progress");
		Write(m_old, "Progress.dat.bak", "backup");
		Write(m_old, "Settings.xml", "settings");
		Write(m_old, "Achievements.xml", "achievements");
		Write(m_old, "contraptions/7A6B81C9B29161495E84.contraption", "contraption");
		// Unity's own files stay behind.
		Write(m_old, "prefs", "<unity_prefs />");
		Write(m_old, "Player.log", "log");
		Write(m_old, "Unity/cache", "cache");
		Dictionary<string, string> before = Snapshot(m_old);

		SaveLocationMigration.Result result = SaveLocationMigration.Migrate(new[] { m_old }, m_new, AcceptAll);

		Assert.That(result, Is.Not.Null);
		Assert.That(result.Source, Is.EqualTo(m_old));
		Assert.That(Snapshot(m_new), Is.EqualTo(new Dictionary<string, string>
		{
			["Achievements.xml"] = "achievements",
			["Progress.dat"] = "progress",
			["Progress.dat.bak"] = "backup",
			["Settings.xml"] = "settings",
			["contraptions/7A6B81C9B29161495E84.contraption"] = "contraption",
		}));
		Assert.That(result.Copied.Last(), Is.EqualTo("Progress.dat"), "Progress.dat must be copied last.");
		Assert.That(result.Kept, Is.Empty);
		Assert.That(result.Failed, Is.Empty);
		Assert.That(Snapshot(m_old), Is.EqualTo(before), "The old location must not change.");
	}

	[Test]
	public void NothingIsCopiedWhenOnlyTheNewLocationHasASave()
	{
		Write(m_new, "Progress.dat", "new progress");
		Dictionary<string, string> before = Snapshot(m_new);

		Assert.That(SaveLocationMigration.Migrate(new[] { m_old }, m_new, AcceptAll), Is.Null);
		Assert.That(Snapshot(m_new), Is.EqualTo(before));
		Assert.That(Directory.Exists(m_old), Is.False);
	}

	[Test]
	public void NewerSaveIsNeverReplacedWhenBothLocationsHaveOne()
	{
		Write(m_old, "Progress.dat", "old progress");
		Write(m_old, "contraptions/A.contraption", "old contraption");
		Write(m_new, "Progress.dat", "new progress");
		Dictionary<string, string> oldBefore = Snapshot(m_old);
		Dictionary<string, string> newBefore = Snapshot(m_new);

		Assert.That(SaveLocationMigration.Migrate(new[] { m_old }, m_new, AcceptAll), Is.Null);
		Assert.That(Snapshot(m_new), Is.EqualTo(newBefore));
		Assert.That(Snapshot(m_old), Is.EqualTo(oldBefore));
	}

	[Test]
	public void NothingHappensWhenNeitherLocationHasASave()
	{
		Assert.That(SaveLocationMigration.Migrate(new[] { m_old }, m_new, AcceptAll), Is.Null);
		Assert.That(Directory.Exists(m_new), Is.False, "No folder may be created when there is nothing to copy.");
	}

	[Test]
	public void FilesAlreadyInTheNewLocationAreKept()
	{
		// A new build that was started but never saved progress: Settings.xml
		// and a contraption exist, Progress.dat does not.
		Write(m_old, "Progress.dat", "old progress");
		Write(m_old, "Settings.xml", "old settings");
		Write(m_old, "contraptions/A.contraption", "old A");
		Write(m_old, "contraptions/B.contraption", "old B");
		Write(m_new, "Settings.xml", "new settings");
		Write(m_new, "contraptions/A.contraption", "new A");

		SaveLocationMigration.Result result = SaveLocationMigration.Migrate(new[] { m_old }, m_new, AcceptAll);

		Assert.That(result, Is.Not.Null);
		Assert.That(Snapshot(m_new), Is.EqualTo(new Dictionary<string, string>
		{
			["Progress.dat"] = "old progress",
			["Settings.xml"] = "new settings",
			["contraptions/A.contraption"] = "new A",
			["contraptions/B.contraption"] = "old B",
		}));
		Assert.That(result.Kept, Is.EquivalentTo(new[] { "Settings.xml", Path.Combine("contraptions", "A.contraption") }));
	}

	[Test]
	public void AnInterruptedCopyIsFinishedOnTheNextStart()
	{
		// The previous attempt stopped after the other files: no Progress.dat
		// yet, only the partial copy.
		Write(m_old, "Progress.dat", "progress");
		Write(m_old, "Settings.xml", "settings");
		Write(m_new, "Settings.xml", "settings");
		Write(m_new, "Progress.dat.migrating", "prog");

		SaveLocationMigration.Result result = SaveLocationMigration.Migrate(new[] { m_old }, m_new, AcceptAll);

		Assert.That(result, Is.Not.Null);
		Assert.That(Snapshot(m_new), Is.EqualTo(new Dictionary<string, string>
		{
			["Progress.dat"] = "progress",
			["Settings.xml"] = "settings",
		}));
	}

	[Test]
	public void AFolderWithoutAGameSaveIsSkipped()
	{
		string foreign = Path.Combine(m_root, "foreign");
		Write(foreign, "Progress.dat", "another game");
		Write(m_old, "Progress.dat", "progress");

		LogAssert.Expect(LogType.Warning, new Regex("foreign has no readable save"));
		SaveLocationMigration.Result result = SaveLocationMigration.Migrate(
			new[] { Path.Combine(m_root, "missing"), foreign, m_old },
			m_new,
			directory => directory != foreign);

		Assert.That(result.Source, Is.EqualTo(m_old));
		Assert.That(Snapshot(m_new), Is.EqualTo(new Dictionary<string, string> { ["Progress.dat"] = "progress" }));
	}

	[Test]
	public void OnlyAGameProgressFileCountsAsASave()
	{
		Func<string, bool> isGameSave = GameSaveCheck();
		string fixtures = Path.Combine(Application.dataPath, "Tests", "SaveCompat", "Fixtures");

		Write(m_old, "Settings.xml", "settings");
		Assert.That(isGameSave(m_old), Is.False, "Settings.xml alone is not a save.");

		File.Copy(Path.Combine(fixtures, "Progress.dat.bytes"), Path.Combine(m_old, "Progress.dat"));
		Assert.That(isGameSave(m_old), Is.True, "The golden Progress.dat is a save.");

		string backupOnly = Path.Combine(m_root, "backup");
		Write(backupOnly, "Progress.dat", "truncated");
		File.Copy(Path.Combine(fixtures, "Progress.dat.bytes"), Path.Combine(backupOnly, "Progress.dat.bak"));
		Assert.That(isGameSave(backupOnly), Is.True, "SettingsData falls back to Progress.dat.bak, so it counts.");

		// Correct SHA1 prefix, different key: what another Unity game in
		// com.Company.ProductName would look like at best.
		string otherKey = Path.Combine(m_root, "other");
		Directory.CreateDirectory(otherKey);
		File.Copy(Path.Combine(fixtures, "Progress.player-1.dat.bytes"), Path.Combine(otherKey, "Progress.dat"));
		Assert.That(isGameSave(otherKey), Is.False);

		string garbage = Path.Combine(m_root, "garbage");
		Directory.CreateDirectory(garbage);
		File.WriteAllBytes(Path.Combine(garbage, "Progress.dat"), Enumerable.Range(0, 200).Select(i => (byte)i).ToArray());
		Assert.That(isGameSave(garbage), Is.False);
	}

	[Test]
	public void WindowsAndLinuxLookUnderTheOldCompanyAndProductName()
	{
		string root = Path.Combine(m_root, "LocalLow");
		string current = Path.Combine(root, "NewbieXvwu", "Rise and Swine");
		string[] expected =
		{
			Path.Combine(root, "Rovio Entertainment Ltd.", "Bad Piggies"),
			Path.Combine(root, "Rovio Entertainment Ltd", "Bad Piggies"),
			Path.Combine(root, "Rovio Entertainment Ltd_", "Bad Piggies"),
		};
		foreach (RuntimePlatform platform in new[] { RuntimePlatform.WindowsPlayer, RuntimePlatform.LinuxPlayer })
		{
			Assert.That(SaveLocationMigration.OldLocations(platform, current, "com.newbiexvwu.riseandswine"), Is.EqualTo(expected), platform.ToString());
			Assert.That(SaveLocationMigration.OldLocations(platform, current + Path.DirectorySeparatorChar, "com.newbiexvwu.riseandswine"), Is.EqualTo(expected), platform + " with a trailing separator");
		}
	}

	[Test]
	public void WindowsWithAnUnexpectedFolderLooksNowhere()
	{
		LogAssert.Expect(LogType.Warning, new Regex("is not <company>/<product>"));
		Assert.That(SaveLocationMigration.OldLocations(RuntimePlatform.WindowsPlayer, Path.Combine(m_root, "Somewhere", "Else"), "com.newbiexvwu.riseandswine"), Is.Empty);
	}

	[Test]
	public void MacLooksUnderTheFirstBundleIdentifier()
	{
		string support = Path.Combine(m_root, "Application Support");
		Assert.That(
			SaveLocationMigration.OldLocations(RuntimePlatform.OSXPlayer, Path.Combine(support, "com.newbiexvwu.riseandswine"), "com.newbiexvwu.riseandswine"),
			Is.EqualTo(new[] { Path.Combine(support, "com.Company.ProductName") }));
	}

	[Test]
	public void MacUsingTheEditorFolderLooksUnderTheBundleIdentifier()
	{
		// Where the Editor has created <company>/<product>, the player uses it
		// instead of the bundle identifier folder it used before.
		string support = Path.Combine(m_root, "Application Support");
		Assert.That(
			SaveLocationMigration.OldLocations(RuntimePlatform.OSXPlayer, Path.Combine(support, "NewbieXvwu", "Rise and Swine"), "com.newbiexvwu.riseandswine"),
			Is.EqualTo(new[]
			{
				Path.Combine(support, "com.newbiexvwu.riseandswine"),
				Path.Combine(support, "com.Company.ProductName"),
			}));
	}

	[Test]
	public void PlatformsKeyedByIdentifierHaveNothingToMigrate()
	{
		foreach (RuntimePlatform platform in new[] { RuntimePlatform.IPhonePlayer, RuntimePlatform.Android, RuntimePlatform.WebGLPlayer, RuntimePlatform.OSXEditor })
		{
			Assert.That(SaveLocationMigration.OldLocations(platform, Path.Combine(m_root, "NewbieXvwu", "Rise and Swine"), "com.newbiexvwu.riseandswine"), Is.Empty, platform.ToString());
		}
	}

	[Test]
	public void LinuxPrefsAreReadFromUnitysXml()
	{
		Write(m_old, "prefs",
			"<unity_prefs version_major=\"1\" version_minor=\"1\">\n" +
			"\t<pref name=\"hatch_install_id\" type=\"string\">" + Convert.ToBase64String(Encoding.UTF8.GetBytes("e8a2ac297926441da1209b7169e58a8a")) + "</pref>\n" +
			"\t<pref name=\"unity.player_session_count\" type=\"string\">NDc=</pref>\n" +
			"\t<pref name=\"Screenmanager Resolution Width\" type=\"int\">1024</pref>\n" +
			"\t<pref name=\"non_ascii\" type=\"string\">" + Convert.ToBase64String(Encoding.UTF8.GetBytes("\u732A")) + "</pref>\n" +
			"</unity_prefs>\n");

		Dictionary<string, string> values = LegacyPlayerPrefs.ReadStrings(RuntimePlatform.LinuxPlayer, m_old, new[] { "hatch_install_id", "non_ascii", "absent" });

		Assert.That(values, Is.EqualTo(new Dictionary<string, string>
		{
			["hatch_install_id"] = "e8a2ac297926441da1209b7169e58a8a",
			["non_ascii"] = "\u732A",
		}));
	}

	[Test]
	public void LinuxPrefsOfAnotherTypeAreNotCopied()
	{
		Write(m_old, "prefs", "<unity_prefs version_major=\"1\" version_minor=\"1\">\n\t<pref name=\"hatch_install_id\" type=\"int\">3</pref>\n</unity_prefs>\n");
		LogAssert.Expect(LogType.Error, new Regex("hatch_install_id is not a string"));
		Assert.That(LegacyPlayerPrefs.ReadLinuxPrefs(Path.Combine(m_old, "prefs"), new[] { "hatch_install_id" }), Is.Empty);
	}

	[Test]
	public void WindowsValueNamesAndStringsAreDecoded()
	{
		Assert.That(LegacyPlayerPrefs.WindowsValueKey("hatch_install_id_h3581237432"), Is.EqualTo("hatch_install_id"));
		Assert.That(LegacyPlayerPrefs.WindowsValueKey("a_h1_h22"), Is.EqualTo("a_h1"));
		Assert.That(LegacyPlayerPrefs.WindowsValueKey("hatch_install_id"), Is.Null);
		Assert.That(LegacyPlayerPrefs.WindowsValueKey("hatch_install_id_h"), Is.Null);
		Assert.That(LegacyPlayerPrefs.WindowsValueKey("hatch_install_id_hx1"), Is.Null);

		byte[] data = Encoding.UTF8.GetBytes("e8a2ac29\0\0\0\0");
		Assert.That(LegacyPlayerPrefs.DecodeWindowsString(data, 9), Is.EqualTo("e8a2ac29"));
	}

	private static bool AcceptAll(string directory)
	{
		return true;
	}

	private static Func<string, bool> GameSaveCheck()
	{
		Type type = Type.GetType(StartupTypeName, throwOnError: true);
		MethodInfo method = type.GetMethod("IsGameSave", BindingFlags.Public | BindingFlags.Static);
		Assert.That(method, Is.Not.Null, "Missing SaveLocationStartup.IsGameSave");
		return (Func<string, bool>)Delegate.CreateDelegate(typeof(Func<string, bool>), method);
	}

	private static void Write(string directory, string relativePath, string text)
	{
		string path = Path.Combine(directory, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		File.WriteAllText(path, text);
	}

	// Relative path (with '/') -> contents of every file under directory.
	private static Dictionary<string, string> Snapshot(string directory)
	{
		Dictionary<string, string> files = new Dictionary<string, string>();
		if (!Directory.Exists(directory))
		{
			return files;
		}
		foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
		{
			string relative = file.Substring(directory.Length + 1).Replace(Path.DirectorySeparatorChar, '/');
			files[relative] = File.ReadAllText(file);
		}
		return files;
	}
}
