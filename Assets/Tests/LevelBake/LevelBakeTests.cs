using System;
using NUnit.Framework;

/// <summary>
/// The baked level checks live in the predefined Editor assembly, which an
/// asmdef test cannot reference, so they are called through reflection, as
/// the Spine bake tests do.
/// </summary>
public sealed class LevelBakeTests
{
	// A baked level whose table no longer fits its level is rejected before
	// anything is made (BakedLevelLoader.Validate), and the level loads
	// nothing.
	[Test]
	public void BrokenTablesAreRejected()
	{
		Type checks = Type.GetType("BakedLevelChecks, Assembly-CSharp-Editor", true);
		string error = (string)checks.GetMethod("CheckBrokenTablesAreRejected").Invoke(null, null);
		Assert.IsNull(error, error);
	}

	// Every committed baked level passes the checks the game runs before it
	// makes the level, so a hand edit that breaks a table fails here.
	[Test]
	public void EveryBakedLevelValidates()
	{
		Type checks = Type.GetType("BakedLevelChecks, Assembly-CSharp-Editor", true);
		string error = (string)checks.GetMethod("CheckEveryBakedLevelValidates").Invoke(null, null);
		Assert.IsNull(error, error);
	}
}
