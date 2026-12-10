using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>Kept because level data still contains it. It destroys itself: the game has no achievements, and nothing reads achievementId.</summary>
	public class AreaAchievement : MonoBehaviour
	{
		private void Awake()
		{
			Destroy(gameObject);
		}

		public string achievementId;
	}
}
