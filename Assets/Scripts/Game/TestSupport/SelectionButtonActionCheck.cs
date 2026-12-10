#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Checks the actions that the episode, sandbox and race selections'
	/// buttons get at run time against what the old MethodCaller.SetMethod
	/// calls set on them
	/// (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md,
	/// batch 5). For every active button that ContentLock, TooltipInfo,
	/// SandboxLevelButton, SandboxLevelSpecialButton, SandboxSkullLevelButton
	/// or RaceLevelButton (and the button RaceLevelButton adds over a locked
	/// level) gave a MethodCaller.SetMethod call, it replays those calls on a
	/// MethodCaller of its own, under the conditions the old code tested and
	/// in the order Awake and Start made them, and PressActionDispatch
	/// requires the button's action, as Invoke's compiled code dispatches it,
	/// to call the same method on the same component with the same
	/// arguments. A button that those classes left alone must have no action.
	///
	/// Inactive buttons are skipped: their Start has not run. The unlock
	/// dialogs are made by the code under test, so the replay takes the
	/// instance the button's owner made and keeps (UnlockDialog), after
	/// checking it was made from the prefab the old code instantiated. The
	/// PlayMode smoke test runs it on the real scenes.
	/// </summary>
	public static class SelectionButtonActionCheck
	{
		/// <summary>
		/// Null when every button agrees; otherwise one line per button.
		/// Counts the buttons it compared.
		/// </summary>
		public static string Check(out int checkedButtons)
		{
			var steps = new Dictionary<Button, Replay>();
			var problems = new List<string>();
			GameData gameData = WPFMonoBehaviour.gameData;
			bool isOdyssey = Singleton<BuildCustomizationLoader>.Instance.IsOdyssey;

			// Awake: EpisodeButton instantiates its ContentLock, which takes over
			// the episode button while the content is limited.
			foreach (EpisodeButton episode in Active<EpisodeButton>())
			{
				foreach (ContentLock contentLock in episode.GetComponentsInChildren<ContentLock>(true).Where(child => child.transform.parent == episode.transform))
				{
					Button button = episode.GetComponent<Button>();
					if (button != null && LevelInfo.IsContentLimited(episode.Index, 0))
					{
						For(steps, button).Awake.Add(expected => expected.SetMethod(contentLock, nameof(ContentLock.ShowContentLimitNotification)));
					}
				}
			}
			// Awake: a TooltipInfo that uses its button (or its parent's).
			foreach (TooltipInfo tooltip in Active<TooltipInfo>().Where(tooltip => tooltip.UsesAttachedButton))
			{
				Button button = tooltip.GetComponent<Button>();
				if (button == null && tooltip.transform.parent != null)
				{
					button = tooltip.transform.parent.GetComponent<Button>();
				}
				if (button != null)
				{
					For(steps, button).Awake.Add(expected => expected.SetMethod(tooltip, nameof(TooltipInfo.Show)));
				}
			}

			foreach (SandboxLevelButton sandbox in Active<SandboxLevelButton>())
			{
				Button button = sandbox.GetComponent<Button>();
				string identifier = sandbox.m_sandboxIdentifier;
				bool unlocked = GameProgress.GetSandboxUnlocked(identifier);
				if (isOdyssey && (identifier.Equals("S-M") || identifier.Equals("S-F")))
				{
					unlocked = true;
				}
				List<Action<MethodCaller>> start = For(steps, button).Start;
				if (!unlocked && identifier.Equals("S-M"))
				{
					if (gameData.m_lpaUnlockDialog != null)
					{
						TextDialog dialog = DialogOf(button, sandbox.UnlockDialog, gameData.m_lpaUnlockDialog, problems);
						if (dialog != null)
						{
							start.Add(expected => expected.SetMethod(dialog, nameof(TextDialog.Open)));
						}
					}
				}
				else if (!unlocked && identifier.Equals("S-F"))
				{
					start.Add(expected => expected.SetMethod(sandbox, nameof(SandboxLevelButton.OpenFieldOfDreamsShopPage)));
				}
				else if (!unlocked && !isOdyssey)
				{
					start.Add(expected => expected.SetMethod(sandbox, nameof(SandboxLevelButton.OpenSandboxUnlockDialog)));
				}
				else if (!unlocked && isOdyssey)
				{
					TooltipInfo tooltip = sandbox.GetComponent<TooltipInfo>();
					if (tooltip != null)
					{
						start.Add(expected => expected.SetMethod(tooltip, nameof(TooltipInfo.Show)));
					}
				}
				// OnEnable sets the same call as this when it sets one: only for
				// an unlocked S-F, after Start has found the selector.
				if (unlocked)
				{
					start.Add(expected => expected.SetMethod(sandbox.Selector, nameof(SandboxSelector.LoadSandboxLevel), identifier));
				}
			}

			foreach (SandboxLevelSpecialButton special in Active<SandboxLevelSpecialButton>())
			{
				Button button = special.GetComponent<Button>();
				if (isOdyssey || GameProgress.GetSandboxUnlocked("S-F"))
				{
					For(steps, button).Start.Add(expected => expected.SetMethod(special.Selector.gameObject.GetComponent<SandboxSelector>(), nameof(SandboxSelector.LoadSandboxLevel), special.SandboxIdentifier));
				}
				else
				{
					For(steps, button).Start.Add(expected => expected.SetMethod(special.Selector, nameof(SandboxSelector.OpenIapPopup)));
				}
			}

			foreach (SandboxSkullLevelButton skull in Active<SandboxSkullLevelButton>())
			{
				Button button = skull.GetComponent<Button>();
				string identifier = skull.m_sandboxIdentifier;
				bool unlocked = false;
				if (skull.Collectable == CollectableType.Skull)
				{
					unlocked = GameProgress.SecretSkullCount() >= skull.Limit || GameProgress.GetSandboxUnlocked(identifier);
				}
				else if (skull.Collectable == CollectableType.Statue)
				{
					unlocked = GameProgress.SecretStatueCount() >= skull.Limit || GameProgress.GetSandboxUnlocked(identifier);
				}
				List<Action<MethodCaller>> start = For(steps, button).Start;
				if (unlocked)
				{
					start.Add(expected => expected.SetMethod(skull.Selector.gameObject.GetComponent<SandboxSelector>(), nameof(SandboxSelector.LoadSandboxLevel), identifier));
				}
				else if (skull.CountText == null)
				{
					// Start throws writing the count before it sets anything (the
					// legacy sandbox level selection's skull and statue buttons).
				}
				else if (isOdyssey)
				{
					TooltipInfo tooltip = skull.GetComponent<TooltipInfo>();
					if (tooltip != null)
					{
						start.Add(expected => expected.SetMethod(tooltip, nameof(TooltipInfo.Show)));
					}
				}
				else if (gameData.m_specialSandboxUnlockDialog != null && gameData.m_genericButtonPrefab != null)
				{
					SpecialSandboxUnlockDialog dialog = DialogOf(button, skull.UnlockDialog, gameData.m_specialSandboxUnlockDialog, problems);
					if (dialog != null)
					{
						start.Add(expected => expected.SetMethod(dialog, nameof(SpecialSandboxUnlockDialog.Open)));
					}
				}
			}

			foreach (RaceLevelButton race in Active<RaceLevelButton>())
			{
				ReplayRaceLevelButton(race, steps, problems, gameData, isOdyssey);
			}

			checkedButtons = 0;
			foreach (KeyValuePair<Button, Replay> entry in steps)
			{
				Button button = entry.Key;
				string problem = null;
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
					// Any of the replays may match (see ReplayRaceLevelButton).
					foreach (List<Action<MethodCaller>> calls in entry.Value.Alternatives())
					{
						MethodCaller expected = new MethodCaller();
						foreach (Action<MethodCaller> call in calls)
						{
							// SetMethod on a missing target, or the old code's own
							// dereference of one, threw: the rest of that Start did
							// not run, and the MethodCaller kept what it had.
							try
							{
								call(expected);
							}
							catch (NullReferenceException)
							{
								break;
							}
						}
						problem = PressActionDispatch.Compare(button.Action, expected);
						if (problem == null)
						{
							break;
						}
					}
				}
				checkedButtons++;
				if (problem != null)
				{
					problems.Add(PathOf(button.transform) + ": " + problem);
				}
			}
			return problems.Count == 0 ? null : "SelectionButtonActionCheck:\n" + string.Join("\n", problems);
		}

		private static void ReplayRaceLevelButton(RaceLevelButton race, Dictionary<Button, Replay> steps, List<string> problems, GameData gameData, bool isOdyssey)
		{
			Button button = race.GetComponent<Button>();
			string identifier = race.m_raceLevelIdentifier;
			RaceLevelSelector selector = race.Selector;
			bool previousLevelCleared = false;
			bool previousLevelUnlocked = false;
			bool unlockedNow = GameProgress.GetRaceLevelUnlocked(identifier) || GameProgress.AllLevelsUnlocked();
			bool contentLimitedAtStart = LevelInfo.IsContentLimited(-1, race.m_levelNumber);
			int levelIndex = LevelRegistry.IndexOfIdentifier(LevelRegistry.Race, identifier);
			if (levelIndex > 0)
			{
				LevelDefinition previous = LevelRegistry.LevelsOf(LevelRegistry.Race)[levelIndex - 1];
				if (GameProgress.GetRaceLevelUnlocked(previous.Identifier()) && GameProgress.GetInt(ProgressKeys.LevelStars(previous.SceneName()), 0, GameProgress.Location.Local, null) > 0)
				{
					previousLevelCleared = true;
				}
				if (GameProgress.GetRaceLevelUnlocked(previous.Identifier()) || GameProgress.AllLevelsUnlocked())
				{
					previousLevelUnlocked = true;
				}
			}
			// Start unlocks a level whose previous level is cleared, after it
			// has read whether the level was unlocked; a level unlocked now may
			// have been locked when Start read it.
			var unlockedAtStart = new List<bool> { unlockedNow };
			if (unlockedNow && !contentLimitedAtStart && previousLevelCleared)
			{
				unlockedAtStart.Add(false);
			}
			// AddRoadHogsUnlockDialog adds a confirm button over the level's
			// button; whether it is there tells which history Start had.
			Button confirmButton = null;
			if (gameData.m_genericButtonPrefab != null)
			{
				Transform confirm = race.transform.Find(gameData.m_genericButtonPrefab.name + "(Clone)");
				confirmButton = confirm != null ? confirm.GetComponent<Button>() : null;
			}
			Replay replay = For(steps, button);
			foreach (bool levelUnlocked in unlockedAtStart)
			{
				bool addsDialog = !isOdyssey && previousLevelUnlocked && !levelUnlocked && gameData.m_roadHogsUnlockDialog != null && gameData.m_genericButtonPrefab != null;
				if (addsDialog != (confirmButton != null))
				{
					continue;
				}
				var start = new List<Action<MethodCaller>>();
				if (addsDialog)
				{
					TextDialog dialog = DialogOf(confirmButton, race.UnlockDialog, gameData.m_roadHogsUnlockDialog, problems);
					if (dialog == null)
					{
						return;
					}
					start.Add(expected => expected.SetMethod(dialog, nameof(TextDialog.Open)));
					For(steps, confirmButton).Start.Add(expected => expected.SetMethod(dialog, nameof(TextDialog.Open)));
				}
				bool contentLimited = contentLimitedAtStart && !(previousLevelCleared || previousLevelUnlocked);
				if ((levelUnlocked && !contentLimited) || !race.transform.Find("Lock"))
				{
					start.Add(expected => expected.SetMethod(selector.gameObject.GetComponent<RaceLevelSelector>(), nameof(RaceLevelSelector.LoadRaceLevel), identifier));
				}
				replay.StartAlternatives.Add(start);
			}
			if (replay.StartAlternatives.Count == 0)
			{
				problems.Add(PathOf(race.transform) + ": " + (confirmButton != null ? "has" : "lacks") + " the road hogs unlock dialog's confirm button, which no replay of Start explains");
			}
		}

		// The dialog the button's owner made for it from the prefab the old
		// code instantiated, which the old code passed to SetMethod: the
		// owner keeps it, so the replay names that very object and the
		// comparison requires the action to target it, not another clone of
		// the same prefab made for another button. Null when the owner made
		// none, or none from that prefab.
		private static T DialogOf<T>(Button button, T made, GameObject prefab, List<string> problems) where T : Component
		{
			if (made == null || made.name != prefab.name + "(Clone)")
			{
				problems.Add(PathOf(button.transform) + ": its owner made no " + typeof(T).Name + " from " + prefab.name);
				return null;
			}
			return made;
		}

		private static IEnumerable<T> Active<T>() where T : MonoBehaviour
		{
			return UnityEngine.Object.FindObjectsByType<T>().Where(component => component.isActiveAndEnabled);
		}

		private static Replay For(Dictionary<Button, Replay> steps, Button button)
		{
			if (!steps.TryGetValue(button, out Replay replay))
			{
				replay = new Replay();
				steps.Add(button, replay);
			}
			return replay;
		}

		private static string PathOf(Transform transform)
		{
			return transform.parent == null ? transform.name : PathOf(transform.parent) + "/" + transform.name;
		}

		// The SetMethod calls a button got: from Awake first, then from Start.
		// RaceLevelButton's Start may have more than one possible history.
		private sealed class Replay
		{
			public readonly List<Action<MethodCaller>> Awake = new List<Action<MethodCaller>>();

			public readonly List<Action<MethodCaller>> Start = new List<Action<MethodCaller>>();

			public readonly List<List<Action<MethodCaller>>> StartAlternatives = new List<List<Action<MethodCaller>>>();

			public IEnumerable<List<Action<MethodCaller>>> Alternatives()
			{
				if (StartAlternatives.Count == 0)
				{
					yield return Awake.Concat(Start).ToList();
					yield break;
				}
				foreach (List<Action<MethodCaller>> start in StartAlternatives)
				{
					yield return Awake.Concat(Start).Concat(start).ToList();
				}
			}
		}
	}
}
#endif
