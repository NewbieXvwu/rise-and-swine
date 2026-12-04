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
	public IEnumerator ConvertedGraphSamplesLikeLegacy()
	{
		foreach ((string asset, string[] clips) in Cases)
		{
			foreach (string clipName in clips)
			{
				AnimationClip modern = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + clipName + ".anim");
				AnimationClip original = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Tests/AnimationEditor/LegacyBatch2Originals/" + clipName + ".anim");
				Assert.IsNotNull(modern, clipName);
				Assert.IsNotNull(original, clipName + " original");
				GameObject converted = Build(modern, out AnimationPlayback playback);
				GameObject legacy = Build(modern, out _);
				Animation animation = legacy.AddComponent<Animation>();
				animation.playAutomatically = false;
				animation.AddClip(original, clipName);
				animation.clip = original;
				animation.Play();
				foreach (float time in new[] { 0.25f, 0.5f, 0.75f })
				{
					PlaybackState state = playback[clipName];
					Assert.IsNotNull(state, clipName);
					Assert.IsTrue(playback.Play(clipName), clipName);
					state.Enabled = true;
					Assert.Greater(state.Weight, 0f, "fresh state weight");
					state.Time = time;
					playback.Sample();
					Animator animator = converted.GetComponent<Animator>();
					if (animator)
					{
						animator.Update(0f);
					}
					AnimationState legacyState = animation[clipName];
					legacyState.enabled = true;
					legacyState.time = time;
					animation.Sample();
					Compare(converted.transform, legacy.transform, asset + "/" + clipName + " at " + time);
				}
				Object.DestroyImmediate(converted);
				Object.DestroyImmediate(legacy);
				yield return null;
			}
		}
	}

	[UnityTest]
	public IEnumerator ReversePlaybackMatchesLegacy()
	{
		foreach (string clipName in new[] { "ToolBoxButtonSlide", "SchematicsButtonSlide" })
		{
			AnimationClip modern = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + clipName + ".anim");
			AnimationClip original = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Tests/AnimationEditor/LegacyBatch2Originals/" + clipName + ".anim");
			Assert.IsNotNull(modern, clipName);
			Assert.IsNotNull(original, clipName + " original");
			GameObject converted = Build(modern, out AnimationPlayback playback);
			GameObject legacy = Build(modern, out _);
			Animation animation = legacy.AddComponent<Animation>();
			animation.playAutomatically = false;
			animation.AddClip(original, clipName);
			animation.clip = original;
			animation.Play();
			PlaybackState state = playback[clipName];
			Assert.IsTrue(playback.Play(clipName), clipName);
			state.Enabled = true;
			state.Speed = -1f;
			state.Time = state.Length;
			playback.Sample();
			Animator reverseAnimator = converted.GetComponent<Animator>();
			if (reverseAnimator)
			{
				reverseAnimator.Update(0f);
			}
			AnimationState legacyState = animation[clipName];
			legacyState.enabled = true;
			legacyState.speed = -1f;
			legacyState.time = legacyState.length;
			animation.Sample();
			Compare(converted.transform, legacy.transform, clipName + " reverse");
			Object.DestroyImmediate(converted);
			Object.DestroyImmediate(legacy);
			yield return null;
		}
	}

	[Test]
	public void ToolboxUpdateReopensToggleListWhenPlaybackStops()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/InGameBuildMenu.prefab");
		var parent = new GameObject("Off");
		parent.SetActive(false);
		GameObject instance = Object.Instantiate(prefab, parent.transform);
		try
		{
			Component toolbox = instance.GetComponentInChildren(System.Type.GetType("ToolboxButton, Assembly-CSharp"), true);
			Assert.IsNotNull(toolbox, "ToolboxButton");
			var type = toolbox.GetType();
			var toggleList = (List<GameObject>)type.GetField("m_toggleList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public).GetValue(toolbox);
			Assert.IsNotEmpty(toggleList, "m_toggleList");
			foreach (GameObject toggle in toggleList)
			{
				toggle.SetActive(false);
			}
			type.GetField("lastIsPlaying", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(toolbox, true);
			type.GetField("isButtonOut", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(toolbox, false);
			type.GetMethod("Update", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(toolbox, null);
			foreach (GameObject toggle in toggleList)
			{
				Assert.IsTrue(toggle.activeSelf, "stopped playback must reopen the toggle list");
			}
		}
		finally
		{
			Object.DestroyImmediate(instance);
			Object.DestroyImmediate(parent);
		}
	}

	private static GameObject Build(AnimationClip clip, out AnimationPlayback playback)
	{
		var root = new GameObject(clip.name);
		var seen = new HashSet<string>();
		foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
		{
			if (string.IsNullOrEmpty(binding.path) || !seen.Add(binding.path))
			{
				continue;
			}
			Transform parent = root.transform;
			foreach (string part in binding.path.Split('/'))
			{
				Transform child = parent.Find(part);
				if (!child)
				{
					child = new GameObject(part).transform;
					child.SetParent(parent, false);
				}
				parent = child;
			}
		}
		playback = root.AddComponent<AnimationPlayback>();
		playback.AddClip(clip, clip.name);
		return root;
	}

	private static void Compare(Transform converted, Transform legacy, string context)
	{
		Assert.Less(Vector3.Distance(converted.localPosition, legacy.localPosition), 0.0001f, context + " position");
		Assert.Less(Quaternion.Angle(converted.localRotation, legacy.localRotation), 0.01f, context + " rotation");
		Assert.Less(Vector3.Distance(converted.localScale, legacy.localScale), 0.0001f, context + " scale");
		Assert.AreEqual(converted.childCount, legacy.childCount, context + " children");
		for (int i = 0; i < converted.childCount; i++)
		{
			Assert.AreEqual(converted.GetChild(i).name, legacy.GetChild(i).name, context + " child name");
			Compare(converted.GetChild(i), legacy.GetChild(i), context + "/" + converted.GetChild(i).name);
		}
	}
}
#endif
