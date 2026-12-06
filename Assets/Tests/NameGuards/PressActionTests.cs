using System;
using System.Reflection;
using NUnit.Framework;

// A button's PressAction as Unity binds it in prefabs, and the pilot batch of
// the MethodCaller migration (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md).
// The checks live in the predefined Editor assembly, which an asmdef test
// cannot reference, so they are called through reflection, as LevelBakeTests
// does. They read prefabs as assets and run no game code; the migration copy
// is made, checked and deleted inside the fixture folder.
public sealed class PressActionTests : NameGuardTest
{
	private const int PilotBatch = 1;

	private static readonly Type Checks = Type.GetType("PressActionAssetChecks, Assembly-CSharp-Editor", true);

	private static readonly Type Migration = Type.GetType("MethodCallerMigration, Assembly-CSharp-Editor", true);

	[Test]
	public void PrefabActionsAreBound()
	{
		AssertPasses(Checks.GetMethod("CheckPrefabs"));
	}

	[Test]
	public void PilotBatchCanBeMigrated()
	{
		AssertPasses(Migration.GetMethod("Check"), PilotBatch);
	}

	[Test]
	public void MigratingACopyOfThePilotLeavesBoundActions()
	{
		AssertPasses(Migration.GetMethod("CheckApplyOnCopy"), PilotBatch);
	}

	private static void AssertPasses(MethodInfo check, params object[] arguments)
	{
		string error = (string)check.Invoke(null, arguments);
		Assert.IsNull(error, error);
	}
}
