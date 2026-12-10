namespace RiseAndSwine.Rewards
{
	public class RewardVideoManager
	{
		// Without a domain reload, put back what the type initializer set.
		[UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			AddTimeRewardOnLevelStart = false;
			HadRewardAlready = false;
			AddTimeRewardCounterOnLevelStart = false;
			TimeToReward = 2;
		}

		public static bool AddTimeRewardOnLevelStart;

		public static bool HadRewardAlready;

		public static bool AddTimeRewardCounterOnLevelStart;

		public static int TimeToReward = 2;
	}
}
