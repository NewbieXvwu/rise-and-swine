#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the batch 2 cutover: owners use playbacks, and runtime AddClip sources are not legacy.</summary>
	public sealed class LegacyBatch2CutoverTests
	{
		private static readonly string[] Owners =
		{
			"Assets/Prefab/PartBox.prefab",
			"Assets/Prefab/InGameBuildMenu.prefab",
			"Assets/Prefab/RewardPopup.prefab",
		};


		[Test]
		public void StandaloneConversionStaysInsideTheClipFolder()
		{
			const string probePath = "Assets/Tests/AnimationEditor/PartAppearProbe.anim";
			AssetDatabase.DeleteAsset(probePath);
			var probe = new AnimationClip { name = "PartAppear", legacy = true };
			AssetDatabase.CreateAsset(probe, probePath);
			try
			{
				MethodInfo method = Type.GetType("AnimationPlaybackConverter, Assembly-CSharp-Editor", throwOnError: true).GetMethod("ConvertStandaloneClips", BindingFlags.Static | BindingFlags.NonPublic);
				Assert.IsNotNull(method);
				method.Invoke(null, new object[] { new[] { "PartAppear" } });
				Assert.IsTrue(probe.legacy, "a test fixture outside Assets/AnimationClip must stay legacy");
			}
			finally
			{
				AssetDatabase.DeleteAsset(probePath);
			}
		}

		private static readonly string[] Clips =
		{
			"BringInPartBox", "BringOutPartBox", "ToolBoxButton", "ToolBoxButtonSlide",
			"SchematicsButtonSlide", "RewardShow", "RewardClaim", "PartAppear", "PartboxCollect",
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
		public void RuntimeAddClipSourcesAreNotLegacy()
		{
			var data = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/ScriptableObject/GameData.asset");
			Assert.IsNotNull(data);
			using (var serialized = new SerializedObject(data))
			{
				var clip = serialized.FindProperty("m_partAppearAnimation").objectReferenceValue as AnimationClip;
				Assert.IsNotNull(clip, "GameData.m_partAppearAnimation");
				Assert.IsFalse(clip.legacy, "GameData.m_partAppearAnimation");
			}
			foreach (string path in new[] { "Assets/Prefab/FloatingPartBox.prefab", "Assets/Prefab/DynamicPartBox.prefab", "Assets/Prefab/PartBox_0.prefab" })
			{
				Component box = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent("PartBox");
				Assert.IsNotNull(box, path);
				using (var serialized = new SerializedObject(box))
				{
					var clip = serialized.FindProperty("collectAnimation").objectReferenceValue as AnimationClip;
					Assert.IsNotNull(clip, path + ".collectAnimation");
					Assert.IsFalse(clip.legacy, path + ".collectAnimation");
				}
			}
		}

		[Test]
		public void AddClipRejectsLegacyClipWithoutMutatingIt()
		{
			var go = new GameObject("add-clip");
			try
			{
				AnimationPlayback playback = go.AddComponent<AnimationPlayback>();
				var clip = new AnimationClip { name = "legacy-probe", legacy = true };
				LogAssert.Expect(LogType.Error, new Regex("cannot use legacy clip"));
				playback.AddClip(clip, clip.name);
				Assert.IsTrue(clip.legacy, "AddClip must not mutate the shared clip");
				Assert.IsNull(playback.GetClip(clip.name), "legacy clip must not be added");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(go);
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
}
#endif
