using RiseAndSwine.Saves;

namespace RiseAndSwine.Core
{
	/// <summary>Destroys its GameObject at Start when the build or the save matches the condition, unless m_not is set. HasLeaderboards always matches, so objects that ask for it are always removed.</summary>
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

		/// <summary>The build or save condition the object checks. Prefabs store it as a number: do not reorder.</summary>
		public enum Condition
		{
			IsContentLimited,
			IsContentLimitedHasFieldOfDreams,
			HasLeaderboards
		}
	}
}
