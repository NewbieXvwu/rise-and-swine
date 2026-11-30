using UnityEngine;

public class ScreenPlacement : MonoBehaviour
{
	public static bool IsAspectRatioNarrowerThan(float width, float height)
	{
		return (float)Screen.width / (float)Screen.height < width / height - 0.01f;
	}

	private void OnEnable()
	{
		this.PlaceHorizontal();
	}

	private void Update()
	{
		bool flag = Screen.width != this.lastScreenWidth || Screen.height != this.lastScreenHeight || ScreenPlacement.SafeArea != this.lastSafeArea;
		if (flag)
		{
			this.PlaceHorizontal();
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
		bool flag = Screen.width > 0 && Screen.height > 0;
		if (flag)
		{
			this.lastScreenWidth = Screen.width;
			this.lastScreenHeight = Screen.height;
		}
		this.lastSafeArea = ScreenPlacement.SafeArea;
		// Buttons and counters keep their distance from the safe edge instead
		// of the physical one. Anchors placed off-screen on purpose (slide-in
		// start points, decorations peeking in) stay relative to the real edge.
		float leftInset = 0f;
		float rightInset = 0f;
		if (this.lastSafeArea.width > 0f && this.lastScreenWidth > 0)
		{
			float maxInset = 0.25f * (float)this.lastScreenWidth;
			leftInset = Mathf.Clamp(this.lastSafeArea.xMin, 0f, maxInset);
			rightInset = Mathf.Clamp((float)this.lastScreenWidth - this.lastSafeArea.xMax, 0f, maxInset);
		}
		float num = 0f;
		GameObject gameObject = GameObject.FindWithTag("HUDCamera");
		if (gameObject)
		{
			num = gameObject.transform.position.x;
		}
		if (this.m_anchor == ScreenPlacement.Anchor.Left)
		{
			float num2 = 10f * (float)this.lastScreenWidth / (float)this.lastScreenHeight;
			float num3 = (float)this.lastScreenHeight / 768f;
			float edge = -0.5f * (float)this.lastScreenWidth + ((this.relativePosition < 0f) ? 0f : leftInset);
			Vector3 position = base.transform.position;
			position.x = (edge + num3 * this.relativePosition) / (0.5f * (float)this.lastScreenWidth) * num2 + num;
			base.transform.position = position;
		}
		else if (this.m_anchor == ScreenPlacement.Anchor.Right)
		{
			float num4 = 10f * (float)this.lastScreenWidth / (float)this.lastScreenHeight;
			float num5 = (float)this.lastScreenHeight / 768f;
			float edge2 = 0.5f * (float)this.lastScreenWidth - ((this.relativePosition > 0f) ? 0f : rightInset);
			Vector3 position2 = base.transform.position;
			position2.x = (edge2 + num5 * this.relativePosition) / (0.5f * (float)this.lastScreenWidth) * num4 + num;
			base.transform.position = position2;
		}
	}

	private void OnDrawGizmos()
	{
		if (!Application.isPlaying)
		{
			this.CalculateHorizontal();
		}
	}

	private void CalculateHorizontal()
	{
		if (this.m_anchor == ScreenPlacement.Anchor.Left)
		{
			this.relativePosition = base.transform.position.x / 13.333333f * 512f + 512f;
		}
		else if (this.m_anchor == ScreenPlacement.Anchor.Right)
		{
			this.relativePosition = base.transform.position.x / 13.333333f * 512f - 512f;
		}
	}

	public Anchor m_anchor;

	// SandboxStarCounterCompleted.anim names this field, but InGameFlightMenu,
	// the only object that plays it, has no ScreenPlacement on the animated
	// children, so the curve has never applied (see AnimationNameTests).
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

	private static Rect s_safeArea;

	private static int s_safeAreaFrame = -1;

	public enum Anchor
	{
		Left,
		Right
	}
}
