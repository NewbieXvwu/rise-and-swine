using System;
using UnityEngine;

public class GoldenPig : BasePart
{
	public override bool CanBeEnclosed()
	{
		return true;
	}

	public override void Initialize()
	{
		base.rigidbody.linearDamping = 0.5f;
		base.rigidbody.angularDamping = 1f;
		if (!loopingRollingSound)
		{
			loopingRollingSound = Singleton<AudioManager>.Instance.SpawnLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.goldenPigRoll, base.transform).GetComponent<AudioSource>();
		}
		loopingRollingSound.volume = 0f;
		loopingRollingSound.Play();
	}

	private void Update()
	{
		UpdateSoundEffect();
	}

	protected override void UpdateSoundEffect()
	{
		if (!loopingRollingSound)
		{
			return;
		}
		targetVolume = ((!m_isOnGround) ? 0f : (Mathf.Clamp01(base.rigidbody.linearVelocity.magnitude) / 1f));
		loopingRollingSound.volume = Mathf.Lerp(loopingRollingSound.volume, targetVolume, Time.deltaTime * 5f);
	}

	private AudioSource loopingRollingSound;

	private float targetVolume;
}
