using UnityEngine;

public class PlayOnEnable : MonoBehaviour
{
	private void OnEnable()
	{
		if (base.GetComponent<Animation>() && !string.IsNullOrEmpty(animName))
		{
			base.GetComponent<Animation>().Play(animName);
		}
		if (base.GetComponent<ParticleSystem>())
		{
			base.GetComponent<ParticleSystem>().Play();
		}
		if (soundEffect2d)
		{
			Singleton<AudioManager>.Instance.Play2dEffect(soundEffect2d);
		}
	}

	public string animName;

	public AudioSource soundEffect2d;
}
