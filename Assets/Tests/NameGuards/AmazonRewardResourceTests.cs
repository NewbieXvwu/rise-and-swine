using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>
	/// The daily reward dialog loads its prefabs by path (RewardDialog loads
	/// UI/Amazon/DailyReward and takes its Reward; Reward loads RewardBundle and
	/// one prefab per prize type and takes their RewardIcon). Moving or renaming
	/// one of them still compiles but leaves the dialog without the prefab.
	/// Loading an asset runs no game code; the components are matched by class
	/// name because the tests cannot reference Assembly-CSharp.
	/// </summary>
	public sealed class AmazonRewardResourceTests : NameGuardTest
	{
		private static readonly (string Path, string Component)[] s_prefabs =
		{
			("UI/Amazon/DailyReward", "Reward"),
			("UI/Amazon/RewardBundle", "RewardIcon"),
			("UI/Amazon/RewardSuperGlue", "RewardIcon"),
			("UI/Amazon/RewardSuperMagnet", "RewardIcon"),
			("UI/Amazon/RewardTurboCharger", "RewardIcon"),
			("UI/Amazon/RewardSuperMechanic", "RewardIcon"),
			("UI/Amazon/RewardNightVision", "RewardIcon"),
		};

		[Test]
		public void RewardPrefabsLoadWithTheComponentTheCodeTakes()
		{
			foreach ((string path, string component) in s_prefabs)
			{
				GameObject prefab = Resources.Load<GameObject>(path);
				Assert.IsNotNull(prefab, "Resources.Load(\"" + path + "\") found no prefab");
				Assert.IsTrue(prefab.GetComponents<MonoBehaviour>().Any(behaviour => behaviour != null && behaviour.GetType().Name == component),
					path + " has no " + component + " on its root");
			}
		}
	}
}
