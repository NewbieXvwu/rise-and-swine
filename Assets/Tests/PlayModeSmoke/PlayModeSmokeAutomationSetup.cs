#if UNITY_EDITOR
using RiseAndSwine.ModLoader;
#endif
using UnityEngine.TestTools;

namespace RiseAndSwine.PlayModeSmokeTests
{
	/// <summary>
	/// Marks the PlayMode smoke test session as <c>ModSessionKind.Automation</c>
	/// before domain startup so tests never read user <c>active.json</c> or write Editor
	/// <c>PlayerPrefs</c> (<c>hatch_install_id</c>).
	/// </summary>
	public sealed class PlayModeSmokeAutomationSetup : IPrebuildSetup, IPostBuildCleanup
	{
		private const string PrevAutomationKey = "RiseAndSwine.PlayModeSmoke.PrevAutomation";

		/// <summary>Sets the automation SessionState flag before PlayMode tests boot.</summary>
		public void Setup()
		{
#if UNITY_EDITOR
			ModEditorAutomationSession.BeginAutomation(PrevAutomationKey);
#endif
		}

		/// <summary>Restores the automation SessionState flag after PlayMode tests finish.</summary>
		public void Cleanup()
		{
#if UNITY_EDITOR
			ModEditorAutomationSession.RestoreAutomation(PrevAutomationKey);
#endif
		}
	}
}
