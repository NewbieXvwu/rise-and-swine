using UnityEngine;

public class AudioFX : MonoBehaviour
{
	public virtual void Awake()
	{
		if (type == AudioFX.FXType.Preprocess)
		{
			ProcessAudio();
		}
	}

	public virtual void Update()
	{
		if (type == AudioFX.FXType.Continuous)
		{
			ProcessAudio();
		}
	}

	protected virtual void ProcessAudio()
	{
		if (base.GetComponent<AudioSource>() == null)
		{
			return;
		}
	}

	[SerializeField]
	protected FXType type;

	public enum FXType
	{
		Preprocess,
		Continuous
	}
}
