#if UNITY_EDITOR
using UnityEditor;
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
		private const string AutomationSessionStateKey = "RiseAndSwine.ModLoader.Automation";
		private const string PrevAutomationKey = "RiseAndSwine.PlayModeSmoke.PrevAutomation";

		/// <summary>Sets the automation SessionState flag before PlayMode tests boot.</summary>
		public void Setup()
		{
#if UNITY_EDITOR
			if (SessionState.GetInt(PrevAutomationKey, -1) < 0)
			{
				bool previous = SessionState.GetBool(AutomationSessionStateKey, false);
				SessionState.SetInt(PrevAutomationKey, previous ? 1 : 0);
			}
			SessionState.SetBool(AutomationSessionStateKey, true);
#endif
		}

		/// <summary>Restores the automation SessionState flag after PlayMode tests finish.</summary>
		public void Cleanup()
		{
#if UNITY_EDITOR
			int previous = SessionState.GetInt(PrevAutomationKey, -1);
			if (previous < 0)
			{
				return;
			}
			if (previous == 0)
			{
				SessionState.EraseBool(AutomationSessionStateKey);
			}
			else
			{
				SessionState.SetBool(AutomationSessionStateKey, true);
			}
			SessionState.EraseInt(PrevAutomationKey);
#endif
		}
	}
}
