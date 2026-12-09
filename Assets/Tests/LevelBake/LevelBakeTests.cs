using System;
using NUnit.Framework;

namespace RiseAndSwine.Tests
{
	/// <summary>
	/// The level baker lives in the predefined Editor assembly, which an asmdef
	/// test cannot reference, so it is called through reflection, as the Spine
	/// bake tests do.
	/// </summary>
	public sealed class LevelBakeTests
	{
		// Rebaking the pilot levels twice writes exactly the committed files: the
		// baker's output depends only on the level data and the baker
		// (StableFileIds), so a rebake shows only real changes.
		[Test]
		public void RebakingThePilotChangesNoFile()
		{
			Type baker = Type.GetType("LevelBaker, Assembly-CSharp-Editor", true);
			string error = (string)baker.GetMethod("CheckRebake").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// A baked level whose table no longer fits its level is rejected before
		// anything is made (BakedLevelLoader.Validate), and LevelLoader loads the
		// binary data instead.
		[Test]
		public void BrokenTablesAreRejected()
		{
			Type checks = Type.GetType("BakedLevelChecks, Assembly-CSharp-Editor", true);
			string error = (string)checks.GetMethod("CheckBrokenTablesAreRejected").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// A loader prefab saved with m_dataSource: 1 selects its baked level.
		[Test]
		public void SerializedSwitchSelectsBaked()
		{
			Type checks = Type.GetType("BakedLevelChecks, Assembly-CSharp-Editor", true);
			string error = (string)checks.GetMethod("CheckSerializedSwitchSelectsBaked").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// The levels of the units switched so far load from their baked levels
		// and every other level from its binary data (LevelBaker.BakedFolders),
		// so a loader that a rebake or an edit switched back, or one that was
		// switched by hand, fails here.
		[Test]
		public void LoadersSelectTheSwitchedUnits()
		{
			Type baker = Type.GetType("LevelBaker, Assembly-CSharp-Editor", true);
			string error = (string)baker.GetMethod("CheckDataSources").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// Rebaking every level writes exactly the committed files: a change to a
		// level's data, a template or the baker comes with its rebake. About two
		// minutes, so the local Unity check runs it only for a pull request that
		// changes what the baker reads (tools/ci/affected.py level-bake).
		[Test]
		[Explicit("Run by tools/ci/local-unity-check.sh when tools/ci/affected.py level-bake says so.")]
		[Timeout(1_800_000)]
		public void RebakingEveryLevelChangesNoFile()
		{
			Type baker = Type.GetType("LevelBaker, Assembly-CSharp-Editor", true);
			string error = (string)baker.GetMethod("CheckRebakeAll").Invoke(null, null);
			Assert.IsNull(error, error);
		}
	}
}
