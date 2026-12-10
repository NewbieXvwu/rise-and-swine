using System;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Construction
{
	/// <summary>The button of a part the player cannot use yet: pressing it plays its lock and star animations.</summary>
	[RequireComponent(typeof(Sprite))]
	[RequireComponent(typeof(BoxCollider))]
	public class UnavailablePartButton : Widget
	{
		private void Start()
		{
			m_lockAnimation = FindPlayback("Lock");
			m_starAnimation = FindPlayback("Star");
			m_starlimitAnimation = FindPlayback("Starlimit");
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

		private AnimationPlayback FindPlayback(string child)
		{
			Transform target = transform.Find(child);
			if (!target)
			{
				Debug.LogError($"UnavailablePartButton is missing the '{child}' child.", this);
				return null;
			}
			AnimationPlayback playback = target.GetComponent<AnimationPlayback>();
			if (!playback)
			{
				Debug.LogError($"UnavailablePartButton's '{child}' child has no AnimationPlayback.", target);
			}
			return playback;
		}

		public Action OnPress;

		private AnimationPlayback m_lockAnimation;

		private AnimationPlayback m_starAnimation;

		private AnimationPlayback m_starlimitAnimation;
	}
}
