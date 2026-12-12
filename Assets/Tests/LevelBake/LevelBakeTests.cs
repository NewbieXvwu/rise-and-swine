using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests
{
	/// <summary>
	/// The baked level checks live in the predefined Editor assembly, which an
	/// asmdef test cannot reference, so they are called through reflection, as
	/// the Spine bake tests do.
	/// </summary>
	public sealed class LevelBakeTests
	{
		// A baked level whose table no longer fits its level is rejected before
		// anything is made (BakedLevelLoader.Validate); RejectedLevelLoadsNothing
		// checks that the level then loads nothing.
		[Test]
		public void BrokenTablesAreRejected()
		{
			Type checks = Type.GetType("BakedLevelChecks, Assembly-CSharp-Editor", true);
			string error = (string)checks.GetMethod("CheckBrokenTablesAreRejected").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// A loader whose baked level is rejected, or that refers to none, makes no
		// object and does not count as loaded: there is no binary data left to
		// fall back to.
		[Test]
		public void RejectedLevelLoadsNothing()
		{
			Type checks = Type.GetType("BakedLevelChecks, Assembly-CSharp-Editor", true);
			LogAssert.Expect(LogType.Error, new Regex("did not load its baked level \\(.*is the baked level of.*\\) and loads nothing\\."));
			LogAssert.Expect(LogType.Error, new Regex("did not load its baked level \\(the loader refers to no baked level\\) and loads nothing\\."));
			string error = (string)checks.GetMethod("CheckRejectedLevelLoadsNothing").Invoke(null, null);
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
}
