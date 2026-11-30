using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Copies a player's save from where an earlier build kept it, once, before
// anything reads it.
//
// Two changes moved the save folder:
//  * Build 6 (2026-11-28) shipped for macOS with Unity's default bundle
//    identifier, com.Company.ProductName. A macOS player keeps its data under
//    the bundle identifier, so every later build (com.newbiexvwu.riseandswine)
//    started from an empty save.
//  * Until this build the project was called "Bad Piggies" by "Rovio
//    Entertainment Ltd.". Windows and Linux players keep persistentDataPath
//    (and on Linux, PlayerPrefs) under <company>/<product>, and Windows keeps
//    PlayerPrefs in HKCU\Software\<company>\<product>, so the rename moves
//    them. macOS, iOS, Android and Web key their data by bundle identifier,
//    package name or page URL instead, which the rename does not change.
//
// Rules, so a migration can never lose anything:
//  * Copy only; the old folder is never changed or deleted.
//  * Only when the current folder has no Progress.dat. A first run of the game
//    writes Progress.dat at once, so a folder that has one belongs to a player
//    who has already started; their save is never replaced, even if it looks
//    empty. They can still copy the old folder by hand (see README).
//  * An existing file in the current folder is never overwritten.
//  * Progress.dat is copied last and renamed into place, so an interrupted
//    copy has no Progress.dat and is simply retried on the next start.
//  * The old folder must hold a save of this game (the caller checks that
//    Progress.dat decrypts with the game's key), because com.Company.ProductName
//    is shared by every Unity game that never set a bundle identifier.
public static class SaveLocationMigration
{
	// ProjectSettings must use these; SaveLocationMigrationTests checks it.
	public const string CompanyName = "NewbieXvwu";
	public const string ProductName = "Rise and Swine";

	public const string OldCompanyName = "Rovio Entertainment Ltd.";
	public const string OldProductName = "Bad Piggies";
	public const string DefaultMacIdentifier = "com.Company.ProductName";

	public const string ProgressFileName = "Progress.dat";

	private const string PartialSuffix = ".migrating";

