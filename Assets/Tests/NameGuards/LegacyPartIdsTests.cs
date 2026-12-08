using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>
	/// The frozen table between part integers and names and resource IDs
	/// (LegacyPartIds, resource IDs note I2-3) maps both ways. The game code is
	/// in the predefined Assembly-CSharp, which an asmdef test cannot
	/// reference, so the checks are called through reflection
	/// (LegacyPartIdsTestSupport). namecheck pins the rows themselves
	/// (tools/namecheck/expected/legacy-part-ids.txt).
	/// </summary>
	public sealed class LegacyPartIdsTests
	{
		// The lookups CheckUndefined makes without a row, each logging once.
		private const int UndefinedIntegers = 5;
		private const int UndefinedNames = 4;

		internal static readonly Type Support = Type.GetType("RiseAndSwine.TestSupport.LegacyPartIdsTestSupport, Assembly-CSharp", throwOnError: true);

		// Integer, enum value, name and ID each lead to the same row.
		[Test]
		public void EveryRowMapsBothWays()
		{
			string error = (string)Support.GetMethod("CheckRows").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// Unknown (0) is ResourceId.None in both directions, without an error.
		[Test]
		public void UnknownIsNone()
		{
			string error = (string)Support.GetMethod("CheckUnknown").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// Every lookup without a row logs an error and returns no ID: five
		// integers, four names, and the save name and the integer of an ID
		// that is not the game's own.
		[Test]
		public void UndefinedValuesLogAnError()
		{
			for (int i = 0; i < UndefinedIntegers; i++)
			{
				LogAssert.Expect(LogType.Error, new Regex("^LegacyPartIds: .* is not a part integer\\.$"));
			}
			for (int i = 0; i < UndefinedNames; i++)
			{
				LogAssert.Expect(LogType.Error, new Regex("^LegacyPartIds: .* is not a part name\\.$"));
			}
			LogAssert.Expect(LogType.Error, new Regex("^LegacyPartIds: 'mod:part' is not one of the game's own parts and has no save name\\.$"));
			LogAssert.Expect(LogType.Error, new Regex("^LegacyPartIds: 'mod:part' is not one of the game's own parts and has no part integer\\.$"));
			string error = (string)Support.GetMethod("CheckUndefined").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// Every enum value maps as a search of the rows would, through both
		// ToId overloads; MAX has no row and logs once per overload.
		[Test]
		public void EveryPartTypeMapsToItsRow()
		{
			LogAssert.Expect(LogType.Error, "LegacyPartIds: 49 is not a part integer.");
			LogAssert.Expect(LogType.Error, "LegacyPartIds: 49 is not a part integer.");
			string error = (string)Support.GetMethod("CheckEveryPartType").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// PartIds has the table's IDs under the enum members' names.
		[Test]
		public void PartIdsMatchTheTable()
		{
			string error = (string)Support.GetMethod("CheckPartIds").Invoke(null, null);
			Assert.IsNull(error, error);
		}
	}
}
