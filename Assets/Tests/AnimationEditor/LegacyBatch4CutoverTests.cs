#if UNITY_EDITOR
using System.IO;
using NUnit.Framework;
using UnityEditor;

public sealed class LegacyBatch4CutoverTests
{
	private const string KingPig = "Assets/Scene/Scenes/UI/KingPigFeed.unity";
	private const string Episode5 = "Assets/Scene/Scenes/Cutscenes/Episode5_Mid.unity";

	[Test]
	public void SceneWiringUsesPlayback()
	{
		string kingPig = File.ReadAllText(KingPig);
		string randomGuid = AssetDatabase.AssetPathToGUID("Assets/Scripts/Assembly-CSharp/RandomAnimPlay.cs");
		StringAssert.Contains($"guid: {randomGuid}", kingPig, "RandomAnimPlay component");
		StringAssert.Contains("animationName: ChefPigSpying", kingPig, "RandomAnimPlay clip name");
		StringAssert.Contains("m_ClipNames:\n  - ChiefPigSpying\n  - ChefPigSpying", kingPig, "Chief/Chef playback names");

		string episode5 = File.ReadAllText(Episode5);
		StringAssert.Contains("m_ClipNames:\n  - CrossLinkPromoPulse", episode5, "Crosslink clip name");
		StringAssert.Contains("m_ClipWrapModes: 04000000i", episode5, "Crosslink PingPong");

		string clipGuid = AssetDatabase.AssetPathToGUID("Assets/AnimationClip/CrossLinkPromoPulse.anim");
		StringAssert.Contains($"guid: {clipGuid}", episode5, "Crosslink clip reference");
	}
}
#endif
