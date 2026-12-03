#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

public sealed class LegacyBatch2CutoverTests
{
	private static readonly string[] Owners =
	{
		"Assets/Prefab/PartBox.prefab",
		"Assets/Prefab/InGameBuildMenu.prefab",
		"Assets/Prefab/RewardPopup.prefab",
	};

	private static readonly string[] Clips =
	{
		"BringInPartBox", "BringOutPartBox", "ToolBoxButton", "ToolBoxButtonSlide",
		"SchematicsButtonSlide", "RewardShow", "RewardClaim",
	};

	[Test]
	public void OwnersUsePlaybackAndHaveNoLegacyAnimation()
	{
		foreach (string path in Owners)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			Assert.IsNotNull(prefab, path);
			Assert.IsNull(prefab.GetComponentInChildren<Animation>(true), path);
			Assert.IsNotEmpty(prefab.GetComponentsInChildren<AnimationPlayback>(true), path);
		}
	}

	[Test]
	public void ClipsAreNotLegacy()
	{
		foreach (string name in Clips)
		{
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + name + ".anim");
			Assert.IsNotNull(clip, name);
			Assert.IsFalse(clip.legacy, name);
		}
	}


}
#endif
