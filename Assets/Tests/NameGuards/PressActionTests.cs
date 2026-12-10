using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>
	/// A button's PressAction as Unity binds it in prefabs, and the migrated
	/// batches of the MethodCaller migration (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md).
	/// The checks live in the predefined Editor assembly, which an asmdef test
	/// cannot reference, so they are called through reflection, as
	/// LevelBakeTests does. They read prefabs as assets and run no game code;
	/// the migration rewrites inactive in-memory copies and saves nothing.
	///
	/// The in-memory copy is an Object.Instantiate clone with no prefab link,
	/// so it cannot exercise the migration's refusal of buttons on nested
	/// prefab instances: Check (PilotBatchCanBeMigrated) is the run that sees
	/// those, because it plans the asset itself.
	///
	/// A test may not open a scene, so a batch's scenes are left out here
	/// (CheckPrefabs, and CheckMigrateInMemory skips them): its migration ran
	/// Check on them first, and namecheck checks their migrated YAML.
	/// </summary>
	public sealed class PressActionTests : NameGuardTest
	{
		private const int PilotBatch = 1;

		// The shop and its purchase dialogs: the first batch with arguments.
		private const int ShopBatch = 2;

		// The main menu scene, the credits and the option buttons.
		private const int MainMenuBatch = 3;

		// The sandbox, race and episode selections and the episode buttons.
		private const int SelectionBatch = 5;

		// The in-game menus and the episode loot crate button.
		private const int InGameMenuBatch = 6;

		// The cake race and the daily challenge.
		private const int CakeRaceBatch = 7;

		// The reward screens, the cross promotion overlay, the tutorial book
		// and the cutscenes, whose scenes are left out here.
		private const int RewardsBatch = 8;

		// The workshop and the rest of the dialogs; the workshop and King
		// Pig's feeding scenes are left out here.
		private const int WorkshopBatch = 9;

		private static readonly Type s_checks = Type.GetType("RiseAndSwine.EditorTools.PressActionAssetChecks, Assembly-CSharp-Editor", true);

		private static readonly Type s_migration = Type.GetType("RiseAndSwine.EditorTools.MethodCallerMigration, Assembly-CSharp-Editor", true);

		[Test]
		public void PrefabActionsAreBound()
		{
			AssertPasses(s_checks.GetMethod("CheckPrefabs"));
		}

		[Test]
		public void PilotBatchCanBeMigrated()
		{
			AssertPasses(s_migration.GetMethod("Check"), PilotBatch);
		}

		[Test]
		public void ShopBatchCanBeMigrated()
		{
			AssertPasses(s_migration.GetMethod("Check"), ShopBatch);
		}

		[Test]
		public void MainMenuBatchCanBeMigrated()
		{
			AssertPasses(s_migration.GetMethod("CheckPrefabs"), MainMenuBatch);
		}

		[Test]
		public void SelectionBatchCanBeMigrated()
		{
			AssertPasses(s_migration.GetMethod("CheckPrefabs"), SelectionBatch);
		}

		[Test]
		public void InGameMenuBatchCanBeMigrated()
		{
			AssertPasses(s_migration.GetMethod("CheckPrefabs"), InGameMenuBatch);
		}

		[Test]
		public void CakeRaceBatchCanBeMigrated()
		{
			AssertPasses(s_migration.GetMethod("CheckPrefabs"), CakeRaceBatch);
		}

		[Test]
		public void RewardsBatchCanBeMigrated()
		{
			AssertPasses(s_migration.GetMethod("CheckPrefabs"), RewardsBatch);
		}

		[Test]
		public void WorkshopBatchCanBeMigrated()
		{
			AssertPasses(s_migration.GetMethod("CheckPrefabs"), WorkshopBatch);
		}

		[Test]
		public void MigratingCopiesOfThePilotLeavesBoundActions()
		{
			AssertMigratesInMemory(PilotBatch);
		}

		[Test]
		public void MigratingCopiesOfTheShopBatchLeavesBoundActions()
		{
			AssertMigratesInMemory(ShopBatch);
		}

		[Test]
		public void MigratingCopiesOfTheMainMenuBatchLeavesBoundActions()
		{
			AssertMigratesInMemory(MainMenuBatch);
		}

		[Test]
		public void MigratingCopiesOfTheSelectionBatchLeavesBoundActions()
		{
			AssertMigratesInMemory(SelectionBatch);
		}

		[Test]
		public void MigratingCopiesOfTheInGameMenuBatchLeavesBoundActions()
		{
			AssertMigratesInMemory(InGameMenuBatch);
		}

		[Test]
		public void MigratingCopiesOfTheCakeRaceBatchLeavesBoundActions()
		{
			AssertMigratesInMemory(CakeRaceBatch);
		}

		[Test]
		public void MigratingCopiesOfTheRewardsBatchLeavesBoundActions()
		{
			AssertMigratesInMemory(RewardsBatch);
		}

		[Test]
		public void MigratingCopiesOfTheWorkshopBatchLeavesBoundActions()
		{
			AssertMigratesInMemory(WorkshopBatch);
		}

		// The migration only edits scenes it opened itself, so that closing
		// them drops a failed write. The active scene stands in for a scene
		// someone has open; no scene is opened here.
		[Test]
		public void AnAlreadyOpenSceneIsRefused()
		{
			Scene active = SceneManager.GetActiveScene();
			Assert.IsTrue(active.isLoaded, "The Editor has no loaded active scene to test with.");
			Assert.IsNotNull(s_migration.GetMethod("OpenSceneRefusal").Invoke(null, new object[] { active }), "A loaded scene was not refused.");
			Assert.IsNull(s_migration.GetMethod("OpenSceneRefusal").Invoke(null, new object[] { default(Scene) }), "A scene that is not loaded was refused.");
		}

		private static void AssertMigratesInMemory(int batch)
		{
			Scene active = SceneManager.GetActiveScene();
			bool dirty = active.isDirty;
			AssertPasses(s_migration.GetMethod("CheckMigrateInMemory"), batch);
			// The copies live in a preview scene, and nothing the check does
			// may dirty the scene a user has open (ObjectFactory.CreateGameObject
			// into the preview scene did).
			Assert.AreEqual(dirty, SceneManager.GetActiveScene().isDirty, "CheckMigrateInMemory changed the active scene's dirty flag.");
		}

		private static void AssertPasses(MethodInfo check, params object[] arguments)
		{
			string error = (string)check.Invoke(null, arguments);
			Assert.IsNull(error, error);
		}
	}
}
