using System.Collections;
using UnityEngine;

public class AudioTimeRandomizer : MonoBehaviour
{
	private void Start()
	{
		baseAudioSource = base.GetComponent<AudioSource>();
		audioManager = Singleton<AudioManager>.Instance;
		base.StartCoroutine(SpawnAudios());
	}

	private void OnDestroy()
	{
		doRandomize = false;
	}

	private IEnumerator SpawnAudios()
	{
		while (doRandomize)
		{
			yield return new WaitForSeconds(UnityEngine.Random.Range(minDelay, maxDelay));
			if (is3DSound)
			{
				audioManager.SpawnOneShotEffect(baseAudioSource, base.transform);
			}
			else
			{
				audioManager.Play2dEffect(baseAudioSource);
			}
		}
		yield break;
	}

	[SerializeField]
	private float minDelay = 1f;

	[SerializeField]
	private float maxDelay = 2f;

	[SerializeField]
	private bool is3DSound;

	private AudioSource baseAudioSource;

	private AudioManager audioManager;

	private bool doRandomize = true;
}
