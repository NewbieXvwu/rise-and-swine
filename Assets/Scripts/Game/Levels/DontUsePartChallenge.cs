using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;

namespace RiseAndSwine.Levels
{
	public class DontUsePartChallenge : Challenge
	{
		public override ChallengeType Type
		{
			get
			{
				return Challenge.ChallengeType.DontUseParts;
			}
		}

		public override bool IsCompleted()
		{
			return !WPFMonoBehaviour.levelManager.ContraptionProto.HasPart(PartId);
		}

		private void Start()
		{
			if (m_icons.Count >= 1)
			{
				m_icons[0].icon = WPFMonoBehaviour.gameData.GetPart(PartId).GetComponent<BasePart>().m_constructionIconSprite.gameObject;
			}
		}

		/// <summary>
		/// The part the challenge forbids: <see cref="m_partType" />, the old
		/// integer, until I2-7 of the resource IDs note moves the field itself.
		/// </summary>
		public ResourceId PartId => LegacyPartIds.ToId(m_partType);

		public BasePart.PartType m_partType;
	}
}
