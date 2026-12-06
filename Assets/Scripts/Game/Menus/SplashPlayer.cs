using System.Collections;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SplashPlayer : MonoBehaviour
	{
		// A SimHost player starts the game session from this prefab without the
		// splash, as the Editor's physics replay does (SimHostBootstrap).
		public GameObject SingletonSpawnerPrefab => singletonSpawnerPrefab;

		private IEnumerator Start()
		{
			Instantiate<GameObject>(singletonSpawnerPrefab);
			while (!SingletonSpawner.SpawnDone)
			{
				yield return null;
			}
			StartSplash();
			yield break;
		}

		private void StartSplash()
		{
			string arg;
			if (Singleton<BuildCustomizationLoader>.Instance.IsHDVersion)
			{
				// The old platform check always matched Android, so HD builds use
				// the iPad sequence.
				arg = "iPad";
			}
			else
			{
				arg = "iPhone";
			}
			SplashScreenSequence original = Resources.Load<SplashScreenSequence>(string.Format("Splashes/Sequences/SplashSequence_{0}", arg));
			Instantiate<SplashScreenSequence>(original);
		}

		[SerializeField]
		private GameObject singletonSpawnerPrefab;
	}
}
