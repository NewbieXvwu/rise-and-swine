#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ButtonPulseLegacyFallbackTests
{
	private static readonly Type PulseType = Type.GetType("ButtonPulse, Assembly-CSharp", throwOnError: true);

	[UnityTest]
	public IEnumerator PulseStillPlaysALegacyAnimationOwner()
	{
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/ButtonPulse.anim");
		Assert.IsNotNull(clip, "ButtonPulse legacy clip");
		var root = new GameObject("legacy pulse");
		root.SetActive(false);
		try
		{
			Animation animation = root.AddComponent<Animation>();
			animation.AddClip(clip, "ButtonPulse");
			animation.clip = clip;
			Component pulse = root.AddComponent(PulseType);
			Assert.IsNull(root.GetComponent("AnimationPlayback"), "this fixture must be a legacy owner");
			PulseType.GetMethod("Pulse").Invoke(pulse, null);
			Assert.IsTrue(animation.isPlaying, "legacy ButtonPulse did not start its Animation");
			Assert.AreEqual("ButtonPulse", animation.clip.name);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(root);
		}
		yield return null;
	}
}
#endif
