#if UNITY_EDITOR
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the batch 3 cutover: owners use playbacks, and the clips are not legacy.</summary>
	public sealed class LegacyBatch3CutoverTests
	{
		private static readonly string[] Owners =
		{
			"Assets/Resources/prefabs/pigduo.prefab",
			"Assets/Prefab/Bird_Black_01.prefab",
			"Assets/Prefab/Bird_Blue_01.prefab",
			"Assets/Prefab/Bird_Red_01.prefab",
			"Assets/Prefab/Bird_Yellow_01.prefab",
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
			foreach (string name in new[] { "BirdSleep", "PigDuoError" })
			{
				AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + name + ".anim");
				Assert.IsNotNull(clip, name);
				Assert.IsFalse(clip.legacy, name);
			}
		}
	}
}
#endif
