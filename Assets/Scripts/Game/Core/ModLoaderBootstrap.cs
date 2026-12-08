using System;
using System.IO;
using RiseAndSwine.ModLoader;
using RiseAndSwine.Saves;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace RiseAndSwine.Core
{
	/// <summary>
	/// Decides the active <see cref="ModSessionKind" /> at
	/// <see cref="RuntimeInitializeLoadType.AfterAssembliesLoaded" /> before any save file opens,
	/// routes <see cref="WPFPrefs.PersistentDataPath" /> to the settled session folder, and clears
	/// <c>loading.marker</c> when the main menu loads.
	/// </summary>
	internal static class ModLoaderBootstrap
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
#if UNITY_EDITOR
			s_initialized = false;
			s_initializing = false;
#endif
			s_loggedPrematureRead = false;
			s_editorRootOverride = null;
		}

#if UNITY_EDITOR
		private static bool s_initialized;
		private static bool s_initializing;
#endif
		private static bool s_loggedPrematureRead;
		private static string s_editorRootOverride;

		internal static string EditorRootOverride
		{
			get
			{
#if UNITY_EDITOR
				if (!s_initialized && !s_initializing && string.IsNullOrEmpty(s_editorRootOverride))
				{
					return ReadEditorRootSessionState();
				}
#endif
				return s_editorRootOverride;
			}
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
		private static void InitializeAtStartup()
		{
			RunStartupSequence(null);
		}

#if UNITY_EDITOR
		internal static void RunStartupWithFaultForTests(Action faultHook)
		{
			RunStartupSequence(faultHook);
		}
#endif

		private static void RunStartupSequence(Action faultHookForTests)
		{
#if UNITY_EDITOR
			s_initializing = true;
			s_initialized = false;
#endif
			s_loggedPrematureRead = false;
			string resolvedRoot = null;
			try
			{
				(ModSessionStartMode startMode, string rootOverride) = ResolveStartupSelection();
				s_editorRootOverride = rootOverride;
				resolvedRoot = WPFPrefs.SaveRoot;
				if (faultHookForTests != null)
				{
					faultHookForTests();
				}
				// The handler is created only once a profile session reaches stage 1; a forced
				// vanilla or automation start does not even build the (cached) factory delegate.
				if (startMode == ModSessionStartMode.AutoFromSaveRoot)
				{
					ModLoaderRuntime.BeginStartup(resolvedRoot, startMode, () => new ModContentStages());
				}
				else
				{
					ModLoaderRuntime.BeginStartup(resolvedRoot, startMode);
				}
			}
			catch (Exception ex)
			{
				string fallbackRoot = resolvedRoot ?? TryResolveFallbackSaveRoot();
				ModLoaderRuntime.AbortStartupAsBlocked(fallbackRoot, ex);
			}
			finally
			{
#if UNITY_EDITOR
				s_initializing = false;
				s_initialized = true;
#endif
			}
		}

		private static string TryResolveFallbackSaveRoot()
		{
			try
			{
#if UNITY_EDITOR
				if (string.IsNullOrEmpty(s_editorRootOverride))
				{
					s_editorRootOverride = ReadEditorRootSessionState();
				}
#endif
				return WPFPrefs.SaveRoot;
			}
			catch
			{
#if UNITY_EDITOR
				return s_editorRootOverride;
#else
				return null;
#endif
			}
		}

		internal static string ResolveSessionSaveDirectory()
		{
			if (ModLoaderRuntime.TryGetSettledSaveDirectory(out string saveDirectory))
			{
				return saveDirectory;
			}
			if (!s_loggedPrematureRead)
			{
				s_loggedPrematureRead = true;
				Debug.LogError("[ModLoader] WPFPrefs.PersistentDataPath was accessed before the session save directory settled; routing reads/writes to profiles/.blocked/.");
			}
			return ModLoaderRuntime.GetPrematureReadFallbackDirectory(WPFPrefs.SaveRoot);
		}

		internal static void NotifyMainMenuReached()
		{
			ModLoaderRuntime.MarkMainMenuReached();
		}

		private static (ModSessionStartMode mode, string rootOverride) ResolveStartupSelection()
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			return (ModSessionStartMode.ForceVanilla, null);
#elif UNITY_EDITOR
			if (SessionState.GetBool(ModEditorAutomationSession.AutomationSessionStateKey, false))
			{
				return (ModSessionStartMode.Automation, null);
			}
			string configuredRoot = ReadEditorRootSessionState();
			if (!string.IsNullOrEmpty(configuredRoot))
			{
				return (ModSessionStartMode.AutoFromSaveRoot, configuredRoot);
			}
			return (ModSessionStartMode.ForceVanilla, null);
#else
			ModSessionStartMode mode = ModSessionCoordinator.DeterminePlayerStartMode(Environment.GetCommandLineArgs());
			return (mode, null);
#endif
		}

#if UNITY_EDITOR
		private static string ReadEditorRootSessionState()
		{
			if (SessionState.GetBool(ModEditorAutomationSession.AutomationSessionStateKey, false))
			{
				return null;
			}
			string configuredRoot = SessionState.GetString(ModEditorAutomationSession.RootSessionStateKey, string.Empty);
			return string.IsNullOrEmpty(configuredRoot) ? null : Path.GetFullPath(configuredRoot);
		}
#endif
	}
}
