using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Converter for the animation migration. It replaces legacy
/// <see cref="Animation" /> components with <see cref="AnimationPlayback" />,
/// keeps the clip order and per-clip legacy wrap mode and length, and rewires
/// the AnimationHandler fields that point at the converted components.
///
/// A batch names the clips it owns. Only components whose every clip is in
/// that set are converted, so a scene that shares assets with a later batch
/// keeps its other legacy owners and their clips untouched.
/// </summary>
public static class AnimationPlaybackConverter
{
	private static readonly Dictionary<string, string> s_AssetText = new Dictionary<string, string>();

	private static readonly HashSet<Animation> s_PreparedReferences = new HashSet<Animation>();

	// Purely visual background waves. Every owner of both clips is listed:
	// the three resources prefabs and the six menu/selector scenes that carry
	// a baked copy. No code reads these components.
	private static readonly string[] OceanAssets =
	{
		"Assets/Resources/environment/background/background_jungle_01_set.prefab",
		"Assets/Resources/environment/background/background_forest_01_set 1.prefab",
		"Assets/Resources/environment/background/background_mm_01_set.prefab",
		"Assets/Scene/Scenes/UI/MainMenu.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/Episode1LevelSelection.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/Episode2LevelSelection.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/Episode6LevelSelection.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/RaceLevelSelection.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/SandboxLevelSelection.unity",
	};

	private static readonly string[] OceanClips = { "OceanAnimation", "OceanFoamAnimation" };

	// UI loading spinners. These are the current owners of the clip; the
	// inventory in docs/plans still lists prefabs that no longer exist.
	private static readonly string[] LoadingIndicatorAssets =
	{
		"Assets/Prefab/DailyChallengeDialog.prefab",
		"Assets/Prefab/InGameLevelCompleteMenu.prefab",
		"Assets/Prefab/LeaderboardDialog.prefab",
		"Assets/Prefab/Loader.prefab",
		"Assets/Prefab/SeasonEndDialog.prefab",
		"Assets/Prefab/Shop.prefab",
		"Assets/Scene/Scenes/UI/CakeRaceMenu.unity",
	};

	private static readonly string[] LoadingIndicatorClips = { "LoadingIndicatorRoll" };

	// The six Halloween/Indy masks and hats that fly away from a pig. Their
	// clip is only used by these prefabs, so the whole group moves together.
	private static readonly string[] LevelCompleteAssets = { "Assets/Prefab/InGameLevelCompleteMenu.prefab" };

	private static readonly string[] LevelCompleteClips =
	{
		"PigLevelCompleteAnimation",
		"LevelCompleteShadowAnimation",
		"LevelCompleteUnlockPartAnimation",
		"LevelCompleteLockAnimation",
		"RewardAnimation",
		"StarPulsing",
		"StarAppearing",
		"StarAppearing2",
		"StarAppearing3",
		"LevelCompleteLonePig1Star",
	};

	private static readonly string[] PartTutorialAssets =
	{
		"Assets/Prefab/Shop.prefab",
		"Assets/Prefab/InGameBuildMenu.prefab",
		"Assets/Prefab/CreditsMenu.prefab",
		"Assets/Prefab/InGameMechanicGiftScreen.prefab",
		"Assets/Prefab/TutorialBook.prefab",
		"Assets/Prefab/CakeRaceTutorialBook.prefab",
		"Assets/Prefab/PartUnavailableButton.prefab",
		"Assets/Prefab/InGameLevelCompleteMenu.prefab",
	};

	private static readonly string[] PartTutorialClips =
	{
		"PigMechanic",
		"PigMechanicWrench",
		"BringInTutorialBook",
		"BookOpen",
		"PageTurn",
		"PageTurnLeft",
		"PartLockClickAnimation",
		"PartStarClickAnimation",
		"PartStarlimitClickAnimation",
	};

	private static readonly string[] ButtonShakeAssets =
	{
		"Assets/Prefab/DailyChallengeDialog.prefab",
		"Assets/Prefab/LPASandboxUnlock.prefab",
		"Assets/Prefab/SpecialSandboxUnlock.prefab",
		"Assets/Prefab/LevelButton.prefab",
		"Assets/Prefab/RoadHogsUnlockDialog.prefab",
		"Assets/Prefab/UnlockRoadHogsPartsDialog.prefab",
		"Assets/Prefab/LevelJokerButton.prefab",
		"Assets/Prefab/LevelJokerButtonHalloween.prefab",
		"Assets/Prefab/InGamePauseMenu.prefab",
		"Assets/Prefab/LevelJokerButtonMM.prefab",
		"Assets/Prefab/EpisodeLootCrate.prefab",
		"Assets/Prefab/GetMoreScrapPopup.prefab",
		"Assets/Scene/Scenes/UI/CakeRaceMenu.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/RaceLevelSelection.unity",
	};

	private static readonly string[] ButtonShakeClips = { "ButtonShake" };

	private static readonly string[] HardCaseAssets =
	{
		"Assets/Prefab/InGameLevelCompleteMenu.prefab",
	};

	private static readonly string[] HardCaseClips = { "EpisodeThreeStarStamp" };

	private static readonly string[] LegacyBatch2Assets =
	{
		"Assets/Prefab/PartBox.prefab",
		"Assets/Prefab/InGameBuildMenu.prefab",
		"Assets/Prefab/RewardPopup.prefab",
	};

	private static readonly string[] LegacyBatch2Clips =
	{
		"BringInPartBox",
		"BringOutPartBox",
		"ToolBoxButton",
		"ToolBoxButtonSlide",
		"SchematicsButtonSlide",
		"RewardShow",
		"RewardClaim",
		"PartAppear",
		"PartboxCollect",
	};

	private static readonly string[] LegacyBatch3Assets =
	{
		"Assets/Resources/prefabs/pigduo.prefab",
		"Assets/Prefab/Bird_Black_01.prefab",
		"Assets/Prefab/Bird_Blue_01.prefab",
		"Assets/Prefab/Bird_Red_01.prefab",
		"Assets/Prefab/Bird_Yellow_01.prefab",
	};

	private static readonly string[] LegacyBatch3Clips = { "BirdSleep", "PigDuoError" };

	private static readonly string[] LegacyBatch4Assets =
	{
		"Assets/Scene/Scenes/Cutscenes/Episode5_Mid.unity",
		"Assets/Scene/Scenes/UI/KingPigFeed.unity",
	};

	private static readonly string[] LegacyBatch4Clips =
	{
		"CrossLinkPromoPulse",
		"ChiefPigSpying",
		"ChefPigSpying",
	};

	private static readonly string[] LegacyBatch1Assets =
	{
		"Assets/Resources/ui/tooltip.prefab",
		"Assets/Prefab/SandBox_Toggle.prefab",
		"Assets/Prefab/ContentNotAvailable.prefab",
		"Assets/Prefab/InGameFlightMenu.prefab",
	};

	private static readonly string[] LegacyBatch1Clips =
	{
		"TooltipOpen",
		"TooltipClose",
		"Sandbox_Toggle",
		"Episodes_To_SandBox",
		"ContentNotAvailable",
		"SandboxStarCounterCompleted",
	};

	private static readonly string[] LevelCompleteSharedAssets =
	{
		"Assets/Prefab/PartButtonLock.prefab",
		"Assets/Prefab/EpisodeButtonPlateauSandbox.prefab",
		"Assets/Prefab/EpisodeButtonJungleSandbox.prefab",
		"Assets/Prefab/EpisodeButtonSkullSandbox.prefab",
		"Assets/Prefab/EpisodeButtonForestSandbox.prefab",
		"Assets/Prefab/EpisodeButtonFODSandbox.prefab",
		"Assets/Prefab/EpisodeButtonMMSandbox.prefab",
		"Assets/Prefab/EpisodeButtonNightSandbox.prefab",
		"Assets/Prefab/EpisodeButtonStatueSandbox.prefab",
		"Assets/Prefab/EpisodeButtonLPASandbox.prefab",
		"Assets/Prefab/CreditsMenu.prefab",
		"Assets/Scene/Scenes/UI/KingPigFeed.unity",
		"Assets/Prefab/Reward.prefab",
		"Assets/Scene/Scenes/UI/LevelSelection/RaceLevelSelection.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/SandboxLevelSelection.unity",
	};

