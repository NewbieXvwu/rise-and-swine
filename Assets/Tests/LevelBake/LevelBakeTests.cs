using System;
using NUnit.Framework;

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
}
