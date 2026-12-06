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
		internal const string AutomationSessionStateKey = "RiseAndSwine.ModLoader.Automation";
		internal const string RootSessionStateKey = "RiseAndSwine.ModLoader.Root";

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
#if UNITY_EDITOR
			s_initializing = true;
			s_initialized = false;
#endif
			s_loggedPrematureRead = false;
			try
			{
				(ModSessionStartMode startMode, string rootOverride) = ResolveStartupSelection();
				s_editorRootOverride = rootOverride;
				ModLoaderRuntime.BeginStartup(WPFPrefs.SaveRoot, startMode);
#if UNITY_EDITOR
				s_initialized = true;
#endif
			}
			finally
			{
#if UNITY_EDITOR
				s_initializing = false;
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
			if (SessionState.GetBool(AutomationSessionStateKey, false))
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
			if (SessionState.GetBool(AutomationSessionStateKey, false))
			{
				return null;
			}
			string configuredRoot = SessionState.GetString(RootSessionStateKey, string.Empty);
			return string.IsNullOrEmpty(configuredRoot) ? null : Path.GetFullPath(configuredRoot);
		}
#endif
	}
}