	// Unity's own entries in a Windows or Linux persistentDataPath: the Linux
	// PlayerPrefs file (copied key by key instead, see LegacyPlayerPrefs), the
	// player logs and Unity's cache folder.
	private static readonly HashSet<string> UnityOwnedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"prefs", "Player.log", "Player-prev.log", "Unity",
	};

	public sealed class Result
	{
		public Result(string source)
		{
			Source = source;
		}

		public string Source { get; }

		// Paths relative to the save folder.
		public List<string> Copied { get; } = new List<string>();

		public List<string> Kept { get; } = new List<string>();

		public List<string> Failed { get; } = new List<string>();
	}

	// Runs the migration for the running player. stringPrefsKeys are the
	// PlayerPrefs keys the game uses; tools/namecheck keeps the list complete.
	public static Result Run(
		RuntimePlatform platform,
		string persistentDataPath,
		string identifier,
		Func<string, bool> isGameSave,
		IReadOnlyCollection<string> stringPrefsKeys)
	{
		IReadOnlyList<string> oldLocations = OldLocations(platform, persistentDataPath, identifier);
		if (oldLocations.Count == 0)
		{
			return null;
		}
		if (File.Exists(Path.Combine(persistentDataPath, ProgressFileName)))
		{
			foreach (string oldLocation in oldLocations)
			{
				if (File.Exists(Path.Combine(oldLocation, ProgressFileName)))
				{
					Debug.Log("Not copying " + oldLocation + ", which may hold a save of an earlier build: " + persistentDataPath + " already has a save.");
				}
			}
			return null;
		}

		Result result = Migrate(oldLocations, persistentDataPath, isGameSave);
		if (result == null)
		{
			return null;
		}
		Debug.Log("Copied the save from " + result.Source + " to " + persistentDataPath + ": " + Describe(result.Copied)
			+ (result.Kept.Count > 0 ? "; kept the newer " + Describe(result.Kept) : string.Empty));
		foreach (string failed in result.Failed)
		{
			Debug.LogError("Could not copy " + failed + " from " + result.Source + " to " + persistentDataPath + ".");
		}

		Dictionary<string, string> prefs = LegacyPlayerPrefs.ReadStrings(platform, result.Source, stringPrefsKeys);
		List<string> copiedKeys = new List<string>();
		foreach (KeyValuePair<string, string> pair in prefs)
		{
			if (!PlayerPrefs.HasKey(pair.Key))
			{
				PlayerPrefs.SetString(pair.Key, pair.Value);
				copiedKeys.Add(pair.Key);
			}
		}
		if (copiedKeys.Count > 0)
		{
			PlayerPrefs.Save();
			Debug.Log("Copied PlayerPrefs from the old location: " + string.Join(", ", copiedKeys));
		}
		return result;
	}

	// Where earlier builds kept the save, most likely first. Empty where the
	// save has not moved. Pure, so the tests can check every platform.
	public static IReadOnlyList<string> OldLocations(RuntimePlatform platform, string persistentDataPath, string identifier)
	{
		List<string> locations = new List<string>();
		string current = TrimSeparators(persistentDataPath);
		string product = Path.GetFileName(current);
		string companyFolder = Path.GetDirectoryName(current);
		bool companyProductLayout = product == ProductName && companyFolder != null && Path.GetFileName(companyFolder) == CompanyName;
		switch (platform)
		{
			case RuntimePlatform.WindowsPlayer:
			case RuntimePlatform.LinuxPlayer:
				if (!companyProductLayout)
				{
					Debug.LogWarning("persistentDataPath " + persistentDataPath + " is not <company>/<product>; saves from builds named " + OldProductName + " cannot be found.");
					break;
				}
				string root = Path.GetDirectoryName(companyFolder);
				locations.Add(Path.Combine(root, OldCompanyName, OldProductName));
				// Windows drops a trailing dot from a folder name; Unity's
				// Editor writes it as an underscore.
				locations.Add(Path.Combine(root, OldCompanyName.TrimEnd('.'), OldProductName));
				locations.Add(Path.Combine(root, OldCompanyName.Replace('.', '_'), OldProductName));
				break;
			case RuntimePlatform.OSXPlayer:
				// A macOS player uses ~/Library/Application Support/<bundle id>,
				// or <company>/<product> there if that folder already exists,
				// which only happens where the Editor has run.
				string applicationSupport;
				if (product == identifier)
				{
					applicationSupport = companyFolder;
				}
				else if (companyProductLayout)
				{
					applicationSupport = Path.GetDirectoryName(companyFolder);
				}
				else
				{
					Debug.LogWarning("persistentDataPath " + persistentDataPath + " is neither the bundle identifier nor <company>/<product>; older saves cannot be found.");
					break;
				}
				if (product != identifier)
				{
					locations.Add(Path.Combine(applicationSupport, identifier));
				}
				if (identifier != DefaultMacIdentifier)
				{
					locations.Add(Path.Combine(applicationSupport, DefaultMacIdentifier));
				}
				break;
		}
		// Windows may resolve two spellings to the same folder.
		List<string> distinct = new List<string>();
		foreach (string location in locations)
		{
			if (!SamePath(location, current) && !distinct.Exists(other => SamePath(other, location)))
			{
				distinct.Add(location);
			}
		}
		return distinct;
	}

	// Copies the first old location that holds a save into newLocation, unless
	// newLocation already has Progress.dat. Returns null when nothing was copied.
	public static Result Migrate(IEnumerable<string> oldLocations, string newLocation, Func<string, bool> isGameSave)
	{
		if (File.Exists(Path.Combine(newLocation, ProgressFileName)))
		{
			return null;
		}
		foreach (string oldLocation in oldLocations)
		{
			if (!Directory.Exists(oldLocation))
			{
				continue;
			}
			if (!isGameSave(oldLocation))
			{
				Debug.LogWarning(oldLocation + " has no readable save of this game; it was not copied.");
				continue;
			}
			Result result = new Result(oldLocation);
			CopyFolder(oldLocation, newLocation, string.Empty, result);
			return result;
		}
		return null;
	}

	private static void CopyFolder(string source, string destination, string relative, Result result)
	{
		bool isRoot = relative.Length == 0;
		Directory.CreateDirectory(destination);
		string[] files = Directory.GetFiles(source);
		Array.Sort(files, StringComparer.Ordinal);
		string progress = null;
		foreach (string file in files)
		{
			string name = Path.GetFileName(file);
			if (isRoot && UnityOwnedNames.Contains(name))
			{
				continue;
			}
			if (isRoot && name == ProgressFileName)
			{
				progress = file;
				continue;
			}
			if (isRoot && name == ProgressFileName + PartialSuffix)
			{
				continue;
			}
			CopyFile(file, Path.Combine(destination, name), Path.Combine(relative, name), result, false);
		}
		string[] folders = Directory.GetDirectories(source);
		Array.Sort(folders, StringComparer.Ordinal);
		foreach (string folder in folders)
		{
			string name = Path.GetFileName(folder);
			if (isRoot && UnityOwnedNames.Contains(name))
			{
				continue;
			}
			CopyFolder(folder, Path.Combine(destination, name), Path.Combine(relative, name), result);
		}
		if (progress != null)
		{
			CopyFile(progress, Path.Combine(destination, ProgressFileName), ProgressFileName, result, true);
		}
	}

	private static void CopyFile(string source, string destination, string relative, Result result, bool renameIntoPlace)
	{
		if (File.Exists(destination))
		{
			result.Kept.Add(relative);
			return;
		}
		try
		{
			if (renameIntoPlace)
			{
				string partial = destination + PartialSuffix;
				File.Copy(source, partial, true);
				File.Move(partial, destination);
			}
			else
			{
				File.Copy(source, destination, false);
			}
			result.Copied.Add(relative);
		}
		catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
		{
			Debug.LogException(e);
			result.Failed.Add(relative);
		}
	}

	private static string Describe(List<string> paths)
	{
		return paths.Count + (paths.Count == 1 ? " file (" : " files (") + string.Join(", ", paths) + ")";
	}

	private static string TrimSeparators(string path)
	{
		return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
	}

	private static bool SamePath(string a, string b)
	{
		return string.Equals(TrimSeparators(Path.GetFullPath(a)), TrimSeparators(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
	}
}
