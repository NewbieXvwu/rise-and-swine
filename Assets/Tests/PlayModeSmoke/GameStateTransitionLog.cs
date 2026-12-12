using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>
	/// The game state transitions a PlayMode smoke or sample test sees,
	/// compared with Assets/Tests/Samples/Expected/GameStateTransitions.txt:
	/// a transition the list does not have is new behaviour, and the test
	/// fails. The smoke test's run is scripted, so its whole sequence of
	/// requests is compared too (GameStateSequence.txt), which catches a
	/// transition made once more or once less. The recorder is the
	/// Editor-only RiseAndSwine.TestSupport.GameStateRecorder; see
	/// .agents/notes/proposed/architecture/2026-12-11-levelmanager-transition-table.md.
	/// </summary>
	// Each test writes what it saw to Library/Samples/GameStates/<test>.txt
	// and the union of those files to Library/Samples/GameStateTransitions.txt,
	// with the list's header, so after a full run that file is the list to
	// check in. GameStateRunStart empties the folder when a run starts, so the
	// union is what this run saw. The test arms the recorder; the driver opens
	// and closes its window (GameStateRecorder.Open and Close), so a test sees
	// neither the previous test's teardown nor the frames after its script.
	// Nothing here refuses or logs anything at run time.
	public static class GameStateTransitionLog
	{
		public const string TransitionsName = "GameStateTransitions.txt";
		public const string SequenceName = "GameStateSequence.txt";

		private const string TransitionsHeader =
			"# Game state transitions the PlayMode smoke and sample tests saw, one per line:\n"
			+ "# mode, source state, requested state, stored state (GameStateTransitionLog).\n"
			+ "# A test that sees a transition not listed here fails: add it once the new\n"
			+ "# behaviour is meant, and say in the pull request which test made it.\n"
			+ "# python3 -I tools/check.py checks that every line is within the static upper\n"
			+ "# bound of docs/architecture/game-states.md.\n";

		private const string SequenceHeader =
			"# Every LevelManager.SetGameState request PlayModeSmokeTests.MainMenuToLevelCompleteAndSave\n"
			+ "# makes from the main menu to the press of the results screen's continue button, in order:\n"
			+ "# mode, source state, requested state, stored state (GameStateTransitionLog).\n"
			+ "# \"tool\" marks a request from tooling.\n";

		private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;

		// The recorder is #if UNITY_EDITOR, so this would throw in a test player build; PlayMode tests run only in the Editor today.
		private static readonly Type s_recorder = Type.GetType("RiseAndSwine.TestSupport.GameStateRecorder, Assembly-CSharp", true);
		private static readonly MethodInfo s_begin = s_recorder.GetMethod("Begin", PublicStatic);
		private static readonly MethodInfo s_end = s_recorder.GetMethod("End", PublicStatic);
		private static readonly PropertyInfo s_rows = s_recorder.GetProperty("Rows", PublicStatic);
		private static readonly PropertyInfo s_failure = s_recorder.GetProperty("Failure", PublicStatic);
		private static readonly PropertyInfo s_opened = s_recorder.GetProperty("Opened", PublicStatic);
		private static readonly PropertyInfo s_closed = s_recorder.GetProperty("Closed", PublicStatic);
		private static readonly FieldInfo s_toolPrefix = s_recorder.GetField("ToolPrefix", PublicStatic);

		private static string Library => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "Samples"));

		private static string Seen => Path.Combine(Library, "GameStates");

		private static string Expected => Path.Combine(Application.dataPath, "Tests", "Samples", "Expected");

		/// <summary>Forgets what earlier runs saw; GameStateRunStart calls it once per run.</summary>
		public static void StartRun()
		{
			if (Directory.Exists(Seen))
			{
				Directory.Delete(Seen, true);
			}
		}

		/// <summary>Arms the recorder, from nothing; the driver opens its window.</summary>
		public static void Begin()
		{
			Require();
			s_begin.Invoke(null, null);
		}

		/// <summary>Stops recording; safe to call more than once.</summary>
		public static void Stop()
		{
			s_end?.Invoke(null, null);
		}

		/// <summary>
		/// Stops recording, writes what the test saw to Library/Samples, and
		/// returns what differs from the checked-in list (and, with
		/// pinSequence, the checked-in sequence), or null.
		/// </summary>
		public static string Finish(string test, bool pinSequence)
		{
			Require();
			Stop();
			string failure = (string)s_failure.GetValue(null);
			if (!string.IsNullOrEmpty(failure))
			{
				return failure;
			}
			if (!(bool)s_opened.GetValue(null) || !(bool)s_closed.GetValue(null))
			{
				return test + ": the driver did not " + ((bool)s_opened.GetValue(null) ? "close" : "open")
					+ " the game state recording window (GameStateRecorder.Open after its first scene, Close at the end of its script)";
			}
			string[] rows = (string[])s_rows.GetValue(null);
			string toolPrefix = (string)s_toolPrefix.GetValue(null);

			string seen = Seen;
			Directory.CreateDirectory(seen);
			File.WriteAllText(Path.Combine(seen, test + ".txt"), string.Concat(rows.Select(row => row + "\n")));
			List<string> union = Directory.GetFiles(seen, "*.txt")
				.SelectMany(File.ReadAllLines)
				.Where(row => row.Length > 0 && !row.StartsWith(toolPrefix, StringComparison.Ordinal))
				.Distinct().OrderBy(row => row, StringComparer.Ordinal).ToList();
			string recordedList = Path.Combine(Library, TransitionsName);
			File.WriteAllText(recordedList, TransitionsHeader + string.Concat(union.Select(row => row + "\n")));
			string recordedSequence = Path.Combine(Library, SequenceName);
			if (pinSequence)
			{
				File.WriteAllText(recordedSequence, SequenceHeader + string.Concat(rows.Select(row => row + "\n")));
			}

			var problems = new List<string>();
			List<string> listed = Lines(Path.Combine(Expected, TransitionsName));
			if (listed == null)
			{
				problems.Add(Missing(TransitionsName));
			}
			else if (listed.Count == 0)
			{
				problems.Add(Unseeded(TransitionsName, recordedList));
			}
			else
			{
				var known = new HashSet<string>(listed, StringComparer.Ordinal);
				List<string> added = rows.Where(row => !row.StartsWith(toolPrefix, StringComparison.Ordinal) && !known.Contains(row))
					.Distinct().ToList();
				if (added.Count > 0)
				{
					problems.Add(test + " made game state transitions " + TransitionsName + " does not list (mode, source, requested, stored): "
						+ string.Join("; ", added) + ". If the new behaviour is meant, add them from " + recordedList);
				}
			}
			if (pinSequence)
			{
				List<string> sequence = Lines(Path.Combine(Expected, SequenceName));
				if (sequence == null)
				{
					problems.Add(Missing(SequenceName));
				}
				else if (sequence.Count == 0)
				{
					problems.Add(Unseeded(SequenceName, recordedSequence));
				}
				else if (!sequence.SequenceEqual(rows))
				{
					int at = 0;
					while (at < sequence.Count && at < rows.Length && sequence[at] == rows[at])
					{
						at++;
					}
					problems.Add(test + " made a different sequence of game state requests than " + SequenceName + ": request " + (at + 1)
						+ " is \"" + (at < rows.Length ? rows[at] : "none") + "\", listed \"" + (at < sequence.Count ? sequence[at] : "none")
						+ "\"; see " + recordedSequence);
				}
			}
			return problems.Count == 0 ? null : string.Join("\n", problems);
		}

		private static void Require()
		{
			if (s_begin == null || s_end == null || s_rows == null || s_failure == null || s_opened == null || s_closed == null || s_toolPrefix == null)
			{
				throw new InvalidOperationException("GameStateRecorder.Begin, End, Rows, Failure, Opened, Closed or ToolPrefix was not found");
			}
		}

		// The rows of a checked-in file, without its comments and blank lines;
		// null when it is missing.
		private static List<string> Lines(string path)
		{
			return File.Exists(path)
				? File.ReadAllLines(path).Where(line => line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal)).ToList()
				: null;
		}

		private static string Missing(string name)
		{
			return "Assets/Tests/Samples/Expected/" + name + " is missing; it is checked in, with its header even before it is seeded.";
		}

		private static string Unseeded(string name, string recorded)
		{
			return "Assets/Tests/Samples/Expected/" + name + " lists nothing yet. After a full PlayMode run of RiseAndSwine.PlayModeSmokeTests, check in "
				+ recorded + " as it.";
		}
	}
}
