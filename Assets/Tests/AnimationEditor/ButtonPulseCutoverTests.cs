#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the button pulse cutover: every owner converted, the state name kept, no legacy clip left.</summary>
	public sealed class ButtonPulseCutoverTests
	{
		private static readonly string[] Assets =
		{
			"Assets/Prefab/BronzeCrate_0.prefab",
			"Assets/Prefab/BronzeCrate_Small.prefab",
			"Assets/Prefab/CardboardCrate_0.prefab",
			"Assets/Prefab/CardboardCrate_Small.prefab",
			"Assets/Prefab/DailyChallengeDialog.prefab",
			"Assets/Prefab/GlassCrate_0.prefab",
			"Assets/Prefab/GlassCrate_Small.prefab",
			"Assets/Prefab/GoldCrate.prefab",
			"Assets/Prefab/GoldCrate_Small.prefab",
			"Assets/Prefab/InGameBuildMenu.prefab",
			"Assets/Prefab/InGameFlightMenu.prefab",
			"Assets/Prefab/InGameLevelCompleteMenu.prefab",
			"Assets/Prefab/KingPigFeedButton.prefab",
			"Assets/Prefab/KingsFavoriteTag.prefab",
			"Assets/Prefab/LeaderboardDialog.prefab",
			"Assets/Prefab/MarbleCrate_0.prefab",
			"Assets/Prefab/MarbleCrate_Small.prefab",
			"Assets/Prefab/MetalCrate_0.prefab",
			"Assets/Prefab/MetalCrate_Small.prefab",
			"Assets/Prefab/NewContentTag.prefab",
			"Assets/Prefab/ResourceBar.prefab",
			"Assets/Prefab/Shop.prefab",
			"Assets/Prefab/WoodCrate.prefab",
			"Assets/Prefab/WoodCrate_Small.prefab",
			"Assets/Prefab/Wow.prefab",
			"Assets/Scene/Scenes/UI/CakeRaceMenu.unity",
			"Assets/Scene/Scenes/UI/KingPigFeed.unity",
			"Assets/Scene/Scenes/UI/LevelSelection/Episode1LevelSelection.unity",
			"Assets/Scene/Scenes/UI/LevelSelection/Episode2LevelSelection.unity",
			"Assets/Scene/Scenes/UI/LevelSelection/Episode3LevelSelection.unity",
			"Assets/Scene/Scenes/UI/LevelSelection/Episode4LevelSelection.unity",
			"Assets/Scene/Scenes/UI/LevelSelection/Episode5LevelSelection.unity",
			"Assets/Scene/Scenes/UI/LevelSelection/Episode6LevelSelection.unity",
			"Assets/Scene/Scenes/UI/LevelSelection/RaceLevelSelection.unity",
			"Assets/Scene/Scenes/UI/LevelSelection/SandboxLevelSelection.unity",
			"Assets/Scene/Scenes/UI/Prefabs/EpisodeSelection.unity",
			"Assets/Scene/Scenes/UI/Workshop.unity",
			"Assets/Scene/Scenes/UI/MainMenu.unity",
		};

		[Test]
		public void ConvertedOwnersUseTheButtonPulseStateName()
		{
			int prefabOwners = 0;
			int sceneOwners = 0;
			foreach (string path in Assets)
			{
				string text = File.ReadAllText(path);
				int count = text.Split(new[] { "  - ButtonPulse\n" }, System.StringSplitOptions.None).Length - 1;
				if (path.EndsWith(".unity"))
				{
					sceneOwners += count;
					continue;
				}
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				Assert.IsNotNull(prefab, path);
				foreach (AnimationPlayback playback in prefab.GetComponentsInChildren<AnimationPlayback>(true))
				{
					if (playback.GetClip("ButtonPulse"))
					{
						prefabOwners++;
						using (var serialized = new SerializedObject(playback))
						{
							SerializedProperty names = serialized.FindProperty("m_ClipNames");
							Assert.IsTrue(names.arraySize > 0 && names.GetArrayElementAtIndex(0).stringValue == "ButtonPulse",
								path + " must keep the state name after using the shared copy");
						}
					}
				}
			}
			Assert.AreEqual(41, prefabOwners, "converted prefab owners");
			Assert.AreEqual(21, sceneOwners, "converted scene owners");
		}

		[Test]
		public void EveryOwnerIsConvertedAndTheOriginalIsNotLegacy()
		{
			AnimationClip original = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/ButtonPulse.anim");
			Assert.IsNotNull(original);
			Assert.IsFalse(original.legacy, "the tail converted the last owners");
			Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/ButtonPulse_Playback.anim"), "the copy is deleted");
			string guid = AssetDatabase.AssetPathToGUID("Assets/AnimationClip/ButtonPulse.anim");
			foreach (string path in Assets)
			{
				Assert.IsFalse(File.ReadAllText(path).Contains("m_Animation: {fileID: 7400000, guid: " + guid),
					path + " still references a legacy ButtonPulse Animation");
			}
		}

		[Test]
		public void PlayerProgressBarFieldPointsAtThePlayback()
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/ResourceBar.prefab");
			Assert.IsNotNull(prefab);
			Type barType = Type.GetType("RiseAndSwine.Menus.PlayerProgressBar, Assembly-CSharp", throwOnError: true);
			Component bar = prefab.GetComponentsInChildren(barType, true).FirstOrDefault() as Component;
			Assert.IsNotNull(bar);
			using (var serialized = new SerializedObject(bar))
			{
				SerializedProperty pulse = serialized.FindProperty("pulseAnimation");
				Assert.IsNotNull(pulse);
				Assert.IsInstanceOf<AnimationPlayback>(pulse.objectReferenceValue);
				Assert.IsNotNull(pulse.objectReferenceValue);
			}
		}

		[Test]
		public void ButtonPulseCodeNoLongerCachesAnimation()
		{
			Type pulseType = Type.GetType("RiseAndSwine.Ui.ButtonPulse, Assembly-CSharp", throwOnError: true);
			Assert.IsNull(pulseType.GetField("m_animation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic), "ButtonPulse still has an Animation field");
			Assert.IsNull(pulseType.GetField("m_legacyAnimation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic), "ButtonPulse still has the fallback field");
			Assert.IsNotNull(pulseType.GetField("m_playback", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic), "ButtonPulse has no playback field");
		}
	}
}
#endif
