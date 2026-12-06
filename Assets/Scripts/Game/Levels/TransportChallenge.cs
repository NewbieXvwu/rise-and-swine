using RiseAndSwine.Core;
using RiseAndSwine.Parts;

namespace RiseAndSwine.Levels
{
	public class TransportChallenge : Challenge
	{
		public override ChallengeType Type
		{
			get
			{
				return Challenge.ChallengeType.Transport;
			}
		}

		public override bool IsCompleted()
		{
			return WPFMonoBehaviour.levelManager.IsPartTransported(partToTransport);
		}

		public BasePart.PartType partToTransport;
	}
}
