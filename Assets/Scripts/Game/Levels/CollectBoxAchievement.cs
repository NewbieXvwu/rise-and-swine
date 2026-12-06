using RiseAndSwine.Core;

namespace RiseAndSwine.Levels
{
	public class CollectBoxAchievement : WPFMonoBehaviour
	{
		private void Awake()
		{
			Destroy(gameObject);
		}

		public string boxToCollect;

		public string achievementId;
	}
}
