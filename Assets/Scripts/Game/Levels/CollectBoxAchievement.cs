using RiseAndSwine.Core;

namespace RiseAndSwine.Levels
{
	/// <summary>Kept because levels still contain it. It destroys itself: the game has no achievements, and nothing reads its fields.</summary>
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
