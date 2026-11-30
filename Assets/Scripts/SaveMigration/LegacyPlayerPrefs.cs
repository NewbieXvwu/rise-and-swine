using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml.Linq;
using UnityEngine;
#if UNITY_STANDALONE_WIN
using System.Runtime.InteropServices;
#endif

// Reads string PlayerPrefs that an earlier build stored under the old company
// and product name. Only Windows and Linux key the PlayerPrefs store by those
// names (Unity's PlayerPrefs page); macOS uses the bundle identifier, iOS
// NSUserDefaults, Android the package name and Web IndexedDB, none of which the
// rename changes. PlayerPrefs itself can only open the current store, so the
// old one is read directly, in Unity's on-disk formats:
//  * Linux: <persistentDataPath>/prefs, an XML file of
//    <pref name="key" type="string">base64 of the UTF-8 value</pref>.
//  * Windows: values in HKCU\Software\<company>\<product> named
//    "<key>_h<hash>"; a string is REG_BINARY UTF-8 ending in a NUL.
public static class LegacyPlayerPrefs
{
	public static Dictionary<string, string> ReadStrings(RuntimePlatform platform, string oldLocation, IReadOnlyCollection<string> keys)
	{
		switch (platform)
		{
			case RuntimePlatform.LinuxPlayer:
				return ReadLinuxPrefs(Path.Combine(oldLocation, "prefs"), keys);
#if UNITY_STANDALONE_WIN
			case RuntimePlatform.WindowsPlayer:
				foreach (string company in new[] { SaveLocationMigration.OldCompanyName, SaveLocationMigration.OldCompanyName.TrimEnd('.') })
				{
					Dictionary<string, string> values = ReadWindowsRegistry(@"Software\" + company + @"\" + SaveLocationMigration.OldProductName, keys);
					if (values != null)
					{
						return values;
					}
				}
				Debug.LogWarning("No PlayerPrefs found under HKCU\\Software\\" + SaveLocationMigration.OldCompanyName + "\\" + SaveLocationMigration.OldProductName + ".");
				return new Dictionary<string, string>();
#endif
			default:
				return new Dictionary<string, string>();
		}
	}

	public static Dictionary<string, string> ReadLinuxPrefs(string path, IReadOnlyCollection<string> keys)
	{
		Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
		if (!File.Exists(path))
		{
			Debug.LogWarning("No PlayerPrefs file at " + path + ".");
			return values;
		}
		XDocument document;
		try
		{
			document = XDocument.Load(path);
		}
		catch (Exception e)
		{
			Debug.LogError("Could not read the old PlayerPrefs file " + path + ": " + e.Message);
			return values;
		}
		if (document.Root == null)
		{
			return values;
		}
		foreach (XElement pref in document.Root.Elements("pref"))
		{
			string key = (string)pref.Attribute("name");
			if (key == null || !Contains(keys, key))
			{
				continue;
			}
			if ((string)pref.Attribute("type") != "string")
			{
				Debug.LogError("The old PlayerPrefs value " + key + " is not a string; it was not copied.");
				continue;
			}
			try
			{
				values[key] = Encoding.UTF8.GetString(Convert.FromBase64String(pref.Value));
			}
			catch (FormatException)
			{
				Debug.LogError("The old PlayerPrefs value " + key + " is not base64; it was not copied.");
			}
		}
		return values;
	}

	// "hatch_install_id_h1234567" -> "hatch_install_id". Unity appends "_h"
	// and the key's hash; the hash is not recomputed, matching on the name is
	// enough because the store holds one value per key.
	public static string WindowsValueKey(string valueName)
	{
		int index = valueName.LastIndexOf("_h", StringComparison.Ordinal);
		if (index <= 0 || index + 2 == valueName.Length)
		{
			return null;
		}
		for (int i = index + 2; i < valueName.Length; i++)
		{
			if (valueName[i] < '0' || valueName[i] > '9')
			{
				return null;
			}
		}
		return valueName.Substring(0, index);
	}

	public static string DecodeWindowsString(byte[] data, int length)
	{
		while (length > 0 && data[length - 1] == 0)
		{
			length--;
		}
		return Encoding.UTF8.GetString(data, 0, length);
	}

	private static bool Contains(IReadOnlyCollection<string> keys, string key)
	{
		foreach (string candidate in keys)
		{
			if (candidate == key)
			{
				return true;
			}
		}
		return false;
	}

#if UNITY_STANDALONE_WIN
	private static readonly UIntPtr HkeyCurrentUser = (UIntPtr)0x80000001u;
	private const int KeyRead = 0x20019;
	private const int ErrorSuccess = 0;
	private const int ErrorMoreData = 234;
	private const int ErrorNoMoreItems = 259;
	private const int RegBinary = 3;

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
	private static extern int RegOpenKeyExW(UIntPtr key, string subKey, int options, int access, out UIntPtr result);

	[DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
	private static extern int RegEnumValueW(UIntPtr key, int index, StringBuilder name, ref int nameLength, IntPtr reserved, out int type, byte[] data, ref int dataLength);

	[DllImport("advapi32.dll")]
	private static extern int RegCloseKey(UIntPtr key);

	// Null when the key does not exist.
	private static Dictionary<string, string> ReadWindowsRegistry(string subKey, IReadOnlyCollection<string> keys)
	{
		if (RegOpenKeyExW(HkeyCurrentUser, subKey, 0, KeyRead, out UIntPtr handle) != ErrorSuccess)
		{
			return null;
		}
		Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
		try
		{
			// A value name is at most 16383 characters.
			StringBuilder name = new StringBuilder(16384);
			byte[] data = new byte[4096];
			for (int index = 0; ; index++)
			{
				int nameLength = name.Capacity;
				int dataLength = data.Length;
				int status = RegEnumValueW(handle, index, name, ref nameLength, IntPtr.Zero, out int type, data, ref dataLength);
				if (status == ErrorMoreData)
				{
					data = new byte[dataLength];
					nameLength = name.Capacity;
					status = RegEnumValueW(handle, index, name, ref nameLength, IntPtr.Zero, out type, data, ref dataLength);
				}
				if (status == ErrorNoMoreItems)
				{
					break;
				}
				if (status != ErrorSuccess)
				{
					Debug.LogError("Could not read the old PlayerPrefs in HKCU\\" + subKey + " (error " + status + ").");
					break;
				}
				string key = WindowsValueKey(name.ToString(0, nameLength));
				if (key == null || !Contains(keys, key))
				{
					continue;
				}
				if (type != RegBinary)
				{
					Debug.LogError("The old PlayerPrefs value " + key + " is not a string; it was not copied.");
					continue;
				}
				values[key] = DecodeWindowsString(data, dataLength);
			}
		}
		finally
		{
			RegCloseKey(handle);
		}
		return values;
	}
#endif
}
