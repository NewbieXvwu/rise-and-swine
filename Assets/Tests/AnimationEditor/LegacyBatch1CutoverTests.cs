#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the batch 1 cutover: owners use playbacks, and the clips are not legacy and have no copies.</summary>
	public sealed class LegacyBatch1CutoverTests
	{
		private static readonly Dictionary<string, string[]> Owners = new Dictionary<string, string[]>(StringComparer.Ordinal)
		{
			{ "Assets/Resources/ui/tooltip.prefab", new[] { "TooltipOpen", "TooltipClose" } },
			{ "Assets/Prefab/SandBox_Toggle.prefab", new[] { "Sandbox_Toggle", "Episodes_To_SandBox" } },
			{ "Assets/Prefab/ContentNotAvailable.prefab", new[] { "ContentNotAvailable" } },
			{ "Assets/Prefab/InGameFlightMenu.prefab", new[] { "SandboxStarCounterCompleted" } },
		};

		[Test]
		public void BatchOneOwnersUsePlaybackAndNoLegacyAnimation()
		{
			foreach (KeyValuePair<string, string[]> owner in Owners)
			{
				GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(owner.Key);
				Assert.IsNotNull(root, owner.Key);
				Assert.IsEmpty(root.GetComponentsInChildren<Animation>(true).Select(animation => animation.name), owner.Key + " still has legacy Animation");
				AnimationPlayback[] playbacks = root.GetComponentsInChildren<AnimationPlayback>(true);
				Assert.Greater(playbacks.Length, 0, owner.Key + " playback");
				foreach (AnimationPlayback playback in playbacks)
				{
					using (var serialized = new SerializedObject(playback))
					{
						Assert.Greater(serialized.FindProperty("m_Clips").arraySize, 0, owner.Key + " clips");
					}
				}
			}
		}

		[Test]
		public void BatchOneClipsAreNonlegacyAndHaveNoCopies()
		{
			foreach (string name in new[] { "TooltipOpen", "TooltipClose", "Sandbox_Toggle", "Episodes_To_SandBox", "ContentNotAvailable", "SandboxStarCounterCompleted" })
			{
				AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + name + ".anim");
				Assert.IsNotNull(clip, name);
				Assert.IsFalse(clip.legacy, name);
				Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/" + name + "_Playback.anim"), name + " copy");
			}
		}

		[Test]
		public void SandboxToggleHasOnePlaybackWithBothClips()
		{
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/SandBox_Toggle.prefab");
			AnimationPlayback[] playbacks = root.GetComponentsInChildren<AnimationPlayback>(true);
			Assert.AreEqual(1, playbacks.Length);
			AnimationPlayback playback = playbacks[0];
			using (var serialized = new SerializedObject(playback))
			{
				Assert.AreEqual(2, serialized.FindProperty("m_Clips").arraySize);
				CollectionAssert.AreEquivalent(new[] { "Sandbox_Toggle", "Episodes_To_SandBox" }, new[]
				{
					serialized.FindProperty("m_ClipNames").GetArrayElementAtIndex(0).stringValue,
					serialized.FindProperty("m_ClipNames").GetArrayElementAtIndex(1).stringValue,
				});
			}
		}
	}
}
#endif
