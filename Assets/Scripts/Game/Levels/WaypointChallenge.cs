namespace RiseAndSwine.Levels
{
	/// <summary>Completed when the contraption has collected its target box.</summary>
	public class WaypointChallenge : Challenge
	{
		public override ChallengeType Type
		{
			get
			{
				return Challenge.ChallengeType.Box;
			}
		}

		public override bool IsCompleted()
		{
			return m_target.collected;
		}

		public Collectable m_target;
	}
}
