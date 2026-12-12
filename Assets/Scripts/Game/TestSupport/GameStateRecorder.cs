#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using RiseAndSwine.Levels;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Records every LevelManager.SetGameState request inside a test's
	/// recording window: the mode, the source state, the requested state and
	/// the stored state, in the order LevelManager stores them
	/// (LevelManager.StateStored). The PlayMode smoke and sample tests compare
	/// what it saw with the checked-in list of transitions seen before
	/// (GameStateTransitionLog in the test assembly, which arms it through
	/// reflection).
	/// </summary>
	// The test arms the recorder (Begin) and reads it (Rows); the driver opens
	// the window once its first scene has replaced whatever the previous test
	// left (Open), and closes it at the end of its script (Close). Without the
	// window, the previous test's LevelManager, destroyed by the driver's first
	// LoadScene, would record its OnDestroy request in this test, and the
	// next level a driver leaves loading would record as many requests as the
	// frames before the test reads the rows allow.
	//
	// A row is "Mode Source Requested Stored"; a request from a tooling file
	// (s_toolingFiles: the Editor test drivers, the replay harness, the
	// screenshot tool) gets a "tool " prefix, because play never makes it. The
	// recorder only reads, and it never throws into SetGameState: an exception
	// there would skip the GameStateChanged that follows.
	public static class GameStateRecorder
	{
		public const string ToolPrefix = "tool ";

		// ECMA-335 III.1.2.1: an opcode is one byte, or this byte and another.
		private const byte TwoByteOpCodePrefix = 0xFE;
		private const int BitsPerByte = 8;

		// The source files whose SetGameState requests are tooling, by path from
		// the project folder (a folder ends with '/'). tools/namecheck
		// (GameStateTable) reads this list from this file and lists the same
		// files' requests apart, so the recorder and check 28 cannot disagree
		// about which request is play.
		private static readonly string[] s_toolingFiles =
		{
			"Assets/Scripts/Game/TestSupport/",
			"Assets/Scripts/Game/Replay/",
			"Assets/Scripts/Game/Core/PhysicsReplay.cs",
			"Assets/Scripts/Desktop/ScreenshotCapture.cs",
		};

		private static readonly List<string> s_rows = new List<string>();
		private static readonly Dictionary<MethodBase, bool> s_callsSetGameState = new Dictionary<MethodBase, bool>();
		private static readonly Action<GameMode, LevelManager.GameState, LevelManager.GameState, LevelManager.GameState> s_record = Record;
		private static Dictionary<short, OpCode> s_opCodes;
		private static string s_projectFolder;
		private static bool s_armed;
		private static bool s_open;

		// Without a domain reload, put back what the type initializer set.
		[UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_rows.Clear();
			s_armed = false;
			s_open = false;
			Opened = false;
			Closed = false;
			Failure = null;
		}

		/// <summary>The first problem the recorder had, if any.</summary>
		public static string Failure { get; private set; }

		/// <summary>Whether the driver opened the window since Begin.</summary>
		public static bool Opened { get; private set; }

		/// <summary>Whether the driver closed the window since Begin.</summary>
		public static bool Closed { get; private set; }

		/// <summary>The rows recorded in the window, in order.</summary>
		public static string[] Rows => s_rows.ToArray();

		/// <summary>The test arms the recorder; nothing is recorded until the driver opens the window.</summary>
		public static void Begin()
		{
			End();
			s_rows.Clear();
			Opened = false;
			Closed = false;
			Failure = null;
			LevelManager.StateStored += s_record;
			s_armed = true;
		}

		/// <summary>
		/// The driver opens the window once its first scene is loaded; nothing
		/// when no test armed the recorder.
		/// </summary>
		public static void Open()
		{
			if (s_armed && !Opened)
			{
				s_open = true;
				Opened = true;
			}
		}

		/// <summary>The driver closes the window at the end of its script; safe to call more than once.</summary>
		public static void Close()
		{
			if (s_open)
			{
				s_open = false;
				Closed = true;
			}
		}

		/// <summary>The test disarms the recorder; the rows stay until the next Begin.</summary>
		public static void End()
		{
			if (s_armed)
			{
				LevelManager.StateStored -= s_record;
				s_armed = false;
				s_open = false;
			}
		}

		private static void Record(GameMode mode, LevelManager.GameState source, LevelManager.GameState requested, LevelManager.GameState stored)
		{
			if (!s_open)
			{
				return;
			}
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

		// The frame that called SetGameState: the first one past this class,
		// the event's delegate and SetGameState itself (none when the JIT
		// inlined SetGameState into its caller).
		private static StackFrame Caller()
		{
			StackFrame[] frames = new StackTrace(true).GetFrames();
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
				return frame;
			}
			return null;
		}

		// A request is tooling when the source file of its caller is one of
		// s_toolingFiles: the same rule, from the same list, as GameStateTable.
		// The file comes from the frame's debug information, so a lambda or
		// iterator counts as the file that wrote it. Mono's JIT may inline a
		// small method into its caller, and then the stack names the caller's
		// caller. In a tooling file that could hide a game method that requests
		// a state (a game transition recorded as tooling), so a tooling frame
		// whose own body does not call SetGameState is a failure, never a guess.
		// A game frame stays game: what it could hide is a tool's request, which
		// then shows as a game row in the list and in check 28. What this cannot
		// see is a tooling method that calls SetGameState itself and also an
		// inlined game method that does.
		private static bool IsTooling(StackFrame caller)
		{
			MethodBase method = caller?.GetMethod();
			if (method == null)
			{
				Failure ??= "GameStateRecorder: the stack does not show what called LevelManager.SetGameState";
				return false;
			}
			string where = method.DeclaringType + "." + method.Name;
			string file = ProjectPath(caller.GetFileName());
			if (file == null)
			{
				Failure ??= "GameStateRecorder: no source file in the project for " + where + " (" + caller.GetFileName()
					+ "), which called LevelManager.SetGameState";
				return false;
			}
			foreach (string tooling in s_toolingFiles)
			{
				if (tooling.EndsWith("/", StringComparison.Ordinal) ? file.StartsWith(tooling, StringComparison.Ordinal) : file == tooling)
				{
					if (!CallsSetGameState(method))
					{
						Failure ??= "GameStateRecorder: the stack names the tooling method " + where + " as the caller of LevelManager.SetGameState,"
							+ " but it does not call it (the JIT inlined what did, or it calls it through a delegate), so a game request could be hidden as tooling";
						return false;
					}
					return true;
				}
			}
			return false;
		}

		// A debug information path as a path from the project folder with '/',
		// or null when it is outside the project.
		private static string ProjectPath(string file)
		{
			if (string.IsNullOrEmpty(file))
			{
				return null;
			}
			file = file.Replace('\\', '/');
			if (!System.IO.Path.IsPathRooted(file))
			{
				return file.StartsWith("./", StringComparison.Ordinal) ? file.Substring(2) : file;
			}
			s_projectFolder ??= System.IO.Path.GetFullPath(System.IO.Path.Combine(UnityEngine.Application.dataPath, "..")).Replace('\\', '/').TrimEnd('/') + "/";
			return file.StartsWith(s_projectFolder, StringComparison.Ordinal) ? file.Substring(s_projectFolder.Length) : null;
		}

		// Whether the method's IL has a call of LevelManager.SetGameState,
		// decoded instruction by instruction.
		private static bool CallsSetGameState(MethodBase method)
		{
			if (s_callsSetGameState.TryGetValue(method, out bool calls))
			{
				return calls;
			}
			byte[] il = method.GetMethodBody()?.GetILAsByteArray() ?? Array.Empty<byte>();
			Type[] typeArguments = method.DeclaringType != null && method.DeclaringType.IsGenericType ? method.DeclaringType.GetGenericArguments() : null;
			Type[] methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
			int at = 0;
			while (at < il.Length)
			{
				short value = il[at] == TwoByteOpCodePrefix && at + 1 < il.Length ? (short)(TwoByteOpCodePrefix << BitsPerByte | il[at + 1]) : il[at];
				if (!OpCodeTable().TryGetValue(value, out OpCode code))
				{
					break;
				}
				at += code.Size;
				if ((code == OpCodes.Call || code == OpCodes.Callvirt) && at + sizeof(int) <= il.Length)
				{
					int token = BitConverter.ToInt32(il, at);
					MethodBase target;
					try
					{
						target = method.Module.ResolveMethod(token, typeArguments, methodArguments);
					}
					catch (ArgumentException)
					{
						target = null;
					}
					if (target != null && target.DeclaringType == typeof(LevelManager) && target.Name == nameof(LevelManager.SetGameState))
					{
						calls = true;
						break;
					}
				}
				at += Operand(code, il, at);
			}
			s_callsSetGameState[method] = calls;
			return calls;
		}

		private static int Operand(OpCode code, byte[] il, int at)
		{
			switch (code.OperandType)
			{
				case OperandType.InlineNone:
					return 0;
				case OperandType.ShortInlineBrTarget:
				case OperandType.ShortInlineI:
				case OperandType.ShortInlineVar:
					return 1;
				case OperandType.InlineVar:
					return 2;
				case OperandType.InlineI8:
				case OperandType.InlineR:
					return sizeof(long);
				case OperandType.InlineSwitch:
					// A count, then that many branch offsets.
					return at + sizeof(int) <= il.Length ? sizeof(int) * (1 + BitConverter.ToInt32(il, at)) : il.Length;
				default:
					// A metadata token, a 32-bit number or branch offset, or a float32.
					return sizeof(int);
			}
		}

		private static Dictionary<short, OpCode> OpCodeTable()
		{
			if (s_opCodes == null)
			{
				s_opCodes = new Dictionary<short, OpCode>();
				foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
				{
					if (field.GetValue(null) is OpCode code)
					{
						s_opCodes[code.Value] = code;
					}
				}
			}
			return s_opCodes;
		}
	}
}
#endif
