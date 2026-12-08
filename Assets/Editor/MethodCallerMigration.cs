using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Online;
using RiseAndSwine.Rewards;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RiseAndSwine.EditorTools
{
	/// <summary>
	/// Replaces the MethodCaller of a button with a typed PressAction
	/// (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md),
	/// one batch of assets at a time, through Unity's serialization API rather
	/// than by editing YAML. A one-off tool: delete it with the last batch.
	///
	/// Check(batch) only reads, and CheckMigrateInMemory(batch) rewrites copies that
	/// are never saved. Apply(batch) checks the whole batch first and
	/// writes nothing when any site fails; then, for each prefab or scene, it
	/// adds the action component to the button's GameObject, points the
	/// button's m_action at it, empties the MethodCaller and saves the asset.
	/// Scenes are opened additively and closed again; opening one runs its
	/// edit mode scripts, so EditMode tests call CheckPrefabs, which skips
	/// them. It lists the assets
	/// in tools/namecheck/migrated-press-actions.txt, where namecheck then
	/// rejects any MethodCaller name, and writes a manifest of every site that
	/// `tools/analysis/methodcaller_inventory.py --verify` checks against the
	/// YAML independently.
	///
	/// From a shell, with no Editor open on the project:
	///   Unity -batchmode -nographics -projectPath &lt;checkout&gt; -logFile &lt;log&gt;
	///     -executeMethod RiseAndSwine.EditorTools.MethodCallerMigration.RunFromCommandLine -pressActionBatch 1 [-pressActionApply]
	/// In the integration Editor (under tools/ci/editor_lock.py):
	///   unity command script eval --project-path &lt;checkout&gt; 'UnityEngine.Debug.Log(RiseAndSwine.EditorTools.MethodCallerMigration.Apply(1) ?? "migrated")'
	/// </summary>
	public static class MethodCallerMigration
	{
		public const string MigratedListPath = "tools/namecheck/migrated-press-actions.txt";

		public const string ManifestFolder = "tools/analysis/press-action-manifests";

		// The batches of the note. Batch 1 is the pilot: plain prefabs whose
		// targets are in the same prefab, one ConfirmationPopup with two kinds,
		// and two sites whose stale stored parameters PrepareCall drops.
		private static readonly string[][] s_batches =
		{
			new[]
			{
				"Assets/Prefab/ContentNotAvailable.prefab",
				"Assets/Resources/prefabs/assetloaderrortext.prefab",
				"Assets/Resources/ui/aboutpage.prefab",
				"Assets/Resources/ui/confirmationpopup.prefab",
				"Assets/Resources/ui/notificationpopup.prefab",
				"Assets/Resources/ui/tutorialpage.prefab",
			},
			// The shop and its purchase dialogs: the first actions with
			// arguments (Shop.ChangeShopPage's page, and Shop.ConfirmPurchase,
			// whose four arguments PurchaseInfo writes at run time), and
			// dialogs that hide TextDialog's Close and Confirm with new methods.
			new[]
			{
				"Assets/Prefab/GetMoreScrapPopup.prefab",
				"Assets/Prefab/LPASandboxUnlock.prefab",
				"Assets/Prefab/NoFreeSlotsPopup.prefab",
				"Assets/Prefab/PurchaseLootcrateConfirmation.prefab",
				"Assets/Prefab/PurchaseProductConfirmation.prefab",
				"Assets/Prefab/ResourceBar.prefab",
				"Assets/Prefab/Shop.prefab",
			},
			// The main menu and its options: the first scene, the first
			// AnimatedButton (the cake race button), a dialog that hides
			// TextDialog's Open and Close (SettingsPopup), and option buttons
			// whose MethodCaller names a method but has no target.
			new[]
			{
				"Assets/Prefab/CreditsMenu.prefab",
				"Assets/Resources/optionbuttons/aboutbutton.prefab",
				"Assets/Resources/optionbuttons/moregamesbutton.prefab",
				"Assets/Scene/Scenes/UI/MainMenu.unity",
			},
			// The six episodes' level selection: LevelSelector's cutscene,
			// page and back buttons, one with two arguments (LoadMidCutscene),
			// and each scene's shop button. LevelSelector itself gives the
			// level buttons their actions at run time, where it called
			// MethodCaller.SetMethod before.
			new[]
			{
				"Assets/Scene/Scenes/UI/LevelSelection/Episode1LevelSelection.unity",
				"Assets/Scene/Scenes/UI/LevelSelection/Episode2LevelSelection.unity",
				"Assets/Scene/Scenes/UI/LevelSelection/Episode3LevelSelection.unity",
				"Assets/Scene/Scenes/UI/LevelSelection/Episode4LevelSelection.unity",
				"Assets/Scene/Scenes/UI/LevelSelection/Episode5LevelSelection.unity",
				"Assets/Scene/Scenes/UI/LevelSelection/Episode6LevelSelection.unity",
			},
			// The sandbox, race and episode selections: their back, page,
			// leaderboard, shop and sandbox toggle buttons, and the seven
			// episode buttons, which the episode selection scene holds as
			// prefab instances (so the prefabs go first). The sandbox and
			// race level buttons, ContentLock and TooltipInfo give buttons
			// their actions at run time, where they called
			// MethodCaller.SetMethod before.
			new[]
			{
				"Assets/Prefab/EpisodeButtonForest.prefab",
				"Assets/Prefab/EpisodeButtonHalloween.prefab",
				"Assets/Prefab/EpisodeButtonJungle.prefab",
				"Assets/Prefab/EpisodeButtonMM.prefab",
				"Assets/Prefab/EpisodeButtonNight.prefab",
				"Assets/Prefab/EpisodeButtonPlateau.prefab",
				"Assets/Prefab/EpisodeButtonRace.prefab",
				"Assets/Scene/Scenes/UI/LevelSelection/RaceLevelSelection.unity",
				"Assets/Scene/Scenes/UI/LevelSelection/SandboxLevelSelection.unity",
				"Assets/Scene/Scenes/UI/Prefabs/EpisodeSelection.unity",
			},
			// The in-game menus: the build, preview, flight, pause and level
			// complete screens, and the episode loot crate button. The cake
			// race complete screen's two buttons name a method but have no
			// target. LevelComplete gives its reward buttons their actions,
			// turns its cutscene button and sets its race level button's
			// argument at run time, where it called MethodCaller.SetMethod and
			// SetParameter before.
			new[]
			{
				"Assets/Prefab/EpisodeLootCrate.prefab",
				"Assets/Prefab/InGameBuildMenu.prefab",
				"Assets/Prefab/InGameCakeRaceCompleteMenu.prefab",
				"Assets/Prefab/InGameFlightMenu.prefab",
				"Assets/Prefab/InGameLevelCompleteMenu.prefab",
				"Assets/Prefab/InGamePauseMenu.prefab",
				"Assets/Prefab/InGamePreviewMenu.prefab",
			},
			// The cake race and the daily challenge: the cake race menu, its
			// locked, unlocked, tutorial, king's favorite, leaderboard and
			// season end dialogs, and the daily challenge dialog with its ad
			// and cheat buttons. Four of the dialogs' buttons store
			// TextDialog.Close on a dialog that hides it with new
			// (CakeRaceLockedDialog, KingsFavoriteDialog). CakeRaceMenu takes
			// the leaderboard button's action away during the tutorial, where
			// it called MethodCaller.Reset before.
			new[]
			{
				"Assets/Prefab/CakeRaceLocked.prefab",
				"Assets/Prefab/CakeRaceTutorialBook.prefab",
				"Assets/Prefab/CakeRaceUnlocked.prefab",
				"Assets/Prefab/DailyChallengeDialog.prefab",
				"Assets/Prefab/KingsFavoritePopup.prefab",
				"Assets/Prefab/LeaderboardDialog.prefab",
				"Assets/Prefab/SeasonEndDialog.prefab",
				"Assets/Scene/Scenes/UI/CakeRaceMenu.unity",
			},
			// The reward screens, the cross promotion overlay, the tutorial
			// book and the cutscenes: the loot crate opening, pig rescue and
			// slot unlock dialogs, and each cutscene's continue button, which
			// the cutscene scenes hold as their own objects. The first enum
			// argument (CrossPromotionOverlay.OpenUrl's URLManager.LinkType,
			// stored as text that Enum.Parse read). The slot unlock dialog's
			// Close hides TextDialog's with new. No code gives these buttons
			// their actions at run time.
			new[]
			{
				"Assets/Prefab/CrossPromotionOverlay.prefab",
				"Assets/Prefab/LootCratePopup.prefab",
				"Assets/Prefab/RewardPopup.prefab",
				"Assets/Prefab/TutorialBook.prefab",
				"Assets/Prefab/UnlockLootCrateSlot.prefab",
				"Assets/Scene/Scenes/Cutscenes/CakeRaceIntro.unity",
				"Assets/Scene/Scenes/Cutscenes/DailyChallenge.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode1_End.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode1_Start.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode2_End.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode2_Start.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode2a_End.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode2a_Start.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode3_End.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode3_Start.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode5_End.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode5_Mid.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode5_Start.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode6_End.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode6_Mid.unity",
				"Assets/Scene/Scenes/Cutscenes/Episode6_Start.unity",
			},
			// The workshop and the rest: the workshop scene with its two pull
			// chains (the first PullButtons, whose method name Activate sent
			// to callObject with SendMessage), King Pig's feeding scene, the
			// part listing, the loot crate slot, the scrap button, and the
			// sandbox, skull and statue, Road Hogs and workshop dialogs; three
			// of them hide TextDialog's Close and Confirm with new.
			new[]
			{
				"Assets/Prefab/PartListing.prefab",
				"Assets/Prefab/RoadHogsUnlockDialog.prefab",
				"Assets/Prefab/SandboxUnlock.prefab",
				"Assets/Prefab/ScrapButton.prefab",
				"Assets/Prefab/Slot.prefab",
				"Assets/Prefab/SpecialSandboxUnlock.prefab",
				"Assets/Prefab/UnlockRoadHogsPartsDialog.prefab",
				"Assets/Prefab/WorkshopIntroduction.prefab",
				"Assets/Scene/Scenes/UI/KingPigFeed.unity",
				"Assets/Scene/Scenes/UI/Workshop.unity",
			},
		};

		// Stored (component, method) pair → action. The types and method names are
		// code (typeof, nameof), so a rename either compiles here too or fails to.
		// A method with parameters names the action's serialized fields that
		// Invoke passes, in parameter order; they are private, so they are
		// strings here, checked against the action type before anything is
		// written, and --verify reads the order from Invoke's source.
		private static readonly Mapping[] s_mappings =
		{
			Mapping.Of<NotificationPopup, NotificationPopupAction>(nameof(NotificationPopup.Close)),
			Mapping.Of<ConfirmationPopup, ConfirmationPopupAction>(nameof(ConfirmationPopup.DismissDialog), ConfirmationPopupAction.Kind.DismissDialog),
			Mapping.Of<ConfirmationPopup, ConfirmationPopupAction>(nameof(ConfirmationPopup.ExitGame), ConfirmationPopupAction.Kind.ExitGame),
			Mapping.Of<TooltipInfo, TooltipInfoAction>(nameof(TooltipInfo.Show)),
			Mapping.Of<LevelsUnlockDialog, LevelsUnlockDialogAction>(nameof(LevelsUnlockDialog.DismissDialog)),
			Mapping.Of<ButtonCallback, ButtonCallbackAction>(nameof(ButtonCallback.OkButtonPressed)),
			Mapping.Of<Shop, ShopAction>(nameof(Shop.Close), ShopAction.Kind.Close),
			Mapping.Of<Shop, ShopAction>(nameof(Shop.ChangeShopPage), ShopAction.Kind.ChangeShopPage, "m_pageName", "m_immediately"),
			Mapping.Of<Shop, ShopAction>(nameof(Shop.ConfirmPurchase), ShopAction.Kind.ConfirmPurchase, "m_productName", "m_spriteId", "m_effectId", "m_count"),
			Mapping.Of<Shop, ShopAction>(nameof(Shop.ConfirmLootCratePurchase), ShopAction.Kind.ConfirmLootCratePurchase, "m_productName"),
			Mapping.Of<PurchaseInfo, PurchaseInfoAction>(nameof(PurchaseInfo.Purchase)),
			Mapping.Of<FreeLootCrate, FreeLootCrateAction>(nameof(FreeLootCrate.GiveReward)),
			Mapping.Of<Dialog, DialogAction>(nameof(Dialog.Close)),
			Mapping.Of<TextDialog, TextDialogAction>(nameof(TextDialog.Close), TextDialogAction.Kind.Close),
			Mapping.Of<TextDialog, TextDialogAction>(nameof(TextDialog.Confirm), TextDialogAction.Kind.Confirm),
			Mapping.Of<PurchaseProductConfirmDialog, PurchaseProductConfirmDialogAction>(nameof(PurchaseProductConfirmDialog.Close), PurchaseProductConfirmDialogAction.Kind.Close),
			Mapping.Of<PurchaseProductConfirmDialog, PurchaseProductConfirmDialogAction>(nameof(PurchaseProductConfirmDialog.Confirm), PurchaseProductConfirmDialogAction.Kind.Confirm),
			Mapping.Of<UnlockLootCrateSlotDialog, UnlockLootCrateSlotDialogAction>(nameof(UnlockLootCrateSlotDialog.TryToUnlock), UnlockLootCrateSlotDialogAction.Kind.TryToUnlock),
			Mapping.Of<UnlockLootCrateSlotDialog, UnlockLootCrateSlotDialogAction>(nameof(UnlockLootCrateSlotDialog.DiscardCrate), UnlockLootCrateSlotDialogAction.Kind.DiscardCrate),
			Mapping.Of<PlayerProgressBar, PlayerProgressBarAction>(nameof(PlayerProgressBar.LevelUp)),
			Mapping.Of<ScrapButton, ScrapButtonAction>(nameof(ScrapButton.OpenWorkshop)),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.OpenLevelMenu), MainMenuAction.Kind.OpenLevelMenu),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.OpenCakeRaceMenu), MainMenuAction.Kind.OpenCakeRaceMenu),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.OpenShop), MainMenuAction.Kind.OpenShop),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.OpenCredits), MainMenuAction.Kind.OpenCredits),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.OpenGameCenter), MainMenuAction.Kind.OpenGameCenter),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.OpenToons), MainMenuAction.Kind.OpenToons),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.OpenConfirmationPopup), MainMenuAction.Kind.OpenConfirmationPopup),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.LaunchFacebook), MainMenuAction.Kind.LaunchFacebook),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.LaunchTwitter), MainMenuAction.Kind.LaunchTwitter),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.LaunchYoutubeFilm), MainMenuAction.Kind.LaunchYoutubeFilm),
			Mapping.Of<MainMenu, MainMenuAction>(nameof(MainMenu.SetFullscreen), MainMenuAction.Kind.SetFullscreen),
			Mapping.Of<SettingsPopup, SettingsPopupAction>(nameof(SettingsPopup.Close), SettingsPopupAction.Kind.Close),
			Mapping.Of<SettingsPopup, SettingsPopupAction>(nameof(SettingsPopup.Open), SettingsPopupAction.Kind.Open),
			Mapping.Of<RewardDialog, RewardDialogAction>(nameof(RewardDialog.ClaimReward), RewardDialogAction.Kind.ClaimReward),
			Mapping.Of<RewardDialog, RewardDialogAction>(nameof(RewardDialog.Open), RewardDialogAction.Kind.Open),
			Mapping.Of<RewardDialog, RewardDialogAction>(nameof(RewardDialog.Close), RewardDialogAction.Kind.Close),
			// LootWheelPopup does not hide TextDialog.Close, so the MethodCaller
			// reached TextDialog's virtual Close; its stored bool is stale.
			Mapping.Of<LootWheelPopup, TextDialogAction>(nameof(LootWheelPopup.Close), TextDialogAction.Kind.Close),
			Mapping.Of<Dialog, DialogOpenAction>(nameof(Dialog.Open)),
			Mapping.Of<NotificationButton, NotificationButtonAction>(nameof(NotificationButton.ToggleNotifications)),
			Mapping.Of<AudioButton, AudioButtonAction>(nameof(AudioButton.ToggleAudio)),
			Mapping.Of<FacebookLoginButton, FacebookLoginButtonAction>(nameof(FacebookLoginButton.ButtonPressed)),
			Mapping.Of<LootWheel, LootWheelAction>(nameof(LootWheel.Spin)),
			Mapping.Of<LootWheelRewardingRoutine, LootWheelRewardingRoutineAction>(nameof(LootWheelRewardingRoutine.OnPressed)),
			Mapping.Of<FreeCrateAdReward, FreeCrateAdRewardAction>(nameof(FreeCrateAdReward.ClaimFreeCrate)),
			Mapping.Of<CreditsMenu, CreditsMenuAction>(nameof(CreditsMenu.CloseCredits)),
			Mapping.Of<CreditsScroller, CreditsScrollerAction>(nameof(CreditsScroller.LaunchPrivacyPolicy)),
			Mapping.Of<LevelSelector, LevelSelectorAction>(nameof(LevelSelector.LoadOpeningCutscene), LevelSelectorAction.Kind.LoadOpeningCutscene, "m_levelOrCutscene"),
			Mapping.Of<LevelSelector, LevelSelectorAction>(nameof(LevelSelector.LoadMidCutscene), LevelSelectorAction.Kind.LoadMidCutscene, "m_levelOrCutscene", "m_isStartedFromLevelSelection"),
			Mapping.Of<LevelSelector, LevelSelectorAction>(nameof(LevelSelector.LoadEndingCutscene), LevelSelectorAction.Kind.LoadEndingCutscene, "m_levelOrCutscene"),
			Mapping.Of<LevelSelector, LevelSelectorAction>(nameof(LevelSelector.NextPage), LevelSelectorAction.Kind.NextPage),
			Mapping.Of<LevelSelector, LevelSelectorAction>(nameof(LevelSelector.PreviousPage), LevelSelectorAction.Kind.PreviousPage),
			Mapping.Of<LevelSelector, LevelSelectorAction>(nameof(LevelSelector.GoToEpisodeSelection), LevelSelectorAction.Kind.GoToEpisodeSelection),
			Mapping.Of<ShopOpener, ShopOpenerAction>(nameof(ShopOpener.OpenShop)),
			Mapping.Of<EpisodeButton, EpisodeButtonAction>(nameof(EpisodeButton.GoToLevelSelection), "m_levelSelectionPage"),
			Mapping.Of<CompactEpisodeSelector, CompactEpisodeSelectorAction>(nameof(CompactEpisodeSelector.GoToMainMenu), CompactEpisodeSelectorAction.Kind.GoToMainMenu),
			Mapping.Of<CompactEpisodeSelector, CompactEpisodeSelectorAction>(nameof(CompactEpisodeSelector.ReleaseRotation), CompactEpisodeSelectorAction.Kind.ReleaseRotation, "m_toggleRotation"),
			Mapping.Of<PageSelector, PageSelectorAction>(nameof(PageSelector.NextPage), PageSelectorAction.Kind.NextPage),
			Mapping.Of<PageSelector, PageSelectorAction>(nameof(PageSelector.PreviousPage), PageSelectorAction.Kind.PreviousPage),
			Mapping.Of<RaceLevelSelector, RaceLevelSelectorAction>(nameof(RaceLevelSelector.GoToEpisodeSelection), RaceLevelSelectorAction.Kind.GoToEpisodeSelection),
			Mapping.Of<RaceLevelSelector, RaceLevelSelectorAction>(nameof(RaceLevelSelector.OpenLeaderboard), RaceLevelSelectorAction.Kind.OpenLeaderboard),
			Mapping.Of<SandboxSelector, SandboxSelectorAction>(nameof(SandboxSelector.GoToEpisodeSelection), SandboxSelectorAction.Kind.GoToEpisodeSelection),
			Mapping.Of<DailyChallengeButton, DailyChallengeButtonAction>(nameof(DailyChallengeButton.OnPress), DailyChallengeButtonAction.Kind.OnPress),
			Mapping.Of<DailyChallengeButton, DailyChallengeButtonAction>(nameof(DailyChallengeButton.CreateNewChallenge), DailyChallengeButtonAction.Kind.CreateNewChallenge),
			Mapping.Of<ToolboxButton, ToolboxButtonAction>(nameof(ToolboxButton.OnPressed)),
			Mapping.Of<SchematicButton, SchematicButtonAction>(nameof(SchematicButton.OnPressed)),
			Mapping.Of<CustomizePartWidget, CustomizePartWidgetAction>(nameof(CustomizePartWidget.OpenPartList)),
			Mapping.Of<ExtendedScrollList, ExtendedScrollListAction>(nameof(ExtendedScrollList.ScrollLeft), ExtendedScrollListAction.Kind.ScrollLeft),
			Mapping.Of<ExtendedScrollList, ExtendedScrollListAction>(nameof(ExtendedScrollList.ScrollRight), ExtendedScrollListAction.Kind.ScrollRight),
			Mapping.Of<RewardVideoButton, RewardVideoButtonAction>(nameof(RewardVideoButton.StartRewardVideo), RewardVideoButtonAction.Kind.StartRewardVideo),
			Mapping.Of<RewardVideoButton, RewardVideoButtonAction>(nameof(RewardVideoButton.AddRewardOnRetryLevel), RewardVideoButtonAction.Kind.AddRewardOnRetryLevel),
			Mapping.Of<InGameFlightMenu, InGameFlightMenuAction>(nameof(InGameFlightMenu.CompleteLevelWithOneStar), InGameFlightMenuAction.Kind.CompleteLevelWithOneStar),
			Mapping.Of<InGameFlightMenu, InGameFlightMenuAction>(nameof(InGameFlightMenu.CompleteLevelWithThreeStars), InGameFlightMenuAction.Kind.CompleteLevelWithThreeStars),
			Mapping.Of<ExtraCoinsRewardButton, ExtraCoinsRewardButtonAction>(nameof(ExtraCoinsRewardButton.OnPress)),
			Mapping.Of<DoubleRewardButton, DoubleRewardButtonAction>(nameof(DoubleRewardButton.ClaimDoubleReward)),
			Mapping.Of<PreviewMenu, PreviewMenuAction>(nameof(PreviewMenu.OpenObjectiveTutorial), "m_slot"),
			Mapping.Of<LevelComplete, LevelCompleteAction>(nameof(LevelComplete.OpenObjectiveTutorial), LevelCompleteAction.Kind.OpenObjectiveTutorial, "m_argument"),
			Mapping.Of<LevelComplete, LevelCompleteAction>(nameof(LevelComplete.LoadEndingCutscene), LevelCompleteAction.Kind.LoadEndingCutscene),
			Mapping.Of<LevelComplete, LevelCompleteAction>(nameof(LevelComplete.LoadRaceLevel), LevelCompleteAction.Kind.LoadRaceLevel, "m_argument"),
			Mapping.Of<LevelComplete, LevelCompleteAction>(nameof(LevelComplete.LoadSandboxLevelSelection), LevelCompleteAction.Kind.LoadSandboxLevelSelection, "m_argument"),
			Mapping.Of<CakeRaceMenu, CakeRaceMenuAction>(nameof(CakeRaceMenu.GoToMainMenu), CakeRaceMenuAction.Kind.GoToMainMenu),
			Mapping.Of<CakeRaceMenu, CakeRaceMenuAction>(nameof(CakeRaceMenu.OpenLeaderboardDialog), CakeRaceMenuAction.Kind.OpenLeaderboardDialog),
			Mapping.Of<CakeRaceMenu, CakeRaceMenuAction>(nameof(CakeRaceMenu.StartRace), CakeRaceMenuAction.Kind.StartRace),
			Mapping.Of<KingsFavoriteBubble, KingsFavoriteBubbleAction>(nameof(KingsFavoriteBubble.OpenDialog)),
			Mapping.Of<CakeRaceTutorialBook, CakeRaceTutorialBookAction>(nameof(CakeRaceTutorialBook.TurnPageLeft), CakeRaceTutorialBookAction.Kind.TurnPageLeft),
			Mapping.Of<CakeRaceTutorialBook, CakeRaceTutorialBookAction>(nameof(CakeRaceTutorialBook.TurnPageRight), CakeRaceTutorialBookAction.Kind.TurnPageRight),
			Mapping.Of<CakeRaceUnlockedDialog, CakeRaceUnlockedDialogAction>(nameof(CakeRaceUnlockedDialog.Close), CakeRaceUnlockedDialogAction.Kind.Close),
			Mapping.Of<CakeRaceUnlockedDialog, CakeRaceUnlockedDialogAction>(nameof(CakeRaceUnlockedDialog.TryNow), CakeRaceUnlockedDialogAction.Kind.TryNow),
			Mapping.Of<KingsFavoriteDialog, KingsFavoriteDialogAction>(nameof(KingsFavoriteDialog.Close)),
			// These dialogs' buttons store TextDialog.Close, and
			// GetComponent("TextDialog") finds the dialog, whose own type's
			// GetMethod finds the Close that hides TextDialog's with new.
			Mapping.Of<TextDialog, KingsFavoriteDialogAction>(nameof(TextDialog.Close)),
			Mapping.Of<TextDialog, CakeRaceLockedDialogAction>(nameof(TextDialog.Close)),
			Mapping.Of<LeaderboardDialog, LeaderboardDialogAction>(nameof(LeaderboardDialog.Close), LeaderboardDialogAction.Kind.Close),
			// OpenCupView takes no parameters; the two stored strings are stale.
			Mapping.Of<LeaderboardDialog, LeaderboardDialogAction>(nameof(LeaderboardDialog.OpenCupView), LeaderboardDialogAction.Kind.OpenCupView),
			Mapping.Of<LeaderboardSeasonEndDialog, LeaderboardSeasonEndDialogAction>(nameof(LeaderboardSeasonEndDialog.Close)),
			Mapping.Of<DailyChallengeDialog, DailyChallengeDialogAction>(nameof(DailyChallengeDialog.Close), DailyChallengeDialogAction.Kind.Close),
			Mapping.Of<DailyChallengeDialog, DailyChallengeDialogAction>(nameof(DailyChallengeDialog.OpenChallengeLevel), DailyChallengeDialogAction.Kind.OpenChallengeLevel, "m_challengeIndex"),
			// ChangeDays takes no parameters; the one stored int is stale.
			Mapping.Of<DailyChallengeDialog, DailyChallengeDialogAction>(nameof(DailyChallengeDialog.ChangeDays), DailyChallengeDialogAction.Kind.ChangeDays),
			Mapping.Of<DailyChallengeDialog, DailyChallengeDialogAction>(nameof(DailyChallengeDialog.ChangeLootCrate), DailyChallengeDialogAction.Kind.ChangeLootCrate),
			Mapping.Of<DailyChallengeDialog, DailyChallengeDialogAction>(nameof(DailyChallengeDialog.OpenLootCrateShop), DailyChallengeDialogAction.Kind.OpenLootCrateShop),
			Mapping.Of<DailyChallengeRevealAd, DailyChallengeRevealAdAction>(nameof(DailyChallengeRevealAd.WatchAd)),
			Mapping.Of<CheatsToggle, CheatsToggleAction>(nameof(CheatsToggle.Toggle)),
			Mapping.Of<CrossPromotionOverlay, CrossPromotionOverlayAction>(nameof(CrossPromotionOverlay.OpenUrl), CrossPromotionOverlayAction.Kind.OpenUrl, "m_linkType"),
			Mapping.Of<CrossPromotionOverlay, CrossPromotionOverlayAction>(nameof(CrossPromotionOverlay.CloseDialog), CrossPromotionOverlayAction.Kind.CloseDialog),
			Mapping.Of<TutorialBook, TutorialBookAction>(nameof(TutorialBook.TurnPageLeft), TutorialBookAction.Kind.TurnPageLeft),
			Mapping.Of<TutorialBook, TutorialBookAction>(nameof(TutorialBook.TurnPageRight), TutorialBookAction.Kind.TurnPageRight),
			Mapping.Of<UnlockLootCrateSlotDialog, UnlockLootCrateSlotDialogAction>(nameof(UnlockLootCrateSlotDialog.Close), UnlockLootCrateSlotDialogAction.Kind.Close),
			Mapping.Of<UnlockLootCrateSlotDialog, UnlockLootCrateSlotDialogAction>(nameof(UnlockLootCrateSlotDialog.StartUnlockingNow), UnlockLootCrateSlotDialogAction.Kind.StartUnlockingNow),
			Mapping.Of<LootCrateOpenDialog, LootCrateOpenDialogAction>(nameof(LootCrateOpenDialog.Close)),
			Mapping.Of<RewardPigRescuePopup, RewardPigRescuePopupAction>(nameof(RewardPigRescuePopup.ClaimReward)),
			Mapping.Of<ComicPlayer, ComicPlayerAction>(nameof(ComicPlayer.Continue), ComicPlayerAction.Kind.Continue),
			Mapping.Of<ComicPlayer, ComicPlayerAction>(nameof(ComicPlayer.ShowConfirmationPopup), ComicPlayerAction.Kind.ShowConfirmationPopup),
			Mapping.Of<ComicPlayer, ComicPlayerAction>(nameof(ComicPlayer.CrossPromoLink), ComicPlayerAction.Kind.CrossPromoLink),
			Mapping.Of<Cutscene, CutsceneAction>(nameof(Cutscene.Continue)),
			Mapping.Of<WorkshopMenu, WorkshopMenuAction>(nameof(WorkshopMenu.CollectReward), WorkshopMenuAction.Kind.CollectReward, "m_hideProgressBar"),
			Mapping.Of<WorkshopMenu, WorkshopMenuAction>(nameof(WorkshopMenu.OpenShop), WorkshopMenuAction.Kind.OpenShop),
			Mapping.Of<WorkshopMenu, WorkshopMenuAction>(nameof(WorkshopMenu.ResetScrap), WorkshopMenuAction.Kind.ResetScrap, "m_playAnimation"),
			Mapping.Of<WorkshopMenu, WorkshopMenuAction>(nameof(WorkshopMenu.OpenPartList), WorkshopMenuAction.Kind.OpenPartList),
			Mapping.Of<WorkshopMenu, WorkshopMenuAction>(nameof(WorkshopMenu.GoBack), WorkshopMenuAction.Kind.GoBack),
			// The two pull chains' receivers (PullButton.methodToCall).
			Mapping.Of<WorkshopMenu, WorkshopMenuAction>(nameof(WorkshopMenu.ChainPulled), WorkshopMenuAction.Kind.ChainPulled),
			Mapping.Of<WorkshopMenu, WorkshopMenuAction>(nameof(WorkshopMenu.CraftSelectedPart), WorkshopMenuAction.Kind.CraftSelectedPart),
			Mapping.Of<KingPigFeedLevel, KingPigFeedLevelAction>(nameof(KingPigFeedLevel.OpenShop), KingPigFeedLevelAction.Kind.OpenShop),
			Mapping.Of<KingPigFeedLevel, KingPigFeedLevelAction>(nameof(KingPigFeedLevel.GoBack), KingPigFeedLevelAction.Kind.GoBack),
			Mapping.Of<ScrollList, ScrollListAction>(nameof(ScrollList.ScrollLeft), ScrollListAction.Kind.ScrollLeft),
			Mapping.Of<ScrollList, ScrollListAction>(nameof(ScrollList.ScrollRight), ScrollListAction.Kind.ScrollRight),
			Mapping.Of<PartListing, PartListingAction>(nameof(PartListing.Close), PartListingAction.Kind.Close),
			Mapping.Of<PartListing, PartListingAction>(nameof(PartListing.ToggleScope), PartListingAction.Kind.ToggleScope),
			Mapping.Of<PartListing, PartListingAction>(nameof(PartListing.OpenShop), PartListingAction.Kind.OpenShop),
			Mapping.Of<SandboxUnlockDialog, SandboxUnlockDialogAction>(nameof(SandboxUnlockDialog.Close), SandboxUnlockDialogAction.Kind.Close),
			Mapping.Of<SandboxUnlockDialog, SandboxUnlockDialogAction>(nameof(SandboxUnlockDialog.Confirm), SandboxUnlockDialogAction.Kind.Confirm),
			Mapping.Of<SpecialSandboxUnlockDialog, SpecialSandboxUnlockDialogAction>(nameof(SpecialSandboxUnlockDialog.Close), SpecialSandboxUnlockDialogAction.Kind.Close),
			Mapping.Of<SpecialSandboxUnlockDialog, SpecialSandboxUnlockDialogAction>(nameof(SpecialSandboxUnlockDialog.Confirm), SpecialSandboxUnlockDialogAction.Kind.Confirm),
			Mapping.Of<UnlockRoadHogsParts, UnlockRoadHogsPartsAction>(nameof(UnlockRoadHogsParts.Close), UnlockRoadHogsPartsAction.Kind.Close),
			// Confirm takes no parameters; the one stored string is stale.
			Mapping.Of<UnlockRoadHogsParts, UnlockRoadHogsPartsAction>(nameof(UnlockRoadHogsParts.Confirm), UnlockRoadHogsPartsAction.Kind.Confirm),
			Mapping.Of<LootCrateSlot, LootCrateSlotAction>(nameof(LootCrateSlot.OnSlotPressed)),
		};

		private sealed class Mapping
		{
			public Type TargetType;
			public Type ActionType;
			public string Method;
			// The Kind member's value, or null for an action that calls one method.
			public int? Kind;
			public string KindName;
			// The action's fields that Invoke passes, one per parameter.
			public string[] Arguments = Array.Empty<string>();

			public static Mapping Of<TTarget, TAction>(string method) where TTarget : Component where TAction : PressAction
			{
				return new Mapping { TargetType = typeof(TTarget), ActionType = typeof(TAction), Method = method };
			}

			// An action without a Kind whose one method takes arguments.
			public static Mapping Of<TTarget, TAction>(string method, string argument, params string[] arguments) where TTarget : Component where TAction : PressAction
			{
				Mapping mapping = Of<TTarget, TAction>(method);
				mapping.Arguments = new[] { argument }.Concat(arguments).ToArray();
				return mapping;
			}

			public static Mapping Of<TTarget, TAction>(string method, Enum kind, params string[] arguments) where TTarget : Component where TAction : PressAction
			{
				Mapping mapping = Of<TTarget, TAction>(method);
				mapping.Kind = Convert.ToInt32(kind);
				mapping.KindName = kind.ToString();
				mapping.Arguments = arguments;
				return mapping;
			}
		}

		private sealed class Site
		{
			public string Asset;
			// A Button, an AnimatedButton or a PullButton.
			public Widget Owner;
			// A PullButton's methodToCall and callObject rather than a MethodCaller.
			public bool Pull;
			public string OwnerPath;
			public string StoredComponent;
			public string StoredMethod;
			public int StoredParameters;
			public int EffectiveParameters;
			// Null for a slot without a target object: MethodCaller.Call returns
			// before it calls anything, so it is emptied and gets no action.
			public Mapping Mapping;
			public Component Target;
			// What PrepareCall would pass: one string, int, bool or enum per
			// parameter of the method, for the fields Mapping.Arguments names.
			public object[] Arguments = Array.Empty<object>();
		}

		[Serializable]
		private sealed class Manifest
		{
			public int Batch;
			public List<ManifestEntry> Sites = new List<ManifestEntry>();
		}

		[Serializable]
		private sealed class ManifestEntry
		{
			public string Asset;
			public string Owner;
			public long OwnerFileId;
			// "PullButton" for a pull button's methodToCall, empty for a MethodCaller.
			public string Caller;
			public string Component;
			public string Method;
			public int StoredParameters;
			public int EffectiveParameters;
			// "migrated", or "cleared" for a slot without a target object.
			public string State;
			public string ActionType;
			public string ActionScriptGuid;
			public long ActionFileId;
			public long TargetFileId;
			// The Kind value, or -1 for an action without a Kind.
			public int Kind;
			// The effective arguments written to the action's fields, as text
			// (bools as true/false, enums as their number), in parameter order.
			public List<string> Arguments = new List<string>();
			// The action's fields they were written to, in the same order:
			// --verify compares it with the order Invoke passes them, which
			// catches two fields swapped even when their values are equal.
			public List<string> ArgumentFields = new List<string>();
		}

		public static void RunFromCommandLine()
		{
			string[] args = Environment.GetCommandLineArgs();
			int index = Array.IndexOf(args, "-pressActionBatch");
			string error;
			if (index < 0 || index + 1 >= args.Length || !int.TryParse(args[index + 1], out int batch))
			{
				error = "MethodCallerMigration: pass -pressActionBatch <number>";
			}
			else
			{
				error = Array.IndexOf(args, "-pressActionApply") >= 0 ? Apply(batch) : Check(batch);
			}
			if (error != null)
			{
				Debug.LogError(error);
			}
			else
			{
				Debug.Log("MethodCallerMigration: batch passed");
			}
			EditorApplication.Exit(error == null ? 0 : 1);
		}

		/// <summary>Checks a batch without writing anything; null when every site can be migrated.</summary>
		public static string Check(int batch)
		{
			return Check(batch, true);
		}

		/// <summary>
		/// Check without the batch's scenes, which an EditMode test may not
		/// open: the run before Apply checks them, and namecheck checks the
		/// migrated scenes' YAML.
		/// </summary>
		public static string CheckPrefabs(int batch)
		{
			return Check(batch, false);
		}

		private static string Check(int batch, bool scenes)
		{
			string[] assets = BatchAssets(batch, out string error);
			if (assets == null)
			{
				return error;
			}
			List<string> errors = new List<string>();
			foreach (string asset in assets)
			{
				if (!scenes && IsScene(asset))
				{
					continue;
				}
				using (OpenedAsset opened = OpenedAsset.Open(asset, errors))
				{
					if (opened != null)
					{
						Plan(opened, errors);
					}
				}
			}
			return Report(errors);
		}

		/// <summary>Migrates a batch; null when it did.</summary>
		public static string Apply(int batch)
		{
			string[] assets = BatchAssets(batch, out string error);
			if (assets == null)
			{
				return error;
			}
			error = Check(batch);
			if (error != null)
			{
				return error;
			}
			Manifest manifest = new Manifest { Batch = batch };
			List<string> written = new List<string>();
			string current = null;
			try
			{
				foreach (string asset in assets)
				{
					current = asset;
					Migrate(asset, manifest.Sites, written);
					current = null;
				}
				AppendMigrated(assets);
				Directory.CreateDirectory(ProjectPath(ManifestFolder));
				File.WriteAllText(ProjectPath(ManifestFolder + "/batch-" + batch + ".json"), JsonUtility.ToJson(manifest, true) + "\n", new UTF8Encoding(false));
			}
			catch (Exception e)
			{
				// Migrate records a prefab before its first change that outlives
				// the call, so the failing prefab is listed here too. Reimport
				// it: an edit that never reached SavePrefabAsset would otherwise
				// stay on the loaded asset for a later SaveAssets to write.
				string reimported = "";
				if (current != null)
				{
					try
					{
						AssetDatabase.ImportAsset(current, ImportAssetOptions.ForceUpdate);
						reimported = "\nReimported " + current + " to drop an unsaved edit.";
					}
					catch (Exception reimportError)
					{
						reimported = "\nCould not reimport " + current + ": " + reimportError.Message;
					}
				}
				return "MethodCallerMigration: stopped at " + e.Message
					+ "\nWritten or changed before the failure: " + (written.Count == 0 ? "none" : string.Join(", ", written))
					+ reimported
					+ "\nRestore the written files with git checkout before running it again.";
			}
			return null;
		}

		/// <summary>
		/// Migrates in-memory copies of a batch (the EditMode test): proves the
		/// rewrite leaves bound actions and no site behind, without writing an
		/// asset. Each copy is instantiated below an inactive GameObject moved
		/// to a preview scene, so no Awake or OnEnable of a game script runs and
		/// the active scene is not marked dirty; the holder is destroyed and the
		/// preview scene closed afterwards. Null when it did.
		/// </summary>
		public static string CheckMigrateInMemory(int batch)
		{
			string[] assets = BatchAssets(batch, out string error);
			if (assets == null)
			{
				return error;
			}
			List<string> errors = new List<string>();
			foreach (string asset in assets)
			{
				if (IsScene(asset))
				{
					// A scene cannot be copied without opening it.
					continue;
				}
				GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
				if (source == null)
				{
					errors.Add(asset + ": not a prefab");
					continue;
				}
				Scene preview = EditorSceneManager.NewPreviewScene();
				GameObject holder = null;
				try
				{
					// Made with new GameObject and moved to the preview scene,
					// not with ObjectFactory.CreateGameObject(preview, ...):
					// that call, which handles Undo registration, marks the
					// active scene dirty; creating, moving and destroying a plain
					// GameObject, and every other step here, leave it clean
					// (measured step by step in the integration Editor). The copy
					// is instantiated below the inactive holder, so no Awake,
					// OnEnable or Update of a game script runs on it.
					holder = new GameObject("MethodCallerMigration check");
					holder.SetActive(false);
					SceneManager.MoveGameObjectToScene(holder, preview);
					GameObject copy = Object.Instantiate(source, holder.transform);
					copy.name = source.name;
					List<string> planErrors = new List<string>();
					OpenedAsset opened = OpenedAsset.OfCopy(asset, copy);
					List<Site> sites = Plan(opened, planErrors);
					errors.AddRange(planErrors);
					if (planErrors.Count > 0)
					{
						continue;
					}
					int rewritten = Rewrite(sites).Count(done => done.Action != null);
					if (rewritten != sites.Count(site => site.Mapping != null))
					{
						errors.Add(asset + ": rewrote a different number of sites than it planned");
					}
					if (Plan(opened, errors).Count > 0)
					{
						errors.Add(asset + ": a MethodCaller site is left after the rewrite");
					}
					PressActionAssetChecks.CheckRoot(asset, copy, errors);
				}
				finally
				{
					// ClosePreviewScene alone is not documented to destroy a
					// DontSave object; destroy the holder and its copy here so
					// nothing leaks into the Editor session.
					if (holder != null)
					{
						Object.DestroyImmediate(holder);
					}
					EditorSceneManager.ClosePreviewScene(preview);
				}
			}
			return Report(errors);
		}

		private static string[] BatchAssets(int batch, out string error)
		{
			if (batch < 1 || batch > s_batches.Length)
			{
				error = "MethodCallerMigration: no batch " + batch + " (1 to " + s_batches.Length + ")";
				return null;
			}
			error = null;
			return s_batches[batch - 1];
		}

		private static string Report(List<string> errors)
		{
			return errors.Count == 0 ? null : "MethodCallerMigration: " + errors.Count + " problem(s):\n" + string.Join("\n", errors);
		}

		private static bool IsScene(string asset)
		{
			return asset.EndsWith(".unity", StringComparison.Ordinal);
		}

		// The GameObjects of a batch asset: a prefab asset's root, an
		// in-memory copy of one, or the root GameObjects of a scene, which
		// Open opens additively and Dispose closes again. Nested prefab
		// instances come with the batch that first needs them.
		private sealed class OpenedAsset : IDisposable
		{
			public string Asset;
			// The prefab root, or null for a scene.
			public GameObject PrefabRoot;
			public GameObject[] Roots;
			public Scene Scene;

			public static OpenedAsset OfCopy(string asset, GameObject copy)
			{
				return new OpenedAsset { Asset = asset, PrefabRoot = copy, Roots = new[] { copy } };
			}

			// The asset opened, or null with the reason in errors.
			public static OpenedAsset Open(string asset, List<string> errors)
			{
				if (IsScene(asset))
				{
					string refusal = OpenSceneRefusal(SceneManager.GetSceneByPath(asset));
					if (refusal != null)
					{
						errors.Add(asset + ": " + refusal);
						return null;
					}
					Scene scene = EditorSceneManager.OpenScene(asset, OpenSceneMode.Additive);
					if (!scene.IsValid() || !scene.isLoaded)
					{
						errors.Add(asset + ": cannot open the scene");
						return null;
					}
					return new OpenedAsset { Asset = asset, Roots = scene.GetRootGameObjects(), Scene = scene };
				}
				if (!asset.EndsWith(".prefab", StringComparison.Ordinal))
				{
					errors.Add(asset + ": only prefabs and scenes can be migrated");
					return null;
				}
				GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
				if (root == null)
				{
					errors.Add(asset + ": not a prefab");
					return null;
				}
				return new OpenedAsset { Asset = asset, PrefabRoot = root, Roots = new[] { root } };
			}

			// Whether a GameObject belongs to this asset, where the action
			// can reference it.
			public bool Contains(GameObject item)
			{
				return PrefabRoot != null ? item.transform.IsChildOf(PrefabRoot.transform) : item.scene == Scene;
			}

			// The path the inventory and the manifest use: from the prefab
			// root, or from the scene root GameObject.
			public string PathOf(Transform transform)
			{
				return PressActionAssetChecks.HierarchyPath(transform, PrefabRoot != null ? PrefabRoot.transform : null);
			}

			public void Save()
			{
				if (PrefabRoot != null)
				{
					PrefabUtility.SavePrefabAsset(PrefabRoot, out bool saved);
					if (!saved)
					{
						throw new InvalidOperationException(Asset + ": cannot save the prefab");
					}
					return;
				}
				EditorSceneManager.MarkSceneDirty(Scene);
				if (!EditorSceneManager.SaveScene(Scene))
				{
					throw new InvalidOperationException(Asset + ": cannot save the scene");
				}
			}

			public void Dispose()
			{
				// Every scene here is one Open opened, so closing it without
				// saving drops whatever a failed write left in memory.
				if (Scene.IsValid() && !EditorSceneManager.CloseScene(Scene, true))
				{
					Debug.LogError("MethodCallerMigration: cannot close " + Asset);
				}
			}
		}

		/// <summary>
		/// Why a batch scene cannot be migrated now, or null. A scene that is
		/// already loaded is refused, dirty or not: the tool could not close it
		/// after a failed write, and its in-memory edits would then stay in
		/// someone's open scene for a later save to write, unlike what the
		/// manifest says. Close the scene and run the migration again.
		/// </summary>
		public static string OpenSceneRefusal(Scene scene)
		{
			return scene.IsValid() && scene.isLoaded ? "the scene is open in the Editor; close it first" : null;
		}

		// Every MethodCaller site of an asset with a target or a name,
		// checked; each problem goes to errors as "asset owner: reason".
		private static List<Site> Plan(OpenedAsset opened, List<string> errors)
		{
			List<Site> sites = new List<Site>();
			foreach (MonoBehaviour behaviour in opened.Roots.SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)))
			{
				if (behaviour == null)
				{
					continue;
				}
				string owner = opened.Asset + " " + opened.PathOf(behaviour.transform);
				if (behaviour is PullButton pull)
				{
					Site pullSite = PlanPullSite(opened, pull, owner, errors);
					if (pullSite != null)
					{
						sites.Add(pullSite);
					}
					continue;
				}
				SerializedObject serialized = new SerializedObject(behaviour);
				SerializedProperty property = serialized.GetIterator();
				while (property.Next(true))
				{
					if (property.propertyType != SerializedPropertyType.Generic || property.type != nameof(MethodCaller))
					{
						continue;
					}
					Site site = PlanSite(opened, behaviour, owner, property, errors);
					if (site != null)
					{
						sites.Add(site);
					}
				}
			}
			return sites;
		}

		private static Site PlanSite(OpenedAsset opened, MonoBehaviour behaviour, string owner, SerializedProperty slot, List<string> errors)
		{
			GameObject target = slot.FindPropertyRelative("m_targetObject").objectReferenceValue as GameObject;
			string component = slot.FindPropertyRelative("m_targetComponent").stringValue ?? "";
			string method = slot.FindPropertyRelative("m_methodToInvoke").stringValue ?? "";
			SerializedProperty parameters = slot.FindPropertyRelative("m_parameters");
			if (target == null && component.Length == 0 && method.Length == 0)
			{
				return null;
			}
			Widget button = behaviour as Widget;
			if (!(button is Button || button is AnimatedButton) || slot.propertyPath != "methodToCall")
			{
				errors.Add(owner + ": " + behaviour.GetType().Name + "." + slot.propertyPath + " is not a Button's or an AnimatedButton's MethodCaller; only buttons are migrated so far");
				return null;
			}
			if (IsPrefabOverride(button, opened.PrefabRoot))
			{
				errors.Add(owner + ": the button is an override on a nested prefab instance or a prefab variant; only an asset's own buttons are migrated so far");
				return null;
			}
			if (PressActionAssetChecks.ActionOf(button) != null)
			{
				errors.Add(owner + ": the button already has an action and a MethodCaller");
				return null;
			}
			Site site = new Site
			{
				Asset = opened.Asset,
				Owner = button,
				OwnerPath = opened.PathOf(button.transform),
				StoredComponent = component,
				StoredMethod = method,
				StoredParameters = parameters.arraySize,
			};
			if (target == null)
			{
				return site;
			}
			if (component.Length == 0 || method.Length == 0)
			{
				errors.Add(owner + ": the MethodCaller has a target object but no component or method");
				return null;
			}
			string pair = component + "." + method;
			if (!opened.Contains(target))
			{
				errors.Add(owner + ": " + pair + " targets an object outside this asset");
				return null;
			}
			List<Mapping> mappings = s_mappings.Where(m => m.TargetType.Name == component && m.Method == method).ToList();
			if (mappings.Count == 0)
			{
				errors.Add(owner + ": " + pair + " has no mapping; add it to MethodCallerMigration.s_mappings");
				return null;
			}
			// The component PrepareCall finds. GetComponent(string) resolves
			// the name to a type and returns the first component of that type
			// or a subclass (GetMoreScrapPopup's TextDialog is a
			// GetMoreScrapDialog), so the class name alone does not say which
			// component it is. The Editor cannot be asked directly: there
			// "Dialog" resolves to the Input System's editor-only
			// UnityEngine.InputSystem.Editor.Dialog, which is no component, and
			// finds nothing on Shop's restore popup, where a player, which has
			// no such type, finds the game's Dialog. So the name is resolved
			// among the component types, and must name exactly one.
			Type[] named = TypeCache.GetTypesDerivedFrom<Component>().Where(type => type.Name == component).ToArray();
			if (named.Length != 1)
			{
				errors.Add(owner + ": " + pair + ": " + named.Length + " component types are called " + component
					+ (named.Length == 0 ? "" : " (" + string.Join(", ", named.Select(type => type.FullName)) + ")"));
				return null;
			}
			Component found = target.GetComponent(named[0]);
			if (found == null)
			{
				errors.Add(owner + ": " + pair + ": " + opened.PathOf(target.transform) + " has no " + component);
				return null;
			}
			if (IsPrefabOverride(found, opened.PrefabRoot))
			{
				errors.Add(owner + ": " + pair + " targets " + opened.PathOf(target.transform)
					+ ", which is inside a nested prefab instance or a prefab variant; only an asset's own components are migrated so far");
				return null;
			}
			Mapping mapping = NearestMapping(mappings, found, out string mappingError);
			if (mapping == null)
			{
				errors.Add(owner + ": " + pair + ": " + mappingError);
				return null;
			}
			if (!mapping.TargetType.IsInstanceOfType(found))
			{
				errors.Add(owner + ": " + pair + ": the component is a " + found.GetType().FullName + ", not a " + mapping.TargetType.FullName);
				return null;
			}
			MethodInfo info;
			try
			{
				info = found.GetType().GetMethod(method);
			}
			catch (AmbiguousMatchException)
			{
				errors.Add(owner + ": " + pair + " is overloaded; PrepareCall's GetMethod throws");
				return null;
			}
			if (info == null)
			{
				errors.Add(owner + ": " + pair + " is not a public method; PrepareCall finds none");
				return null;
			}
			string actionError = CheckActionType(mapping, found, info);
			if (actionError != null)
			{
				errors.Add(owner + ": " + pair + ": " + actionError);
				return null;
			}
			object[] arguments = EffectiveArguments(info, parameters, out string argumentError);
			if (arguments == null)
			{
				errors.Add(owner + ": " + pair + ": " + argumentError);
				return null;
			}
			string clash = PressActionAssetChecks.AnimationEventClash(button.gameObject, mapping.ActionType);
			if (clash != null)
			{
				errors.Add(owner + ": " + pair + ": " + clash);
				return null;
			}
			site.Mapping = mapping;
			site.Target = found;
			site.EffectiveParameters = arguments.Length;
			site.Arguments = arguments;
			return site;
		}

		// A PullButton's call: Activate sent methodToCall to callObject with
		// SendMessage(DontRequireReceiver), which calls the method of that
		// name on every MonoBehaviour of callObject that has one, public or
		// not, and nothing when none has. The migration requires exactly one
		// receiver whose method is public, takes no parameters and is not
		// overloaded, so the action's one call is what SendMessage made; the
		// mapping is looked up by the receiver's class and the method, as for
		// a MethodCaller. A method name without a callObject sent nothing, so
		// the slot is emptied and gets no action.
		private static Site PlanPullSite(OpenedAsset opened, PullButton button, string owner, List<string> errors)
		{
			SerializedObject serialized = new SerializedObject(button);
			GameObject target = serialized.FindProperty("callObject").objectReferenceValue as GameObject;
			string method = serialized.FindProperty("methodToCall").stringValue ?? "";
			if (method.Length == 0)
			{
				return null;
			}
			if (IsPrefabOverride(button, opened.PrefabRoot))
			{
				errors.Add(owner + ": the pull button is an override on a nested prefab instance or a prefab variant; only an asset's own buttons are migrated so far");
				return null;
			}
			if (PressActionAssetChecks.ActionOf(button) != null)
			{
				errors.Add(owner + ": the pull button already has an action and a method name");
				return null;
			}
			Site site = new Site { Asset = opened.Asset, Owner = button, OwnerPath = opened.PathOf(button.transform), Pull = true, StoredMethod = method };
			if (target == null)
			{
				return site;
			}
			if (!opened.Contains(target))
			{
				errors.Add(owner + ": " + method + " is sent to an object outside this asset");
				return null;
			}
			const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
			List<MonoBehaviour> receivers = target.GetComponents<MonoBehaviour>()
				.Where(behaviour => behaviour != null && ReceiverMethods(behaviour.GetType(), method, Any).Any())
				.ToList();
			if (receivers.Count != 1)
			{
				errors.Add(owner + ": " + method + " has " + receivers.Count + " receivers on " + opened.PathOf(target.transform) + "; only one receiver is migrated");
				return null;
			}
			MonoBehaviour receiver = receivers[0];
			site.StoredComponent = receiver.GetType().Name;
			string pair = site.StoredComponent + "." + method;
			List<MethodInfo> methods = ReceiverMethods(receiver.GetType(), method, Any).ToList();
			if (methods.Count != 1 || !methods[0].IsPublic || methods[0].GetParameters().Length != 0)
			{
				errors.Add(owner + ": " + pair + " is not one public method without parameters");
				return null;
			}
			if (IsPrefabOverride(receiver, opened.PrefabRoot))
			{
				errors.Add(owner + ": " + pair + " is received inside a nested prefab instance or a prefab variant; only an asset's own components are migrated so far");
				return null;
			}
			List<Mapping> mappings = s_mappings.Where(m => m.TargetType.Name == site.StoredComponent && m.Method == method).ToList();
			if (mappings.Count == 0)
			{
				errors.Add(owner + ": " + pair + " has no mapping; add it to MethodCallerMigration.s_mappings");
				return null;
			}
			Mapping mapping = NearestMapping(mappings, receiver, out string mappingError);
			if (mapping == null)
			{
				errors.Add(owner + ": " + pair + ": " + mappingError);
				return null;
			}
			string actionError = CheckActionType(mapping, receiver, methods[0]);
			if (actionError != null)
			{
				errors.Add(owner + ": " + pair + ": " + actionError);
				return null;
			}
			string clash = PressActionAssetChecks.AnimationEventClash(button.gameObject, mapping.ActionType);
			if (clash != null)
			{
				errors.Add(owner + ": " + pair + ": " + clash);
				return null;
			}
			site.Mapping = mapping;
			site.Target = receiver;
			return site;
		}

		// The methods of a type and its base classes with a name, as
		// SendMessage looks them up: instance methods of any access.
		private static IEnumerable<MethodInfo> ReceiverMethods(Type type, string name, BindingFlags flags)
		{
			for (Type current = type; current != null && current != typeof(MonoBehaviour); current = current.BaseType)
			{
				foreach (MethodInfo method in current.GetMethods(flags | BindingFlags.DeclaredOnly).Where(method => method.Name == name))
				{
					yield return method;
				}
			}
		}

		// The mapping for the component PrepareCall finds. A stored pair has
		// one mapping per subclass that hides the method with new
		// (TextDialog.Close on a CakeRaceLockedDialog), and the one whose
		// action's m_target type is nearest the component's own type is the
		// one whose call reaches the method PrepareCall found, as --verify
		// picks it. A pair with one mapping keeps it; CheckActionType then
		// says when its m_target cannot hold the component.
		private static Mapping NearestMapping(List<Mapping> mappings, Component found, out string error)
		{
			error = null;
			if (mappings.Count == 1)
			{
				return mappings[0];
			}
			const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
			for (Type type = found.GetType(); type != null; type = type.BaseType)
			{
				List<Mapping> nearest = mappings.Where(m => m.ActionType.GetField("m_target", Instance)?.FieldType == type).ToList();
				if (nearest.Count == 1)
				{
					return nearest[0];
				}
				if (nearest.Count > 1)
				{
					error = nearest.Count + " mappings have an m_target of type " + type.Name;
					return null;
				}
			}
			error = "none of its " + mappings.Count + " mappings' m_target can hold a " + found.GetType().Name;
			return null;
		}

		// The values MethodCaller.PrepareCall passes: GetParameters keeps the
		// stored entry at each index of the method's parameters, gives it the
		// parameter's type and reads the value field of that type; a missing
		// entry is a new Parameter (empty string, 0, false), and the entries
		// beyond the parameters are dropped. A stored entry of another type
		// would pass whatever its other value field holds; no site does that,
		// so it is refused rather than reproduced. An enum value is the stored
		// text through Enum.Parse, as CreateParameterObjects reads it (a
		// number or a member name); text that Enum.Parse rejects, an empty
		// one included, made the old call throw, so it is refused too.
		private static object[] EffectiveArguments(MethodInfo method, SerializedProperty stored, out string error)
		{
			ParameterInfo[] parameters = method.GetParameters();
			object[] values = new object[parameters.Length];
			for (int i = 0; i < parameters.Length; i++)
			{
				Type type = parameters[i].ParameterType;
				if (type != typeof(string) && type != typeof(int) && type != typeof(bool) && !type.IsEnum)
				{
					error = "parameter " + i + " is a " + type.FullName + "; only string, int, bool and enum parameters are migrated so far";
					return null;
				}
				if (i >= stored.arraySize)
				{
					if (type.IsEnum)
					{
						error = "parameter " + i + " is a " + type.FullName + " with no stored entry; Enum.Parse of an empty text throws";
						return null;
					}
					values[i] = type == typeof(string) ? string.Empty : type == typeof(int) ? (object)0 : false;
					continue;
				}
				SerializedProperty entry = stored.GetArrayElementAtIndex(i);
				string typeName = entry.FindPropertyRelative("typeName").stringValue;
				if (typeName != type.FullName)
				{
					error = "stored parameter " + i + " is a " + typeName + ", the method takes a " + type.FullName;
					return null;
				}
				if (type.IsEnum)
				{
					string text = entry.FindPropertyRelative("stringValue").stringValue;
					try
					{
						values[i] = Enum.Parse(type, text);
					}
					catch (Exception parseError) when (parseError is ArgumentException || parseError is OverflowException)
					{
						// A name it does not know, or a number outside the
						// underlying type: the old call threw.
						error = "stored parameter " + i + " is \"" + text + "\", which Enum.Parse cannot read as a " + type.FullName + " (" + parseError.GetType().Name + ")";
						return null;
					}
					if (Enum.GetUnderlyingType(type) != typeof(int))
					{
						error = "parameter " + i + " is a " + type.FullName + ", whose underlying type is not int";
						return null;
					}
					continue;
				}
				values[i] = type == typeof(string) ? entry.FindPropertyRelative("stringValue").stringValue
					: type == typeof(int) ? (object)entry.FindPropertyRelative("intValue").intValue
					: entry.FindPropertyRelative("boolValue").boolValue;
			}
			error = null;
			return values;
		}

		// True when the component belongs to a prefab instance nested in the
		// asset (or placed in the scene), or the asset is a prefab variant:
		// writing an action there, or pointing one at it, writes an override
		// against another asset, which this tool does not do yet. The root
		// checks cover a variant asset (a scene has no root); the component
		// checks cover an inherited or added component on a nested instance,
		// whose own source may be null. IsPartOfPrefabInstance is asked about
		// the GameObject because an added component's own m_PrefabInstance is
		// 0; IsAddedComponentOverride names that case too.
		private static bool IsPrefabOverride(Component component, GameObject prefabRoot)
		{
			return (prefabRoot != null && (PrefabUtility.GetCorrespondingObjectFromSource(prefabRoot) != null || PrefabUtility.IsPartOfVariantPrefab(prefabRoot)))
				|| PrefabUtility.GetCorrespondingObjectFromSource(component) != null
				|| PrefabUtility.IsPartOfPrefabInstance(component.gameObject)
				|| PrefabUtility.IsAddedComponentOverride(component)
				|| PrefabUtility.IsPartOfVariantPrefab(component);
		}

		// The action's declared m_target accepts the component, a call through
		// it reaches the method PrepareCall found, its Kind agrees with the
		// mapping (the member named after the method it calls), and the
		// argument fields are serialized fields of the parameters' types.
		private static string CheckActionType(Mapping mapping, Component target, MethodInfo method)
		{
			const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
			FieldInfo targetField = mapping.ActionType.GetField("m_target", Instance);
			if (targetField == null || !targetField.FieldType.IsInstanceOfType(target))
			{
				return mapping.ActionType.Name + ".m_target cannot hold a " + target.GetType().Name;
			}
			// PrepareCall's GetMethod runs on the component's own type, so it
			// finds a method that hides the base one with new; the action's
			// call binds on m_target's declared type. Both have to end in the
			// same method, after virtual dispatch.
			ParameterInfo[] parameters = method.GetParameters();
			MethodInfo bound = targetField.FieldType.GetMethod(method.Name, parameters.Select(p => p.ParameterType).ToArray());
			if (bound == null || !SameMethod(bound.GetBaseDefinition(), method.GetBaseDefinition()))
			{
				return "a call through " + mapping.ActionType.Name + ".m_target (" + targetField.FieldType.Name + ") does not reach "
					+ method.DeclaringType.Name + "." + method.Name + ", which the MethodCaller calls";
			}
			if (mapping.Arguments.Length != parameters.Length)
			{
				return "the mapping names " + mapping.Arguments.Length + " argument field(s) for " + parameters.Length + " parameter(s)";
			}
			for (int i = 0; i < parameters.Length; i++)
			{
				FieldInfo field = mapping.ActionType.GetField(mapping.Arguments[i], Instance);
				if (field == null || field.IsStatic || field.FieldType != parameters[i].ParameterType
					|| !(field.IsPublic || field.IsDefined(typeof(SerializeField), false)))
				{
					return mapping.ActionType.Name + "." + mapping.Arguments[i] + " is not a serialized " + parameters[i].ParameterType.Name + " field for parameter " + i;
				}
			}
			FieldInfo kindField = mapping.ActionType.GetField("m_kind", Instance);
			if ((kindField == null) != (mapping.Kind == null))
			{
				return mapping.ActionType.Name + (kindField == null ? " has no m_kind but the mapping gives a kind" : " has an m_kind but the mapping gives none");
			}
			if (kindField != null)
			{
				if (!kindField.FieldType.IsEnum || !Enum.IsDefined(kindField.FieldType, mapping.Kind.Value))
				{
					return mapping.KindName + " is not a value of " + mapping.ActionType.Name + "." + kindField.FieldType.Name;
				}
				if (mapping.KindName != mapping.Method)
				{
					return "the kind " + mapping.KindName + " is not named after the method " + mapping.Method;
				}
			}
			return null;
		}

		private static bool SameMethod(MethodInfo a, MethodInfo b)
		{
			return a.Module == b.Module && a.MetadataToken == b.MetadataToken;
		}

		// Migrates one prefab or scene and adds its entries to the manifest;
		// an asset without a site is left alone.
		private static void Migrate(string asset, List<ManifestEntry> manifest, List<string> written)
		{
			List<string> errors = new List<string>();
			using (OpenedAsset opened = OpenedAsset.Open(asset, errors))
			{
				List<Site> sites = opened != null ? Plan(opened, errors) : new List<Site>();
				if (errors.Count > 0)
				{
					throw new InvalidOperationException(asset + ": " + string.Join("; ", errors));
				}
				if (sites.Count == 0)
				{
					return;
				}
				// Rewrite mutates the loaded asset's objects and Save writes the
				// file; the manifest lookups after it can still throw. The asset
				// counts as written from here on, so an error report names it
				// and the recovery restores it too.
				written.Add(asset);
				// A prefab is edited as an asset, not loaded into a prefab
				// stage, so no [ExecuteInEditMode] game script runs; a scene's
				// ran when it was opened.
				List<(Site Site, PressAction Action)> done = Rewrite(sites);
				opened.Save();
				foreach ((Site site, PressAction action) in done)
				{
					manifest.Add(Entry(asset, site, action));
				}
			}
		}

		// Adds each site's action to its button and empties the MethodCaller.
		private static List<(Site Site, PressAction Action)> Rewrite(List<Site> sites)
		{
			List<(Site Site, PressAction Action)> done = new List<(Site, PressAction)>();
			foreach (Site site in sites)
			{
				PressAction action = null;
				if (site.Mapping != null)
				{
					action = (PressAction)site.Owner.gameObject.AddComponent(site.Mapping.ActionType);
					if (action == null)
					{
						throw new InvalidOperationException(site.Asset + " " + site.OwnerPath + ": cannot add " + site.Mapping.ActionType.Name);
					}
					SerializedObject actionObject = new SerializedObject(action);
					Required(actionObject.FindProperty("m_target"), actionObject, site).objectReferenceValue = site.Target;
					if (site.Mapping.Kind != null)
					{
						Required(actionObject.FindProperty("m_kind"), actionObject, site).intValue = site.Mapping.Kind.Value;
					}
					for (int i = 0; i < site.Arguments.Length; i++)
					{
						SerializedProperty argument = Required(actionObject.FindProperty(site.Mapping.Arguments[i]), actionObject, site);
						switch (site.Arguments[i])
						{
							case string text:
								argument.stringValue = text;
								break;
							case int number:
								argument.intValue = number;
								break;
							case bool on:
								argument.boolValue = on;
								break;
							case Enum value:
								// Unity stores an enum field as its number.
								argument.intValue = Convert.ToInt32(value);
								break;
							default:
								throw new InvalidOperationException(site.Asset + " " + site.OwnerPath + ": cannot write argument " + i);
						}
					}
					actionObject.ApplyModifiedPropertiesWithoutUndo();
				}
				SerializedObject ownerObject = new SerializedObject(site.Owner);
				Required(ownerObject.FindProperty("m_action"), ownerObject, site).objectReferenceValue = action;
				if (site.Pull)
				{
					Required(ownerObject.FindProperty("callObject"), ownerObject, site).objectReferenceValue = null;
					Required(ownerObject.FindProperty("methodToCall"), ownerObject, site).stringValue = "";
				}
				else
				{
					SerializedProperty slot = Required(ownerObject.FindProperty("methodToCall"), ownerObject, site);
					slot.FindPropertyRelative("m_targetObject").objectReferenceValue = null;
					slot.FindPropertyRelative("m_targetComponent").stringValue = "";
					slot.FindPropertyRelative("m_methodToInvoke").stringValue = "";
					slot.FindPropertyRelative("m_parameters").arraySize = 0;
				}
				ownerObject.ApplyModifiedPropertiesWithoutUndo();
				done.Add((site, action));
			}
			return done;
		}

		private static ManifestEntry Entry(string asset, Site site, PressAction action)
		{
			ManifestEntry entry = new ManifestEntry
			{
				Asset = asset,
				Owner = site.OwnerPath,
				OwnerFileId = LocalFileId(site.Owner),
				Component = site.StoredComponent,
				Method = site.StoredMethod,
				StoredParameters = site.StoredParameters,
				EffectiveParameters = site.EffectiveParameters,
				State = action != null ? "migrated" : "cleared",
				Caller = site.Pull ? nameof(PullButton) : "",
				Kind = -1,
			};
			if (action != null)
			{
				entry.ActionType = site.Mapping.ActionType.FullName;
				entry.ActionScriptGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(action)));
				entry.ActionFileId = LocalFileId(action);
				entry.TargetFileId = LocalFileId(site.Target);
				entry.Kind = site.Mapping.Kind ?? -1;
				entry.Arguments = site.Arguments.Select(ManifestValue).ToList();
				entry.ArgumentFields = site.Mapping.Arguments.ToList();
			}
			return entry;
		}

		// An argument as the manifest writes it: bools as true/false, an enum
		// as its number, which is what the action's YAML stores.
		private static string ManifestValue(object value)
		{
			if (value is bool on)
			{
				return on ? "true" : "false";
			}
			if (value is Enum)
			{
				value = Convert.ToInt32(value);
			}
			return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
		}

		private static SerializedProperty Required(SerializedProperty property, SerializedObject serialized, Site site)
		{
			if (property == null)
			{
				throw new InvalidOperationException(site.Asset + " " + site.OwnerPath + ": " + serialized.targetObject.GetType().Name + " lacks a serialized field the migration writes");
			}
			return property;
		}

		// The object's fileID in its prefab or scene file. The AssetDatabase
		// knows it for an object of a prefab asset; an object of an open scene
		// is not an asset, and its GlobalObjectId holds it instead.
		private static long LocalFileId(Object item)
		{
			if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(item, out string _, out long id) && id != 0)
			{
				return id;
			}
			GlobalObjectId global = GlobalObjectId.GetGlobalObjectIdSlow(item);
			if (global.identifierType == 2 && global.targetPrefabId == 0 && global.targetObjectId != 0)
			{
				return (long)global.targetObjectId;
			}
			throw new InvalidOperationException(item.name + ": no file ID after saving");
		}

		private static void AppendMigrated(IEnumerable<string> assets)
		{
			string path = ProjectPath(MigratedListPath);
			List<string> lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
			HashSet<string> listed = new HashSet<string>(lines.Select(line => line.Trim()), StringComparer.Ordinal);
			lines.AddRange(assets.Where(asset => !listed.Contains(asset)));
			File.WriteAllText(path, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
		}

		private static string ProjectPath(string relative)
		{
			return Path.Combine(Path.GetDirectoryName(Application.dataPath), relative);
		}
	}
}
