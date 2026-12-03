#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class LegacyBatch3SamplingTests
{
	private static readonly (string Asset, string Clip)[] Cases =
	{
		("Assets/Prefab/Bird_Black_01.prefab", "BirdSleep"),
		("Assets/Prefab/Bird_Blue_01.prefab", "BirdSleep"),
		("Assets/Prefab/Bird_Red_01.prefab", "BirdSleep"),
		("Assets/Prefab/Bird_Yellow_01.prefab", "BirdSleep"),
		("Assets/Resources/prefabs/pigduo.prefab", "PigDuoError"),
	};

	[UnityTest]
	public IEnumerator ConvertedBirdsSampleLikeLegacy()
	{
		foreach ((string asset, string clipName) in Cases)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
			Assert.IsNotNull(prefab, asset);
			var parent = new GameObject("Off");
			parent.SetActive(false);
			GameObject converted = Object.Instantiate(prefab, parent.transform);
			GameObject legacy = Object.Instantiate(prefab, parent.transform);
			AnimationPlayback convertedPlayback = converted.GetComponentInChildren<AnimationPlayback>(true);
			Assert.IsNotNull(convertedPlayback, asset);
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + clipName + ".anim");
			Assert.IsNotNull(clip, clipName);
			AnimationClip legacyClip = Object.Instantiate(clip);
			legacyClip.legacy = true;
			string relative = RelativePath(convertedPlayback.transform, converted.transform);
			Transform legacyTarget = legacy.transform.Find(relative);
			Assert.IsNotNull(legacyTarget, asset + " target");
			Animation animation = legacyTarget.gameObject.AddComponent<Animation>();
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
				Compare(converted.transform, legacy.transform, asset + " at " + time);
			}
			Object.DestroyImmediate(legacyClip);
			Object.DestroyImmediate(converted);
			Object.DestroyImmediate(legacy);
			Object.DestroyImmediate(parent);
			yield return null;
		}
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
