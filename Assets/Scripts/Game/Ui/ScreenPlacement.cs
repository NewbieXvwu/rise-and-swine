using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class ScreenPlacement : MonoBehaviour
	{
		// A screen must be narrower by more than this tolerance to count as narrower.
		private const float AspectRatioTolerance = 0.01f;

		// The safe area may inset this fraction of the screen at most.
		private const float MaximumSafeAreaInsetFraction = 0.25f;

		// The left screen edge, as a fraction of the screen width from its centre.
		private const float LeftEdgeFraction = -0.5f;

		public static bool IsAspectRatioNarrowerThan(float width, float height)
		{
			return (float)Screen.width / (float)Screen.height < width / height - AspectRatioTolerance;
		}

		private void OnEnable()
		{
			PlaceHorizontal();
		}

		private void Update()
		{
			bool screenChanged = Screen.width != lastScreenWidth || Screen.height != lastScreenHeight || ScreenPlacement.SafeArea != lastSafeArea;
			if (screenChanged)
			{
				PlaceHorizontal();
			}
		}

		// Screen.safeArea, read once per frame for all anchors. It excludes the
		// notch / Dynamic Island and rounded corners on phones, and the window
		// controls of a windowed iPad app; on desktops it is the whole window.
		private static Rect SafeArea
		{
			get
			{
				if (ScreenPlacement.s_safeAreaFrame != Time.frameCount)
				{
					ScreenPlacement.s_safeAreaFrame = Time.frameCount;
					ScreenPlacement.s_safeArea = Screen.safeArea;
				}
				return ScreenPlacement.s_safeArea;
			}
		}

		private void PlaceHorizontal()
		{
			bool screenSizeValid = Screen.width > 0 && Screen.height > 0;
			if (screenSizeValid)
			{
				lastScreenWidth = Screen.width;
				lastScreenHeight = Screen.height;
			}
			lastSafeArea = ScreenPlacement.SafeArea;
			// Buttons and counters keep their distance from the safe edge instead
			// of the physical one. Anchors placed off-screen on purpose (slide-in
			// start points, decorations peeking in) stay relative to the real edge.
			float leftInset = 0f;
			float rightInset = 0f;
			if (lastSafeArea.width > 0f && lastScreenWidth > 0)
			{
				float maxInset = MaximumSafeAreaInsetFraction * (float)lastScreenWidth;
				leftInset = Mathf.Clamp(lastSafeArea.xMin, 0f, maxInset);
				rightInset = Mathf.Clamp((float)lastScreenWidth - lastSafeArea.xMax, 0f, maxInset);
			}
			float cameraX = 0f;
			GameObject hudCameraObject = GameObject.FindWithTag("HUDCamera");
			if (hudCameraObject)
			{
				cameraX = hudCameraObject.transform.position.x;
			}
			if (m_anchor == ScreenPlacement.Anchor.Left)
			{
				float cameraWidth = DefaultCameraSize * (float)lastScreenWidth / (float)lastScreenHeight;
				float pixelScale = (float)lastScreenHeight / DefaultScreenHeight;
				float leftEdge = LeftEdgeFraction * (float)lastScreenWidth + ((relativePosition < 0f) ? 0f : leftInset);
				Vector3 newPosition = transform.position;
				newPosition.x = (leftEdge + pixelScale * relativePosition) / (0.5f * (float)lastScreenWidth) * cameraWidth + cameraX;
				transform.position = newPosition;
			}
			else if (m_anchor == ScreenPlacement.Anchor.Right)
			{
				float cameraWidth = DefaultCameraSize * (float)lastScreenWidth / (float)lastScreenHeight;
				float pixelScale = (float)lastScreenHeight / DefaultScreenHeight;
				float rightEdge = 0.5f * (float)lastScreenWidth - ((relativePosition > 0f) ? 0f : rightInset);
				Vector3 newPosition = transform.position;
				newPosition.x = (rightEdge + pixelScale * relativePosition) / (0.5f * (float)lastScreenWidth) * cameraWidth + cameraX;
				transform.position = newPosition;
			}
		}

		private void OnDrawGizmos()
		{
			if (!Application.isPlaying)
			{
				CalculateHorizontal();
			}
		}

		private void CalculateHorizontal()
		{
			if (m_anchor == ScreenPlacement.Anchor.Left)
			{
				relativePosition = transform.position.x / DefaultViewHalfWidth * DefaultScreenHalfWidth + DefaultScreenHalfWidth;
			}
			else if (m_anchor == ScreenPlacement.Anchor.Right)
			{
				relativePosition = transform.position.x / DefaultViewHalfWidth * DefaultScreenHalfWidth - DefaultScreenHalfWidth;
			}
		}

		public Anchor m_anchor;

		public float relativePosition;

		public const float DefaultScreenWidth = 1024f;

		public const float DefaultScreenHeight = 768f;

		public const float DefaultScreenHalfWidth = 512f;

		public const float DefaultScreenHalfHeight = 384f;

		public const float DefaultCameraSize = 10f;

		public const float DefaultViewHalfWidth = 13.333333f;

		private int lastScreenWidth;

		private int lastScreenHeight;

		private Rect lastSafeArea;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			ScreenPlacement.s_safeArea = default;
			ScreenPlacement.s_safeAreaFrame = -1;
		}

		private static Rect s_safeArea;

		private static int s_safeAreaFrame = -1;

		public enum Anchor
		{
			Left,
			Right
		}
	}
}
