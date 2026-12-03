#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class LegacyBatch2SamplingTests
{
	private static readonly (string Asset, string[] Clips)[] Cases =
	{
		("Assets/Prefab/PartBox.prefab", new[] { "BringInPartBox", "BringOutPartBox" }),
		("Assets/Prefab/InGameBuildMenu.prefab", new[] { "ToolBoxButton", "ToolBoxButtonSlide", "SchematicsButtonSlide" }),
		("Assets/Prefab/RewardPopup.prefab", new[] { "RewardShow", "RewardClaim" }),
	};

	[UnityTest]
	public IEnumerator ConvertedPrefabsSampleLikeLegacy()
	{
		foreach ((string asset, string[] clips) in Cases)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
			Assert.IsNotNull(prefab, asset);
			var parent = new GameObject("Off");
			parent.SetActive(false);
			GameObject converted = Object.Instantiate(prefab, parent.transform);
			GameObject legacy = Object.Instantiate(prefab, parent.transform);
			foreach (string clipName in clips)
			{
				AnimationPlayback convertedPlayback = FindClip(converted, clipName);
				Assert.IsNotNull(convertedPlayback, asset + "/" + clipName + " playback");
				AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + clipName + ".anim");
				Assert.IsNotNull(clip, clipName);
				AnimationClip legacyClip = Object.Instantiate(clip);
				legacyClip.legacy = true;
				Transform legacyTarget = legacy.transform.Find(RelativePath(convertedPlayback.transform, converted.transform));
				Assert.IsNotNull(legacyTarget, asset + " legacy target");
				Animation animation = legacyTarget.GetComponent<Animation>();
				if (animation == null)
				{
					animation = legacyTarget.gameObject.AddComponent<Animation>();
				}
				animation.playAutomatically = false;
				animation.AddClip(legacyClip, clipName);
				convertedPlayback.Stop();
				animation.Stop();
				foreach (float time in new[] { 0.25f, 0.5f, 0.75f })
				{
					PlaybackState state = convertedPlayback[clipName];
					Assert.IsNotNull(state, clipName);
					state.Enabled = true;
					state.Weight = 1f;
					state.Time = time;
					convertedPlayback.Sample();
					AnimationState legacyState = animation[clipName];
					legacyState.enabled = true;
					legacyState.weight = 1f;
					legacyState.time = time;
					animation.Sample();
					Compare(converted.transform, legacy.transform, asset + "/" + clipName + " at " + time);
				}
				Object.DestroyImmediate(legacyClip);
			}
			Object.DestroyImmediate(converted);
			Object.DestroyImmediate(legacy);
			Object.DestroyImmediate(parent);
			yield return null;
		}
	}

	private static AnimationPlayback FindClip(GameObject root, string clipName)
	{
		foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
		{
			if (playback[clipName] != null)
			{
				return playback;
			}
		}
		return null;
	}

	private static string RelativePath(Transform target, Transform root)
	{
		var parts = new List<string>();
		for (Transform current = target; current && current != root; current = current.parent)
		{
			parts.Add(current.name);
		}
		parts.Reverse();
		return string.Join("/", parts);
	}

	private static void Compare(Transform converted, Transform legacy, string context)
	{
		Assert.AreEqual(converted.localPosition, legacy.localPosition, context + " position");
		Assert.AreEqual(converted.localRotation, legacy.localRotation, context + " rotation");
		Assert.AreEqual(converted.localScale, legacy.localScale, context + " scale");
		Assert.AreEqual(converted.childCount, legacy.childCount, context + " children");
		for (int i = 0; i < converted.childCount; i++)
		{
			Assert.AreEqual(converted.GetChild(i).name, legacy.GetChild(i).name, context + " child name");
			Compare(converted.GetChild(i), legacy.GetChild(i), context + "/" + converted.GetChild(i).name);
		}
	}
}
#endif
