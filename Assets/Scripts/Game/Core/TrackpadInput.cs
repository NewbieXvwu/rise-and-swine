using System;
using System.Runtime.InteropServices;
using RiseAndSwine.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RiseAndSwine.Core
{
	// Per-frame scroll / pinch state for desktop pointing devices.
	//
	// On the macOS IL2CPP player the data comes from the native NSEvent monitor in
	// Assets/Plugins/macOS/RSTrackpad.mm, which adds what the Input System does
	// not expose: pinch magnification, trackpad-vs-wheel detection and the inertial
	// "momentum" phase of a two-finger swipe. Everywhere else (editor, Windows,
	// Linux, Mono builds) it falls back to the Input System's mouse scroll.
	//
	// Units are "lines" (one wheel notch ~= 1). Signs follow Cocoa and Unity's legacy
	// input: +y means "scroll up" (reveal content above), +x means "scroll left"
	// (reveal content on the left). With natural scrolling enabled the OS has
	// already flipped the values, so honouring the sign honours the user's setting.
	public static class TrackpadInput
	{
		// Slots of the float buffer RS_Trackpad_Poll fills; the layout is
		// documented next to RS_Trackpad_Poll in RSTrackpad.mm.
		private const int ScrollXSlot = 0;

		private const int ScrollYSlot = 1;

		private const int PreciseSlot = 2;

		private const int MomentumSlot = 3;

		private const int GestureSerialSlot = 4;

		private const int PinchSlot = 5;

		private const int BackingScaleSlot = 6;

		private const int MonitorInstalledSlot = 7;

		// One wheel line in the original "Mouse ScrollWheel" axis units.
		public const float LineToWheelAxis = 0.1f;

		// Converts pinch magnification (a full spread of the fingers is ~1.0) into
		// "Mouse ScrollWheel" axis units, so pinching feels like a fast wheel.
		public const float PinchToWheelAxis = 0.8f;

		// The panel and other overlays set this to stop scroll reaching the game.
		public static bool Suppressed { get; set; }

		public static bool HasNativeBridge
		{
			get
			{
				TrackpadInput.Refresh();
				return TrackpadInput.s_nativeActive;
			}
		}

		public static Vector2 ScrollDelta
		{
			get
			{
				TrackpadInput.Refresh();
				return (!TrackpadInput.Suppressed) ? TrackpadInput.s_scroll : Vector2.zero;
			}
		}

		// This frame's scroll even while Suppressed, for the overlays that suppress
		// it (the settings screen and the debug menu scroll their own lists).
		public static Vector2 RawScrollDelta
		{
			get
			{
				TrackpadInput.Refresh();
				return TrackpadInput.s_scroll;
			}
		}

		// True when the scroll in this frame came from a trackpad / Magic Mouse
		// (continuous deltas) rather than a notched wheel.
		public static bool IsPreciseScroll
		{
			get
			{
				TrackpadInput.Refresh();
				return TrackpadInput.s_precise;
			}
		}

		// True while the scroll is the inertial tail after the fingers left the pad.
		public static bool IsMomentum
		{
			get
			{
				TrackpadInput.Refresh();
				return TrackpadInput.s_momentum;
			}
		}

		// Changes whenever a new two-finger scroll gesture begins (native bridge only).
		public static int GestureSerial
		{
			get
			{
				TrackpadInput.Refresh();
				return TrackpadInput.s_gestureSerial;
			}
		}

		// Pinch magnification in this frame, + when the fingers spread (zoom in).
		public static float PinchDelta
		{
			get
			{
				TrackpadInput.Refresh();
				return (!TrackpadInput.Suppressed) ? TrackpadInput.s_pinch : 0f;
			}
		}

		// Backing scale factor of the game window reported by AppKit, 0 if unknown.
		public static float BackingScale
		{
			get
			{
				TrackpadInput.Refresh();
				return TrackpadInput.s_backingScale;
			}
		}

		// Cmd / Option (and Ctrl, which is what Windows and Linux users expect) turn
		// a trackpad scroll into a zoom.
		public static bool ZoomModifierHeld
		{
			get
			{
				var keyboard = Keyboard.current;
				return keyboard != null && (keyboard.leftCommandKey.isPressed || keyboard.rightCommandKey.isPressed || keyboard.altKey.isPressed || keyboard.ctrlKey.isPressed);
			}
		}

		// Zoom intent in "Mouse ScrollWheel" axis units (+ = zoom in): every notched
		// wheel scroll, trackpad scrolls only while a zoom modifier is held, plus pinch.
		public static float ZoomAxis
		{
			get
			{
				Vector2 scrollDelta = TrackpadInput.ScrollDelta;
				float zoomAxis = 0f;
				if (scrollDelta.y != 0f && (!TrackpadInput.IsPreciseScroll || TrackpadInput.ZoomModifierHeld))
				{
					zoomAxis += scrollDelta.y * LineToWheelAxis;
				}
				return zoomAxis + TrackpadInput.PinchDelta * PinchToWheelAxis;
			}
		}

		// Pan intent in lines: trackpad scrolls without a zoom modifier.
		public static Vector2 PanLines
		{
			get
			{
				Vector2 scrollDelta = TrackpadInput.ScrollDelta;
				if (scrollDelta == Vector2.zero || !TrackpadInput.IsPreciseScroll || TrackpadInput.ZoomModifierHeld)
				{
					return Vector2.zero;
				}
				return scrollDelta;
			}
		}

		// A scrollable list under the pointer calls this when it consumed the scroll,
		// so the in-game camera does not also react to it.
		public static void ClaimScroll()
		{
			TrackpadInput.s_claimFrame = Time.frameCount;
		}

		public static bool ScrollClaimedRecently
		{
			get
			{
				return Time.frameCount - TrackpadInput.s_claimFrame <= 1;
			}
		}

		// Converts a scroll in lines into screen pixels (one line ~= 10 points).
		public static float LinesToPixels(float lines)
		{
			const float pointsPerScrollLine = 10f;
			return lines * pointsPerScrollLine * DisplayMetrics.PixelsPerPoint;
		}

		private static void Refresh()
		{
			int frameCount = Time.frameCount;
			if (frameCount == TrackpadInput.s_frame)
			{
				return;
			}
			TrackpadInput.s_frame = frameCount;
			if (TrackpadInput.PollNative())
			{
				return;
			}
			Vector2 mouseScrollDelta = InputManager.MouseScroll;
			TrackpadInput.s_scroll = mouseScrollDelta;
			TrackpadInput.s_pinch = 0f;
			TrackpadInput.s_momentum = false;
			if (mouseScrollDelta != Vector2.zero)
			{
				// Notched wheels report whole lines on a single axis; trackpads report
				// fractional values and horizontal motion. Keep the verdict for a short
				// while so a gesture does not flip modes when a value happens to be whole.
				const float wholeScrollLineTolerance = 0.001f;
				bool preciseScroll = mouseScrollDelta.x != 0f || Mathf.Abs(mouseScrollDelta.y - Mathf.Round(mouseScrollDelta.y)) > wholeScrollLineTolerance;
				float unscaledTime = Time.unscaledTime;
				if (preciseScroll)
				{
					const float preciseScrollHoldSeconds = 0.5f;
					TrackpadInput.s_preciseUntil = unscaledTime + preciseScrollHoldSeconds;
				}
				TrackpadInput.s_precise = preciseScroll || unscaledTime < TrackpadInput.s_preciseUntil;
			}
		}

		private static bool PollNative()
		{
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR && ENABLE_IL2CPP
			if (TrackpadInput.s_nativeFailed)
			{
				return false;
			}
			try
			{
				TrackpadInput.RS_Trackpad_Poll(TrackpadInput.s_buffer);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("Trackpad bridge unavailable, falling back to Unity input: " + ex.Message);
				TrackpadInput.s_nativeFailed = true;
				TrackpadInput.s_nativeActive = false;
				return false;
			}
			if (TrackpadInput.s_buffer[MonitorInstalledSlot] < 0.5f)
			{
				TrackpadInput.s_nativeFailed = true;
				TrackpadInput.s_nativeActive = false;
				return false;
			}
			TrackpadInput.s_nativeActive = true;
			TrackpadInput.s_scroll = new Vector2(TrackpadInput.s_buffer[ScrollXSlot], TrackpadInput.s_buffer[ScrollYSlot]);
			if (TrackpadInput.s_scroll != Vector2.zero)
			{
				TrackpadInput.s_precise = TrackpadInput.s_buffer[PreciseSlot] > 0.5f;
			}
			TrackpadInput.s_momentum = TrackpadInput.s_buffer[MomentumSlot] > 0.5f;
			TrackpadInput.s_gestureSerial = (int)TrackpadInput.s_buffer[GestureSerialSlot];
			TrackpadInput.s_pinch = TrackpadInput.s_buffer[PinchSlot];
			TrackpadInput.s_backingScale = TrackpadInput.s_buffer[BackingScaleSlot];
			return true;
#else
			return false;
#endif
		}

#if UNITY_STANDALONE_OSX && !UNITY_EDITOR && ENABLE_IL2CPP
		[DllImport("__Internal")]
		private static extern void RS_Trackpad_Poll([Out] float[] data);

		private static readonly float[] s_buffer = new float[8];

		private static bool s_nativeFailed;
#endif

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			TrackpadInput.Suppressed = false;
			TrackpadInput.s_frame = -1;
			TrackpadInput.s_claimFrame = UnclaimedFrame;
			TrackpadInput.s_scroll = default;
			TrackpadInput.s_precise = false;
			TrackpadInput.s_preciseUntil = 0f;
			TrackpadInput.s_momentum = false;
			TrackpadInput.s_gestureSerial = 0;
			TrackpadInput.s_pinch = 0f;
			TrackpadInput.s_backingScale = 0f;
			TrackpadInput.s_nativeActive = false;
		}

		private static int s_frame = -1;

		// Far enough before the first frame that no scroll counts as claimed.
		private const int UnclaimedFrame = -10;

		private static int s_claimFrame = UnclaimedFrame;

		private static Vector2 s_scroll;

		private static bool s_precise;

		private static float s_preciseUntil;

		private static bool s_momentum;

		private static int s_gestureSerial;

		private static float s_pinch;

		private static float s_backingScale;

		private static bool s_nativeActive;
	}
}
