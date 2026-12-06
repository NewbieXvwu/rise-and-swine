using System;
using System.Reflection;
using NUnit.Framework;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>
	/// A button's PressAction as Unity binds it in prefabs, and the pilot batch
	/// of the MethodCaller migration (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md).
	/// The checks live in the predefined Editor assembly, which an asmdef test
	/// cannot reference, so they are called through reflection, as
	/// LevelBakeTests does. They read prefabs as assets and run no game code;
	/// the migration rewrites inactive in-memory copies and saves nothing.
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

		[Test]
		public void MigratingCopiesOfThePilotLeavesBoundActions()
		{
			AssertPasses(s_migration.GetMethod("CheckMigrateInMemory"), PilotBatch);
		}

		private static void AssertPasses(MethodInfo check, params object[] arguments)
		{
			string error = (string)check.Invoke(null, arguments);
			Assert.IsNull(error, error);
		}
	}
}
