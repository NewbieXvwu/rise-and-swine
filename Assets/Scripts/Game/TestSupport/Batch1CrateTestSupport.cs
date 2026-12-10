#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.TestSupport
{
	// Test-only driver for the real loot crate flow with the batch 1 baked rigs:
	// the reward elements (Loot_Box_Scrap) and the close button (EpicWow). It
	// boots the real game from SplashScreen, unlocks every part so each part
	// reward is a duplicate, opens a crate whose slots guarantee a rare and an
	// epic part, taps the crate through GuiManager's raycast until it opens,
	// waits for every duplicate rare/epic element to finish its jump and play
	// its scrap animation, and closes the dialog with the close button or Esc.
	// The in-level mode opens the crate on the build screen the way LootCrate
	// does, with time stopped, so only real-time clocks move the rigs.
	// The test assembly cannot reference Assembly-CSharp, so it starts this
	// through reflection and polls Finished/Failure.
	public static class Batch1CrateTestSupport
	{
		private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

		// Real-time limits, in seconds, for a scene to load, a level to start, an
		// animation or a dialog step, and a short wait.
		private const float SceneLoadTimeout = 60f;

		private const float LevelStartTimeout = 30f;

		private const float StepTimeout = 30f;

		private const float ShortTimeout = 15f;

		private const float TapTimeout = 10f;

		// The in-level dialog is placed this far in front of the HUD camera.
		private const float DialogDistance = 5f;

		// A crate opens after a few taps; more than this is a failure.
		private const int MaxTaps = 12;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_runner = null;
			s_previousMute = false;
			s_previousSilentMode = false;
			s_previousProfile = null;
			s_previousSkipLogin = false;
			Finished = false;
			Failure = null;
			Report = null;
		}

		private static Runner s_runner;
		private static bool s_previousMute;
		private static bool s_previousSilentMode;
		private static string s_previousProfile;
		private static bool s_previousSkipLogin;

		public static bool Finished { get; private set; }

		public static string Failure { get; private set; }

		/// <summary>What each baked player did, one line per callback.</summary>
		public static string Report { get; private set; }

		/// <param name="mode">"close", "escape" or "level".</param>
		public static void Begin(string profileDirectory, string mode)
		{
			Finished = false;
			Failure = null;
			Report = null;
			s_previousMute = EditorUtility.audioMasterMute;
			EditorUtility.audioMasterMute = true;
			s_previousSilentMode = AudioOutput.SilentMode;
			AudioOutput.SilentMode = Environment.GetEnvironmentVariable("RS_REAL_AUDIO") != "1";
			s_previousSkipLogin = HatchManager.SkipOnlineLoginForTests;
			HatchManager.SkipOnlineLoginForTests = true;
			s_previousProfile = WPFPrefs.TestProfilePath;
			TestProfile.Use(profileDirectory);
			if (s_runner != null)
			{
				UnityEngine.Object.Destroy(s_runner.gameObject);
			}
			var host = new GameObject("Batch 1 crate test");
			UnityEngine.Object.DontDestroyOnLoad(host);
			s_runner = host.AddComponent<Runner>();
			s_runner.Mode = mode;
		}

		public static void End()
		{
			if (s_runner != null)
			{
				UnityEngine.Object.Destroy(s_runner.gameObject);
				s_runner = null;
			}
			GameTime.Pause(false);
			var autoSave = typeof(GameProgress).GetProperty("EnableAutoSave", BindingFlags.Static | BindingFlags.NonPublic);
			if (autoSave != null)
			{
				autoSave.SetValue(null, false);
			}
			WPFPrefs.TestProfilePath = s_previousProfile;
			HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
			AudioOutput.SilentMode = s_previousSilentMode;
			EditorUtility.audioMasterMute = s_previousMute;
		}

		private sealed class Runner : MonoBehaviour
		{
			public string Mode;

			private readonly StringBuilder m_report = new StringBuilder();

			private readonly List<Watch> m_watches = new List<Watch>();

			private void Start()
			{
				StartCoroutine(Run(Drive(), m_report));
			}

			private void Update()
			{
				foreach (Watch watch in m_watches)
				{
					watch.Poll();
				}
			}

			private static IEnumerator Run(IEnumerator drive, StringBuilder report)
			{
				// Step nested iterators here, as PlayModeSmokeTestSupport does, so an
				// exception is reported without yielding inside a try/catch.
				var stack = new Stack<IEnumerator>();
				stack.Push(drive);
				while (stack.Count > 0)
				{
					object current;
					try
					{
						if (!stack.Peek().MoveNext())
						{
							stack.Pop();
							continue;
						}
						current = stack.Peek().Current;
					}
					catch (Exception exception)
					{
						Failure = exception is TimeoutException ? exception.Message : exception.GetType().Name + ": " + exception.Message + "\n" + exception.StackTrace;
						Report = report.ToString();
						Finished = true;
						yield break;
					}
					if (current is IEnumerator nested)
					{
						stack.Push(nested);
						continue;
					}
					yield return current;
				}
				Finished = true;
			}

			private IEnumerator Drive()
			{
				// A previous test may have left MainMenu loaded; wait for a new one.
				bool menuLoaded = false;
				UnityEngine.Events.UnityAction<Scene, LoadSceneMode> onLoaded = (scene, loadMode) => menuLoaded |= scene.name == "MainMenu";
				SceneManager.sceneLoaded += onLoaded;
				SceneManager.LoadScene("SplashScreen", LoadSceneMode.Single);
				yield return WaitFor(() => menuLoaded && UnityEngine.Object.FindAnyObjectByType<MainMenu>() != null && LootCrateRewards.Initialized, "the main menu and the crate rewards", SceneLoadTimeout);
				SceneManager.sceneLoaded -= onLoaded;
				UnlockEveryPart();
				LootCrateType crateType = CrateWithRareAndEpicParts();
				m_report.Append("crate ").Append(crateType).Append(", mode ").Append(Mode).Append('\n');
				var data = new LootCrate.AnalyticData("batch1", "found", LootCrate.AdWatched.No);
				LootCrateOpenDialog dialog;
				if (Mode == "level")
				{
					Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0);
					yield return WaitFor(() => { LevelPreviewWait.End(); return WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building; }, "the build screen", SceneLoadTimeout);
					// A crate is collected by a running contraption: build level
					// 1-1's shipped contraption and press the build screen's play
					// button, as the PlayMode smoke test does.
					LevelManager manager = WPFMonoBehaviour.levelManager;
					TextAsset blueprint = manager.OneStarContraption;
					Require(blueprint != null, "Level 1-1 has no shipped contraption.");
					manager.ConstructionUI.ClearContraption();
					manager.CurrentGameMode.BuildContraption(WPFPrefs.LoadContraptionDataset(blueprint));
					yield return null;
					Button play = null;
					foreach (Button button in UnityEngine.Object.FindObjectsByType<Button>())
					{
						if (button.isActiveAndEnabled && button.EventToSend.HasEvent() && button.EventToSend.EventType == EventProperty.EventType.UI && button.EventToSend.UIEventType == UIEvent.Type.Play)
						{
							play = button;
						}
					}
					Require(play != null, "Could not find the build screen's play button.");
					play.Activate();
					yield return WaitFor(() => manager.gameState == LevelManager.GameState.Running, "the level to start running", LevelStartTimeout);
					// LootCrate.Start, then OnGoalEnter/SpawnDialog with the bullet
					// time already at its end: time stopped, the level in its crate
					// state, the dialog opened in front of the HUD camera.
					dialog = LootCrate.SpawnLootCrateOpeningDialog();
					Require(dialog != null, "LootCrate.SpawnLootCrateOpeningDialog returned no dialog in the level.");
					GameTime.Pause(true);
					dialog.PrepareOpening();
					dialog.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * DialogDistance;
					dialog.gameObject.SetActive(true);
					dialog.AddLootCrate(crateType, 1, data, false, 0);
					Require(Time.timeScale == 0f, "Time did not stop for the in-level crate.");
				}
				else
				{
					dialog = LootCrate.SpawnLootCrateOpeningDialog(crateType, 1, WPFMonoBehaviour.hudCamera, null, data);
					Require(dialog != null, "LootCrate.SpawnLootCrateOpeningDialog returned no dialog.");
				}
				LootCrateButton crate = dialog.GetComponentInChildren<LootCrateButton>(true);
				Require(crate != null, "The crate dialog has no LootCrateButton.");
				var elements = (List<LootRewardElement>)typeof(LootCrateButton).GetField("rewardElements", PrivateInstance).GetValue(crate);
				var watched = new List<(LootRewardElement Element, Watch Watch)>();
				foreach (LootRewardElement element in elements)
				{
					if (element.IsDuplicatePart && (element.Tier == BasePart.PartTier.Rare || element.Tier == BasePart.PartTier.Epic))
					{
						var watch = new Watch(element.GetComponentInChildren<SpineCompactPlayback>(), element.Tier + " " + element.name, m_report);
						m_watches.Add(watch);
						watched.Add((element, watch));
					}
				}
				Require(watched.Count > 0, "The crate gave no duplicate rare or epic part.");
				// ScrapDuplicateParts ends by showing the scrap icon that SetScrapIcon
				// hid in each duplicate's slot, the icon root the element itself
				// was parented to (LootCrateButton.SetIcon). Keep those icons to see
				// the same objects come back at the end.
				var scrapIcons = new List<(GameObject Icon, Transform Slot)>();
				foreach (LootRewardElement element in elements)
				{
					if (!element.IsDuplicatePart)
					{
						continue;
					}
					Transform slot = element.transform.parent;
					Require(slot != null, "Duplicate " + element.name + " is not in an icon slot.");
					int hidden = 0;
					for (int i = 0; i < slot.childCount; i++)
					{
						GameObject child = slot.GetChild(i).gameObject;
						if (!child.activeSelf)
						{
							scrapIcons.Add((child, slot));
							hidden++;
						}
					}
					Require(hidden > 0, "The slot of duplicate " + element.name + " has no hidden scrap icon.");
				}

				FieldInfo canBeHit = typeof(LootCrateButton).GetField("canBeHit", PrivateInstance);
				var crateCollider = crate.GetComponent<Collider>();
				int taps = 0;
				while (crateCollider.enabled)
				{
					Require(taps < MaxTaps, "The crate did not open after " + taps + " taps.");
					yield return WaitFor(() => (bool)canBeHit.GetValue(crate) || !crateCollider.enabled, "the crate to accept a tap", StepTimeout);
					if (!crateCollider.enabled)
					{
						break;
					}
					if (Tap(crate, crateCollider))
					{
						taps++;
					}
					yield return null;
				}
				m_report.Append("opened after ").Append(taps).Append(" taps\n");

				var closeButton = (GameObject)typeof(LootCrateOpenDialog).GetField("closeButton", PrivateInstance).GetValue(dialog);
				FieldInfo crateOpened = typeof(LootCrateOpenDialog).GetField("crateOpened", PrivateInstance);
				yield return WaitFor(() => closeButton.activeSelf && (bool)crateOpened.GetValue(dialog), "the close button", StepTimeout);
				// Activating the close button ran its player's Awake; CrateOpened
				// then queued Intro1 on the empty track, which takes it without a
				// Start callback. It must end on its own.
				var closePlayback = (SpineCompactPlayback)typeof(LootCrateOpenDialog).GetField("closeBtnAnimation", PrivateInstance).GetValue(dialog);
				Require(closePlayback != null && closePlayback.State != null, "The close button has no initialised baked player.");
				SpineCompactTrackEntry intro = closePlayback.State.GetCurrent(0);
				Require(intro != null && intro.ToString() == "Intro1", "The close button is not playing Intro1 (" + closePlayback.State + ").");
				var close = new Watch(closePlayback, "close button", m_report);
				yield return WaitFor(() => close.Ended.ContainsKey("Intro1"), "the close button's Intro1 to end", ShortTimeout);
				// LootCrateButton scraps each duplicate once its jump has ended
				// (WaitJumpAnimation). The jump is queued by WaitForOpening, one
				// real second after the opening starts and once the element's socket
				// has settled, while the scraps start from the crate's open End, so
				// in the original as here a scrap can win that race and an element
				// then jumps after its scrap, or not at all. Every duplicate must
				// scrap, at least one must jump first, and a jump that came first
				// must have completed and ended before its scrap.
				int jumpedFirst = 0;
				foreach (var item in watched)
				{
					string jump = item.Element.Tier == BasePart.PartTier.Rare ? "Rare_Item" : "Epic_Item";
					Watch watch = item.Watch;
					yield return WaitFor(() => watch.Ended.ContainsKey("Scrap1"), item.Element.Tier + " duplicate's scrap animation", StepTimeout);
					if (watch.Current.TryGetValue(jump, out int jumped) && jumped < watch.Started["Scrap1"])
					{
						// WaitJumpAnimation waits for the jump's End; the jump must have
						// played to its end (Complete) and then been cleared, not cut off.
						Require(watch.Completed.TryGetValue(jump, out int completed) && watch.Ended.TryGetValue(jump, out int ended) && completed <= ended && ended <= watch.Started["Scrap1"],
							item.Element.Tier + " duplicate scrapped before its " + jump + " jump completed and ended.");
						jumpedFirst++;
					}
					else
					{
						m_report.Append(item.Element.Tier).Append(": scrapped before its jump was queued\n");
					}
				}
				Require(jumpedFirst > 0, "No duplicate jumped before its scrap.");
				// ScrapDuplicateParts waits two real-time seconds after each scrap
				// starts, then shows that duplicate's scrap icons; after the last
				// one it is done. Wait for those icons rather than a fixed 2.5 s:
				// the last scrap's two seconds have usually passed by the time its
				// Scrap1 ends, so this returns at once instead of 2.5 s later.
				yield return WaitFor(() => scrapIcons.TrueForAll(scrap => scrap.Icon != null && scrap.Icon.transform.parent == scrap.Slot && scrap.Icon.activeSelf), "ScrapDuplicateParts to show the scrap icons", ShortTimeout);

				if (Mode == "escape")
				{
					KeyListener listener = Singleton<KeyListener>.Instance;
					FieldInfo released = typeof(KeyListener).GetField("keyReleased", BindingFlags.Static | BindingFlags.NonPublic);
					MethodInfo invoke = typeof(KeyListener).GetMethod("InvokeDelegates", PrivateInstance).MakeGenericMethod(typeof(KeyCode));
					invoke.Invoke(listener, new object[] { released.GetValue(null), KeyCode.Escape });
				}
				else
				{
					Button button = closeButton.GetComponentInChildren<Button>(true);
					// The prefab's close button calls Close through its press
					// action; read the call from the action's IL.
					PressActionDispatch.Call closeCall = button != null && button.Action != null ? PressActionDispatch.Resolve(button.Action, out string _) : null;
					Require(closeCall != null && ReferenceEquals(closeCall.Target, dialog) && closeCall.Method.Name == nameof(LootCrateOpenDialog.Close), "The close button does not call the dialog's Close.");
					yield return WaitFor(() => Tap(button, button.GetComponent<Collider>()), "a raycast hit on the close button", TapTimeout);
				}
				yield return WaitFor(() => !LootCrateOpenDialog.DialogOpen && !dialog.gameObject.activeSelf, "the dialog to close", ShortTimeout);
				if (Mode == "level")
				{
					yield return null;
					Require(WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Running, "Closing the dialog left the level in " + WPFMonoBehaviour.levelManager.gameState + ", not Running.");
				}
				Report = m_report.ToString();
			}

			private static void UnlockEveryPart()
			{
				foreach (BasePart.PartTier tier in new[] { BasePart.PartTier.Common, BasePart.PartTier.Rare, BasePart.PartTier.Epic, BasePart.PartTier.Legendary })
				{
					foreach (BasePart part in CustomizationManager.GetAllTierParts(tier))
					{
						if (!CustomizationManager.IsPartUnlocked(part))
						{
							CustomizationManager.UnlockPart(part, "test");
						}
					}
				}
			}

			/// <summary>The first crate type whose minimum rewards include a rare and an epic part.</summary>
			private static LootCrateType CrateWithRareAndEpicParts()
			{
				foreach (LootCrateType type in Enum.GetValues(typeof(LootCrateType)))
				{
					if (type == LootCrateType.None)
					{
						continue;
					}
					bool rare = false;
					bool epic = false;
					foreach (var reward in LootCrateRewards.MinimumRewards(type))
					{
						rare |= reward.Item1 == LootCrateRewards.Reward.Part && reward.Item2 == BasePart.PartTier.Rare;
						epic |= reward.Item1 == LootCrateRewards.Reward.Part && reward.Item2 == BasePart.PartTier.Epic;
					}
					if (rare && epic)
					{
						return type;
					}
				}
				throw new InvalidOperationException("No crate type guarantees a rare and an epic part.");
			}

			/// <summary>A tap where GuiManager's raycast hits the widget, as a real touch.</summary>
			private static bool Tap(Widget widget, Collider collider)
			{
				Camera camera = Singleton<GuiManager>.Instance.FindCamera();
				if (camera == null || collider == null || !collider.enabled)
				{
					return false;
				}
				Vector3 screen = camera.WorldToScreenPoint(collider.bounds.center);
				if (Singleton<GuiManager>.Instance.RayCastForTests(new Vector2(screen.x, screen.y)) != widget)
				{
					return false;
				}
				widget.SendInput(new InputEvent(InputEvent.EventType.Press, screen));
				widget.SendInput(new InputEvent(InputEvent.EventType.Release, screen));
				return true;
			}

			private static void Require(bool condition, string message)
			{
				if (!condition)
				{
					throw new InvalidOperationException(message);
				}
			}

			private static IEnumerator WaitFor(Func<bool> condition, string stage, float timeout)
			{
				var limit = new TestTimeout(timeout);
				while (!condition())
				{
					if (limit.Expired())
					{
						throw new TimeoutException("Timed out waiting for " + stage + ".");
					}
					yield return null;
				}
			}
		}

		/// <summary>Records what one baked player's state does, by frame.</summary>
		private sealed class Watch
		{
			/// <summary>The first frame each animation was current on track 0 (seen in Update or a Start callback).</summary>
			public readonly Dictionary<string, int> Current = new Dictionary<string, int>();
			public readonly Dictionary<string, int> Started = new Dictionary<string, int>();
			public readonly Dictionary<string, int> Ended = new Dictionary<string, int>();
			public readonly Dictionary<string, int> Completed = new Dictionary<string, int>();

			private readonly SpineCompactPlayback m_playback;
			private readonly string m_label;
			private readonly StringBuilder m_report;

			public Watch(SpineCompactPlayback playback, string label, StringBuilder report)
			{
				if (playback == null || playback.State == null)
				{
					throw new InvalidOperationException(label + " has no initialised baked player.");
				}
				m_playback = playback;
				m_label = label;
				m_report = report;
				playback.State.Start += (state, track) => Record(Started, "start", state.ToString());
				playback.State.End += (state, track) => Record(Ended, "end", state.ToString());
				playback.State.Complete += (state, track, loops) => Record(Completed, "complete", state.ToString());
			}

			public void Poll()
			{
				SpineCompactTrackEntry entry = m_playback != null && m_playback.State != null ? m_playback.State.GetCurrent(0) : null;
				if (entry != null && !Current.ContainsKey(entry.ToString()))
				{
					Record(Current, "current", entry.ToString());
				}
			}

			private void Record(Dictionary<string, int> frames, string what, string name)
			{
				if (!frames.ContainsKey(name))
				{
					frames[name] = Time.frameCount;
				}
				if (what == "start" && !Current.ContainsKey(name))
				{
					Current[name] = Time.frameCount;
				}
				m_report.Append(m_label).Append(": ").Append(what).Append(' ').Append(name).Append(" at ").Append(Time.frameCount).Append('\n');
			}
		}
	}
}
#endif
