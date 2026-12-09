#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.AnimationEditorTests
{
	/// <summary>Checks the main menu's cutover: three clips on playbacks, no legacy copies, fields rebound.</summary>
	public sealed class MainMenuAnimationCutoverTests
	{
		private static readonly string[] Prefabs =
		{
			"Assets/Resources/ui/notificationpopup.prefab",
			"Assets/Prefab/CakeRaceLocked.prefab",
			"Assets/Prefab/CakeRaceUnlocked.prefab",
			"Assets/Prefab/InGameBuildMenu.prefab",
			"Assets/Prefab/KingsFavoritePopup.prefab",
			"Assets/Prefab/NoFreeSlotsPopup.prefab",
			"Assets/Prefab/PurchaseLootcrateConfirmation.prefab",
			"Assets/Prefab/PurchaseProductConfirmation.prefab",
			"Assets/Prefab/SeasonEndDialog.prefab",
			"Assets/Prefab/SecretPartPineapple.prefab",
			"Assets/Prefab/SecretPartWilfred.prefab",
			"Assets/Prefab/UnlockLootCrateSlot.prefab",
		};

		private static readonly string[] Clips = { "Button_MouseOver", "GearAnimation", "MuljuJump" };

		[Test]
		public void PrefabsUsePlaybackForAllThreeClips()
		{
			var counts = new Dictionary<string, int>();
			foreach (string path in Prefabs)
			{
				GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				Assert.IsNotNull(root, path);
				foreach (Animation animation in root.GetComponentsInChildren<Animation>(true))
				{
					using (var serialized = new SerializedObject(animation))
					{
						SerializedProperty animations = serialized.FindProperty("m_Animations");
						for (int i = 0; i < animations.arraySize; i++)
						{
							AnimationClip clip = animations.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip;
							Assert.IsFalse(clip && Clips.Contains(clip.name), path + " still has " + (clip ? clip.name : "<null>"));
						}
					}
				}
				foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
				{
					foreach (string clip in Clips)
					{
						if (playback.GetClip(clip))
						{
							counts.TryGetValue(clip, out int count);
							counts[clip] = count + 1;
						}
					}
				}
			}
			Assert.AreEqual(11, counts["Button_MouseOver"], "prefab Button_MouseOver owners");
			Assert.AreEqual(1, counts["GearAnimation"], "prefab GearAnimation owners");
			Assert.AreEqual(2, counts["MuljuJump"], "prefab MuljuJump owners");
		}

		[Test]
		public void ClipsAreNotLegacyAndNoCopyRemains()
		{
			foreach (string name in Clips)
			{
				AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + name + ".anim");
				Assert.IsNotNull(clip, name);
				Assert.IsFalse(clip.legacy, name + " is still legacy");
			}
			Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/Button_MouseOver_Playback.anim"), "Button_MouseOver copy");
			Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/GearAnimation_Playback.anim"), "GearAnimation copy");
			Assert.IsNull(AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Playback/MuljuJump_Playback.anim"), "MuljuJump copy");
		}

		[Test]
		public void MainMenuGearFieldIsNotLeftNull()
		{
			string text = File.ReadAllText("Assets/Scene/Scenes/UI/MainMenu.unity");
			Assert.IsFalse(text.Contains("gearButtonAnimation: {fileID: 0}"), "the gear field must point at GearButton's playback");
			StringAssert.Contains("gearButtonAnimation: {fileID: 1714872862}", text);
		}

		[Test]
		public void ConsumerFieldsAreTypedAndRebound()
		{
			Type mainMenu = Type.GetType("RiseAndSwine.Menus.MainMenu, Assembly-CSharp", throwOnError: true);
			Assert.AreEqual(typeof(AnimationPlayback), mainMenu.GetField("gearButtonAnimation", BindingFlags.Instance | BindingFlags.NonPublic).FieldType);
			Type partSecret = Type.GetType("RiseAndSwine.Levels.PartSecret, Assembly-CSharp", throwOnError: true);
			Assert.AreEqual(typeof(AnimationPlayback), partSecret.GetField("onTapAnimation").FieldType);
			foreach (string path in new[] { "Assets/Prefab/SecretPartPineapple.prefab", "Assets/Prefab/SecretPartWilfred.prefab" })
			{
				GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				Component secret = root.GetComponentsInChildren(partSecret, true).FirstOrDefault();
				Assert.IsNotNull(secret, path + " PartSecret");
				using (var serialized = new SerializedObject(secret))
				{
					Assert.IsInstanceOf<AnimationPlayback>(serialized.FindProperty("onTapAnimation").objectReferenceValue, path);
				}
			}
		}
	}
}
#endif
