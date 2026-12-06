using RiseAndSwine.Saves;

namespace RiseAndSwine.Core
{
	public class BuildCustomizationSpecificObject : WPFMonoBehaviour
	{
		private void Start()
		{
			Condition condition = m_condition;
			if (condition != BuildCustomizationSpecificObject.Condition.IsContentLimited)
			{
				if (condition != BuildCustomizationSpecificObject.Condition.IsContentLimitedHasFieldOfDreams)
				{
					if (condition == BuildCustomizationSpecificObject.Condition.HasLeaderboards)
					{
						DestroyIf(true);
					}
				}
				else
				{
					DestroyIf(GameProgress.GetFullVersionUnlocked() || !GameProgress.GetSandboxUnlocked("S-F"));
				}
			}
			else
			{
				DestroyIf(GameProgress.GetFullVersionUnlocked());
			}
		}

		private void DestroyIf(bool flag)
		{
			if (flag && !m_not)
			{
				Destroy(gameObject);
			}
		}

		public Condition m_condition;

		public bool m_not;

		public enum Condition
		{
			IsContentLimited,
			IsContentLimitedHasFieldOfDreams,
			HasLeaderboards
		}
	}
}
