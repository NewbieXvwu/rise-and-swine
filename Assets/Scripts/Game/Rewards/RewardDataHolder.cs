namespace RiseAndSwine.Rewards
{
	internal struct RewardDataHolder
	{
		public int TimerMode
		{
			get
			{
				return m_timerMode;
			}
			set
			{
				m_timerMode = value;
			}
		}

		public int Level
		{
			get
			{
				return m_level;
			}
			set
			{
				m_level = value;
			}
		}

		public int PendingRewardLevel
		{
			get
			{
				return m_pendingRewardLevel;
			}
			set
			{
				m_pendingRewardLevel = value;
			}
		}

		public int RewardTime
		{
			get
			{
				return m_rewardTime;
			}
			set
			{
				m_rewardTime = value;
			}
		}

		public int ResetTime
		{
			get
			{
				return m_resetTime;
			}
			set
			{
				m_resetTime = value;
			}
		}

		public int ServerTime
		{
			get
			{
				return m_serverTime;
			}
			set
			{
				m_serverTime = value;
			}
		}

		public int ServerTimeUpdated
		{
			get
			{
				return m_serverTimeUpdated;
			}
			set
			{
				m_serverTimeUpdated = value;
			}
		}

		public int RandomSeed
		{
			get
			{
				return m_randomSeed;
			}
			set
			{
				m_randomSeed = value;
			}
		}

		private int m_timerMode;

		private int m_level;

		private int m_pendingRewardLevel;

		private int m_rewardTime;

		private int m_resetTime;

		private int m_serverTime;

		private int m_serverTimeUpdated;

		private int m_randomSeed;
	}
}
