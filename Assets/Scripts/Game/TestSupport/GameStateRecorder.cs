#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using RiseAndSwine.Core;
using RiseAndSwine.Desktop;
using RiseAndSwine.Levels;
using RiseAndSwine.Replay;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Records every LevelManager.SetGameState request while it is begun:
	/// the mode, the source state, the requested state and the stored state,
	/// in the order LevelManager stores them (LevelManager.StateStored). The
	/// PlayMode smoke and sample tests compare what it saw with the checked-in
	/// list of transitions seen before (GameStateTransitionLog in the test
	/// assembly, which starts it through reflection).
	/// </summary>
	// A row is "Mode Source Requested Stored"; a request from tooling (the
	// Editor test drivers, the replay harness, the screenshot tool: the files
	// GameStateTable in tools/namecheck lists as tooling) gets a "tool "
	// prefix, because play never makes it. The recorder only reads, and it
	// never throws into SetGameState: an exception there would skip the
	// GameStateChanged that follows.
	public static class GameStateRecorder
	{
		public const string ToolPrefix = "tool ";

		private static readonly List<string> s_rows = new List<string>();
		private static readonly Action<GameMode, LevelManager.GameState, LevelManager.GameState, LevelManager.GameState> s_record = Record;
		private static bool s_recording;

		// Without a domain reload, put back what the type initializer set.
		[UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_rows.Clear();
			s_recording = false;
			Failure = null;
		}

		/// <summary>The first problem the recorder had, if any.</summary>
		public static string Failure { get; private set; }

		/// <summary>The rows recorded since Begin, in order.</summary>
		public static string[] Rows => s_rows.ToArray();

		public static void Begin()
		{
			End();
			s_rows.Clear();
			Failure = null;
			LevelManager.StateStored += s_record;
			s_recording = true;
		}

		public static void End()
		{
			if (s_recording)
			{
				LevelManager.StateStored -= s_record;
				s_recording = false;
			}
		}

		private static void Record(GameMode mode, LevelManager.GameState source, LevelManager.GameState requested, LevelManager.GameState stored)
		{
			try
			{
				string row = mode.GetType().Name + " " + source + " " + requested + " " + stored;
				s_rows.Add(IsTooling(Caller()) ? ToolPrefix + row : row);
			}
			catch (Exception exception)
			{
				Failure ??= "GameStateRecorder: " + exception;
			}
		}

		// The method that called SetGameState: the first frame past this
		// class, the event's delegate and SetGameState itself.
		private static Type Caller()
		{
			StackFrame[] frames = new StackTrace(false).GetFrames();
			if (frames == null)
			{
				return null;
			}
			foreach (StackFrame frame in frames)
			{
				MethodBase method = frame.GetMethod();
				Type type = method?.DeclaringType;
				if (type == null || type == typeof(GameStateRecorder) || typeof(Delegate).IsAssignableFrom(type)
					|| (type == typeof(LevelManager) && method.Name == nameof(LevelManager.SetGameState)))
				{
					continue;
				}
				return type;
			}
			return null;
		}

		// The same files GameStateTable (tools/namecheck) counts as tooling:
		// Assets/Scripts/Game/TestSupport/, Assets/Scripts/Game/Replay/,
		// PhysicsReplay and ScreenshotCapture, by their namespaces and types.
		// Lambdas and iterators are nested in the type that wrote them. A
		// caller outside the game's assembly is tooling too; one the stack
		// does not show is a failure.
		private static bool IsTooling(Type caller)
		{
			if (caller == null)
			{
				Failure ??= "GameStateRecorder: the stack does not show what called LevelManager.SetGameState";
				return false;
			}
			if (caller.Assembly != typeof(LevelManager).Assembly)
			{
				return true;
			}
			Type outer = caller;
			while (outer.DeclaringType != null)
			{
				outer = outer.DeclaringType;
			}
			return outer.Namespace == typeof(GameStateRecorder).Namespace
				|| outer.Namespace == typeof(SimAttempt).Namespace
				|| outer == typeof(PhysicsReplay)
				|| outer == typeof(ScreenshotCapture);
		}
	}
}
#endif
