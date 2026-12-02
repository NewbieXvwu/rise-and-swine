using System.IO;
using NUnit.Framework;
using UnityEngine;

// The workshop scene is not opened in tests. Its cutover fields are checked
// from the serialized YAML: a null player here makes WorkshopMenu.Init throw
// before the first frame, so every run of the EditMode suite catches it.
public class WorkshopCutoverReferencesTests
{
	private static readonly string[] RequiredFields =
	{
		"machineAnimation:",
		"m_craftingMachineAnimation:",
		"m_curtainAnimation:",
	};

	[Test]
	public void WorkshopPlayersAreWired()
	{
		string path = Path.Combine(Application.dataPath, "Scene/Scenes/UI/Workshop.unity");
		string yaml = File.ReadAllText(path);
		foreach (string field in RequiredFields)
		{
			int start = yaml.IndexOf(field, System.StringComparison.Ordinal);
			Assert.GreaterOrEqual(start, 0, field + " is missing from Workshop.unity");
			string line = yaml.Substring(start, yaml.IndexOf('\n', start) - start);
			Assert.IsFalse(line.Contains("{fileID: 0}"), field + " is null in Workshop.unity");
		}
	}
}
