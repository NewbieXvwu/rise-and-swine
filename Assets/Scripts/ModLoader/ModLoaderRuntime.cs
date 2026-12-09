using System;
using System.IO;
using UnityEngine;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Holds the active read-only mod session state (<see cref="Session" />) decided at startup
	/// before any save file opens, and tracks save-directory settlement and main-menu arrival.
	/// </summary>
	public static class ModLoaderRuntime
	{
		private static ModSessionInfo s_session = CreateDefaultVanillaSession(null);
		private static bool s_saveDirectorySettled;
		private static string s_settledSaveDirectory;
		private static string s_pendingSaveRoot;
		private static bool s_mainMenuReached;

		/// <summary>
		/// Read-only snapshot of the current session kind and published mod IDs.
		/// </summary>
		public static ModSessionInfo Session => s_session;

		/// <summary>
		/// True once the session save directory has been settled (or committed after stage 1).
		/// </summary>
		internal static bool IsSaveDirectorySettled => s_saveDirectorySettled;

		internal static void BeginStartup(
			string saveRoot,
			ModSessionStartMode mode,
			IModSessionStageHandler stageHandler = null,
			IModLog log = null)
		{
			BeginStartup(saveRoot, mode, stageHandler, log, null);
		}

		/// <summary>
		/// Starts the session, creating the stage handler with <paramref name="stageHandlerFactory" />
		/// only when a mod profile session reaches stage 1.
		/// </summary>
		internal static void BeginStartup(
			string saveRoot,
			ModSessionStartMode mode,
			Func<IModSessionStageHandler> stageHandlerFactory)
		{
			BeginStartup(saveRoot, mode, null, null, null, stageHandlerFactory);
		}

		internal static void BeginStartup(
			string saveRoot,
			ModSessionStartMode mode,
			IModSessionStageHandler stageHandler,
			IModLog log,
			Action beforeSessionStartForTests,
			Func<IModSessionStageHandler> stageHandlerFactory = null)
		{
			s_pendingSaveRoot = saveRoot;
			s_saveDirectorySettled = false;
			s_settledSaveDirectory = null;
			s_mainMenuReached = false;

			try
			{
				beforeSessionStartForTests?.Invoke();
				s_session = ModSessionCoordinator.StartSession(
					saveRoot,
					mode,
					stageHandler,
					log,
					onSaveDirectorySettled: directory =>
					{
						s_settledSaveDirectory = directory;
						s_saveDirectorySettled = true;
					},
					stageHandlerFactory: stageHandlerFactory);
			}
			catch (Exception ex)
			{
				AbortStartupAsBlocked(saveRoot, ex, log);
			}
		}

		internal static void AbortStartupAsBlocked(string saveRoot, Exception exception, IModLog log = null)
		{
			string effectiveRoot = !string.IsNullOrEmpty(saveRoot) ? saveRoot : s_pendingSaveRoot;
			string message = "Mod loader startup failed with "
				+ (exception != null ? exception.GetType().Name + ": " + exception.Message : "an unexpected error")
				+ ".";
			if (!string.IsNullOrEmpty(effectiveRoot))
			{
				message += " Delete '" + ModProfileStore.GetActiveProfilePath(effectiveRoot) + "' to return to vanilla.";
			}

			try
			{
				(log ?? UnityModLog.Default).LogError(null, message);
			}
			catch
			{
			}

			string blockedDirectory = ResolveLastResortBlockedDirectory(effectiveRoot);
			try
			{
				if (!string.IsNullOrEmpty(effectiveRoot) && ModProfileStore.PrepareBlockedDirectory(
					effectiveRoot,
					clearExistingContents: false,
					out string preparedBlocked,
					out _,
					out _))
				{
					blockedDirectory = preparedBlocked;
				}
			}
			catch
			{
			}

			s_pendingSaveRoot = effectiveRoot;
			s_settledSaveDirectory = blockedDirectory;
			s_saveDirectorySettled = true;
			s_mainMenuReached = false;
			s_session = new ModSessionInfo(
				ModSessionKind.Blocked,
				effectiveRoot,
				blockedDirectory,
				null,
				null,
				null,
				Array.Empty<string>(),
				null,
				false,
				ModSessionBlockReason.StartupFailed,
				message,
				Array.Empty<string>());
		}

		internal static string ResolveLastResortBlockedDirectory(string saveRoot)
		{
			if (!string.IsNullOrEmpty(saveRoot))
			{
				try
				{
					return ModProfileStore.GetBlockedDirectory(saveRoot);
				}
				catch
				{
				}
			}
			return Path.Combine(Path.GetTempPath(), "rs-modloader-blocked");
		}

		internal static bool TryGetSettledSaveDirectory(out string saveDirectory)
		{
			if (s_saveDirectorySettled && !string.IsNullOrEmpty(s_settledSaveDirectory))
			{
				saveDirectory = s_settledSaveDirectory;
				return true;
			}
			saveDirectory = null;
			return false;
		}

		internal static string GetPrematureReadFallbackDirectory(string saveRoot)
		{
			string effectiveRoot = !string.IsNullOrEmpty(s_pendingSaveRoot) ? s_pendingSaveRoot : saveRoot;
			if (!ModProfileStore.PrepareBlockedDirectory(
				effectiveRoot,
				clearExistingContents: false,
				out string blockedDirectory,
				out _,
				out string error))
			{
				Debug.LogError("[ModLoader] " + error);
			}
			return blockedDirectory;
		}

		internal static void MarkMainMenuReached()
		{
			if (s_mainMenuReached)
			{
				return;
			}
			s_mainMenuReached = true;
			if (!s_session.IsProfile || string.IsNullOrEmpty(s_session.SaveDirectory))
			{
				return;
			}
			if (!ModProfileStore.TryClearCrashMarker(s_session.SaveDirectory, out string error))
			{
				Debug.LogError("[ModLoader] " + error);
			}
		}

		internal static IDisposable OverrideSessionForTests(
			ModSessionInfo session,
			bool saveDirectorySettled,
			string pendingSaveRoot = null)
		{
			ModSessionInfo previousSession = s_session;
			bool previousSettled = s_saveDirectorySettled;
			string previousDirectory = s_settledSaveDirectory;
			string previousPendingRoot = s_pendingSaveRoot;
			bool previousMainMenu = s_mainMenuReached;

			s_session = session ?? CreateDefaultVanillaSession(pendingSaveRoot);
			s_saveDirectorySettled = saveDirectorySettled;
			s_settledSaveDirectory = saveDirectorySettled ? s_session.SaveDirectory : null;
			s_pendingSaveRoot = pendingSaveRoot ?? s_session.SaveRoot;
			s_mainMenuReached = false;

			return new SessionOverrideScope(
				previousSession,
				previousSettled,
				previousDirectory,
				previousPendingRoot,
				previousMainMenu);
		}

		private static ModSessionInfo CreateDefaultVanillaSession(string saveRoot)
		{
			return new ModSessionInfo(
				ModSessionKind.Vanilla,
				saveRoot,
				saveRoot,
				null,
				null,
				null,
				Array.Empty<string>(),
				null,
				false,
				ModSessionBlockReason.None,
				null,
				Array.Empty<string>());
		}

		private sealed class SessionOverrideScope : IDisposable
		{
			private readonly ModSessionInfo m_previousSession;
			private readonly bool m_previousSettled;
			private readonly string m_previousDirectory;
			private readonly string m_previousPendingRoot;
			private readonly bool m_previousMainMenu;
			private bool m_disposed;

			public SessionOverrideScope(
				ModSessionInfo previousSession,
				bool previousSettled,
				string previousDirectory,
				string previousPendingRoot,
				bool previousMainMenu)
			{
				m_previousSession = previousSession;
				m_previousSettled = previousSettled;
				m_previousDirectory = previousDirectory;
				m_previousPendingRoot = previousPendingRoot;
				m_previousMainMenu = previousMainMenu;
			}

			public void Dispose()
			{
				if (m_disposed)
				{
					return;
				}
				m_disposed = true;
				s_session = m_previousSession;
				s_saveDirectorySettled = m_previousSettled;
				s_settledSaveDirectory = m_previousDirectory;
				s_pendingSaveRoot = m_previousPendingRoot;
				s_mainMenuReached = m_previousMainMenu;
			}
		}
	}
}
