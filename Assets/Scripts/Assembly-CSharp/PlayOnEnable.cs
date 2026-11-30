using UnityEngine;

public class PlayOnEnable : MonoBehaviour
{
	private void OnEnable()
	{
		if (GetComponent<Animation>() && !string.IsNullOrEmpty(animName))
		{
			GetComponent<Animation>().Play(animName);
		}
		if (GetComponent<ParticleSystem>())
		{
			GetComponent<ParticleSystem>().Play();
		}
		if (soundEffect2d)
		{
			Singleton<AudioManager>.Instance.Play2dEffect(soundEffect2d);
		}
	}

	public string animName;

	public AudioSource soundEffect2d;
}
