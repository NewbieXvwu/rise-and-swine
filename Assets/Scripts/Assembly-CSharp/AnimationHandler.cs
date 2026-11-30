using System;
using RiseAndSwine.Modding;
using UnityEngine;

public class AnimationHandler : MonoBehaviour
{
	private void Update()
	{
	}

	private AnimationState FindAnimation(string name)
	{
		foreach (AnimationState animationState in m_states)
		{
			if (animationState.name == name)
			{
				return animationState;
			}
		}
		return null;
	}

	public void Play(string name)
	{
		if (m_spriteAnimation)
		{
			m_spriteAnimation.onPlay = new SpriteAnimation.OnPlay(OnPlay);
			m_spriteAnimation.Play(name);
		}
		else
		{
			OnPlay(name);
		}
	}

	private static GameObject AnimationObject(AnimationInfo info)
	{
		if (info.playback)
		{
			return info.playback.gameObject;
		}
		return info.animation ? info.animation.gameObject : null;
	}

	private void OnPlay(string name)
	{
		AnimationState animationState = FindAnimation(name);
		if (m_spriteAnimation)
		{
			SpriteAnimation spriteAnimation = m_spriteAnimation;
			spriteAnimation.onPlay = (SpriteAnimation.OnPlay)Delegate.Remove(spriteAnimation.onPlay, new SpriteAnimation.OnPlay(OnPlay));
		}
		if (m_currentState != null)
		{
			foreach (ParticleSystem particleSystem in m_currentState.particleSystems)
			{
				particleSystem.Stop();
			}
			foreach (AnimationInfo animationInfo in m_currentState.animations)
			{
				bool flag = true;
				foreach (AnimationInfo animationInfo2 in animationState.animations)
				{
					if (AnimationObject(animationInfo2) == AnimationObject(animationInfo))
					{
						flag = false;
						break;
					}
				}
				if (flag)
				{
					if (animationInfo.playback)
					{
						animationInfo.playback.Stop();
					}
					else if (animationInfo.animation)
					{
						animationInfo.animation.Stop();
					}
				}
			}
		}
		foreach (ParticleSystem particleSystem2 in animationState.particleSystems)
		{
			particleSystem2.Play();
		}
		foreach (AnimationInfo animationInfo3 in animationState.animations)
		{
			if (animationInfo3.playback)
			{
				animationInfo3.playback.CrossFade(animationInfo3.name, animationInfo3.crossFadeTime);
			}
			else if (animationInfo3.animation)
			{
				animationInfo3.animation.CrossFade(animationInfo3.name, animationInfo3.crossFadeTime);
			}
		}
		m_currentState = animationState;
	}

	[SerializeField]
	private SpriteAnimation m_spriteAnimation;

	[SerializeField]
	private AnimationState[] m_states;

	[SerializeField]
	private TestKey[] m_testKeys;

	private AnimationState m_currentState;

	[Serializable]
	private class AnimationInfo
	{
		public string name = string.Empty;

		public Animation animation;

		public AnimationPlayback playback;

		public float crossFadeTime;
	}

	[Serializable]
	private class AnimationState
	{
		public string name = string.Empty;

		public ParticleSystem[] particleSystems;

		public AnimationInfo[] animations;
	}

	[Serializable]
	private class TestKey
	{
		public string animationName = string.Empty;

		public KeyCode key;
	}
}
