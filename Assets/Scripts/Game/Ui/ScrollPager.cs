using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	// Turns a stream of scroll deltas into discrete "next / previous page" steps.
	//
	// A macOS trackpad swipe produces dozens of small deltas followed by an inertial
	// tail that can last a second or more; feeding those straight into NextPage()
	// flips through several pages at once. The pager therefore
	//  * accumulates deltas until a threshold (tiny for notched wheels, a short
	//    deliberate swipe for trackpads) and fires at most once,
	//  * stays locked for the rest of that gesture: until a new swipe begins
	//    (native bridge), until scrolling pauses, or (without the bridge) until a
	//    cooldown expires,
	//  * never pages on the momentum tail.
	// Both axes count, so two-finger left/right swipes page just like the wheel.
	public sealed class ScrollPager
	{
		private const float DefaultTrackpadThreshold = 2.5f;

		private const float DefaultWheelThreshold = 0.01f;

		private const float DefaultQuietGap = 0.2f;

		private const float DefaultCooldown = 0.85f;

		// No scroll yet, so the first delta always starts a fresh gesture.
		private const float NoScrollTime = -10f;

		// Returns +1 for the next page, -1 for the previous page, 0 otherwise.
		// Scrolling down or swiping towards the left (revealing content on the right)
		// means "next", matching the existing wheel handling (delta < 0 -> NextPage).
		public int Feed(Vector2 delta)
		{
			if (delta == Vector2.zero)
			{
				return 0;
			}
			float unscaledTime = Time.unscaledTime;
			int gestureSerial = TrackpadInput.GestureSerial;
			bool newGesture = TrackpadInput.HasNativeBridge && gestureSerial != m_gestureSerial;
			m_gestureSerial = gestureSerial;
			if (newGesture || unscaledTime - m_lastScrollTime > QuietGap)
			{
				m_locked = false;
				m_accumulated = 0f;
			}
			m_lastScrollTime = unscaledTime;
			bool isPreciseScroll = TrackpadInput.IsPreciseScroll;
			if (m_locked)
			{
				bool nativePreciseScroll = TrackpadInput.HasNativeBridge && isPreciseScroll;
				if (nativePreciseScroll || TrackpadInput.IsMomentum || unscaledTime - m_lockTime < Cooldown)
				{
					return 0;
				}
				m_locked = false;
				m_accumulated = 0f;
			}
			if (TrackpadInput.IsMomentum)
			{
				return 0;
			}
			float axisDelta = (Mathf.Abs(delta.x) <= Mathf.Abs(delta.y)) ? delta.y : delta.x;
			if (m_accumulated != 0f && Mathf.Sign(axisDelta) != Mathf.Sign(m_accumulated))
			{
				m_accumulated = 0f;
			}
			m_accumulated += axisDelta;
			float threshold = (!isPreciseScroll) ? WheelThreshold : TrackpadThreshold;
			if (Mathf.Abs(m_accumulated) < threshold)
			{
				return 0;
			}
			int pageStep = (m_accumulated >= 0f) ? -1 : 1;
			m_accumulated = 0f;
			m_locked = true;
			m_lockTime = unscaledTime;
			return pageStep;
		}

		public void Reset()
		{
			m_accumulated = 0f;
			m_locked = false;
		}

		// Lines of travel a trackpad swipe needs before it counts (~25 points).
		public float TrackpadThreshold = DefaultTrackpadThreshold;

		// Any notch of a classic wheel is intentional.
		public float WheelThreshold = DefaultWheelThreshold;

		// A pause this long ends the current gesture.
		public float QuietGap = DefaultQuietGap;

		// Minimum time between two steps while scrolling continues without pause.
		public float Cooldown = DefaultCooldown;

		private float m_accumulated;

		private bool m_locked;

		private float m_lockTime;

		private float m_lastScrollTime = NoScrollTime;

		private int m_gestureSerial;
	}
}
