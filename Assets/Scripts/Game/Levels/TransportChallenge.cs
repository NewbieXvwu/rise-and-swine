using RiseAndSwine.Core;
using RiseAndSwine.Modding;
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
			return WPFMonoBehaviour.levelManager.IsPartTransported(PartToTransportId);
		}

		/// <summary>
		/// The part to bring to the goal: <see cref="partToTransport" />, the
		/// old integer, until I2-7 of the resource IDs note moves the field
		/// itself.
		/// </summary>
		public ResourceId PartToTransportId => LegacyPartIds.ToId(partToTransport);

		public BasePart.PartType partToTransport;
	}
}
