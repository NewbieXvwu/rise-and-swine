using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Tests.Parts
{
	/// <summary>
	/// The part events carry the part's ResourceId (resource IDs note,
	/// I2-5e): a subscriber receives the part that was sent, and the gadget
	/// buttons, whose event LevelManager turns back into a part type before
	/// it activates parts, only store parts of the frozen table. The game code
	/// is in the predefined Assembly-CSharp, which an asmdef test cannot
	/// reference, so the checks are called through reflection
	/// (PartEventTestSupport). They connect only their own handlers and
	/// disconnect them again; no scene is opened and no object made.
	/// </summary>
	public sealed class PartEventTests
	{
		private const string FlightMenuPath = "Assets/Prefab/InGameFlightMenu.prefab";

		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.PartEventTestSupport, Assembly-CSharp", throwOnError: true);

		[Test]
		public void EventsDeliverTheirPart()
		{
			PartEventTests.Check(s_support.GetMethod("CheckEventsDeliverTheirPart"));
		}

		[Test]
		public void GadgetButtonsStorePartsOfTheTable()
		{
			Object flightMenu = AssetDatabase.LoadMainAssetAtPath(FlightMenuPath);
			Assert.IsNotNull(flightMenu, FlightMenuPath + " not found");
			PartEventTests.Check(s_support.GetMethod("CheckGadgetButtons"), flightMenu);
		}

		private static void Check(MethodInfo check, params object[] arguments)
		{
			Assert.IsNotNull(check, "PartEventTestSupport has no such check");
			string error = (string)check.Invoke(null, arguments);
			Assert.IsNull(error, error);
		}
	}
}
