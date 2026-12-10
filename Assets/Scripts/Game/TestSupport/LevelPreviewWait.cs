#if UNITY_EDITOR
using RiseAndSwine.Core;
using RiseAndSwine.Levels;

namespace RiseAndSwine.TestSupport
{
	/// <summary>Ends the wait at the start of a level's camera preview.</summary>
	// Every level opens in LevelManager.GameState.Preview: the camera holds on
	// the preview's first point until PreviewTime passes the level's
	// m_previewWaitTime or the player taps, then the preview pans
	// (PreviewMoving) and the build screen opens. The Play mode drivers only
	// wait for the build screen, so each level they loaded spent that wait idle
	// (two seconds on 1-1 and one on R-1; the level data sets it). Pushing
	// PreviewTime past the wait makes the next LevelManager.Update take the same
	// transition the wait running out does; entering PreviewMoving puts PreviewTime back to
	// 0 and the pan still plays at its own speed. Call it each frame while
	// waiting for a level's build screen; outside the Preview state it does
	// nothing. PlayModeSmokeTestSupport does not call it, so the wait running
	// out by itself stays covered.
	public static class LevelPreviewWait
	{
		public static void End()
		{
			LevelManager manager = WPFMonoBehaviour.levelManager;
			if (manager != null && manager.gameState == LevelManager.GameState.Preview)
			{
				manager.PreviewTime = float.PositiveInfinity;
			}
		}
	}
}
#endif
