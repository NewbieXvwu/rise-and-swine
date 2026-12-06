using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class AreaAchievement : MonoBehaviour
	{
		private void Awake()
		{
			Destroy(gameObject);
		}

		public string achievementId;
	}
}
