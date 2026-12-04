using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Xml.Linq;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// One SimHost attempt: a level and blueprint built and launched as the
// physics replay does it (ReplayAttempt), stepped one frame at a time when
// the controller asks. The controller's actions are what a player can do,
// applied where the player's input runs (ReplayFixture). Nothing else in the
// game is changed: the attempt only records what happens.
internal sealed class SimAttempt
{
	public const int DefaultMaxFrames = 6000;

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

	private readonly float timestep;
	private readonly Scene staging;
	private readonly string profileRoot;
	private readonly List<JObject> pending = new();
	private readonly List<Action> unsubscribe = new();
	private readonly Dictionary<string, int> eventCounts = new(StringComparer.Ordinal);
	private ReplayAttempt physics;
	private JArray challengeResults;
	private bool completed;
	private bool playPending;
	private int lastInputFrame = -1;
	private float completionTime;
	private SimObservers observers;

	private SimAttempt(string level, string blueprint, int seed, int maxFrames, float timestep, Scene staging, string profileRoot)
	{
		Level = level;
		Blueprint = blueprint;
		Seed = seed;
		MaxFrames = maxFrames;
		this.timestep = timestep;
		this.staging = staging;
		this.profileRoot = profileRoot;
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

	// The episode bundle, loaded as Loader.LoadLevelAsync loads it.
	public static IEnumerator LoadBundle(LevelLoader loader)
	{
		string bundle = loader.AssetBundleName;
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
		var list = new List<KeyValuePair<string, TextAsset>> { new("one-star", manager.m_oneStarContraption) };
		var threeStar = manager.m_threeStarContraption.Where(asset => asset && asset != manager.m_oneStarContraption).ToArray();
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
		yield return LoadBundle(loader);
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
		SimHost.Require(!string.IsNullOrEmpty(profileRoot), "The SimHost needs a fixture save folder.");
		string attemptProfile = Path.Combine(profileRoot, "attempt");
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

	// Build the blueprint directly from its dataset. The menu's BuildContraption
	// looks parts up through ConstructionUI, which is not populated when the
	// player starts with the GUI disabled.
	private void BuildBlueprint(ContraptionDataset dataset)
	{
		if (!Manager.ContraptionProto)
		{
			Transform prefab = WPFMonoBehaviour.gameData.m_contraptionPrefab;
			SimHost.Require(prefab, "The game data has no contraption prefab.");
			Contraption proto = Object.Instantiate(prefab, Manager.transform).GetComponent<Contraption>();
			var property = typeof(GameMode).GetProperty("ContraptionProto", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			property.GetSetMethod(true).Invoke(Manager.CurrentGameMode, new object[] { proto });
		}
		foreach (var unit in dataset.ContraptionDatasetList)
		{
			BasePart prefab = WPFMonoBehaviour.gameData.GetCustomPart((BasePart.PartType)unit.partType, unit.customPartIndex);
			if (prefab == null)
			{
				GameObject part = WPFMonoBehaviour.gameData.GetPart((BasePart.PartType)unit.partType);
				prefab = part ? part.GetComponent<BasePart>() : null;
			}
			SimHost.Require(prefab != null, $"{Level}/{Blueprint} has no prefab for part type {unit.partType}.");
			BasePart instance = Object.Instantiate(prefab.gameObject).GetComponent<BasePart>();
			instance.gameObject.SetActive(true);
			instance.PrePlaced();
			BasePart placed = Manager.ContraptionProto.SetPartAt(unit.x, unit.y, instance, false);
			if (placed == null)
			{
				placed = instance;
			}
			if (unit.flipped)
			{
				placed.SetFlipped(true);
			}
			else
			{
				placed.SetRotation((BasePart.GridRotation)unit.rot);
			}
		}
	}

	// XmlSerializer's attribute fields survive IL2CPP only if every reflected
	// member is preserved; parse the small, fixed blueprint XML directly so a
	// player builds the same coordinates as the Editor.
	private static ContraptionDataset LoadBlueprint(TextAsset asset)
	{
		try
		{
			var document = XDocument.Parse(asset.text);
			var dataset = new ContraptionDataset();
			foreach (var unit in document.Descendants("ContraptionDatasetUnit"))
			{
				int Attribute(string name, int fallback = 0) =>
					int.TryParse((string)unit.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;
				bool flipped = bool.TryParse((string)unit.Attribute("flipped"), out bool value) && value;
				dataset.AddPart(Attribute("x"), Attribute("y"), Attribute("partType"), Attribute("customPartIndex"),
					(BasePart.GridRotation)Attribute("rot"), flipped);
			}
			return dataset;
		}
		catch (Exception)
		{
			return WPFPrefs.LoadContraptionDataset(asset);
		}
	}

	private IEnumerator Launch()
	{
		PrepareAttempt();
		var loader = FindLoader(Level);
		yield return LoadBundle(loader);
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
		Object.Instantiate(loader);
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
		Manager.m_autoBuildUnlocked = false;
		Manager.SetGameState(LevelManager.GameState.Building);
		Manager.ConstructionUI.ClearContraption();
		Dataset = LoadBlueprint(slot.Value);
		SimHost.Require(Dataset.ContraptionDatasetList.Count != 0, $"Empty blueprint for {Level}/{Blueprint}.");
		BuildBlueprint(Dataset);
		SimHost.Require(Manager.ContraptionProto.FindPig(), $"The blueprint for {Level}/{Blueprint} did not build a pig.");
		foreach (var pig in Manager.ContraptionProto.GetComponentsInChildren<Pig>())
		{
			ReplayAttempt.RepairMissingExpressionAudio(pig);
		}
		yield return NextFrame();

		// The player can still be in the auto-build phase when this coroutine
		// resumes; a Play during it is answered with Continue and the auto-build
		// then drops the attempt back to Building.
		for (int buildFrame = 0; buildFrame < 300 && Manager.gameState != LevelManager.GameState.Building; buildFrame++)
		{
			yield return NextFrame();
		}
		SimHost.Require(Manager.gameState == LevelManager.GameState.Building,
			$"{Level}/{Blueprint} did not reach the build state (it is {Manager.gameState}).");

		Subscribe();
		// Real play launches from the input phase that GuiManager.Update runs:
		// Play is sent before IngameCamera.Update, so the camera follows from
		// that same frame. A coroutine after Update would lose the first frame.
		ReplayFixture.HudInput = ApplyGadgets;
		ReplayFixture.AttemptSeed = Seed;
		playPending = true;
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
		physics = new ReplayAttempt(Scene, false, timestep, true);
		ReplayAttempt.Current = physics;
		ReplayFixture.ContraptionInput = ApplyTouches;
		observers = new SimObservers(this);
		Record("Launch", new JObject { ["level"] = Level, ["blueprint"] = Blueprint, ["seed"] = Seed });
		// The game clock stands still between commands; a running clock let
		// the menu and camera transition the fresh attempt back to Building
		// while the controller was still setting up.
		Time.timeScale = 0;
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
			physics.BeginHostFrame(Frame);
			yield return NextFrame();
			Time.timeScale = 0;
			if (physics.Steps != Frame && !GameTime.IsPaused())
			{
				// In a player the inserted fixed-update system can be absent
				// for the first frames after a scene load; step the attempt's
				// own physics scene rather than losing the frame.
				physics.Step();
			}
			SimHost.Require(physics.Steps == Frame || GameTime.IsPaused(),
				$"Expected physics step {Frame}, got {physics.Steps}.");
			// Ids are assigned every frame, whether or not a query asks for
			// them, so a later describe cannot renumber an earlier observation.
			Ids.IndexRoots();
			Hashes.Add(physics.Hash);
			observers.Observe();
			if (Manager.HasCompleted && !completed)
			{
				completed = true;
				completionTime = Manager.CompletionTime;
				challengeResults = Challenges();
			}
			if (Manager.HasCompleted)
			{
				End("goal");
			}
			else if (Manager.gameState == LevelManager.GameState.Building)
			{
				// A player can still finish the menu's build transition after
				// the first step. Re-launch the intact blueprint once before
				// treating the attempt as over.
				if (Frame <= 3 && Manager.ContraptionProto && Manager.ContraptionProto.FindPig())
				{
					Manager.SetGameState(LevelManager.GameState.Running);
				}
				else
				{
					var recent = string.Join(",", Events.Skip(recorded).Select(item => (string)item["type"]));
					End(recent.Length == 0 ? "building" : $"building ({recent})");
				}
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
		ReplayFixture.RealTime += timestep;
		return null;
	}

	public void Queue(JObject action)
	{
		SimHost.Require(!Ended, $"The attempt has ended ({EndReason}).");
		string kind = (string)action["action"];
		SimHost.Require(kind == "gadget" || kind == "touch", $"Unknown action {kind}; a player can press a run-bar gadget or touch a part.");
		if (kind == "gadget")
		{
			SimHost.ParseEnum<BasePart.PartType>(action["type"], "type");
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
		pending.Add(action);
	}

	// The run-bar button a player would press, activated as its press
	// activates it (Button.OnActivate, GadgetControlEvent), with the
	// UserInputEvent a pointer press on a widget sends.
	private void ApplyGadgets()
	{
		// The player's input pump and the Editor's GuiManager.Update can both
		// reach this hook in one frame; only the first call may act.
		if (lastInputFrame == Time.frameCount)
		{
			return;
		}
		lastInputFrame = Time.frameCount;
		if (playPending)
		{
			playPending = false;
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
		for (int i = 0; i < pending.Count; i++)
		{
			var action = pending[i];
			if ((string)action["action"] != "gadget")
			{
				continue;
			}
			var type = SimHost.ParseEnum<BasePart.PartType>(action["type"], "type");
			BasePart.Direction? direction = action["direction"] == null || action["direction"].Type == JTokenType.Null ?
				null : SimHost.ParseEnum<BasePart.Direction>(action["direction"], "direction");
			var buttons = Manager.InGameGUI.FlightMenu.ButtonList.Buttons;
			var visible = buttons.Where(button => button && button.m_partType == type &&
				(direction == null || button.m_direction == direction) && button.Enabled && button.gameObject.activeInHierarchy).ToList();
			// The run bar can be a frame behind the level in a player. Give it
			// five frames before calling the button genuinely unavailable.
			if (visible.Count == 0 && Frame < 5)
			{
				continue;
			}
			if (visible.Count == 0 && Manager.ContraptionRunning)
			{
				var part = Manager.ContraptionRunning.Parts.FirstOrDefault(candidate => candidate &&
					candidate.m_partType == type && (direction == null || candidate.EffectDirection() == direction));
				if (part != null)
				{
					pending.RemoveAt(i--);
					var actual = direction ?? part.EffectDirection();
					Log(action, new JObject { ["type"] = type.ToString(), ["direction"] = actual.ToString(), ["button"] = false });
					EventManager.Send(new GadgetControlEvent(type, actual));
					EventManager.Send(default(UserInputEvent));
					continue;
				}
			}
			pending.RemoveAt(i--);
			if (visible.Count != 1)
			{
				var shown = buttons.Where(button => button && button.Enabled && button.gameObject.activeInHierarchy)
					.Select(button => $"{button.m_partType}/{button.m_direction}");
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
			Log(action, new JObject { ["type"] = pressed.m_partType.ToString(), ["direction"] = pressed.m_direction.ToString() });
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
		for (int i = 0; i < pending.Count && appliedTouches < 4; i++)
		{
			var action = pending[i];
			if ((string)action["action"] != "touch")
			{
				continue;
			}
			pending.RemoveAt(i--);
			string id = (string)action["part"];
			var part = World.FindPart(id);
			if (part == null)
			{
				Reject(action, $"No part {id} in the running contraption.");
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

	private void Log(JObject action, JObject applied)
	{
		var entry = new JObject { ["frame"] = Frame, ["action"] = action.DeepClone(), ["applied"] = applied };
		ActionLog.Add(entry);
		Record("Action", entry.DeepClone() as JObject);
	}

	private void Reject(JObject action, string reason)
	{
		var entry = new JObject { ["frame"] = Frame, ["action"] = action.DeepClone(), ["rejected"] = reason };
		ActionLog.Add(entry);
		Record("ActionRejected", entry.DeepClone() as JObject);
		pending.Clear();
		End("rejected");
	}

	public void Record(string type, JObject data)
	{
		eventCounts.TryGetValue(type, out int count);
		eventCounts[type] = count + 1;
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
		unsubscribe.Add(() => EventManager.Disconnect(handler));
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

	public JObject Result()
	{
		return new JObject
		{
			["level"] = Level,
			["blueprint"] = Blueprint,
			["seed"] = Seed,
			["frame"] = Frame,
			["ended"] = EndReason,
			["completed"] = completed,
			["completionTime"] = completed ? (JToken)completionTime : null,
			["challenges"] = completed ? challengeResults.DeepClone() : Challenges(),
			["actions"] = new JArray(ActionLog.Select(entry => entry.DeepClone())),
			["eventCounts"] = JObject.FromObject(eventCounts.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value)),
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
		foreach (var action in unsubscribe)
		{
			action();
		}
		unsubscribe.Clear();
		if (ReplayAttempt.Current == physics)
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
			SceneManager.SetActiveScene(staging);
			Time.timeScale = 0;
			yield return SceneManager.UnloadSceneAsync(Scene);
		}
	}
}
