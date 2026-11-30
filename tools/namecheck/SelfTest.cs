using System.Text;

namespace NameCheck;

/// <summary>
/// Proves that each check fails when its data/code pairing is broken. The
/// fixture is a small copy of the real repository: all game scripts (so
/// snapshots and type lookups behave the same), one real level, and the
/// prefabs/scenes that exercise MethodCaller, PullButton and serialized fields.
/// </summary>
internal static class SelfTest
{
	public static int Run(string root)
	{
		var fixture = Path.Combine(Path.GetTempPath(), "namecheck-selftest-" + Guid.NewGuid().ToString("N"));
		try
		{
			BuildFixture(root, fixture);
			var baseline = Program.CheckAll(fixture);
			if (baseline.Count > 0)
			{
				Console.Error.WriteLine("namecheck self-test: the unmodified fixture already fails:");
				foreach (var problem in baseline.Take(20))
				{
					Console.Error.WriteLine("  " + problem);
				}
				return 1;
			}

			var failures = new List<string>();

			Check(
				fixture,
				failures,
				"rename a field used by a level",
				() => Replace(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/LevelManager.cs"),
					"m_constructionGridRows",
					"m_constructionGridRowsRenamed"),
				null,
				"LevelManager.m_constructionGridRows resolves to nothing in ObjectDeserializer");

			Check(
				fixture,
				failures,
				"rename a MethodCaller method",
				() => Replace(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/Shop.cs"),
					"public void ChangeShopPage(",
					"public void ChangeShopPageRenamed("),
				null,
				"MethodCaller calls Shop.ChangeShopPage, which does not exist");

			Check(
				fixture,
				failures,
				"store an undefined UIEvent.Type",
				() => Replace(
					Path.Combine(fixture, "Assets/Prefab/InGameFlightMenu.prefab"),
					"      name: type\n      stringValue: 28\n",
					"      name: type\n      stringValue: 999\n"),
				null,
				"UI event sends \"999\", which is not a UIEvent.Type value");

			Check(
				fixture,
				failures,
				"renumber an EventProperty event type",
				() => Replace(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/EventProperty.cs"),
					"UI = 1,",
					"UI = 3,"),
				null,
				"event-types string \"UI = 3\" is new",
				"EventProperty.m_eventType 1 is not a value of EventProperty.EventType");

			Check(
				fixture,
				failures,
				"rename a serialized field without FormerlySerializedAs",
				() => Replace(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/Button.cs"),
					"private MethodCaller methodToCall;",
					"private MethodCaller methodToCallRenamed;"),
				null,
				"Button.methodToCall is not a serialized field");

			Check(
				fixture,
				failures,
				"rename a PullButton receiver",
				() => Replace(
					Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/WorkshopMenu.cs"),
					"public void ChainPulled()",
					"public void ChainPulledRenamed()"),
				null,
				"PullButton.methodToCall \"ChainPulled\" has no receiver");

			var probe = Path.Combine(fixture, "Assets/Scripts/Assembly-CSharp/SelfTestProbe.cs");
			Check(
				fixture,
				failures,
				"add SendMessage(\"X\")",
				() => File.WriteAllText(probe, "using UnityEngine;\npublic class SelfTestProbe : MonoBehaviour\n{\n\tprivate void Probe()\n\t{\n\t\tSendMessage(\"X\");\n\t}\n}\n", new UTF8Encoding(false)),
				() => File.Delete(probe),
				"send-messages string \"X\" is new",
				"send-messages \"X\" has no receiver method anywhere");

			if (failures.Count > 0)
			{
				foreach (var failure in failures)
				{
					Console.Error.WriteLine("namecheck self-test: " + failure);
				}
				return 1;
			}

			Console.WriteLine("Namecheck self-test passed (7 deliberate breakages detected).");
			return 0;
		}
		catch (Exception e)
		{
			Console.Error.WriteLine($"namecheck self-test: {e}");
			return 1;
		}
		finally
		{
			try
			{
				if (Directory.Exists(fixture))
				{
					Directory.Delete(fixture, recursive: true);
				}
			}
			catch
			{
				// Leaving a temp directory behind is not worth failing over.
			}
		}
	}

	private static void Check(
		string fixture,
		List<string> failures,
		string name,
		Action mutate,
		Action? cleanup,
		params string[] expected)
	{
		mutate();
		try
		{
			var problems = Program.CheckAll(fixture);
			foreach (var expectedText in expected)
			{
				if (!problems.Any(p => p.Contains(expectedText, StringComparison.Ordinal)))
				{
					failures.Add($"{name}: expected a problem containing \"{expectedText}\"");
				}
			}
		}
		finally
		{
			cleanup?.Invoke();
		}
	}

	private static void Replace(string path, string oldText, string newText)
	{
		var text = File.ReadAllText(path);
		if (!text.Contains(oldText, StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"{Path.GetFileName(path)} does not contain {oldText}");
		}
		File.WriteAllText(path, text.Replace(oldText, newText, StringComparison.Ordinal));
	}

	private static void BuildFixture(string root, string fixture)
	{
		CopyDirectory(Path.Combine(root, "Assets/Scripts"), Path.Combine(fixture, "Assets/Scripts"));
		CopyFile(
			Path.Combine(root, "Assets/BundledAssets/episode_1_levels.unity3d/Level_05_data.bytes"),
			Path.Combine(fixture, "Assets/BundledAssets/episode_1_levels.unity3d/Level_05_data.bytes"));
		CopyFile(
			Path.Combine(root, "Assets/Prefab/Shop.prefab"),
			Path.Combine(fixture, "Assets/Prefab/Shop.prefab"));
		CopyFile(
			Path.Combine(root, "Assets/Prefab/InGameFlightMenu.prefab"),
			Path.Combine(fixture, "Assets/Prefab/InGameFlightMenu.prefab"));
		CopyFile(
			Path.Combine(root, "Assets/Prefab/EpisodeSandboxLevels.prefab"),
			Path.Combine(fixture, "Assets/Prefab/EpisodeSandboxLevels.prefab"));
		CopyFile(
			Path.Combine(root, "Assets/Scene/Scenes/UI/Workshop.unity"),
			Path.Combine(fixture, "Assets/Scene/Scenes/UI/Workshop.unity"));

		foreach (var name in new[]
				 {
					 "unity-members.txt", "known-unresolved.txt", "known-methodcallers.txt",
				 })
		{
			CopyFile(
				Path.Combine(root, "tools/namecheck", name),
				Path.Combine(fixture, "tools/namecheck", name));
		}
		CopyDirectory(Path.Combine(root, "tools/namecheck/expected"), Path.Combine(fixture, "tools/namecheck/expected"));
	}

	private static void CopyDirectory(string source, string destination)
	{
		foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
		{
			var relative = Path.GetRelativePath(source, file);
			CopyFile(file, Path.Combine(destination, relative));
		}
	}

	private static void CopyFile(string source, string destination)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
		File.Copy(source, destination, overwrite: true);
	}
}
