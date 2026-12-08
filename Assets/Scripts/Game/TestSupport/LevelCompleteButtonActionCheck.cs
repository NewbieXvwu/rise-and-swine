#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Checks the level complete screen's buttons, once the screen has shown
	/// its rewards and controls, against what their MethodCallers would have
	/// held (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md,
	/// batch 6). For every button under the screen it starts from what the
	/// screen's prefab stores, the prefab button's action as Invoke's compiled
	/// code dispatches it (the migration that wrote it is checked against the
	/// old data by --verify), replays on a MethodCaller of its own the
	/// SetMethod and SetParameter calls that LevelComplete made on that button,
	/// under the conditions the old code tested, and PressActionDispatch
	/// requires the live button's action to call the same method on the same
	/// component with the same arguments. A button that has no action in the
	/// prefab and that LevelComplete left alone must have none.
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
			var replays = new Dictionary<Button, List<Action<MethodCaller>>>();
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
				string sceneName = manager.GetCurrentRowJokerLevel().sceneName;
				For(replays, button).Add(expected => expected.SetMethod(screen.gameObject.GetComponent<LevelComplete>(), nameof(LevelComplete.LoadJokerLevel), sceneName));
			}
			else if (screen.RaceLevelPartUnlocked)
			{
				RaceLevels.LevelUnlockablePartsData raceLevel = screen.RaceLevelNumber;
				if (raceLevel != null)
				{
					// The coroutine finds the reward by name, as here, and after a
					// delay sets the level's number and then the argument in one
					// frame; before it has run, neither is set.
					GameObject rewards = GameObject.Find("Rewards");
					Transform reward = rewards != null ? rewards.transform.Find("UnlockRaceLevelPart") : null;
					Transform number = reward != null ? reward.Find("Open/RaceLevelButton/LevelNumber") : null;
					TextMeshPro label = number != null ? number.GetComponent<TextMeshPro>() : null;
					if (label != null && label.text == raceLevel.m_levelNumber)
					{
						Button button = reward.Find("Open/RaceLevelButton").GetComponent<Button>();
						For(replays, button).Add(expected => expected.SetParameter(raceLevel.m_identifier));
					}
				}
			}
			else if (!screen.PartUnlocked && screen.SandboxUnlocked)
			{
				Button button = screen.transform.Find("Rewards/SandboxUnlock/Open/Sandbox").GetComponent<Button>();
				For(replays, button).Add(expected => expected.SetMethod(screen.gameObject.GetComponent<LevelComplete>(), nameof(LevelComplete.LoadSandboxLevelSelection)));
			}

			// SetNextLevelButtons: the cutscene button of an episode's last
			// level, or of the level before its mid cutscene.
			if (screen.ControlsPanel != null && manager.HasCutScene() && manager.LevelCount > LevelsWithoutCutsceneButton)
			{
				Transform cutscene = screen.ControlsPanel.transform.Find("ButtonList/CutsceneButton");
				if (cutscene != null)
				{
					Button button = cutscene.GetComponent<Button>();
					if (manager.IsLastLevelInEpisode())
					{
						For(replays, button).Add(expected => expected.SetMethod(screen, nameof(LevelComplete.LoadEndingCutscene)));
					}
					else if (manager.HasMidCutsceneEnabled())
					{
						For(replays, button).Add(expected => expected.SetMethod(screen, nameof(LevelComplete.LoadMidCutscene)));
					}
				}
			}

			checkedButtons = 0;
			changedButtons = replays.Count;
			foreach (Button button in screen.GetComponentsInChildren<Button>(true))
			{
				string problem = null;
				MethodCaller expected = new MethodCaller();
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
					problem = Stored(screen.transform, prefab.transform, button, expected);
				}
				if (problem == null && replays.TryGetValue(button, out List<Action<MethodCaller>> calls))
				{
					foreach (Action<MethodCaller> call in calls)
					{
						call(expected);
					}
				}
				if (problem == null)
				{
					problem = PressActionDispatch.Compare(button.Action, expected);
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

		// Sets expected to what the prefab's counterpart of the button stores:
		// its action's call, on the live counterpart of the action's target.
		// Null when it could, or when the counterpart has no action.
		private static string Stored(Transform screen, Transform prefab, Button button, MethodCaller expected)
		{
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
				return "the prefab's " + action.GetType().Name + ": " + error;
			}
			if (!(call.Target is Component storedTarget) || storedTarget == null)
			{
				return "the prefab's " + action.GetType().Name + " has no target";
			}
			Transform target = Counterpart(prefab, screen, storedTarget.transform);
			Component liveTarget = target != null ? target.GetComponent(storedTarget.GetType()) : null;
			if (liveTarget == null)
			{
				return "the prefab's " + action.GetType().Name + " targets " + storedTarget.GetType().Name + " on " + storedTarget.name + ", which the screen lacks";
			}
			expected.SetMethod(liveTarget, call.Method.Name, call.Arguments);
			return null;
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

		private static List<Action<MethodCaller>> For(Dictionary<Button, List<Action<MethodCaller>>> replays, Button button)
		{
			if (!replays.TryGetValue(button, out List<Action<MethodCaller>> calls))
			{
				calls = new List<Action<MethodCaller>>();
				replays.Add(button, calls);
			}
			return calls;
		}

		private static string PathOf(Transform transform)
		{
			return transform.parent == null ? transform.name : PathOf(transform.parent) + "/" + transform.name;
		}
	}
}
#endif