	private static readonly string[] LevelCompleteSharedClips =
	{
		"LevelCompleteLockAnimation",
		"LevelCompleteShadowAnimation",
		"LevelCompleteUnlockPartAnimation",
		"PigLevelCompleteAnimation",
	};

	private static readonly string[] MainMenuAssets =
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
		"Assets/Scene/Scenes/UI/MainMenu.unity",
	};

	private static readonly string[] MainMenuClips = { "Button_MouseOver", "GearAnimation", "MuljuJump" };

	private static readonly string[] MainMenuIgnoredConsumers = { "MainMenu", "ToolboxButton" };


	// The four owners left by B6. Their ancestor scripts still animate other
	// objects, but none of them looks up these ButtonPulse components.
	private static readonly string[] ButtonPulseTailAssets =
	{
		"Assets/Prefab/InGameLevelCompleteMenu.prefab",
		"Assets/Scene/Scenes/UI/Prefabs/EpisodeSelection.unity",
		"Assets/Scene/Scenes/UI/MainMenu.unity",
	};

	private static readonly string[] ButtonPulseTailIgnoredConsumers = { "MainMenu", "LevelComplete", "CompactEpisodeSelector" };

	// Autoplay visual loops: rotating glow, loading spinners and Toon eyes.
	private static readonly string[] VisualLoopAssets =
	{
		"Assets/Prefab/BoxChallenge.prefab",
		"Assets/Prefab/Cake.prefab",
		"Assets/Prefab/CakeFloating.prefab",
		"Assets/Prefab/DailyChallengeDialog.prefab",
		"Assets/Prefab/DynamicBoxChallenge.prefab",
		"Assets/Prefab/DynamicStarBox.prefab",
		"Assets/Prefab/FloatingStarBox.prefab",
		"Assets/Prefab/GoalArea_01.prefab",
		"Assets/Prefab/GoalArea_02.prefab",
		"Assets/Prefab/GoalArea_Halloween.prefab",
		"Assets/Prefab/GoalArea_MM.prefab",
		"Assets/Prefab/GoalArea_MM_Gold.prefab",
		"Assets/Prefab/GoalArea_MM_Grey_Light.prefab",
		"Assets/Prefab/GoalArea_MM_Light.prefab",
		"Assets/Prefab/GoalArea_Morning.prefab",
		"Assets/Prefab/GoalArea_StarLevel.prefab",
		"Assets/Prefab/SkullPopup.prefab",
		"Assets/Prefab/StarBox.prefab",
		"Assets/Prefab/StatuePopup.prefab",
		"Assets/Resources/ui/toons.prefab",
		"Assets/Resources/ui/toonsbutton.prefab",
		"Assets/Resources/ui/toonsbutton_cn.prefab",
		"Assets/Scene/Scenes/UI/MainMenu.unity",
	};

	// ButtonPulse is a real button behaviour, so its C# consumers are ported
	// before the batch. MainMenu is left for the MainMenu batch; the shared
	// clip stays legacy and the converted owners use an isolated copy.
	private static readonly string[] ButtonPulseAssets =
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
	};

	private static readonly string[] ButtonPulseClips = { "ButtonPulse" };

	private static readonly string[] VisualLoopClips = { "RotatingGlow", "LoadingIndicatorRoll", "ToonsEyes" };

	// Goal flags and maps are visual-only. GoalBox is already typed to
	// AnimationPlayback; every owner of both clips is in this list.
	private static readonly string[] GoalAssets =
	{
		"Assets/Prefab/GoalArea_01.prefab",
		"Assets/Prefab/GoalArea_02.prefab",
		"Assets/Prefab/GoalArea_Halloween.prefab",
		"Assets/Prefab/GoalArea_MM.prefab",
		"Assets/Prefab/GoalArea_MM_Gold.prefab",
		"Assets/Prefab/GoalArea_MM_Grey_Light.prefab",
		"Assets/Prefab/GoalArea_MM_Light.prefab",
		"Assets/Prefab/GoalArea_Morning.prefab",
		"Assets/Prefab/GoalArea_Night.prefab",
		"Assets/Prefab/GoalArea_StarLevel.prefab",
	};

	private static readonly string[] GoalClips = { "GoalVanishing", "MapVanishing" };

	private static readonly string[] MaskAssets =
	{
		"Assets/Prefab/DemonMask.prefab",
		"Assets/Prefab/DraculaMask.prefab",
		"Assets/Prefab/IndyHat.prefab",
		"Assets/Prefab/JasonMask.prefab",
		"Assets/Prefab/LecterMask.prefab",
		"Assets/Prefab/MummyMask.prefab",
	};

	private static readonly string[] MaskClips = { "HalloweenMaskFlyAway" };

	// Components that still call the legacy Animation API on themselves or a
	// child. A batch must port them to AnimationPlayback before it may convert
	// that owner; otherwise the old code throws after the component is gone.
	private static readonly HashSet<string> LegacyAnimationConsumers = new HashSet<string>(StringComparer.Ordinal)
	{
	};

	private static readonly string[] PilotAssets =
	{
		"Assets/Prefab/Bird_Blue.prefab",
		"Assets/Prefab/Bird_Red.prefab",
		"Assets/Prefab/Bird_Yellow.prefab",
		"Assets/Prefab/CrossPromotionOverlay.prefab",
		"Assets/Scene/Scenes/UI/StarLevelTransition.unity",
	};

	[MenuItem("Tools/Rise and Swine/Animation/Convert Ocean Backgrounds")]
	public static void ConvertOceanBackgroundsMenu()
	{
		ConvertOceanBackgrounds();
	}

	public static ConversionReport[] ConvertOceanBackgrounds()
	{
		return ConvertBatch("Ocean backgrounds", OceanAssets, OceanClips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Loading Indicators")]
	public static void ConvertLoadingIndicatorsMenu()
	{
		ConvertLoadingIndicators();
	}

	public static ConversionReport[] ConvertLoadingIndicators()
	{
		return ConvertBatch("Loading indicators", LoadingIndicatorAssets, LoadingIndicatorClips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Button Pulses")]
	public static void ConvertButtonPulsesMenu()
	{
		ConvertButtonPulses();
	}

	public static ConversionReport[] ConvertButtonPulses()
	{
		return ConvertBatch("Button pulses", ButtonPulseAssets, ButtonPulseClips, null, true);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Repair Material Curves")]
	public static void RepairMaterialCurves()
	{
		const string path = "Assets/Scene/Scenes/UI/StarLevelTransition.unity";
		Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
			{
				var clips = new List<AnimationClip>();
				using (var serialized = new SerializedObject(playback))
				{
					SerializedProperty array = serialized.FindProperty("m_Clips");
					for (int i = 0; i < array.arraySize; i++)
					{
						clips.Add(array.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip);
					}
					WriteMaterialCurves(serialized, clips);
					serialized.ApplyModifiedPropertiesWithoutUndo();
				}
			}
		}
		EditorSceneManager.MarkSceneDirty(scene);
		EditorSceneManager.SaveScene(scene);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Level Complete")]
	public static void ConvertLevelCompleteMenu()
	{
		ConvertLevelComplete();
	}

	public static ConversionReport[] ConvertLevelComplete()
	{
		return ConvertBatch("Level complete", LevelCompleteAssets, LevelCompleteClips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Legacy Batch 2")]
	public static void ConvertLegacyBatch2()
	{
		ConvertLegacyBatch2Batch();
	}

	public static ConversionReport[] ConvertLegacyBatch2Batch()
	{
		ConversionReport[] reports = ConvertBatch("Legacy batch 2", LegacyBatch2Assets, LegacyBatch2Clips);
		ConvertStandaloneClips(LegacyBatch2Clips);
		return reports;
	}

	// PartAppear and PartboxCollect are reached through AddClip at run time and
	// have no legacy Animation owner, so the owner-driven pass cannot flip them.
	private static void ConvertStandaloneClips(IEnumerable<string> names)
	{
		var owned = new HashSet<string>(names, StringComparer.Ordinal);
		foreach (string guid in AssetDatabase.FindAssets("t:AnimationClip"))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (!path.StartsWith("Assets/AnimationClip/", StringComparison.Ordinal))
			{
				continue;
			}
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
			if (!clip || !owned.Contains(clip.name) || !clip.legacy)
			{
				continue;
			}
			float length = clip.length;
			clip.legacy = false;
			AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
			settings.startTime = 0f;
			settings.stopTime = length;
			AnimationUtility.SetAnimationClipSettings(clip, settings);
			EditorUtility.SetDirty(clip);
		}
		AssetDatabase.SaveAssets();
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Legacy Batch 3")]
	public static void ConvertLegacyBatch3()
	{
		ConvertLegacyBatch3Batch();
	}

	public static ConversionReport[] ConvertLegacyBatch3Batch()
	{
		return ConvertBatch("Legacy batch 3", LegacyBatch3Assets, LegacyBatch3Clips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Legacy Batch 4")]
	public static void ConvertLegacyBatch4()
	{
		ConvertLegacyBatch4Batch();
	}

	public static ConversionReport[] ConvertLegacyBatch4Batch()
	{
		return ConvertBatch("Legacy batch 4", LegacyBatch4Assets, LegacyBatch4Clips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Legacy Batch 1")]
	public static void ConvertLegacyBatch1()
	{
		ConvertLegacyBatch1Batch();
	}

	public static ConversionReport[] ConvertLegacyBatch1Batch()
	{
		return ConvertBatch("Legacy batch 1", LegacyBatch1Assets, LegacyBatch1Clips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert LevelComplete Shared")]
	public static void ConvertLevelCompleteShared()
	{
		ConvertLevelCompleteSharedBatch();
	}

	public static ConversionReport[] ConvertLevelCompleteSharedBatch()
	{
		return ConvertBatch("LevelComplete shared clips", LevelCompleteSharedAssets, LevelCompleteSharedClips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Animation Hard Cases")]
	public static void ConvertAnimationHardCases()
	{
		ConvertAnimationHardCasesBatch();
	}

	public static ConversionReport[] ConvertAnimationHardCasesBatch()
	{
		return ConvertBatch("Animation hard cases", HardCaseAssets, HardCaseClips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Part Tutorial")]
	public static void ConvertPartTutorial()
	{
		ConvertPartTutorialBatch();
	}

	public static ConversionReport[] ConvertPartTutorialBatch()
	{
		return ConvertBatch("Part and tutorial", PartTutorialAssets, PartTutorialClips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Button Shake")]
	public static void ConvertButtonShake()
	{
		ConvertButtonShakeBatch();
	}

	public static ConversionReport[] ConvertButtonShakeBatch()
	{
		return ConvertBatch("Button shake", ButtonShakeAssets, ButtonShakeClips, null, PrepareUnscaledAnimations, RebindUnscaledAnimations);
	}

	private static void PrepareUnscaledAnimations(GameObject root)
	{
		foreach (UnscaledAnimation unscaled in root.GetComponentsInChildren<UnscaledAnimation>(true))
		{
			using (var serialized = new SerializedObject(unscaled))
			{
				SerializedProperty animation = serialized.FindProperty("m_animationPlayback");
				if (animation.objectReferenceValue is Animation legacy)
				{
					s_PreparedReferences.Add(legacy);
				}
				animation.objectReferenceValue = null;
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}
		}
	}

	private static void RebindUnscaledAnimations(GameObject root)
	{
		foreach (UnscaledAnimation unscaled in root.GetComponentsInChildren<UnscaledAnimation>(true))
		{
			AnimationPlayback playback = unscaled.GetComponent<AnimationPlayback>();
			if (!playback)
			{
				Debug.LogError("Could not rebind UnscaledAnimation on " + PathOf(unscaled.transform), unscaled);
				throw new InvalidOperationException("Could not rebind UnscaledAnimation on " + PathOf(unscaled.transform));
			}
			using (var serialized = new SerializedObject(unscaled))
			{
				serialized.FindProperty("m_animationPlayback").objectReferenceValue = playback;
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}
		}
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert MainMenu Animations")]
	public static void ConvertMainMenuAnimationsMenu()
	{
		ConvertMainMenuAnimations();
	}

	public static ConversionReport[] ConvertMainMenuAnimations()
	{
		return ConvertBatch("MainMenu animations", MainMenuAssets, MainMenuClips, MainMenuIgnoredConsumers, true);
	}

	private static List<(MonoBehaviour Consumer, Animation Original)> CaptureConsumerBindings(
		string path, GameObject[] roots, ConversionContext context)
	{
		var bindings = new List<(MonoBehaviour Consumer, Animation Original)>();
		if (!context.RebindConsumers)
		{
			return bindings;
		}

		var consumers = roots.SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
			.Where(consumer => consumer is MainMenu or PartSecret or PlayerProgressBar);
		foreach (MonoBehaviour consumer in consumers)
		{
			using var serialized = new SerializedObject(consumer);
			SerializedProperty property = ConsumerAnimationReference(serialized);
			if (property.objectReferenceValue is AnimationPlayback existing && existing)
			{
				continue;
			}

			// The field is already typed as AnimationPlayback. An old Animation
			// may resolve as null in SerializedProperty but still has a PPtr in YAML.
			ulong consumerId = GlobalObjectId.GetGlobalObjectIdSlow(consumer).targetObjectId;
			Match block = YamlBlockPattern.Matches(AssetText(path)).Cast<Match>()
				.FirstOrDefault(match => match.Groups[2].Value == consumerId.ToString());
			Match value = block == null ? null : Regex.Match(block.Groups[3].Value, @"^  " + property.name + @": (.*)$", RegexOptions.Multiline);
			Match reference = value != null && value.Success ? ReferencePattern.Match(value.Groups[1].Value) : null;
			if (reference == null || !reference.Success || !ulong.TryParse(reference.Groups[1].Value, out ulong id) || id == 0)
			{
				throw new InvalidOperationException($"{path}: {consumer.GetType().Name}.{property.name} has no original animation reference.");
			}
			string guid = reference.Groups[2].Success ? reference.Groups[2].Value : null;
			Animation original = roots.SelectMany(root => root.GetComponentsInChildren<Animation>(true))
				.SingleOrDefault(candidate => MatchesOriginalReference(candidate, id, guid));
			if (!original)
			{
				throw new InvalidOperationException($"{path}: {consumer.GetType().Name}.{property.name} references an animation that cannot be resolved.");
			}
			bindings.Add((consumer, original));

			// Allow just this field through the guard. Other owners still block conversion.
			string key = guid == null ? "l:" + path + ":" + id : "g:" + guid + ":" + id;
			context.ReferenceCounts[key]--;
		}
		return bindings;
	}

	private static bool MatchesOriginalReference(Animation candidate, ulong id, string guid)
	{
		GlobalObjectId identifier = GlobalObjectId.GetGlobalObjectIdSlow(candidate);
		if (guid == null)
		{
			return identifier.targetObjectId == id;
		}
		if (identifier.targetObjectId == id && identifier.assetGUID.ToString() == guid)
		{
			return true;
		}
		Animation source = PrefabUtility.GetCorrespondingObjectFromSource(candidate);
		if (!source)
		{
			return false;
		}
		identifier = GlobalObjectId.GetGlobalObjectIdSlow(source);
		return identifier.targetObjectId == id && identifier.assetGUID.ToString() == guid;
	}

	private static SerializedProperty ConsumerAnimationReference(SerializedObject serialized)
	{
		return serialized.targetObject switch
		{
			MainMenu => serialized.FindProperty("gearButtonAnimation"),
			PlayerProgressBar => serialized.FindProperty("pulseAnimation"),
			_ => serialized.FindProperty(nameof(PartSecret.onTapAnimation)),
		};
	}

	private static void RebindConsumers(List<(MonoBehaviour Consumer, Animation Original)> bindings,
		Animation original, AnimationPlayback playback, ConversionReport report)
	{
		for (int i = bindings.Count - 1; i >= 0; i--)
		{
			var (consumer, target) = bindings[i];
			if (target != original)
			{
				continue;
			}
			using var serialized = new SerializedObject(consumer);
			ConsumerAnimationReference(serialized).objectReferenceValue = playback;
			serialized.ApplyModifiedPropertiesWithoutUndo();
			bindings.RemoveAt(i);
			report.ReferencesRewired++;
		}
	}

	private static void RequireBoundConsumers(List<(MonoBehaviour Consumer, Animation Original)> bindings, ConversionReport report)
	{
		if (bindings.Count != 0)
		{
			var (consumer, original) = bindings[0];
			using var serialized = new SerializedObject(consumer);
			throw new InvalidOperationException($"{report.Path}: {consumer.GetType().Name}.{ConsumerAnimationReference(serialized).name} has no replacement on {PathOf(original.transform)}.");
		}
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Button Pulse Tail")]
	public static void ConvertButtonPulseTailMenu()
	{
		ConvertButtonPulseTail();
	}

	public static ConversionReport[] ConvertButtonPulseTail()
	{
		return ConvertBatch("Button pulse tail", ButtonPulseTailAssets, ButtonPulseClips, ButtonPulseTailIgnoredConsumers);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Visual Loops")]
	public static void ConvertVisualLoopsMenu()
	{
		ConvertVisualLoops();
	}

	public static ConversionReport[] ConvertVisualLoops()
	{
		return ConvertBatch("Visual loops", VisualLoopAssets, VisualLoopClips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Goal Areas")]
	public static void ConvertGoalAreasMenu()
	{
		ConvertGoalAreas();
	}

	public static ConversionReport[] ConvertGoalAreas()
	{
		return ConvertBatch("Goal areas", GoalAssets, GoalClips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Mask Animations")]
	public static void ConvertMaskAnimationsMenu()
	{
		ConvertMaskAnimations();
	}

	public static ConversionReport[] ConvertMaskAnimations()
	{
		return ConvertBatch("Mask animations", MaskAssets, MaskClips);
	}

	public static ConversionReport[] ConvertBatch(string label, string[] assets, string[] clipNames, string[] ignoredConsumers = null, Action<GameObject> prepareRoot = null, Action<GameObject> afterConvert = null)
	{
		return ConvertBatch(label, assets, clipNames, ignoredConsumers, false, prepareRoot, afterConvert);
	}

	private static ConversionReport[] ConvertBatch(string label, string[] assets, string[] clipNames, string[] ignoredConsumers, bool rebindConsumers,
		Action<GameObject> prepareRoot = null, Action<GameObject> afterConvert = null)
	{
		s_AssetText.Clear();
		s_PreparedReferences.Clear();
		var batch = new HashSet<string>(assets);
		ConversionContext context = BuildContext(batch, clipNames, ignoredConsumers);
		context.PrepareRoot = prepareRoot;
		context.AfterConvert = afterConvert;
		context.RebindConsumers = rebindConsumers;
		var reports = new List<ConversionReport>(assets.Length);
		try
		{
			foreach (string path in assets)
			{
				if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
				{
					reports.Add(ConvertPrefabWithContext(path, context));
				}
				else if (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
				{
					reports.Add(ConvertSceneWithContext(path, context));
				}
				else
				{
					throw new ArgumentException($"Not a prefab or scene: {path}", nameof(assets));
				}
			}
		}
		catch (Exception exception)
		{
			var saved = new List<string>();
			foreach (ConversionReport report in reports)
			{
				if (report.Converted > 0 || report.ReferencesRewired > 0)
				{
					saved.Add(report.Path);
				}
			}
			string paths = saved.Count == 0
				? string.Empty
				: " Already saved (no clip legacy flag changed): " + string.Join(", ", saved) + ". Run `git checkout -- " + string.Join(" ", saved) + "` before retrying.";
			Debug.LogError($"{label} conversion stopped; no clip legacy flag was changed: {exception.Message}{paths}");
			throw;
		}
		// The clips are flipped only after every owner has been saved. A failed
		// save above therefore leaves the original clips legacy for the old
		// components that are still in the assets.
		ApplyClipChanges(context);
		var summary = new StringBuilder(label + " conversion\n");
		foreach (ConversionReport report in reports)
		{
			summary.AppendLine(report.ToString());
		}
		Debug.Log(summary.ToString());
		return reports.ToArray();
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Pilot Assets")]
	public static void ConvertPilot()
	{
		ConvertBatch("AnimationPlayback pilot", PilotAssets, null);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Validate Pilot Assets")]
	public static void ValidatePilot()
	{
		ValidateAsset("Assets/Prefab/Bird_Blue.prefab");
		ValidateAsset("Assets/Prefab/Bird_Red.prefab");
		ValidateAsset("Assets/Prefab/Bird_Yellow.prefab");
		ValidateAsset("Assets/Prefab/CrossPromotionOverlay.prefab");
		ValidateAsset("Assets/Scene/Scenes/UI/StarLevelTransition.unity");
	}

	public static ConversionReport ConvertPrefab(string path)
	{
		return ConvertBatch("Single prefab", new[] { path }, null)[0];
	}

	public static ConversionReport ConvertScene(string path)
	{
		return ConvertBatch("Single scene", new[] { path }, null)[0];
	}

	private static ConversionContext BuildContext(ISet<string> batch, IEnumerable<string> clipNames = null, IEnumerable<string> ignoredConsumers = null)
	{
		var context = new ConversionContext
		{
			Batch = batch,
		};
		if (ignoredConsumers != null)
		{
			context.IgnoredConsumers = new HashSet<string>(ignoredConsumers, StringComparer.Ordinal);
		}
		if (clipNames != null)
		{
			context.OwnedClips = new HashSet<string>(clipNames, StringComparer.Ordinal);
		}
		// Decide every owner before any legacy flag is changed. A clip used by
		// an owner we are not converting must stay legacy for that owner.
		foreach (string path in batch)
		{
			CollectSkippedClips(path, context);
			CollectAnimationIds(path, context);
		}
		// A previous run may have saved owners before failing. Their playback
		// clips are already referenced by on-disk assets, so flip them in this
		// run even though no legacy component still names them.
		CollectLegacyReferenceCounts(context);
		// Existing playback clips from a partial run are candidates only. They
		// still have to pass the whole-project owner check; never pre-map them.
		foreach (AnimationClip clip in context.AlreadyConvertedClips)
		{
			if (!clip)
			{
				continue;
			}
			if (IsFullyConvertedClip(clip, context))
			{
				context.RecordedLength[clip] = clip.length;
				context.FlipClips.Add(clip);
			}
			else
			{
				Debug.LogWarning($"Leaving clip '{clip.name}' legacy: not every owner is in this batch.");
			}
		}
		return context;
	}

	private static bool IsOwned(Animation animation, ConversionContext context)
	{
		if (context.OwnedClips == null)
		{
			return true;
		}
		bool sawClip = false;
		foreach (AnimationClip clip in ReadClips(animation))
		{
			if (!clip)
			{
				continue;
			}
			sawClip = true;
			if (!context.OwnedClips.Contains(clip.name))
			{
				return false;
			}
		}
		AnimationClip defaultClip = animation.clip;
		if (defaultClip)
		{
			sawClip = true;
			if (!context.OwnedClips.Contains(defaultClip.name))
			{
				return false;
			}
		}
		return sawClip;
	}

	private static void CollectSkippedClips(string path, ConversionContext context)
	{
		if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
		{
			GameObject root = PrefabUtility.LoadPrefabContents(path);
			try
			{
				CollectSkippedClips(root, context);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			return;
		}
		if (!path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
		try
		{
			foreach (GameObject root in scene.GetRootGameObjects())
			{
				CollectSkippedClips(root, context);
			}
		}
		finally
		{
			EditorSceneManager.CloseScene(scene, true);
		}
	}

	private static void CollectSkippedClips(GameObject root, ConversionContext context)
	{
		foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
		{
			using (var serialized = new SerializedObject(playback))
			{
				AnimationClip defaultClip = serialized.FindProperty("m_Clip").objectReferenceValue as AnimationClip;
				if (defaultClip)
				{
					context.AlreadyConvertedClips.Add(defaultClip);
				}
				SerializedProperty clips = serialized.FindProperty("m_Clips");
				for (int i = 0; i < clips.arraySize; i++)
				{
					AnimationClip clip = clips.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip;
					if (clip)
					{
						context.AlreadyConvertedClips.Add(clip);
					}
				}
			}
		}
		foreach (Animation animation in root.GetComponentsInChildren<Animation>(true))
		{
			if (!IsSkipped(animation) && IsOwned(animation, context) && LegacyConsumer(animation.transform, context) == null)
			{
				continue;
			}
			foreach (AnimationClip clip in ReadClips(animation))
			{
				if (clip)
				{
					context.SkippedClips.Add(clip);
				}
			}
		}
	}

	private static readonly Regex ReferencePattern = new Regex(@"\{fileID:\s*(-?\d+)(?:\s*,\s*guid:\s*([0-9a-fA-F]+))?", RegexOptions.Compiled);

	private static readonly Regex YamlBlockPattern = new Regex(@"^--- !u!(\d+) &(\d+).*?$(.*?)(?=^--- !u!|\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.Compiled);

	private static void CollectAnimationIds(string path, ConversionContext context)
	{
		var gameObjects = new Dictionary<long, string>();
		var transforms = new Dictionary<long, (long GameObject, long Father)>();
		var gameObjectTransform = new Dictionary<long, long>();
		var animationObjects = new List<(long Animation, long GameObject)>();
		foreach (Match block in YamlBlockPattern.Matches(AssetText(path)))
		{
			if (!long.TryParse(block.Groups[2].Value, out long fileId))
			{
				continue;
			}
			string body = block.Groups[3].Value;
			string classId = block.Groups[1].Value;
			if (classId == "1")
			{
				Match name = Regex.Match(body, @"^  m_Name: (.*)$", RegexOptions.Multiline);
				gameObjects[fileId] = name.Success ? name.Groups[1].Value.Trim() : string.Empty;
			}
			else if (classId == "4" || classId == "224")
			{
				Match gameObject = Regex.Match(body, @"m_GameObject: \{fileID: (-?\d+)\}");
				Match father = Regex.Match(body, @"m_Father: \{fileID: (-?\d+)\}");
				if (gameObject.Success && long.TryParse(gameObject.Groups[1].Value, out long goId))
				{
					long fatherId = father.Success && long.TryParse(father.Groups[1].Value, out long parsedFather) ? parsedFather : 0;
					transforms[fileId] = (goId, fatherId);
					gameObjectTransform[goId] = fileId;
				}
			}
			else if (classId == "111")
			{
				Match gameObject = Regex.Match(body, @"m_GameObject: \{fileID: (-?\d+)\}");
				if (gameObject.Success && long.TryParse(gameObject.Groups[1].Value, out long goId))
				{
					animationObjects.Add((fileId, goId));
				}
			}
		}
		var perObjectIndex = new Dictionary<long, int>();
		foreach ((long animationId, long gameObjectId) in animationObjects)
		{
			perObjectIndex.TryGetValue(gameObjectId, out int index);
			perObjectIndex[gameObjectId] = index + 1;
			var names = new List<string>();
			long current = gameObjectId;
			for (int guard = 0; guard < 128 && current != 0; guard++)
			{
				if (!gameObjects.TryGetValue(current, out string name))
				{
					break;
				}
				names.Add(name);
				if (!gameObjectTransform.TryGetValue(current, out long transformId)
					|| !transforms.TryGetValue(transformId, out (long GameObject, long Father) transform)
					|| !transforms.TryGetValue(transform.Father, out (long GameObject, long Father) parent))
				{
					break;
				}
				current = parent.GameObject;
				if (current == gameObjectId)
				{
					break;
				}
			}
			names.Reverse();
			context.AnimationIds[path + "|" + string.Join("/", names) + "|" + index] = animationId;
		}
	}

	private static void CollectLegacyReferenceCounts(ConversionContext context)
	{
		foreach (string path in AssetDatabase.GetAllAssetPaths())
		{
			if (!path.StartsWith("Assets/", StringComparison.Ordinal))
			{
				continue;
			}
			if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
				&& !path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
				&& !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text = AssetText(path);
			foreach (Match match in ReferencePattern.Matches(text))
			{
				if (!long.TryParse(match.Groups[1].Value, out long fileId) || fileId == 0)
					{
						continue;
					}
				int lineStart = text.LastIndexOf('\n', match.Index) + 1;
				string before = text.Substring(lineStart, match.Index - lineStart);
				if (before.TrimStart().StartsWith("- component:", StringComparison.Ordinal))
					{
						continue;
					}
				string guid = match.Groups[2].Success ? match.Groups[2].Value : null;
				string key = guid == null
					? "l:" + path + ":" + fileId
					: "g:" + guid + ":" + fileId;
				context.ReferenceCounts.TryGetValue(key, out int count);
				context.ReferenceCounts[key] = count + 1;
			}
		}
	}

	private static bool HasSerializedReference(Animation animation, string assetPath, ConversionContext context)
	{
		if (s_PreparedReferences.Contains(animation))
		{
			return false;
		}
		int index = 0;
		foreach (Animation sibling in animation.gameObject.GetComponents<Animation>())
		{
			if (sibling == animation)
			{
				break;
			}
			index++;
		}
		if (!context.AnimationIds.TryGetValue(assetPath + "|" + PathOf(animation.transform) + "|" + index, out long localId))
		{
			if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(animation, out _, out localId) || localId == 0)
			{
				return true;
			}
		}
		context.ReferenceCounts.TryGetValue("l:" + assetPath + ":" + localId, out int localCount);
		string guid = AssetDatabase.AssetPathToGUID(assetPath);
		context.ReferenceCounts.TryGetValue("g:" + guid + ":" + localId, out int globalCount);
		if (localCount > 0 || globalCount > 0)
		{
			return true;
		}
		return false;
	}

	private static bool IsFullyConvertedClip(AnimationClip clip, ConversionContext context)
	{
		return !context.SkippedClips.Contains(clip) && CountExternalReferences(clip, null, context.Batch) == 0;
	}

	private static string LegacyConsumer(Transform transform, ConversionContext context)
	{
		for (Transform current = transform; current; current = current.parent)
		{
			foreach (MonoBehaviour behaviour in current.GetComponents<MonoBehaviour>())
			{
				string type = behaviour ? behaviour.GetType().Name : null;
				if (type != null && LegacyAnimationConsumers.Contains(type)
					&& (context.IgnoredConsumers == null || !context.IgnoredConsumers.Contains(type)))
				{
					return type;
				}
			}
		}
		return null;
	}

	private static string UnsupportedBinding(Animation animation)
	{
		foreach (AnimationClip clip in ReadClips(animation))
		{
			if (!clip)
			{
				continue;
			}
			foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
			{
				if (binding.type == typeof(Animation) && binding.propertyName != "m_Enabled")
				{
					return $"Animation.{binding.propertyName} in {clip.name}";
				}
			}
		}
		return null;
	}

	private static bool IsSkipped(Animation animation)
	{
		if (animation.gameObject.GetComponent<AnimationPlayback>())
		{
			return true;
		}
		Animator animator = animation.gameObject.GetComponent<Animator>();
		return animator && (animator.runtimeAnimatorController || animator.avatar);
	}

	private static ConversionReport ConvertPrefabWithContext(string path, ConversionContext context)
	{
		var report = new ConversionReport(path);
		GameObject root = PrefabUtility.LoadPrefabContents(path);
		try
		{
			context.PrepareRoot?.Invoke(root);
			var bindings = CaptureConsumerBindings(path, new[] { root }, context);
			ConvertRoot(root, path, context, report, bindings);
			RequireBoundConsumers(bindings, report);
			context.AfterConvert?.Invoke(root);
			if (report.Converted > 0 || report.ReferencesRewired > 0)
			{
				GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
				if (!saved)
				{
					Debug.LogError($"Could not save prefab {path}.");
					throw new InvalidOperationException($"Could not save prefab {path}.");
				}
				AssetDatabase.SaveAssets();
			}
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(root);
		}
		return report;
	}

	private static ConversionReport ConvertSceneWithContext(string path, ConversionContext context)
	{
		var report = new ConversionReport(path);
		Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
		GameObject[] roots = scene.GetRootGameObjects();
		var bindings = CaptureConsumerBindings(path, roots, context);
		foreach (GameObject root in roots)
		{
			ConvertRoot(root, path, context, report, bindings);
		}
		RequireBoundConsumers(bindings, report);
		if (report.Converted > 0 || report.ReferencesRewired > 0)
		{
			EditorSceneManager.MarkSceneDirty(scene);
			if (!EditorSceneManager.SaveScene(scene))
			{
				throw new InvalidOperationException($"Could not save scene {path}.");
			}
			AssetDatabase.SaveAssets();
		}
		return report;
	}

	private static void ConvertRoot(GameObject root, string assetPath, ConversionContext context, ConversionReport report,
		List<(MonoBehaviour Consumer, Animation Original)> bindings)
	{
		Animation[] animations = root.GetComponentsInChildren<Animation>(true);
		if (animations.Length == 0)
		{
			return;
		}

		foreach (var group in animations.GroupBy(animation => animation.gameObject))
		{
			if (group.Count() < 2)
			{
				continue;
			}
			Animation keep = group.First();
			foreach (Animation extra in group.Skip(1))
			{
				keep.playAutomatically |= extra.playAutomatically;
				keep.enabled |= extra.enabled;
				if (!keep.clip)
				{
					keep.clip = extra.clip;
				}
				foreach (AnimationClip clip in ReadClips(extra))
				{
					if (!clip || ReadClips(keep).Contains(clip))
					{
						continue;
					}
					keep.AddClip(clip, clip.name);
				}
				UnityEngine.Object.DestroyImmediate(extra, true);
			}
			Debug.LogWarning($"Merged multiple Animation components on {PathOf(keep.transform)} in {assetPath} into one before conversion.", keep);
		}
		animations = root.GetComponentsInChildren<Animation>(true);
		var converted = new HashSet<Animation>();
		foreach (Animation animation in animations)
		{
			if (IsSkipped(animation))
			{
				report.Skipped.Add($"{PathOf(animation.transform)} is not converted");
				foreach (AnimationClip clip in ReadClips(animation))
				{
					if (clip)
					{
						context.SkippedClips.Add(clip);
					}
				}
				continue;
			}
			if (!IsOwned(animation, context))
			{
				report.Skipped.Add($"{PathOf(animation.transform)} is outside this batch");
				continue;
			}
			if (HasSerializedReference(animation, assetPath, context))
			{
				report.Skipped.Add($"{PathOf(animation.transform)} has a serialized reference");
				Debug.LogWarning($"Not converting {PathOf(animation.transform)} in {assetPath}: a serialized field still references this Animation. Rebind it to AnimationPlayback in the batch first.", animation);
				foreach (AnimationClip clip in ReadClips(animation))
				{
					if (clip)
					{
						context.SkippedClips.Add(clip);
					}
				}
				continue;
			}
			string unsupported = UnsupportedBinding(animation);
			if (unsupported != null)
			{
				report.Skipped.Add($"{PathOf(animation.transform)} has unsupported {unsupported}");
				Debug.LogError($"Not converting {PathOf(animation.transform)} in {assetPath}: {unsupported} has no AnimationPlayback equivalent yet.", animation);
				foreach (AnimationClip clip in ReadClips(animation))
				{
					if (clip)
					{
						context.SkippedClips.Add(clip);
					}
				}
				continue;
			}
			string consumer = LegacyConsumer(animation.transform, context);
			if (consumer != null)
			{
				report.Skipped.Add($"{PathOf(animation.transform)} still calls Animation from {consumer}");
				Debug.LogWarning($"Not converting {PathOf(animation.transform)} in {assetPath}: {consumer} still calls UnityEngine.Animation. Port that code path first.", animation);
				foreach (AnimationClip clip in ReadClips(animation))
				{
					if (clip)
					{
						context.SkippedClips.Add(clip);
					}
				}
				continue;
			}
			converted.Add(animation);
		}
		if (converted.Count == 0)
		{
			return;
		}

		foreach (Animation animation in converted)
		{
			List<AnimationClip> clips = ReadClips(animation);
			foreach (AnimationClip clip in clips)
			{
				ResolveClip(clip, assetPath, context, report);
			}
			ResolveClip(animation.clip, assetPath, context, report);
		}

		foreach (Animation animation in converted)
		{
			List<AnimationClip> clips = ReadClips(animation);
			AnimationClip defaultClip = animation.clip;
			var mapped = new List<AnimationClip>(clips.Count);
			foreach (AnimationClip clip in clips)
			{
				mapped.Add(clip && context.ClipMap.TryGetValue(clip, out AnimationClip replacement) ? replacement : clip);
			}
			AnimationClip mappedDefault = defaultClip && context.ClipMap.TryGetValue(defaultClip, out AnimationClip defaultReplacement)
				? defaultReplacement
				: defaultClip;

			AnimationPlayback playback = animation.gameObject.AddComponent<AnimationPlayback>();
			playback.enabled = animation.enabled;
			using (var serialized = new SerializedObject(playback))
			{
				serialized.FindProperty("m_Clip").objectReferenceValue = mappedDefault;
				SerializedProperty clipArray = serialized.FindProperty("m_Clips");
				SerializedProperty nameArray = serialized.FindProperty("m_ClipNames");
				SerializedProperty wrapArray = serialized.FindProperty("m_ClipWrapModes");
				clipArray.arraySize = mapped.Count;
				nameArray.arraySize = mapped.Count;
				wrapArray.arraySize = mapped.Count;
				for (int i = 0; i < mapped.Count; i++)
				{
					AnimationClip clip = mapped[i];
					AnimationClip original = clips[i];
					clipArray.GetArrayElementAtIndex(i).objectReferenceValue = clip;
					nameArray.GetArrayElementAtIndex(i).stringValue = original ? original.name : string.Empty;
					wrapArray.GetArrayElementAtIndex(i).intValue = original && context.RecordedWrap.TryGetValue(original, out PlaybackWrapMode wrap)
						? (int)wrap
						: 0;
				}
				serialized.FindProperty("m_PlayAutomatically").boolValue = animation.playAutomatically;
				serialized.FindProperty("m_WrapMode").intValue = (int)animation.wrapMode;
				serialized.FindProperty("m_Clock").intValue = (int)animation.updateMode;
				serialized.FindProperty("m_Culling").intValue = animation.cullingType == AnimationCullingType.AlwaysAnimate ? 0 : 1;
				serialized.FindProperty("m_AnimatePhysics").boolValue = animation.animatePhysics;
				WriteMaterialCurves(serialized, clips);
				ValidateMaterialCurves(serialized, clips);
				WritePlaybackCurves(serialized, clips);
				ValidatePlaybackCurves(serialized, clips);
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}

			RebindConsumers(bindings, animation, playback, report);
			report.RemainingReferences += CountRemainingReferences(root, animation);
			UnityEngine.Object.DestroyImmediate(animation, true);
			report.Converted++;
			report.Components.Add($"{PathOf(playback.transform)}: {mapped.Count} clip(s)");
		}
	}

	// A Playables graph does not sample the legacy Material bindings that a mask
	// fade uses. Copy those curves onto the component so the runtime adapter can
	// evaluate them on the same clock and with the same weights.
	private static void WriteMaterialCurves(SerializedObject serialized, List<AnimationClip> originals)
	{
		var entries = new List<MaterialCurveData>();
		for (int i = 0; i < originals.Count; i++)
		{
			AnimationClip original = originals[i];
			if (!original)
			{
				continue;
			}
			string clipName = PlaybackNameAt(serialized, i);
			foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(original))
			{
				string property;
				if (typeof(Renderer).IsAssignableFrom(binding.type))
				{
					if (binding.propertyName == "m_Enabled")
					{
						property = "m_Enabled";
					}
					else if (binding.propertyName.StartsWith("material.", StringComparison.Ordinal))
					{
						property = binding.propertyName.Substring("material.".Length);
					}
					else
					{
						continue;
					}
				}
				else if (binding.type == typeof(Material))
				{
					property = binding.propertyName;
				}
				else
				{
					continue;
				}
				AnimationCurve curve = AnimationUtility.GetEditorCurve(original, binding);
				if (curve != null)
				{
					entries.Add(new MaterialCurveData
					{
						Clip = clipName,
						Path = binding.path,
						Property = property,
						Curve = curve,
					});
				}
			}
		}
		SerializedProperty curves = serialized.FindProperty("m_MaterialCurves");
		curves.arraySize = entries.Count;
		for (int i = 0; i < entries.Count; i++)
		{
			SerializedProperty entry = curves.GetArrayElementAtIndex(i);
			entry.FindPropertyRelative("clip").stringValue = entries[i].Clip;
			entry.FindPropertyRelative("path").stringValue = entries[i].Path;
			entry.FindPropertyRelative("property").stringValue = entries[i].Property;
			entry.FindPropertyRelative("curve").animationCurveValue = entries[i].Curve;
		}
	}

	private static string PlaybackNameAt(SerializedObject serialized, int index)
	{
		SerializedProperty names = serialized.FindProperty("m_ClipNames");
		string name = index < names.arraySize ? names.GetArrayElementAtIndex(index).stringValue : null;
		if (!string.IsNullOrEmpty(name))
		{
			return name;
		}
		var clip = (AnimationClip)serialized.FindProperty("m_Clips").GetArrayElementAtIndex(index).objectReferenceValue;
		return clip ? clip.name : string.Empty;
	}

	// Animation.m_Enabled is a legacy component binding, not a renderer or
	// material binding. Keep it typed so the adapter can apply it after its
	// own sampling without a permanent legacy Animation exception.
	private static void WritePlaybackCurves(SerializedObject serialized, List<AnimationClip> originals)
	{
		var entries = new List<MaterialCurveData>();
		for (int i = 0; i < originals.Count; i++)
		{
			AnimationClip original = originals[i];
			if (!original)
			{
				continue;
			}
			foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(original))
			{
				bool animationEnabled = binding.type == typeof(Animation) && binding.propertyName == "m_Enabled";
				bool animateColor = binding.type == typeof(AnimateColor) && binding.propertyName.StartsWith("color.", StringComparison.Ordinal);
				if (!animationEnabled && !animateColor)
				{
					continue;
				}
				if (animationEnabled && !string.IsNullOrEmpty(binding.path))
				{
					throw new InvalidOperationException($"{original.name} animates Animation.m_Enabled at child path '{binding.path}', which AnimationPlayback cannot apply.");
				}
				AnimationCurve curve = AnimationUtility.GetEditorCurve(original, binding);
				if (curve == null)
				{
					continue;
				}
				entries.Add(new MaterialCurveData
				{
					Clip = PlaybackNameAt(serialized, i),
					Path = binding.path,
					Property = animationEnabled ? "m_Enabled" : binding.propertyName,
					Curve = curve,
				});
			}
		}
		SerializedProperty curves = serialized.FindProperty("m_PlaybackCurves");
		curves.arraySize = entries.Count;
		for (int i = 0; i < entries.Count; i++)
		{
			SerializedProperty entry = curves.GetArrayElementAtIndex(i);
			entry.FindPropertyRelative("clip").stringValue = entries[i].Clip;
			entry.FindPropertyRelative("path").stringValue = entries[i].Path;
			entry.FindPropertyRelative("property").stringValue = entries[i].Property;
			entry.FindPropertyRelative("curve").animationCurveValue = entries[i].Curve;
		}
	}

	private static void ValidatePlaybackCurves(SerializedObject serialized, List<AnimationClip> originals)
	{
		SerializedProperty curves = serialized.FindProperty("m_PlaybackCurves");
		for (int i = 0; i < originals.Count; i++)
		{
			AnimationClip original = originals[i];
			if (!original)
			{
				continue;
			}
			foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(original))
			{
				bool animationEnabled = binding.type == typeof(Animation) && binding.propertyName == "m_Enabled";
				bool animateColor = binding.type == typeof(AnimateColor) && binding.propertyName.StartsWith("color.", StringComparison.Ordinal);
				if (!animationEnabled && !animateColor)
				{
					continue;
				}
				string clipName = PlaybackNameAt(serialized, i);
				bool found = false;
				for (int j = 0; j < curves.arraySize; j++)
				{
					SerializedProperty entry = curves.GetArrayElementAtIndex(j);
					if (entry.FindPropertyRelative("clip").stringValue == clipName
						&& entry.FindPropertyRelative("path").stringValue == binding.path
						&& entry.FindPropertyRelative("property").stringValue == (animationEnabled ? "m_Enabled" : binding.propertyName))
					{
						found = true;
						break;
					}
				}
				if (!found)
				{
					throw new InvalidOperationException($"{original.name} has Animation.m_Enabled curve {binding.path} but the Playback target is missing it.");
				}
			}
		}
	}

	private static void ValidateMaterialCurves(SerializedObject serialized, List<AnimationClip> originals)
	{
		SerializedProperty curves = serialized.FindProperty("m_MaterialCurves");
		for (int i = 0; i < originals.Count; i++)
		{
			AnimationClip original = originals[i];
			if (!original)
			{
				continue;
			}
			string clipName = PlaybackNameAt(serialized, i);
			foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(original))
			{
				if (!typeof(Renderer).IsAssignableFrom(binding.type) && binding.type != typeof(Material))
				{
					continue;
				}
				string property = binding.propertyName == "m_Enabled"
					? "m_Enabled"
					: binding.propertyName.StartsWith("material.", StringComparison.Ordinal)
						? binding.propertyName.Substring("material.".Length)
						: binding.type == typeof(Material) ? binding.propertyName : null;
				if (property == null)
				{
					continue;
				}
				bool found = false;
				for (int j = 0; j < curves.arraySize; j++)
				{
					SerializedProperty entry = curves.GetArrayElementAtIndex(j);
					if (entry.FindPropertyRelative("clip").stringValue == clipName
						&& entry.FindPropertyRelative("path").stringValue == binding.path
						&& entry.FindPropertyRelative("property").stringValue == property)
					{
						found = true;
						break;
					}
				}
				if (!found)
				{
					throw new InvalidOperationException($"{original.name} has material curve {binding.path}/{property} but the Playback target is missing it.");
				}
			}
		}
	}

	private sealed class MaterialCurveData
	{
		public string Clip;

		public string Path;

		public string Property;

		public AnimationCurve Curve;
	}

	private static List<AnimationClip> ReadClips(Animation animation)
	{
		var clips = new List<AnimationClip>();
		using (var serialized = new SerializedObject(animation))
		{
			SerializedProperty animations = serialized.FindProperty("m_Animations");
			if (animations == null)
			{
				return clips;
			}
			for (int i = 0; i < animations.arraySize; i++)
			{
				AnimationClip clip = animations.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip;
				if (clip)
				{
					clips.Add(clip);
				}
			}
		}
		return clips;
	}

	private static AnimationClip ResolveClip(AnimationClip clip, string assetPath, ConversionContext context, ConversionReport report)
	{
		if (!clip)
		{
			return null;
		}
		if (context.ClipMap.TryGetValue(clip, out AnimationClip mapped))
		{
			return mapped;
		}
		// Read the legacy values before the flag changes: wrapMode is a
		// legacy-only setting and the curve-derived length is replaced by
		// AnimationClipSettings.stopTime for a non-legacy clip.
		if (!context.RecordedWrap.ContainsKey(clip))
		{
			context.RecordedWrap.Add(clip, (PlaybackWrapMode)clip.wrapMode);
		}
		if (!context.RecordedLength.ContainsKey(clip))
		{
			context.RecordedLength.Add(clip, clip.length);
		}
		bool shared = context.SkippedClips.Contains(clip) || CountExternalReferences(clip, assetPath, context.Batch) > 0;
		AnimationClip resolved = shared ? IsolatedCopy(clip, report) : clip;
		if (shared)
		{
			Debug.LogWarning($"Leaving clip '{clip.name}' legacy: not every owner is in this batch. Converted owners use '{resolved.name}'.");
			if (IsFullyConvertedClip(resolved, context))
			{
				context.RecordedLength[resolved] = clip.length;
				context.FlipClips.Add(resolved);
			}
		}
		else
		{
			context.FlipClips.Add(resolved);
		}
		context.ClipMap.Add(clip, resolved);
		return resolved;
	}

	// Runs only after every prefab/scene in the batch saved successfully. The
	// legacy flag is global on the clip, so flipping it before the owners are
	// on disk would break the old components if a later save failed.
	private static void ApplyClipChanges(ConversionContext context)
	{
		foreach (AnimationClip clip in context.FlipClips)
		{
			if (!clip || !clip.legacy || !context.RecordedLength.TryGetValue(clip, out float legacyLength))
			{
				continue;
			}
			clip.legacy = false;
			AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
			settings.startTime = 0f;
			settings.stopTime = legacyLength;
			AnimationUtility.SetAnimationClipSettings(clip, settings);
			ClearEditorCurveCache(clip);
			EditorUtility.SetDirty(clip);
		}
		AssetDatabase.SaveAssets();
	}

	// AnimationUtility.GetCurveBindings populates an editor-only mirror of the
	// curves (m_EditorCurves) that Unity then writes into the .anim file. It is
	// not runtime data; clear it so the cutover diff stays the legacy flag, the
	// settings and the bindings instead of hundreds of duplicated keyframes.
	private static void ClearEditorCurveCache(AnimationClip clip)
	{
		using (var serialized = new SerializedObject(clip))
		{
			SerializedProperty curves = serialized.FindProperty("m_EditorCurves");
			if (curves != null)
			{
				curves.arraySize = 0;
			}
			SerializedProperty euler = serialized.FindProperty("m_EulerEditorCurves");
			if (euler != null)
			{
				euler.arraySize = 0;
			}
			serialized.ApplyModifiedPropertiesWithoutUndo();
		}
	}

	private static AnimationClip IsolatedCopy(AnimationClip clip, ConversionReport report)
	{
		string source = AssetDatabase.GetAssetPath(clip);
		string folder = "Assets/AnimationClip/Playback";
		if (!AssetDatabase.IsValidFolder(folder))
		{
			AssetDatabase.CreateFolder("Assets/AnimationClip", "Playback");
		}
		string copyPath = folder + "/" + Path.GetFileNameWithoutExtension(source) + "_Playback.anim";
		if (!File.Exists(copyPath))
		{
			if (!AssetDatabase.CopyAsset(source, copyPath))
			{
				throw new InvalidOperationException($"Could not copy {source} to {copyPath}");
			}
			report.ClipsCopied.Add(copyPath);
		}
		return AssetDatabase.LoadAssetAtPath<AnimationClip>(copyPath);
	}

	private static int CountExternalReferences(AnimationClip clip, string assetPath, ISet<string> batch)
	{
		string clipPath = AssetDatabase.GetAssetPath(clip);
		if (string.IsNullOrEmpty(clipPath))
		{
			return 0;
		}
		string guid = AssetDatabase.AssetPathToGUID(clipPath);
		if (string.IsNullOrEmpty(guid))
		{
			return 0;
		}
		string needle = "guid: " + guid;
		int count = 0;
		foreach (string path in AssetDatabase.GetAllAssetPaths())
		{
			if (!path.StartsWith("Assets/", StringComparison.Ordinal) || path == assetPath)
			{
				continue;
			}
			if (batch != null && batch.Contains(path))
			{
				continue;
			}
			if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
				&& !path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
				&& !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (AssetText(path).IndexOf(needle, StringComparison.Ordinal) >= 0)
			{
				count++;
			}
		}
		return count;
	}

	private static string AssetText(string path)
	{
		if (!s_AssetText.TryGetValue(path, out string text))
		{
			text = File.ReadAllText(path);
			s_AssetText.Add(path, text);
		}
		return text;
	}

	private static int CountRemainingReferences(GameObject root, Animation animation)
	{
		int remaining = 0;
		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (!behaviour)
			{
				continue;
			}
			using (var serialized = new SerializedObject(behaviour))
			{
				SerializedProperty property = serialized.GetIterator();
				while (property.NextVisible(true))
				{
					if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == animation)
					{
						Debug.LogWarning($"AnimationPlayback conversion left a reference in {behaviour.GetType().Name}.{property.propertyPath}", behaviour);
						remaining++;
					}
				}
			}
		}
		return remaining;
	}

	private static void ValidateAsset(string path)
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
		if (prefab)
		{
			int animations = prefab.GetComponentsInChildren<Animation>(true).Length;
			int playbacks = prefab.GetComponentsInChildren<AnimationPlayback>(true).Length;
			Debug.Log($"{path}: Animation={animations} AnimationPlayback={playbacks}");
			return;
		}
		Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
		int sceneAnimations = 0;
		int scenePlaybacks = 0;
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			sceneAnimations += root.GetComponentsInChildren<Animation>(true).Length;
			scenePlaybacks += root.GetComponentsInChildren<AnimationPlayback>(true).Length;
		}
		Debug.Log($"{path}: Animation={sceneAnimations} AnimationPlayback={scenePlaybacks}");
	}

	private static string PathOf(Transform transform)
	{
		var parts = new List<string>();
		while (transform)
		{
			parts.Add(transform.name);
			transform = transform.parent;
		}
		parts.Reverse();
		return string.Join("/", parts);
	}

	private sealed class ConversionContext
	{
		public ISet<string> Batch;

		public ISet<string> OwnedClips;

		public ISet<string> IgnoredConsumers;

		public Action<GameObject> PrepareRoot;

		public Action<GameObject> AfterConvert;

		public bool RebindConsumers;

		public readonly HashSet<AnimationClip> AlreadyConvertedClips = new HashSet<AnimationClip>();

		public readonly Dictionary<string, int> ReferenceCounts = new Dictionary<string, int>(StringComparer.Ordinal);

		public readonly Dictionary<string, long> AnimationIds = new Dictionary<string, long>(StringComparer.Ordinal);

		public readonly HashSet<AnimationClip> FlipClips = new HashSet<AnimationClip>();

		public readonly HashSet<AnimationClip> SkippedClips = new HashSet<AnimationClip>();

		public readonly Dictionary<AnimationClip, AnimationClip> ClipMap = new Dictionary<AnimationClip, AnimationClip>();

		public readonly Dictionary<AnimationClip, PlaybackWrapMode> RecordedWrap = new Dictionary<AnimationClip, PlaybackWrapMode>();

		public readonly Dictionary<AnimationClip, float> RecordedLength = new Dictionary<AnimationClip, float>();
	}

	/// <summary>What converting one asset did: how many owners were converted, which references were rewired and which remain.</summary>
	public sealed class ConversionReport
	{
		public ConversionReport(string path)
		{
			Path = path;
		}

		public string Path { get; }

		public int Converted;

		public int ReferencesRewired;

		public int RemainingReferences;

		public readonly List<string> Components = new List<string>();

		public readonly List<string> ClipsCopied = new List<string>();

		public readonly List<string> Skipped = new List<string>();

		public override string ToString()
		{
			var text = new StringBuilder();
			text.AppendLine($"{Path}: {Converted} component(s), {ReferencesRewired} reference(s), {RemainingReferences} remaining");
			foreach (string component in Components)
			{
				text.AppendLine($"  {component}");
			}
			foreach (string copy in ClipsCopied)
			{
				text.AppendLine($"  copied clip {copy}");
			}
			foreach (string skipped in Skipped)
			{
				text.AppendLine($"  skipped {skipped}");
			}
			return text.ToString();
		}
	}
}
