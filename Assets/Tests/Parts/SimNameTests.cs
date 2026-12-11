using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Tests.Parts
{
	/// <summary>
	/// The replay tools name parts as the part enum's members did before they
	/// read resource IDs (resource IDs note, I2-5g): SimHost replies, part ids
	/// and an action's part, which the accepted guides and the Python tools
	/// compare as text. Each check runs the new code and a copy of the code it
	/// replaced on the same input (SimNameTestSupport, called through
	/// reflection: the game code is in the predefined Assembly-CSharp, which
	/// an asmdef test cannot reference). They destroy what they make and put
	/// back the part registry.
	/// </summary>
	public sealed class SimNameTests
	{
		private const string FlightMenuPath = "Assets/Prefab/InGameFlightMenu.prefab";

		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.SimNameTestSupport, Assembly-CSharp", throwOnError: true);

		[Test]
		public void PartsAreNamedAsTheEnumNamedThem()
		{
			Check(s_support.GetMethod("CheckPartNames"));
		}

		[Test]
		public void ActionPartsParseAndMatchAsTheEnumDid()
		{
			Object flightMenu = AssetDatabase.LoadMainAssetAtPath(FlightMenuPath);
			Assert.IsNotNull(flightMenu, FlightMenuPath + " not found");
			Check(s_support.GetMethod("CheckActionParts"), flightMenu);
		}

		private static void Check(MethodInfo check, params object[] arguments)
		{
			Assert.IsNotNull(check, "SimNameTestSupport has no such check");
			string error = (string)check.Invoke(null, arguments);
			Assert.IsNull(error, error);
		}
	}
}
