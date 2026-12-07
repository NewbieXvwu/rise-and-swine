using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	// Two-finger trackpad swipe that behaves like dragging with the mouse: paged
	// content follows the fingers while they move, and when they lift (the start
	// of the inertial "momentum" phase, or a short pause without the native
	// bridge) the owner decides whether to settle on the next / previous page.
	// Notched mouse wheels are not handled here; they keep stepping one page per
	// notch through ScrollPager.
	//
	// It only acts where a mouse drag would act: not on touch devices and not
	// while a dialog has grabbed the pointer.
	public sealed class TrackpadSwipe
	{
		public bool Active { get; private set; }

		// Screen pixels travelled in the current / last swipe (+ = content moved
		// right, i.e. towards the previous page).
		public float Distance { get; private set; }

		// Pixels per second when the fingers lifted.
		public float Velocity { get; private set; }

		// Returns the horizontal content offset in screen pixels for this frame.
		// `ended` is true on the frame the swipe finished.
		public float Update(out bool ended)
		{
			ended = false;
			if (Singleton<InputManager>.Instance.UsesTouchInput || GuiManager.PointerGrabbed || DesktopSettingsPanel.IsOpen)
			{
				if (Active)
				{
					Active = false;
					ended = true;
					Velocity = 0f;
				}
				return 0f;
			}
			Vector2 scrollDelta = TrackpadInput.ScrollDelta;
			float unscaledTime = Time.unscaledTime;
			bool swiping = scrollDelta != Vector2.zero && TrackpadInput.IsPreciseScroll && !TrackpadInput.IsMomentum && !TrackpadInput.ZoomModifierHeld;
			if (swiping)
			{
				// Horizontal swipes are the natural gesture for these screens, but a
				// vertical two-finger scroll pages too, like the wheel does.
				float lines = (Mathf.Abs(scrollDelta.x) >= Mathf.Abs(scrollDelta.y)) ? scrollDelta.x : scrollDelta.y;
				float pixelDelta = TrackpadInput.LinesToPixels(lines);
				if (!Active)
				{
					Active = true;
					Distance = 0f;
					m_velocity = 0f;
				}
				Distance += pixelDelta;
				const float minVelocitySampleSeconds = 0.001f;
				const float velocitySampleWeight = 0.5f;
				float frameSeconds = Mathf.Max(Time.unscaledDeltaTime, minVelocitySampleSeconds);
				m_velocity = Mathf.Lerp(m_velocity, pixelDelta / frameSeconds, velocitySampleWeight);
				m_lastTime = unscaledTime;
				return pixelDelta;
			}
			const float swipeIdleTimeoutSeconds = 0.12f;
			if (Active && (TrackpadInput.IsMomentum || unscaledTime - m_lastTime > swipeIdleTimeoutSeconds))
			{
				Active = false;
				ended = true;
				Velocity = m_velocity;
			}
			return 0f;
		}

		// Page change for a finished swipe: +1 next, -1 previous, 0 stay. Mirrors
		// the mouse-drag rule (1/16 of the screen width) and also accepts a quick
		// flick in the same direction.
		public int PageStep()
		{
			const float swipeDistanceDivisor = 16f;
			const float flickScreenWidthsPerSecond = 1.2f;
			float distanceThreshold = (float)Screen.width / swipeDistanceDivisor;
			float flickVelocity = (float)Screen.width * flickScreenWidthsPerSecond;
			if (Distance < -distanceThreshold || (Distance < 0f && Velocity < -flickVelocity))
			{
				return 1;
			}
			if (Distance > distanceThreshold || (Distance > 0f && Velocity > flickVelocity))
			{
				return -1;
			}
			return 0;
		}

		private float m_velocity;

		private float m_lastTime;
	}
}
