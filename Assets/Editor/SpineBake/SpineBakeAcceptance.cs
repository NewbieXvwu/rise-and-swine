using UnityEngine;

/// <summary>
/// The maintainer's acceptance limits for the Spine bake, in one place.
/// Visual limits are measured on a 2560x1600 screen with the UI camera that
/// draws menu assets (HUDCamera, orthographic size 10). At that height one
/// skeleton unit is 1600 / (2 * 10) = 80 screen pixels; the episode tile's
/// EpisodeAnimation is scaled 2.5, so its skeleton units are 200 pixels.
/// Gameplay, input and physics values are exact and are covered by the wheel
/// manifest plus PhysicsReplayTests.Strict.
/// </summary>
public static class SpineBakeAcceptance
{
	public const int ScreenWidth = 2560;

	public const int ScreenHeight = 1600;

	public const float UiCameraOrthographicSize = 10f;

	/// <summary>1600 / (2 * 10).</summary>
	public const float ScreenPixelsPerUnit = ScreenHeight / (2f * UiCameraOrthographicSize);

	/// <summary>The episode tile's EpisodeAnimation local scale.</summary>
	public const float TileScale = 2.5f;

	public const float TilePixelsPerUnit = ScreenPixelsPerUnit * TileScale;

	public const float WheelScale = 1f;

	public const float WheelPixelsPerUnit = ScreenPixelsPerUnit * WheelScale;

	public const float WorstPixelLimit = 0.5f;

	public const float RmsPixelLimit = 0.1f;

	public const float ColorChannelLimit = 1f / 255f;

	public const float StepProbe = 0.00005f;

	public const float EventTimeTolerance = 1e-4f;

	public const int DiscreteFrameRate = 60;

	public const float E6MeanDifferenceLimit = 0.5f;

	public const float E6OverThresholdFractionLimit = 0.005f;
}
