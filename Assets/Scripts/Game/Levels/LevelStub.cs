using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>The scene object that loads the current level: it takes the episode's level loader for the current level index and starts it.</summary>
	public class LevelStub : MonoBehaviour
	{
		private void Awake()
		{
			// CurrentLevelLoader gives null when the episode has no level at the
			// current index, which Loader takes as "no bundle to load"; the stub
			// needs the level, so the miss is logged before it fails as it always did.
			LevelLoader levelLoader = Singleton<GameManager>.Instance.CurrentLevelLoader();
			if (levelLoader == null)
			{
				Debug.LogError($"LevelStub got no level loader for the current level (episode level index {Singleton<GameManager>.Instance.CurrentLevel}).", this);
			}
			GameObject gameObject = levelLoader.gameObject;
			Instantiate<GameObject>(gameObject);
			Destroy(base.gameObject);
		}
	}
}
