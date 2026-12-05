using Unity.Jobs.LowLevel.Unsafe;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace RiseAndSwine.Replay
{
	// PhysX runs a step's tasks on Unity's job workers, and in a big scene (a
	// sandbox) the result of a step then depends on how those threads happen
	// to run: the same contacts solved to impulses a few ulps apart
	// (.agents/notes/implemented/bug-fix/2026-12-05-replay-physics-without-job-workers.md).
	// The physics replay and the SimHost run every job on the main thread
	// while they run; the game keeps its workers.
	//
	// The Editor must get its workers back however a run ends. Unity does not
	// dispose a coroutine it stops, so a cancelled test or a forced exit from
	// Play mode skips a run's finally block. The count to restore is kept in
	// SessionState, which outlives a domain reload, and is also restored when
	// Play mode exits and when scripts reload.
	internal static class ReplayJobWorkers
	{
#if UNITY_EDITOR
		private const string SavedKey = "RiseAndSwine.Replay.JobWorkers";
#else
		private static int s_saved = -1;
#endif

		// Keeps the first count it replaces, so a nested call cannot lose it.
		internal static void RunOnMainThread()
		{
			if (Saved < 0)
			{
				Saved = JobsUtility.JobWorkerCount;
			}
			JobsUtility.JobWorkerCount = 0;
		}

		internal static void Restore()
		{
			int saved = Saved;
			if (saved < 0)
			{
				return;
			}
			JobsUtility.JobWorkerCount = saved;
			Saved = -1;
		}

#if UNITY_EDITOR
		private static int Saved
		{
			get => SessionState.GetInt(SavedKey, -1);
			set
			{
				if (value < 0)
				{
					SessionState.EraseInt(SavedKey);
				}
				else
				{
					SessionState.SetInt(SavedKey, value);
				}
			}
		}

		// No run survives a domain reload: the replay and the SimHost start
		// again after it, in the new Play session, and set the count again.
		[InitializeOnLoadMethod]
		private static void RestoreAfterReload()
		{
			Restore();
			EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
			AssemblyReloadEvents.beforeAssemblyReload += Restore;
		}

		internal static void OnPlayModeStateChanged(PlayModeStateChange change)
		{
			if (change == PlayModeStateChange.ExitingPlayMode)
			{
				Restore();
			}
		}
#else
		private static int Saved
		{
			get => s_saved;
			set => s_saved = value;
		}
#endif
	}
}
