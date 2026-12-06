using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>
	/// A button's PressAction as Unity binds it in prefabs, and the pilot batch
	/// of the MethodCaller migration (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md).
	/// The checks live in the predefined Editor assembly, which an asmdef test
	/// cannot reference, so they are called through reflection, as
	/// LevelBakeTests does. They read prefabs as assets and run no game code;
	/// the migration rewrites inactive in-memory copies and saves nothing.
	///
	/// The in-memory copy is an Object.Instantiate clone with no prefab link,
	/// so it cannot exercise the migration's refusal of buttons on nested
	/// prefab instances: Check (PilotBatchCanBeMigrated) is the run that sees
	/// those, because it plans the asset itself.
	/// </summary>
	public sealed class PressActionTests : NameGuardTest
	{
		private const int PilotBatch = 1;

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

		// TEMPORARY diagnostic for PR #316; always fails to show its trace.
		[Test]
		public void AaaDiagnoseDirty()
		{
			Assert.Fail((string)s_migration.GetMethod("DiagnoseDirty").Invoke(null, null));
		}

		[Test]
		public void MigratingCopiesOfThePilotLeavesBoundActions()
		{
			Scene active = SceneManager.GetActiveScene();
			bool dirty = active.isDirty;
			AssertPasses(s_migration.GetMethod("CheckMigrateInMemory"), PilotBatch);
			// The copies live in a preview scene. Creating their holder in the
			// active scene and moving it out would mark a saved interactive
			// scene dirty.
			Assert.AreEqual(dirty, SceneManager.GetActiveScene().isDirty, "CheckMigrateInMemory changed the active scene's dirty flag.");
		}

		private static void AssertPasses(MethodInfo check, params object[] arguments)
		{
			string error = (string)check.Invoke(null, arguments);
			Assert.IsNull(error, error);
		}
	}
}
