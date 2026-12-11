using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RiseAndSwine.Replay
{
	// One SimHost attempt: a level and blueprint built and launched as the
	// physics replay does it (ReplayAttempt), stepped one frame at a time when
	// the controller asks. The controller's actions are what a player can do,
	// applied where the player's input runs (ReplayFixture). Nothing else in the
	// game is changed: the attempt only records what happens.
	internal sealed class SimAttempt
	{
		public const int DefaultMaxFrames = 6000;

		// The most frames an action may wait ("delay"): the acceptance run's
		// reaction jitter (rs_sim.py guides) stays well below it.
		public const int MaxInputDelay = 15;

		public readonly string Level;
		public readonly string Blueprint;
		public readonly int Seed;
		public readonly int MaxFrames;
		public readonly SimIds Ids;
		public readonly SimWorld World;
		public LevelManager Manager { get; private set; }
		public Scene Scene { get; private set; }
		public int Frame { get; private set; }
		public string EndReason { get; private set; }
		public bool Ended => EndReason != null;
		public ContraptionDataset Dataset { get; private set; }

		// Cumulative trajectory hash after each frame (index frame - 1), as the
		// strict replay computes it.
		public readonly List<ulong> Hashes = new();
		public readonly List<JObject> ActionLog = new();
		public readonly List<JObject> Events = new();
		public int EventsReported;

		private readonly float m_timestep;
		private readonly Scene m_staging;
		private readonly string m_profileRoot;
		private readonly List<JObject> m_pending = new();
		// For each pending action: the frame it was issued for (the next frame
		// when it was queued) and the first frame it may apply in.
		private readonly Dictionary<JObject, (int Issued, int Due)> m_schedule = new();
		private readonly List<Action> m_unsubscribe = new();
		private readonly Dictionary<string, int> m_eventCounts = new(StringComparer.Ordinal);
		private ReplayAttempt m_physics;
		private JArray m_challengeResults;
		private bool m_completed;
		private bool m_playPending;
		private int m_lastInputFrame = -1;
		private float m_completionTime;
		private SimObservers m_observers;

		private SimAttempt(string level, string blueprint, int seed, int maxFrames, float timestep, Scene staging, string profileRoot)
		{
			Level = level;
			Blueprint = blueprint;
			Seed = seed;
			MaxFrames = maxFrames;
			m_timestep = timestep;
			m_staging = staging;
			m_profileRoot = profileRoot;
			Ids = new SimIds(default, () => Manager ? Manager.ContraptionRunning : null, () => Manager ? Manager.ContraptionProto : null);
			World = new SimWorld(this);
		}

		public Contraption Running => Manager.ContraptionRunning;

		// Loads the level through the player's paths (Resources for the loader,
		// the episode bundle for its assets), builds the blueprint and launches
		// it. The attempt is then at frame 0. The caller gets the attempt before
		// it loads, so that it can unload whatever a failed load left.
		public static IEnumerator Load(string level, string blueprint, int seed, int maxFrames, float timestep, Scene staging, string profileRoot, Action<SimAttempt> created)
		{
			var attempt = new SimAttempt(level, blueprint, seed, maxFrames, timestep, staging, profileRoot);
			created(attempt);
			yield return attempt.Launch();
		}

		public static LevelLoader FindLoader(string level)
		{
			var prefab = Resources.Load<GameObject>($"levels/{level}_loader");
			SimHost.Require(prefab, $"No level loader for {level} (Resources/levels/{level}_loader.prefab).");
			var loader = prefab.GetComponent<LevelLoader>();
			SimHost.Require(loader, $"{level}_loader has no LevelLoader.");
			return loader;
		}

		// The level's bundle (its definition's, LevelRegistry.BundleOf), loaded
		// as Loader.LoadLevelAsync loads it.
		public static IEnumerator LoadBundle(string level)
		{
			string content = $"Assets/Resources/levels/{level}_loader.prefab";
			LevelDefinition definition = LevelRegistry.Levels.All.FirstOrDefault(candidate => candidate.Content == content);
			SimHost.Require(definition != null, $"No level definition has the content {content}.");
			string bundle = LevelRegistry.BundleOf(definition);
			if (string.IsNullOrEmpty(bundle))
			{
				yield break;
			}
			SimHost.Require(Bundle.HasBundle(bundle), $"The asset bundle {bundle} is not staged (tools/physics-replay/README.md).");
			Bundle.LoadBundleAsync(bundle);
			float timeout = Time.realtimeSinceStartup + 60f;
			while (!Bundle.IsBundleLoaded(bundle))
			{
				SimHost.Require(Time.realtimeSinceStartup < timeout, $"The asset bundle {bundle} did not load.");
				yield return null;
			}
		}

		// The blueprint slots the physics replay names: "one-star", then each
		// three-star asset other than the one-star one as "three-star",
		// "three-star-2" and so on.
		public static List<KeyValuePair<string, TextAsset>> Blueprints(LevelManager manager)
		{
			var list = new List<KeyValuePair<string, TextAsset>> { new("one-star", manager.OneStarContraption) };
			var threeStar = manager.ThreeStarContraptions.Where(asset => asset && asset != manager.OneStarContraption).ToArray();
			for (int i = 0; i < threeStar.Length; i++)
			{
				list.Add(new(i == 0 ? "three-star" : $"three-star-{i + 1}", threeStar[i]));
			}
			return list;
		}

		// Loads the level scene only, for the blueprint inventory.
		public static IEnumerator Inventory(string level, Scene staging, Action<JArray> done)
		{
			var loader = FindLoader(level);
			yield return LoadBundle(level);
			var scene = SceneManager.CreateScene(loader.SceneName, new CreateSceneParameters(LocalPhysicsMode.Physics3D));
			SceneManager.SetActiveScene(scene);
			ReplayFixture.Scene = scene.GetPhysicsScene();
			Object.Instantiate(loader);
			yield return null;
			var manager = Object.FindAnyObjectByType<LevelManager>();
			var list = manager && manager.gameObject.scene == scene ?
				new JArray(Blueprints(manager).Select(entry => new JObject { ["blueprint"] = entry.Key, ["missing"] = !entry.Value })) : null;
			ReplayFixture.Scene = null;
			SceneManager.SetActiveScene(staging);
			Time.timeScale = 0;
			yield return SceneManager.UnloadSceneAsync(scene);
			SimHost.Require(list != null, $"Level manager failed to load for {level}.");
			done(list);
		}

		// Every attempt starts from the same saved progress and audio state as a
		// fresh session: collection writes, surviving sources and the sound
		// repeat table must not carry over.
		private void PrepareAttempt()
		{
			SimHost.Require(!string.IsNullOrEmpty(m_profileRoot), "The SimHost needs a fixture save folder.");
			string attemptProfile = Path.Combine(m_profileRoot, "attempt");
			if (Directory.Exists(attemptProfile))
			{
				Directory.Delete(attemptProfile, true);
			}
			Directory.CreateDirectory(attemptProfile);
			ReplayFixture.ProfilePath = attemptProfile;
			GameProgress.ReloadForReplay();
			PlayerProgress playerProgress = Singleton<PlayerProgress>.Instance;
			if (playerProgress)
			{
				playerProgress.ReloadForReplay();
			}
			if (Singleton<AudioManager>.Instance)
			{
				Singleton<AudioManager>.Instance.ResetForAttempt();
			}
		}

		private IEnumerator Launch()
		{
			PrepareAttempt();
			var loader = FindLoader(Level);
			yield return LoadBundle(Level);
			// From here on the game's real-time reads follow the frames
			// (ReplayFixture.RealTime), starting after anything already timed.
			ReplayFixture.RealTime = Math.Max(1000.0, Time.realtimeSinceStartupAsDouble + 1.0);
			Random.InitState(Seed);
			GameTime.Pause(false);
			// Each attempt gets a new PhysX scene, as in the physics replay.
			Scene = SceneManager.CreateScene(loader.SceneName, new CreateSceneParameters(LocalPhysicsMode.Physics3D));
			SceneManager.SetActiveScene(Scene);
			ReplayFixture.Scene = Scene.GetPhysicsScene();
			Ids.Bind(Scene);
			// The physics replay's own path: the loader makes its baked level as
			// it wakes. A baked level that fails its checks leaves nothing.
			LevelLoader copy = Object.Instantiate(loader);
			SimHost.Require(copy.Loaded, $"{Level} did not load its baked level (LevelLoader.Loaded).");
			yield return NextFrame();

			Manager = Object.FindAnyObjectByType<LevelManager>();
			SimHost.Require(Manager && Manager.gameObject.scene == Scene, $"Level manager failed to load for {Level}.");
			int[] records = Manager.DynamicObjectTemplates.Select(template => template.GetComponent<DynamicObject>().LoaderRecord).ToArray();
			SimHost.Require(records.All(record => record >= 0) && records.Zip(records.Skip(1), (a, b) => a >= b).All(ordered => ordered),
				$"The dynamic object templates of {Level} are not in reverse loader order: {string.Join(", ", records)}.");
			var slots = Blueprints(Manager);
			var slot = slots.FirstOrDefault(entry => entry.Key == Blueprint);
			SimHost.Require(slot.Key != null, $"{Level} has no blueprint slot {Blueprint}; it has {string.Join(", ", slots.Select(entry => entry.Key))}.");
			SimHost.Require(slot.Value, $"The blueprint slot {Level}/{Blueprint} is empty.");

			// Observe the goal transition without running the results/rewards screen.
			Manager.InGameGUI.LevelCompleteMenu.enabled = false;
			Manager.SetGameState(LevelManager.GameState.Building);
			Manager.ConstructionUI.ClearContraption();
			Dataset = WPFPrefs.LoadContraptionDataset(slot.Value);
			SimHost.Require(Dataset.ContraptionDatasetList.Count != 0, $"Empty blueprint for {Level}/{Blueprint}.");
			Manager.CurrentGameMode.BuildContraption(Dataset);
			SimHost.Require(Manager.ContraptionProto.FindPig(), $"The blueprint for {Level}/{Blueprint} did not build a pig.");
			foreach (var pig in Manager.ContraptionProto.GetComponentsInChildren<Pig>())
			{
				ReplayAttempt.RepairMissingExpressionAudio(pig);
			}
			yield return NextFrame();

			Subscribe();
			// Real play launches from the input phase that GuiManager.Update runs:
			// Play is sent before IngameCamera.Update, so the camera follows from
			// that same frame. A coroutine after Update would lose the first frame.
			ReplayFixture.HudInput = ApplyGadgets;
			ReplayFixture.AttemptSeed = Seed;
			m_playPending = true;
			try
			{
				// The player's input pump and this coroutine can resume in either
				// order on the first frame. Wait for the Play event to be handled;
				// in the Editor this exits after the first frame.
				for (int frame = 0; frame < 5 && !Running; frame++)
				{
					yield return NextFrame();
				}
			}
			finally
			{
				ReplayFixture.AttemptSeed = null;
			}
			if (!Running && Manager != null)
			{
				Manager.SetGameState(LevelManager.GameState.Running);
			}
			SimHost.Require(Running, $"Game did not start {Level}/{Blueprint}.");
			Ids.IndexRoots();
			m_physics = new ReplayAttempt(Scene, false, m_timestep, true);
			ReplayAttempt.Current = m_physics;
			ReplayFixture.ContraptionInput = ApplyTouches;
			m_observers = new SimObservers(this);
			// No seed: what a controller sees must not tell an acceptance attempt
			// apart (the grader knows its seeds; rs_sim.py guides).
			Record("Launch", new JObject { ["level"] = Level, ["blueprint"] = Blueprint });
		}

		// Runs frames until n have run, the attempt ends or one of the `until`
		// event types was recorded.
		public IEnumerator Step(int count, ICollection<string> until)
		{
			SimHost.Require(!Ended, $"The attempt has ended ({EndReason}).");
			for (int i = 0; i < count; i++)
			{
				int recorded = Events.Count;
				Frame++;
				m_physics.BeginHostFrame(Frame);
				yield return NextFrame();
				// The step runs in the fixed-update phase, as in the game and the
				// Editor; stepping here instead would move it after Update.
				SimHost.Require(m_physics.Steps == Frame || GameTime.IsPaused(),
					$"Expected physics step {Frame}, got {m_physics.Steps}.");
				// Ids are assigned every frame, whether or not a query asks for
				// them, so a later describe cannot renumber an earlier observation.
				Ids.IndexRoots();
				Hashes.Add(m_physics.Hash);
				m_observers.Observe();
				if (Manager.HasCompleted && !m_completed)
				{
					m_completed = true;
					m_completionTime = Manager.CompletionTime;
					m_challengeResults = Challenges();
				}
				if (Manager.HasCompleted)
				{
					End("goal");
				}
				else if (Manager.gameState == LevelManager.GameState.Building)
				{
					// Name what sent the attempt back (PigOutOfBounds, a UIEvent).
					var recent = string.Join(",", Events.Skip(recorded).Select(item => (string)item["type"]));
					End(recent.Length == 0 ? "building" : $"building ({recent})");
				}
				else if (GameTime.IsPaused())
				{
					End("paused");
				}
				else if (Frame >= MaxFrames)
				{
					End("maxFrames");
				}
				if (Ended || (until.Count != 0 && Events.Skip(recorded).Any(e => until.Contains((string)e["type"]))))
				{
					yield break;
				}
			}
		}

		// The next frame, with the real-time clock one fixed step on.
		private object NextFrame()
		{
			ReplayFixture.RealTime += m_timestep;
			return null;
		}

		public void Queue(JObject action)
		{
			SimHost.Require(!Ended, $"The attempt has ended ({EndReason}).");
			string kind = (string)action["action"];
			SimHost.Require(kind == "gadget" || kind == "touch", $"Unknown action {kind}; a player can press a run-bar gadget or touch a part.");
			if (kind == "gadget")
			{
				ParsePart(action["type"], "type");
				if (action["direction"] != null && action["direction"].Type != JTokenType.Null)
				{
					SimHost.ParseEnum<BasePart.Direction>(action["direction"], "direction");
				}
			}
			else
			{
				SimHost.Require(action["part"]?.Type == JTokenType.String && !string.IsNullOrEmpty((string)action["part"]),
					"A touch needs a part id.");
				if (action["point"] != null && action["point"].Type != JTokenType.Null)
				{
					SimHost.Require(action["point"] is JArray point && point.Count == 2 &&
						point.All(value => value.Type == JTokenType.Integer || value.Type == JTokenType.Float),
						"A touch point is [x, y] in world units.");
				}
			}
			int delay = 0;
			if (action["delay"] != null && action["delay"].Type != JTokenType.Null)
			{
				SimHost.Require(action["delay"].Type == JTokenType.Integer && (int)action["delay"] >= 0 && (int)action["delay"] <= MaxInputDelay,
					$"An action's delay is a number of frames from 0 to {MaxInputDelay}.");
				delay = (int)action["delay"];
			}
			m_schedule[action] = (Frame + 1, Frame + 1 + delay);
			m_pending.Add(action);
		}

		// A delayed action waits in the queue, in its place, until its frame.
		private bool Due(JObject action)
		{
			return !m_schedule.TryGetValue(action, out var when) || when.Due <= Frame;
		}

		// The run-bar button a player would press, activated as its press
		// activates it (Button.OnActivate, GadgetControlEvent), with the
		// UserInputEvent a pointer press on a widget sends.
		private void ApplyGadgets()
		{
			// The player's input pump and the Editor's GuiManager.Update can both
			// reach this hook in one frame; only the first call may act.
			if (m_lastInputFrame == Time.frameCount)
			{
				return;
			}
			m_lastInputFrame = Time.frameCount;
			if (m_playPending)
			{
				m_playPending = false;
				EventManager.Send(new UIEvent(UIEvent.Type.Play));
				// A real Play can be refused while ConstructionUI believes a drag
				// is active. The host blocks all real pointers, so in this context
				// there is no drag: start the built contraption if the event did
				// not. Fans and freezers already saw the Play event above.
				if (!Running && Manager != null && Manager.gameState == LevelManager.GameState.Building)
				{
					Manager.SetGameState(LevelManager.GameState.Running);
				}
			}
			if (Ended || Manager == null)
			{
				return;
			}
			for (int i = 0; i < m_pending.Count; i++)
			{
				var action = m_pending[i];
				if ((string)action["action"] != "gadget" || !Due(action))
				{
					continue;
				}
				// Matched by name: an enum member name stands for the button of
				// that member, as when the action was parsed as the enum, and a
				// full ID for its part.
				string type = ParsePart(action["type"], "type");
				BasePart.Direction? direction = action["direction"] == null || action["direction"].Type == JTokenType.Null ?
					null : SimHost.ParseEnum<BasePart.Direction>(action["direction"], "direction");
				var buttons = Manager.InGameGUI.FlightMenu.ButtonList.Buttons;
				var visible = buttons.Where(button => button && SimIds.PartName(button.Id) == type &&
					(direction == null || button.m_direction == direction) && button.Enabled && button.gameObject.activeInHierarchy).ToList();
				// The run bar can be a frame behind the level in a player. Give it
				// five frames before calling the button genuinely unavailable.
				if (visible.Count == 0 && Frame < 5)
				{
					continue;
				}
				m_pending.RemoveAt(i--);
				if (visible.Count != 1)
				{
					var shown = buttons.Where(button => button && button.Enabled && button.gameObject.activeInHierarchy)
						.Select(button => $"{SimIds.PartName(button.Id)}/{button.m_direction}");
					Reject(action, visible.Count == 0 ? $"No run-bar button {type}{(direction == null ? "" : "/" + direction)} is shown; shown: {string.Join(", ", shown)}." :
						$"{visible.Count} run-bar buttons match {type}; give the direction ({string.Join(", ", visible.Select(button => button.m_direction))}).");
					continue;
				}
				var pressed = visible[0];
				try
				{
					pressed.Activate();
					EventManager.Send(default(UserInputEvent));
				}
				catch (Exception e)
				{
					Reject(action, $"The gadget action threw {e.GetType().Name}: {e.Message}");
					continue;
				}
				Log(action, new JObject { ["type"] = SimIds.PartName(pressed.Id), ["direction"] = pressed.m_direction.ToString() });
			}
		}

		// A touch goes where Contraption.Update sends a pointer's: the game's own
		// hit test must give the part asked for, at a point the camera shows.
		private void ApplyTouches(Contraption contraption)
		{
			if (Ended || Manager == null || contraption != Running)
			{
				return;
			}
			int appliedTouches = 0;
			for (int i = 0; i < m_pending.Count && appliedTouches < 4; i++)
			{
				var action = m_pending[i];
				if ((string)action["action"] != "touch" || !Due(action))
				{
					continue;
				}
				m_pending.RemoveAt(i--);
				string id = (string)action["part"];
				var part = World.FindPart(id, out string problem);
				if (part == null)
				{
					Reject(action, problem);
					continue;
				}
				Vector3 point = part.transform.position;
				if (action["point"] is JArray at)
				{
					SimHost.Require(at.Count == 2, "A touch point is [x, y] in world units.");
					point = new Vector3((float)at[0], (float)at[1], 0f);
				}
				point.z = 0f;
				var camera = Camera.main;
				Vector3 viewport = camera.WorldToViewportPoint(point);
				if (viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f)
				{
					Reject(action, $"The point {Vec(point)} is off screen; a player cannot tap it.");
					continue;
				}
				// A real tap first goes through the UI raycast; a run-bar button or
				// any other widget takes it before the contraption sees the part.
				var gui = Singleton<GuiManager>.Instance;
				if (gui != null && gui.WidgetAtScreenPoint(camera.WorldToScreenPoint(point)) != null)
				{
					Reject(action, $"A UI element takes the tap at {Vec(point)}.");
					continue;
				}
				var hit = contraption.PartUnderTouch(point);
				if (hit != part)
				{
					Reject(action, hit == null ? $"No part is under {Vec(point)}." : $"A tap at {Vec(point)} reaches {Ids.Id(hit)}, not {id}.");
					continue;
				}
				try
				{
					part.ProcessTouch(point);
					EventManager.Send(default(UserInputEvent));
				}
				catch (Exception e)
				{
					Reject(action, $"The touch action threw {e.GetType().Name}: {e.Message}");
					continue;
				}
				Log(action, new JObject { ["point"] = new JArray(point.x, point.y) });
				appliedTouches++;
			}
		}

		private static string Vec(Vector3 point) => string.Format(CultureInfo.InvariantCulture, "({0}, {1})", point.x, point.y);

		// "issued" is the frame the controller asked for, which a rewind replays
		// the action at; "frame" is the one it applied in.
		private JObject Entry(JObject action)
		{
			int issued = m_schedule.TryGetValue(action, out var when) ? when.Issued : Frame;
			m_schedule.Remove(action);
			return new JObject { ["frame"] = Frame, ["issued"] = issued, ["action"] = action.DeepClone() };
		}

		private void Log(JObject action, JObject applied)
		{
			var entry = Entry(action);
			entry["applied"] = applied;
			ActionLog.Add(entry);
			Record("Action", entry.DeepClone() as JObject);
		}

		private void Reject(JObject action, string reason)
		{
			var entry = Entry(action);
			entry["rejected"] = reason;
			ActionLog.Add(entry);
			Record("ActionRejected", entry.DeepClone() as JObject);
			m_pending.Clear();
			m_schedule.Clear();
			End("rejected");
		}

		public void Record(string type, JObject data)
		{
			m_eventCounts.TryGetValue(type, out int count);
			m_eventCounts[type] = count + 1;
			Events.Add(new JObject { ["frame"] = Frame, ["type"] = type, ["data"] = data });
		}

		// Every concrete EventManager event type, recorded when sent. The handler
		// only reads the event.
		private void Subscribe()
		{
			var method = typeof(SimAttempt).GetMethod(nameof(SubscribeTo), BindingFlags.Instance | BindingFlags.NonPublic);
			foreach (var type in typeof(EventManager).Assembly.GetTypes())
			{
				if (typeof(EventManager.Event).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract && !type.ContainsGenericParameters)
				{
					method.MakeGenericMethod(type).Invoke(this, null);
				}
			}
		}

		private void SubscribeTo<T>() where T : EventManager.Event
		{
			EventManager.OnEvent<T> handler = data => Record(typeof(T).Name, EventData(data));
			EventManager.Connect(handler);
			m_unsubscribe.Add(() => EventManager.Disconnect(handler));
		}

		private JObject EventData(object data)
		{
			var result = new JObject();
			foreach (var field in data.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
			{
				result[field.Name] = Ids.Value(field.GetValue(data), 1);
			}
			return result;
		}

		// Each challenge through its own IsCompleted, as LevelComplete reads it.
		// The fixture's save folder is fresh and its completion screen is off, so
		// no star from an earlier save or attempt counts.
		public JArray Challenges()
		{
			return new JArray(Manager.Challenges.OrderBy(challenge => challenge.ChallengeNumber).Select(challenge => new JObject
			{
				["number"] = challenge.ChallengeNumber,
				["type"] = challenge.Type.ToString(),
				["class"] = challenge.GetType().Name,
				["completed"] = challenge.IsCompleted(),
			}));
		}

		// What `rs_sim.py coverage` needs to rule out challenges that no allowed
		// action can complete: the part types of the fixed prototype, which
		// DontUsePartChallenge reads, and of the running contraption at launch,
		// which TransportChallenge searches. Gadgets, touches and rope cuts
		// change neither list: the prototype is not built on while running, and
		// the running contraption only adds the extra balloons and sandbags its
		// own Initialize made at launch.
		public JObject Structure()
		{
			return new JObject
			{
				["protoPartTypes"] = PartTypes(Manager.ContraptionProto),
				["runningPartTypes"] = PartTypes(Running),
				["challenges"] = new JArray(Manager.Challenges.OrderBy(challenge => challenge.ChallengeNumber).Select(challenge => new JObject
				{
					["number"] = challenge.ChallengeNumber,
					["class"] = challenge.GetType().Name,
					["partType"] = challenge switch
					{
						// The serialized enum's name, as ToString() gave it.
						DontUsePartChallenge dontUse => LegacyPartIds.SaveName(dontUse.m_partType).ToString(),
						TransportChallenge transport => LegacyPartIds.SaveName(transport.partToTransport).ToString(),
						_ => null,
					},
				})),
			};
		}

		// A part an action names, as the name the replay tools print
		// (SimIds.PartName): a BasePart.PartType member name, parsed as
		// SimHost.ParseEnum parses it (no number), or the full ID of a part the
		// registry holds, which a mod's part needs.
		internal static string ParsePart(JToken token, string name)
		{
			string text = token?.Type == JTokenType.String ? (string)token : null;
			if (text != null && text.IndexOf(':') >= 0 && ResourceId.TryParse(text, out ResourceId id))
			{
				SimHost.Require(PartRegistry.Parts.TryGet(id, out _), $"Unknown {name} {token}; the game has no part {id}.");
				return SimIds.PartName(id);
			}
			return SimHost.ParseEnum<BasePart.PartType>(token, name).ToString();
		}

		private static JArray PartTypes(Contraption contraption)
		{
			return new JArray(contraption.Parts.Where(part => part).Select(part => SimIds.PartName(part.Id))
				.Distinct().OrderBy(name => name, StringComparer.Ordinal));
		}

		public JObject Result()
		{
			return new JObject
			{
				["level"] = Level,
				["blueprint"] = Blueprint,
				["seed"] = Seed,
				["frame"] = Frame,
				["ended"] = EndReason,
				["completed"] = m_completed,
				["completionTime"] = m_completed ? (JToken)m_completionTime : null,
				["challenges"] = m_completed ? m_challengeResults.DeepClone() : Challenges(),
				["actions"] = new JArray(ActionLog.Select(entry => entry.DeepClone())),
				["eventCounts"] = JObject.FromObject(m_eventCounts.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value)),
				["hash"] = Hashes.Count == 0 ? null : Hashes[Hashes.Count - 1].ToString("x16", CultureInfo.InvariantCulture),
			};
		}

		public void End(string reason)
		{
			if (!Ended)
			{
				EndReason = reason;
				Record("End", new JObject { ["reason"] = reason });
			}
		}

		// Unloads the attempt's scene and puts the session back as it was.
		public IEnumerator Unload()
		{
			End("controller");
			foreach (var action in m_unsubscribe)
			{
				action();
			}
			m_unsubscribe.Clear();
			if (ReplayAttempt.Current == m_physics)
			{
				ReplayAttempt.Current = null;
			}
			ReplayFixture.HudInput = null;
			ReplayFixture.ContraptionInput = null;
			ReplayFixture.Scene = null;
			ReplayFixture.AttemptSeed = null;
			ReplayFixture.RealTime = null;
			if (Scene.IsValid() && Scene.isLoaded)
			{
				SceneManager.SetActiveScene(m_staging);
				Time.timeScale = 0;
				yield return SceneManager.UnloadSceneAsync(Scene);
			}
		}
	}
}
