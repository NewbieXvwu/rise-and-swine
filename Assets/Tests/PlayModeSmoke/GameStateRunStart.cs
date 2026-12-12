using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>
	/// Forgets the game state transitions earlier runs saw, once before a run
	/// of any test that records them.
	/// </summary>
	// The test runner calls a prebuild setup once per run, whichever of the
	// tests that name it the run selects: the per-test files an earlier run
	// left in Library/Samples/GameStates must not join this run's union
	// (GameStateTransitionLog). A test class takes only one prebuild setup,
	// so the sample tests that have none name this one, and the smoke and
	// auto-build tests get the same from PlayModeSmokeAutomationSetup. A
	// [SetUpFixture] would have to sit outside any namespace to cover
	// PlayModeSmokeTests too.
	public sealed class GameStateRunStart : IPrebuildSetup
	{
		/// <summary>Empties Library/Samples/GameStates.</summary>
		public void Setup()
		{
			GameStateTransitionLog.StartRun();
		}
	}
}
