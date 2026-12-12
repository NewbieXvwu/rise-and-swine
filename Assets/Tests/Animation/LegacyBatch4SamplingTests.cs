#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationTests
{
	/// <summary>Checks that the batch 4 conversions sample as the legacy animations did.</summary>
	public sealed class LegacyBatch4SamplingTests
	{
		private static readonly string[] Clips = { "CrossLinkPromoPulse", "ChiefPigSpying", "ChefPigSpying" };

		[UnityTest]
		public IEnumerator ConvertedClipsSampleLikeLegacy()
		{
			foreach (string clipName in Clips)
			{
				AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + clipName + ".anim");
				AnimationClip original = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Tests/AnimationEditor/LegacyBatch4Originals/" + clipName + ".anim");
				Assert.IsNotNull(clip, clipName);
				Assert.IsNotNull(original, clipName + " original");
				GameObject converted = Build(clip, out AnimationPlayback playback);
				GameObject legacy = Build(clip, out _);
				Animation animation = legacy.AddComponent<Animation>();
				animation.playAutomatically = false;
				animation.AddClip(original, clipName);
				animation.clip = original;
				animation.Play();
				foreach (float time in new[] { 0.25f, 0.5f, 0.75f })
				{
					PlaybackState state = playback[clipName];
					Assert.IsNotNull(state, clipName);
					state.Enabled = true;
					state.Weight = 1f;
					state.Time = time;
					playback.Sample();
					AnimationState legacyState = animation[clipName];
					legacyState.enabled = true;
					legacyState.weight = 1f;
					legacyState.time = time;
					animation.Sample();
					Compare(converted.transform, legacy.transform, clipName + " at " + time);
				}
				Object.DestroyImmediate(converted);
				Object.DestroyImmediate(legacy);
				yield return null;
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
}
#endif
