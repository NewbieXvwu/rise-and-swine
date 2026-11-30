using System.Collections;
using UnityEngine;

public class SplashPlayer : MonoBehaviour
{
	private IEnumerator Start()
	{
        UnityEngine.Object.Instantiate<GameObject>(this.singletonSpawnerPrefab);
		while (!SingletonSpawner.SpawnDone)
		{
			yield return null;
		}
		this.StartSplash();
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
		UnityEngine.Object.Instantiate<SplashScreenSequence>(original);
	}

	[SerializeField]
	private GameObject singletonSpawnerPrefab;
}
