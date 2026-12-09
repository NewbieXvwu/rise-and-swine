#if UNITY_EDITOR
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks that Animation components without clips stay removed.</summary>
	public sealed class ClipLessAnimationCleanupTests
	{
		private static readonly string[] CleanedPrefabs =
		{
			"Assets/Resources/ui/amazon/dailyreward.prefab",
			"Assets/Resources/ui/amazon/rewardbundle.prefab",
			"Assets/Resources/ui/amazon/rewardnightvision.prefab",
			"Assets/Resources/ui/amazon/rewardsuperglue.prefab",
			"Assets/Resources/ui/amazon/rewardsupermagnet.prefab",
			"Assets/Resources/ui/amazon/rewardsupermechanic.prefab",
			"Assets/Resources/ui/amazon/rewardturbocharger.prefab",
		};

		[Test]
		public void AmazonRewardPrefabsHaveNoClipLessAnimations()
		{
			foreach (string path in CleanedPrefabs)
			{
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				Assert.IsNotNull(prefab, path);
				Assert.IsEmpty(prefab.GetComponentsInChildren<Animation>(true), path + " still has an Animation");
			}
		}

		[Test]
		public void MainMenuHasNoClipLessAnimations()
		{
			string text = File.ReadAllText("Assets/Scene/Scenes/UI/MainMenu.unity");
			foreach (string id in new[] { "1696", "1698", "1699", "1706" })
			{
				Assert.IsFalse(text.Contains("--- !u!111 &" + id), "MainMenu still has clip-less Animation &" + id);
			}
		}

		[Test]
		public void UnusedVideoAdButtonShowClipIsDeleted()
		{
			Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/VideoAdButtonShow.anim"));
			Assert.IsEmpty(AssetDatabase.FindAssets("VideoAdButtonShow"), "the clip or a dangling reference remains");
		}
	}
}
#endif
