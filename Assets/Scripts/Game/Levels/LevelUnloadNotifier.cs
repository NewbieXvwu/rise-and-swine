using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>Tells GameManager a level is unloading when its object is disabled with the scene.</summary>
	public class LevelUnloadNotifier : MonoBehaviour
	{
		private void Awake()
		{
		}

		private void OnEnable()
		{
		}

		private void OnDisable()
		{
			if (Singleton<GameManager>.Instance != null)
			{
				Singleton<GameManager>.Instance.OnLevelUnloading();
			}
		}
	}
}
