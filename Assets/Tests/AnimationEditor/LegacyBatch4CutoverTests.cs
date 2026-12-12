#if UNITY_EDITOR
using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the batch 4 cutover's scene wiring.</summary>
	public sealed class LegacyBatch4CutoverTests
	{
		private const string KingPig = "Assets/Scene/Scenes/UI/KingPigFeed.unity";
		private const string Episode5 = "Assets/Scene/Scenes/Cutscenes/Episode5_Mid.unity";

		[Test]
		public void SceneWiringUsesPlayback()
		{
			string kingPig = File.ReadAllText(KingPig);
			string randomGuid = ScriptGuid("RandomAnimPlay");
			StringAssert.Contains($"guid: {randomGuid}", kingPig, "RandomAnimPlay component");
			StringAssert.Contains("animationName: ChefPigSpying", kingPig, "RandomAnimPlay clip name");
			StringAssert.Contains("m_ClipNames:\n  - ChiefPigSpying\n  - ChefPigSpying", kingPig, "Chief/Chef playback names");

			string episode5 = File.ReadAllText(Episode5);
			StringAssert.Contains("m_ClipNames:\n  - CrossLinkPromoPulse", episode5, "Crosslink clip name");
			StringAssert.Contains("m_ClipWrapModes: 04000000i", episode5, "Crosslink PingPong");

			string clipGuid = AssetDatabase.AssetPathToGUID("Assets/AnimationClip/CrossLinkPromoPulse.anim");
			StringAssert.Contains($"guid: {clipGuid}", episode5, "Crosslink clip reference");
		}

		// The script's GUID found through its class rather than its path, which the
		// H3 folder pass changes; an empty GUID would match any reference.
		private static string ScriptGuid(string className)
		{
			Type type = GameTypeByName.Find(className);
			foreach (string guid in AssetDatabase.FindAssets(className + " t:MonoScript"))
			{
				MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
				if (script != null && script.GetClass() == type)
				{
					return guid;
				}
			}
			Assert.Fail("No script asset defines " + className + ".");
			return null;
		}
	}
}
#endif
