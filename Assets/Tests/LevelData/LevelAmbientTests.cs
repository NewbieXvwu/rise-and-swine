using System;
using NUnit.Framework;

namespace RiseAndSwine.Tests.LevelData
{
	/// <summary>
	/// Every level definition's ambient loop is the one the original game chose
	/// for the level (LevelAmbientData, phase H5 step 2b): the rule that probed
	/// the loaded level for background object names is applied to each level's
	/// data and compared with the stored value, so the data cannot drift from it.
	/// LevelAmbientData lives in the predefined Editor assembly, which an asmdef
	/// test cannot reference, so it is called through reflection, as the level
	/// bake tests do.
	/// </summary>
	public sealed class LevelAmbientTests
	{
		[Test]
		[Timeout(600_000)]
		public void EveryLevelHasTheAmbientTheOriginalRulePicks()
		{
			Type data = Type.GetType("RiseAndSwine.EditorTools.LevelAmbientData, Assembly-CSharp-Editor", true);
			string error = (string)data.GetMethod("CheckStored").Invoke(null, null);
			Assert.IsNull(error, error);
		}
	}
}
