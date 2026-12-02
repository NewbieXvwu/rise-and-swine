using System.Collections;
using RiseAndSwine.Modding;
using UnityEngine;

public class ButtonAnimation : MonoBehaviour
{
	public bool PlayWholeAnimation
	{
		get
		{
			return playWholeAnimation;
		}
		set
		{
			playWholeAnimation = value;
		}
	}

	public string ActivateAnimationName
	{
		get
		{
			return activateAnimationName;
		}
		set
		{
			activateAnimationName = value;
		}
	}

	private void OnEnable()
	{
		mouseOver = false;
		transform.localScale = Vector3.one;
		ResetAnimation();
	}

	private void Awake()
	{
		cachedButton = GetComponent<Button>();
		m_playback = GetComponent<AnimationPlayback>();
		m_legacyAnimation = m_playback ? null : GetComponent<Animation>();
		if (cachedButton != null)
		{
			cachedButton.SetInputDelegate(new Button.InputDelegate(InputHandler));
			hasDelegateSet = true;
		}
	}

	private void OnDestroy()
	{
		RemoveInputListener();
	}

	public void RemoveInputListener()
	{
		if (cachedButton != null && hasDelegateSet)
		{
			cachedButton.RemoveInputDelegate(new Button.InputDelegate(InputHandler));
			hasDelegateSet = false;
		}
	}

	public void ResetAnimation()
	{
		if (m_playback)
		{
			PlaybackState state = m_playback[activateAnimationName];
			if (state != null)
			{
				state.Weight = 1f;
				state.Enabled = true;
				state.Time = 0f;
				m_playback.Sample();
				StopAnimation();
			}
			return;
		}
		if (m_legacyAnimation == null)
		{
			return;
		}
		AnimationState animationState = m_legacyAnimation[activateAnimationName];
		if (animationState != null)
		{
			animationState.enabled = true;
			animationState.time = 0f;
			m_legacyAnimation.Sample();
			StopAnimation();
		}
	}

	public void PlayAnimation(string animationName)
	{
		if (m_playback)
		{
			m_playback.Play(animationName);
		}
		else if (m_legacyAnimation)
		{
			m_legacyAnimation.Play(animationName);
		}
	}

	public void StopAnimation()
	{
		if (m_playback)
		{
			m_playback.Stop();
		}
		else if (m_legacyAnimation)
		{
			m_legacyAnimation.Stop();
		}
	}

	private float GetAnimationClipLength(string clipName)
	{
		AnimationClip clip = m_playback ? m_playback.GetClip(clipName) : m_legacyAnimation ? m_legacyAnimation.GetClip(clipName) : null;
		return clip ? clip.length : 0f;
	}

	private void InputHandler(InputEvent input)
	{
		if (input.type == InputEvent.EventType.Press)
		{
			if (!string.IsNullOrEmpty(activateAnimationName))
			{
				mouseOver = true;
				PlayAnimation(activateAnimationName);
				float animationClipLength = GetAnimationClipLength(activateAnimationName);
				StartCoroutine(DelayScaling(animationClipLength));
			}
		}
		else if (input.type == InputEvent.EventType.Release || input.type == InputEvent.EventType.MouseLeave)
		{
			mouseOver = false;
		}
	}

	private IEnumerator DelayScaling(float delay)
	{
		if (playWholeAnimation)
		{
			yield return new WaitForSeconds(delay * 1.05f);
		}
		while (mouseOver)
		{
			yield return null;
		}
		if (!playWholeAnimation)
		{
			StopAnimation();
		}
		transform.localScale = Vector3.one;
		yield break;
	}

	[SerializeField]
	private bool playWholeAnimation = true;

	[SerializeField]
	private string activateAnimationName = string.Empty;

	private Button cachedButton;

	private AnimationPlayback m_playback;

	private Animation m_legacyAnimation;

	private bool mouseOver;

	private bool hasDelegateSet;
}
