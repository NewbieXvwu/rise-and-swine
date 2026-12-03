#if UNITY_EDITOR
using System.IO;
using NUnit.Framework;

public sealed class LegacyBatch4CutoverTests
{
	private static readonly string[] Scenes =
	{
		"Assets/Scene/Scenes/Cutscenes/Episode5_Mid.unity",
		"Assets/Scene/Scenes/UI/KingPigFeed.unity",
	};

	[Test]
	public void ScenesHaveNoLegacyAnimation()
	{
		foreach (string path in Scenes)
		{
			Assert.IsFalse(File.ReadAllText(path).Contains("--- !u!111 "), path);
		}
	}
}
#endif
