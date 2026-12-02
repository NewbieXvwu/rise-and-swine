using System;
using RiseAndSwine.Modding;
using UnityEngine;

[RequireComponent(typeof(Sprite))]
[RequireComponent(typeof(BoxCollider))]
public class UnavailablePartButton : Widget
{
	private void Start()
	{
		m_lockAnimation = transform.Find("Lock").GetComponent<AnimationPlayback>();
		m_starAnimation = transform.Find("Star").GetComponent<AnimationPlayback>();
		m_starlimitAnimation = transform.Find("Starlimit").GetComponent<AnimationPlayback>();
	}

	protected override void OnInput(InputEvent input)
	{
		if (input.type == InputEvent.EventType.Press)
		{
			if (m_lockAnimation != null && !m_lockAnimation.IsPlaying)
			{
				m_lockAnimation.Play();
			}
			if (m_starAnimation != null && !m_starAnimation.IsPlaying)
			{
				m_starAnimation.Play();
			}
			if (m_starlimitAnimation != null && !m_starlimitAnimation.IsPlaying)
			{
				m_starlimitAnimation.Play();
			}
		}
		if (input.type == InputEvent.EventType.Release && OnPress != null)
		{
			OnPress();
		}
	}

	public Action OnPress;

	private AnimationPlayback m_lockAnimation;

	private AnimationPlayback m_starAnimation;

	private AnimationPlayback m_starlimitAnimation;
}
