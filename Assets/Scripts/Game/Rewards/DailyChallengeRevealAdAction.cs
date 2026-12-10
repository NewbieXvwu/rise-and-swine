using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Watches the ad that reveals a daily challenge.</summary>
	public sealed class DailyChallengeRevealAdAction : PressAction
	{
		[SerializeField]
		private DailyChallengeRevealAd m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.WatchAd();
		}
	}
}
