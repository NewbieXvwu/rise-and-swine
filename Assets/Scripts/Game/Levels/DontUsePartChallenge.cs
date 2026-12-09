using RiseAndSwine.Core;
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
			return !WPFMonoBehaviour.levelManager.ContraptionProto.HasPart(LegacyPartIds.ToId(m_partType));
		}

		private void Start()
		{
			if (m_icons.Count >= 1)
			{
				m_icons[0].icon = WPFMonoBehaviour.gameData.GetPart(m_partType).GetComponent<BasePart>().m_constructionIconSprite.gameObject;
			}
		}

		public BasePart.PartType m_partType;
	}
}
