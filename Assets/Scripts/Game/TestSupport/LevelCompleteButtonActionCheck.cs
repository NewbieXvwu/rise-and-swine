#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Checks the level complete screen's buttons, once the screen has shown
	/// its rewards and controls, against what their MethodCallers would have
	/// held (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md,
	/// batch 6). What the screen's prefab stores is the prefab button's
	/// action as Invoke's compiled code dispatches it (--verify checked the
	/// migration that wrote it against the old data). For a button that
	/// LevelComplete changed, it sets that up on a MethodCaller of its own,
	/// replays the SetMethod and SetParameter calls LevelComplete made on the
	/// button under the conditions the old code tested, and
	/// PressActionDispatch requires the live button's action to call the same
	/// method on the same component with the same arguments. Every other
	/// button must call what its prefab counterpart calls, on the screen's
	/// counterpart of its target, or have no action when that has none.
	/// </summary>
	public static class LevelCompleteButtonActionCheck
	{
		// The episodes whose bonus level rewards have their own look.
		private const int HalloweenEpisode = 4;

		private const int GoldenEpisode = 5;

		// An episode with at most this many levels has no cutscene button.
		private const int LevelsWithoutCutsceneButton = 15;

		/// <summary>
		/// Null when every button agrees; otherwise one line per button.
		/// Counts the buttons it compared and those LevelComplete changed.
		/// </summary>
		public static string Check(LevelComplete screen, GameObject prefab, out int checkedButtons, out int changedButtons)
		{
			var replays = new Dictionary<Button, Replay>();
			var problems = new List<string>();
			GameManager manager = Singleton<GameManager>.Instance;

			// ShowRewards: a bonus level's reward (the episode's own), else the
			// race level part's (its coroutine sets the level), else a part's,
			// else the sandbox's.
			if (screen.JokerLevelUnlocked)
			{
				string reward;
				switch (manager.CurrentEpisodeIndex)
				{
					case HalloweenEpisode:
						reward = "BonusLevelUnlockHalloween";
						break;
					case GoldenEpisode:
						reward = "BonusLevelUnlockGolden";
						break;
					default:
						reward = "BonusLevelUnlock";
						break;
				}
				Button button = screen.transform.Find("Rewards").Find(reward).Find("Open").Find("JokerLevelButton").GetComponent<Button>();
				string sceneName = manager.GetCurrentRowJokerLevel().SceneName();
				For(replays, button).Calls.Add(expected => expected.SetMethod(screen.gameObject.GetComponent<LevelComplete>(), nameof(LevelComplete.LoadJokerLevel), sceneName));
			}
			else if (screen.RaceLevelPartUnlocked)
			{
				LevelDefinition raceLevel = screen.RaceLevelNumber;
				if (raceLevel != null)
				{
					// The coroutine finds the reward by name, as here, and after a
					// delay sets the level's number and then the argument in one
					// frame; before it has run, neither is set.
					GameObject rewards = GameObject.Find("Rewards");
					Transform reward = rewards != null ? rewards.transform.Find("UnlockRaceLevelPart") : null;
					Transform number = reward != null ? reward.Find("Open/RaceLevelButton/LevelNumber") : null;
					TextMeshPro label = number != null ? number.GetComponent<TextMeshPro>() : null;
					if (label != null && label.text == raceLevel.Identifier().Substring(2))
					{
						Replay replay = For(replays, reward.Find("Open/RaceLevelButton").GetComponent<Button>());
						replay.StoredMethod = nameof(LevelComplete.LoadRaceLevel);
						replay.Seed = (expected, target, arguments) => expected.SetMethod(target, nameof(LevelComplete.LoadRaceLevel), arguments);
						replay.Calls.Add(expected => expected.SetParameter(raceLevel.Identifier()));
					}
				}
			}
			else if (!screen.PartUnlocked && screen.SandboxUnlocked)
			{
				Button button = screen.transform.Find("Rewards/SandboxUnlock/Open/Sandbox").GetComponent<Button>();
				For(replays, button).Calls.Add(expected => expected.SetMethod(screen.gameObject.GetComponent<LevelComplete>(), nameof(LevelComplete.LoadSandboxLevelSelection)));
			}

			// SetNextLevelButtons: the cutscene button of an episode's last
			// level, or of the level before its mid cutscene.
			if (screen.ControlsPanel != null && manager.HasCutScene() && manager.LevelCount > LevelsWithoutCutsceneButton)
			{
				Transform cutscene = screen.ControlsPanel.transform.Find("ButtonList/CutsceneButton");
				if (cutscene != null && (manager.IsLastLevelInEpisode() || manager.HasMidCutsceneEnabled()))
				{
					Replay replay = For(replays, cutscene.GetComponent<Button>());
					replay.StoredMethod = nameof(LevelComplete.LoadEndingCutscene);
					replay.Seed = (expected, target, arguments) => expected.SetMethod(target, nameof(LevelComplete.LoadEndingCutscene), arguments);
					if (manager.IsLastLevelInEpisode())
					{
						replay.Calls.Add(expected => expected.SetMethod(screen, nameof(LevelComplete.LoadEndingCutscene)));
					}
					else
					{
						replay.Calls.Add(expected => expected.SetMethod(screen, nameof(LevelComplete.LoadMidCutscene)));
					}
				}
			}

			checkedButtons = 0;
			changedButtons = replays.Count;
			foreach (Button button in screen.GetComponentsInChildren<Button>(true))
			{
				string problem;
				if (!string.IsNullOrEmpty(button.MethodToCall.MethodToInvoke))
				{
					problem = "its MethodCaller calls " + button.MethodToCall.MethodToInvoke + "; its action is called only while its MethodCaller is empty";
				}
				else if (button.Action != null && button.Action.gameObject != button.gameObject)
				{
					problem = "its action is on another GameObject";
				}
				else
				{
					PressActionDispatch.Call stored = Stored(screen.transform, prefab.transform, button, out problem);
					if (problem == null)
					{
						problem = replays.TryGetValue(button, out Replay replay) ? Replayed(button, stored, replay) : Unchanged(button, stored);
					}
				}
				checkedButtons++;
				if (problem != null)
				{
					problems.Add(PathOf(button.transform) + ": " + problem);
				}
			}
			foreach (Button button in replays.Keys)
			{
				if (!button.transform.IsChildOf(screen.transform))
				{
					problems.Add(PathOf(button.transform) + ": LevelComplete changed it, but it is not under the level complete screen");
				}
			}
			return problems.Count == 0 ? null : "LevelCompleteButtonActionCheck:\n" + string.Join("\n", problems);
		}

		// A button LevelComplete changed: the old MethodCaller started as the
		// prefab stored it (the replay names the method it expects there, so
		// the replay and the prefab cannot disagree unnoticed), then took the
		// replayed calls.
		private static string Replayed(Button button, PressActionDispatch.Call stored, Replay replay)
		{
			string storedMethod = stored != null ? stored.Method.Name : null;
			if (storedMethod != replay.StoredMethod)
			{
				return "the prefab's button calls " + (storedMethod ?? "nothing") + ", but LevelComplete's calls start from " + (replay.StoredMethod ?? "nothing");
			}
			var expected = new MethodCaller();
			if (stored != null)
			{
				replay.Seed(expected, (Component)stored.Target, stored.Arguments);
			}
			foreach (Action<MethodCaller> call in replay.Calls)
			{
				call(expected);
			}
			return PressActionDispatch.Compare(button.Action, expected);
		}

		// A button LevelComplete left alone calls what the prefab stores.
		private static string Unchanged(Button button, PressActionDispatch.Call stored)
		{
			if (stored == null)
			{
				return button.Action == null ? null : "the prefab's button has no action, but this one has a " + button.Action.GetType().Name;
			}
			if (button.Action == null)
			{
				return "the prefab's button calls " + stored.Method.Name + ", but this one has no action";
			}
			PressActionDispatch.Call call = PressActionDispatch.Resolve(button.Action, out string error);
			if (call == null)
			{
				return button.Action.GetType().Name + ": " + error;
			}
			if (!ReferenceEquals(call.Target, stored.Target))
			{
				return button.Action.GetType().Name + " does not call the screen's counterpart of the prefab's target";
			}
			if (!PressActionDispatch.SameMethod(call.Reached(), stored.Reached()) || !PressActionDispatch.SameArguments(call.Arguments, stored.Arguments))
			{
				return button.Action.GetType().Name + " calls " + call.Method.Name + ", the prefab's button " + stored.Method.Name + " (or with other arguments)";
			}
			return null;
		}

		// The call the prefab's counterpart of the button stores, with its
		// target replaced by the screen's counterpart of the prefab's target;
		// null when the counterpart has no action, or with a problem.
		private static PressActionDispatch.Call Stored(Transform screen, Transform prefab, Button button, out string problem)
		{
			problem = null;
			Transform stored = Counterpart(screen, prefab, button.transform);
			if (stored == null)
			{
				return null;
			}
			Button storedButton = stored.GetComponent<Button>();
			PressAction action = storedButton != null ? storedButton.Action : null;
			if (action == null)
			{
				return null;
			}
			PressActionDispatch.Call call = PressActionDispatch.Resolve(action, out string error);
			if (call == null)
			{
				problem = "the prefab's " + action.GetType().Name + ": " + error;
				return null;
			}
			if (!(call.Target is Component storedTarget) || storedTarget == null)
			{
				problem = "the prefab's " + action.GetType().Name + " has no target";
				return null;
			}
			Transform target = Counterpart(prefab, screen, storedTarget.transform);
			Component liveTarget = target != null ? target.GetComponent(storedTarget.GetType()) : null;
			if (liveTarget == null)
			{
				problem = "the prefab's " + action.GetType().Name + " targets " + storedTarget.GetType().Name + " on " + storedTarget.name + ", which the screen lacks";
				return null;
			}
			call.Target = liveTarget;
			return call;
		}

		// The object at the same place under to as the given one under from:
		// the same child index at every level, with the same names. The
		// screen is a copy of the prefab; code appends what it adds.
		private static Transform Counterpart(Transform from, Transform to, Transform transform)
		{
			var indices = new List<int>();
			for (Transform current = transform; current != from; current = current.parent)
			{
				if (current == null)
				{
					return null;
				}
				indices.Add(current.GetSiblingIndex());
			}
			Transform found = to;
			Transform original = from;
			for (int i = indices.Count - 1; i >= 0; i--)
			{
				original = original.GetChild(indices[i]);
				if (indices[i] >= found.childCount)
				{
					return null;
				}
				found = found.GetChild(indices[i]);
				if (found.name != original.name)
				{
					return null;
				}
			}
			return found;
		}

		private static Replay For(Dictionary<Button, Replay> replays, Button button)
		{
			if (!replays.TryGetValue(button, out Replay replay))
			{
				replay = new Replay();
				replays.Add(button, replay);
			}
			return replay;
		}

		private static string PathOf(Transform transform)
		{
			return transform.parent == null ? transform.name : PathOf(transform.parent) + "/" + transform.name;
		}

		// The calls LevelComplete made on one button. A button whose prefab
		// stores a call names that call's method, and Seed sets it up on the
		// MethodCaller with the stored target and arguments, as the prefab's
		// data did; a button with an empty slot names none.
		private sealed class Replay
		{
			public string StoredMethod;

			public Action<MethodCaller, Component, object[]> Seed;

			public readonly List<Action<MethodCaller>> Calls = new List<Action<MethodCaller>>();
		}
	}
}
#endif
