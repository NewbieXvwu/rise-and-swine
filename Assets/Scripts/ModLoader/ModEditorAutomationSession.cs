#if UNITY_EDITOR
using System;
using UnityEditor;
#endif

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Holds the Editor <c>SessionState</c> keys that control startup session isolation
	/// and shares save/restore helpers across Editor tools and test setups.
	/// </summary>
	public static class ModEditorAutomationSession
	{
		/// <summary>Editor <c>SessionState</c> boolean key forcing <see cref="ModSessionKind.Automation" />.</summary>
		public const string AutomationSessionStateKey = "RiseAndSwine.ModLoader.Automation";

		/// <summary>Editor <c>SessionState</c> string key overriding the startup save root directory.</summary>
		public const string RootSessionStateKey = "RiseAndSwine.ModLoader.Root";

#if UNITY_EDITOR
		private const string UnsetStringSentinel = "__rs_modloader_session_state_unset__";

		/// <summary>
		/// Marks the current Editor session as <see cref="ModSessionKind.Automation" />, saving any
		/// pre-existing automation flag under <paramref name="previousStateKey" />.
		/// </summary>
		public static void BeginAutomation(string previousStateKey)
		{
			if (SessionState.GetInt(previousStateKey, -1) < 0)
			{
				SessionState.SetInt(previousStateKey, SessionState.GetBool(AutomationSessionStateKey, false) ? 1 : 0);
			}
			SessionState.SetBool(AutomationSessionStateKey, true);
		}

		/// <summary>
		/// Restores <see cref="AutomationSessionStateKey" /> from <paramref name="previousStateKey" />
		/// if saved by <see cref="BeginAutomation" />.
		/// </summary>
		public static void RestoreAutomation(string previousStateKey)
		{
			int previous = SessionState.GetInt(previousStateKey, -1);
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
			SessionState.EraseInt(previousStateKey);
		}

		/// <summary>
		/// Snapshots both <see cref="AutomationSessionStateKey" /> and <see cref="RootSessionStateKey" />
		/// under <paramref name="stateKeyPrefix" /> so tests can temporarily override both and restore them later.
		/// </summary>
		public static void SaveSessionKeys(string stateKeyPrefix)
		{
			if (SessionState.GetInt(stateKeyPrefix + ".Saved", -1) >= 0)
			{
				return;
			}

			bool autoWhenFalse = SessionState.GetBool(AutomationSessionStateKey, false);
			bool autoWhenTrue = SessionState.GetBool(AutomationSessionStateKey, true);
			int autoState = autoWhenFalse != autoWhenTrue ? 0 : (autoWhenFalse ? 2 : 1);
			SessionState.SetInt(stateKeyPrefix + ".Auto", autoState);

			string rootValue = SessionState.GetString(RootSessionStateKey, UnsetStringSentinel);
			if (string.Equals(rootValue, UnsetStringSentinel, System.StringComparison.Ordinal))
			{
				SessionState.SetInt(stateKeyPrefix + ".HasRoot", 0);
			}
			else
			{
				SessionState.SetInt(stateKeyPrefix + ".HasRoot", 1);
				SessionState.SetString(stateKeyPrefix + ".Root", rootValue);
			}
			SessionState.SetInt(stateKeyPrefix + ".Saved", 1);
		}

		/// <summary>
		/// Restores <see cref="AutomationSessionStateKey" /> and <see cref="RootSessionStateKey" />
		/// saved by <see cref="SaveSessionKeys" />.
		/// </summary>
		public static void RestoreSessionKeys(string stateKeyPrefix)
		{
			if (SessionState.GetInt(stateKeyPrefix + ".Saved", -1) < 0)
			{
				return;
			}

			int autoState = SessionState.GetInt(stateKeyPrefix + ".Auto", 0);
			if (autoState == 0)
			{
				SessionState.EraseBool(AutomationSessionStateKey);
			}
			else
			{
				SessionState.SetBool(AutomationSessionStateKey, autoState == 2);
			}

			if (SessionState.GetInt(stateKeyPrefix + ".HasRoot", 0) == 0)
			{
				SessionState.EraseString(RootSessionStateKey);
			}
			else
			{
				SessionState.SetString(RootSessionStateKey, SessionState.GetString(stateKeyPrefix + ".Root", string.Empty));
			}

			SessionState.EraseInt(stateKeyPrefix + ".Saved");
			SessionState.EraseInt(stateKeyPrefix + ".Auto");
			SessionState.EraseInt(stateKeyPrefix + ".HasRoot");
			SessionState.EraseString(stateKeyPrefix + ".Root");
		}
#endif
	}
}
