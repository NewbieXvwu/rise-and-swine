using UnityEngine;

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
		bool flag = TrackpadInput.HasNativeBridge && gestureSerial != this.m_gestureSerial;
		this.m_gestureSerial = gestureSerial;
		if (flag || unscaledTime - this.m_lastScrollTime > this.QuietGap)
		{
			this.m_locked = false;
			this.m_accumulated = 0f;
		}
		this.m_lastScrollTime = unscaledTime;
		bool isPreciseScroll = TrackpadInput.IsPreciseScroll;
		if (this.m_locked)
		{
			bool flag2 = TrackpadInput.HasNativeBridge && isPreciseScroll;
			if (flag2 || TrackpadInput.IsMomentum || unscaledTime - this.m_lockTime < this.Cooldown)
			{
				return 0;
			}
			this.m_locked = false;
			this.m_accumulated = 0f;
		}
		if (TrackpadInput.IsMomentum)
		{
			return 0;
		}
		float num = (Mathf.Abs(delta.x) <= Mathf.Abs(delta.y)) ? delta.y : delta.x;
		if (this.m_accumulated != 0f && Mathf.Sign(num) != Mathf.Sign(this.m_accumulated))
		{
			this.m_accumulated = 0f;
		}
		this.m_accumulated += num;
		float num2 = (!isPreciseScroll) ? this.WheelThreshold : this.TrackpadThreshold;
		if (Mathf.Abs(this.m_accumulated) < num2)
		{
			return 0;
		}
		int result = (this.m_accumulated >= 0f) ? -1 : 1;
		this.m_accumulated = 0f;
		this.m_locked = true;
		this.m_lockTime = unscaledTime;
		return result;
	}

	public void Reset()
	{
		this.m_accumulated = 0f;
		this.m_locked = false;
	}

	// Lines of travel a trackpad swipe needs before it counts (~25 points).
	public float TrackpadThreshold = 2.5f;

	// Any notch of a classic wheel is intentional.
	public float WheelThreshold = 0.01f;

	// A pause this long ends the current gesture.
	public float QuietGap = 0.2f;

	// Minimum time between two steps while scrolling continues without pause.
	public float Cooldown = 0.85f;

	private float m_accumulated;

	private bool m_locked;

	private float m_lockTime;

	private float m_lastScrollTime = -10f;

	private int m_gestureSerial;
}
