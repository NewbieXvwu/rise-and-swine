using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RiseAndSwine.Core;
using RiseAndSwine.ModLoader;
using RiseAndSwine.Online;
using RiseAndSwine.Presentation;
using RiseAndSwine.Ui;
using Unity.IntegerTime;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace RiseAndSwine.Replay
{
	/// <summary>
	/// The lockstep simulation host for guide controllers
	/// (tools/physics-replay/sim/rs_sim.py). It is player code that does nothing
	/// until Run is started: the Editor starts it from PhysicsReplay.BeginSimHost,
	/// a headless player will start it from its command line.
	///
	/// A controller connects to 127.0.0.1:&lt;port&gt; and sends one JSON object per
	/// line; the host answers each with one line. Between frames the host waits
	/// for the controller in the frame's coroutine phase and runs nothing else:
	/// no frame, no fixed step and no clock advances while it waits, however
	/// long. Frames run only for "load" and "step", one fixed physics step each,
	/// with the clock of the physics replay.
	///
	/// The game clock stands still outside attempts, and a fresh load launches
	/// at a fixed tick, as strict replay does. Game code subtracts float times
	/// (Bellows, rockets: Time.time - start), so an attempt repeats bit for bit
	/// only from the same launch tick, and the clock cannot go back: a Play
	/// session (or player process) runs one fresh attempt. A fresh load in a
	/// session whose clock has moved on answers "restart" and ends Run; the
	/// Editor starts a new Play session (PhysicsReplayTests) and the controller
	/// reconnects. "fresh": false loads at the current clock instead: quicker,
	/// a valid game run, but not repeatable.
	///
	/// Commands ("cmd"): hello, inventory, load, step, act, state, get, describe,
	/// screenshot, result, hashes, end, shutdown. See the README.
	/// </summary>
	public static class SimHost
	{
		private const int MaxLineLength = 1024 * 1024;
		public const int DefaultPort = 47610;
		public const int ProtocolVersion = 1;
		// The frame rate cap while hosting: high enough never to wait (a frame
		// takes milliseconds), but not int.MaxValue, whose interval rounds to
		// zero in a macOS player's run-loop timer and stops it with SIGTRAP.
		// The frame's length comes from captureDeltaTime, so hashes do not
		// depend on it.
		private const int UncappedFrameRate = 1000000;

		// Render only every this many frames, so in practice a frame is drawn
		// only when a screenshot asks for one.
		private const int ScreenshotOnlyRenderInterval = 1000;

		// How long to wait for the asset bundles to initialize, in seconds.
		private const int BundleInitTimeoutSeconds = 30;

		// Logged once per run; the sandbox smoke requires it in every player log.
		// These are all the game's online services: the fork has no ads, IAP,
		// analytics, news or cloud save code, and Bundle reads local files.
		private const string OfflineMessage = "SimHost offline: kept off NetworkManager reachability checks, " +
			"PlayFab (login, title data, leaderboards, statistics, user data, cloud script) and HatchManager login";

		private static readonly JsonLoadSettings s_strict = new() { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error };

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			StopRequested = false;
			RestartRequested = false;
		}

		// Ends Run once no controller is connected, as "shutdown" does.
		public static bool StopRequested { get; set; }

		// Set when Run ended because a controller asked for a fresh clock.
		public static bool RestartRequested { get; private set; }

		// The game session every host starts, in the Editor and in a player: the
		// persistent singletons without the splash and the menu, which would
		// otherwise live on beside the attempt (a menu pig reports PigOutOfBounds
		// against the level's camera limits), and no account to log in to.
		public static void StartGameSession(GameObject singletonSpawner)
		{
			Require(singletonSpawner, "No SingletonSpawner prefab to start the game session from.");
			UnityEngine.Object.Instantiate(singletonSpawner);
			Singleton<GuiManager>.Instance.IsEnabled = false;
			Singleton<HatchManager>.Instance.enabled = false;
		}

		// Runs a coroutine with its nested iterators stepped in place: a nested
		// iterator that ends without yielding lets its parent go on in the same
		// frame, and only a real yield ends the frame. Unity's own nesting resumes
		// the parent a frame later, so every host command would cost a frame and
		// move the game clock; the host must spend frames only on load and step.
		// An exception ends the run: the iterators waiting on the thrower run
		// their finally blocks and `failed` gets it.
		public static IEnumerator Flatten(IEnumerator run, Action<Exception> failed)
		{
			var stack = new Stack<IEnumerator>();
			stack.Push(run);
			try
			{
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
					catch (Exception e)
					{
						stack.Pop();
						while (stack.Count > 0)
						{
							(stack.Pop() as IDisposable)?.Dispose();
						}
						failed(e);
						yield break;
					}
					if (current is IEnumerator nested)
					{
						stack.Push(nested);
						continue;
					}
					yield return current;
				}
			}
			finally
			{
				// Disposed before the run ended: run the nested iterators'
				// finally blocks, innermost first, as a plain coroutine would.
				while (stack.Count > 0)
				{
					(stack.Pop() as IDisposable)?.Dispose();
				}
			}
		}

		public static IEnumerator Run(int port, Action startSession)
		{
			var priorLoop = PlayerLoop.GetCurrentPlayerLoop();
			var hostLoop = PlayerLoop.GetCurrentPlayerLoop();
			Require(ReplayAttempt.InsertPhysicsStep(ref hostLoop), "Unity's fixed-update loop has no 3D physics phase.");
			Require(AppendEndOfFrame(ref hostLoop), "Unity's player loop has no PostLateUpdate phase.");
			var oldSimulation = Physics.simulationMode;
			var oldRandom = Random.state;
			var oldCapture = Time.captureDeltaTimeRational;
			float oldMaximum = Time.maximumDeltaTime;
			int oldVSync = QualitySettings.vSyncCount;
			int oldRenderInterval = OnDemandRendering.renderFrameInterval;
			int oldFrameRate = Application.targetFrameRate;
			bool oldBackground = Application.runInBackground;
			bool oldIgnoreFocusLoss = ReplayFixture.IgnoreFocusLoss;
			bool oldOffline = ReplayFixture.Offline;
			float oldScale = Time.timeScale;
			float timestep = Time.fixedDeltaTime;
			TcpListener listener = null;
			var connection = new Connection(timestep);
			bool startedSession = !SingletonSpawner.SpawnDone;
			StopRequested = false;
			RestartRequested = false;
			try
			{
				// The physics replay's clock: every frame advances the scaled clock by
				// exactly one fixed step (tools/physics-replay/README.md).
				Physics.simulationMode = SimulationMode.Script;
				// One result per physics step (ReplayJobWorkers).
				ReplayJobWorkers.RunOnMainThread();
				Time.captureDeltaTime = timestep;
				var clock = Time.captureDeltaTimeRational.Ticks;
				Time.captureDeltaTimeRational = new RationalTime(
					(long)Math.Round(timestep * (double)clock.Numerator / clock.Denominator), clock);
				Time.maximumDeltaTime = timestep;
				Time.timeScale = 0;
				connection.Interval = Time.captureDeltaTimeRational;
				PlayerLoop.SetPlayerLoop(hostLoop);
				// Frames are drawn only for screenshots.
				OnDemandRendering.renderFrameInterval = ScreenshotOnlyRenderInterval;
				// Before the session's singletons wake: NetworkManager and
				// PlayFabManager live in the SingletonSpawner, and HatchManager's
				// login (StartGameSession disables it) would go through both.
				ReplayFixture.Offline = true;
				ModSessionInfo modSession = ModLoaderRuntime.Session;
				if (!modSession.IsAutomation || modSession.LoadedModIds.Count != 0)
				{
					throw new InvalidOperationException(
						$"SimHost requires an Automation session with zero loaded mods (got {modSession.Kind}, {modSession.LoadedModIds.Count} mod(s)).");
				}
				Debug.Log($"[SimHost] modSession={modSession.Kind} loadedMods={modSession.LoadedModIds.Count}");
				Debug.Log(OfflineMessage);
				if (startedSession)
				{
					Require(startSession != null, "Start the SimHost in a running game session.");
					startSession();
				}
				Require(ReplayFixture.ProfilePath != null, "The SimHost needs the fixture's own save folder (ReplayFixture.ProfilePath).");
				connection.ProfileRoot = ReplayFixture.ProfilePath;
				Singleton<GuiManager>.Instance.IsEnabled = false;
				QualitySettings.vSyncCount = 0;
				Application.targetFrameRate = UncappedFrameRate;
				Application.runInBackground = true;
				ReplayFixture.IgnoreFocusLoss = true;
				double timeout = Time.realtimeSinceStartupAsDouble + BundleInitTimeoutSeconds;
				while (!Bundle.initialized && Time.realtimeSinceStartupAsDouble < timeout)
				{
					yield return null;
				}
				Require(Bundle.initialized, "Startup bundles failed to load from Assets/StreamingAssets/AssetBundles.");
				connection.Staging = SceneManager.GetActiveScene();

				listener = new TcpListener(IPAddress.Loopback, port);
				listener.Start();
				Debug.Log($"SimHost listening on 127.0.0.1:{port}");
				while (!connection.Shutdown && !connection.Restart && !StopRequested)
				{
					if (!listener.Pending())
					{
						yield return null;
						continue;
					}
					using (var client = listener.AcceptTcpClient())
					{
						client.NoDelay = true;
						yield return connection.Serve(client);
					}
				}
				RestartRequested = connection.Restart;
			}
			finally
			{
				listener?.Stop();
				connection.Abandon();
				PlayerLoop.SetPlayerLoop(priorLoop);
				Physics.simulationMode = oldSimulation;
				ReplayJobWorkers.Restore();
				Random.state = oldRandom;
				Time.captureDeltaTimeRational = oldCapture;
				Time.maximumDeltaTime = oldMaximum;
				QualitySettings.vSyncCount = oldVSync;
				OnDemandRendering.renderFrameInterval = oldRenderInterval;
				Application.targetFrameRate = oldFrameRate;
				Application.runInBackground = oldBackground;
				ReplayFixture.IgnoreFocusLoss = oldIgnoreFocusLoss;
				ReplayFixture.Offline = oldOffline;
				Time.timeScale = oldScale;
				// A session this host created must not leave the Editor's normal play
				// writing to the fixture's save folder.
				if (startedSession)
				{
					ReplayFixture.ProfilePath = null;
				}
			}
		}

		// Unity resumes WaitForEndOfFrame only on frames it draws, and the host draws one in
		// 1,000 at a frame count that depends on how long it waited for its controller. The dark
		// levels build their light colliders after the end of the frame that launched
		// (LightManager.UpdateLights), so they appeared at a different attempt frame from run to
		// run. A player that draws every frame builds them at the end of that frame; so does the host.
		private static bool AppendEndOfFrame(ref PlayerLoopSystem loop)
		{
			var systems = loop.subSystemList;
			int index = systems == null ? -1 : Array.FindIndex(systems, system => system.type == typeof(UnityEngine.PlayerLoop.PostLateUpdate));
			if (index < 0)
			{
				return false;
			}
			var phase = systems[index].subSystemList ?? Array.Empty<PlayerLoopSystem>();
			systems[index].subSystemList = phase.Append(new PlayerLoopSystem { type = typeof(SimHost), updateDelegate = EndOfFrame }).ToArray();
			return true;
		}

		private static void EndOfFrame()
		{
			var lights = LightManager.Instance;
			if (lights)
			{
				lights.RunPendingLightUpdates();
			}
		}

		internal static void Require(bool condition, string message)
		{
			if (!condition)
			{
				throw new InvalidOperationException(message);
			}
		}

		internal static T ParseEnum<T>(JToken token, string name) where T : struct, Enum
		{
			string text = token?.Type == JTokenType.String ? (string)token : null;
			Require(text != null && Enum.TryParse(text, false, out T value) && Enum.IsDefined(typeof(T), value) && !int.TryParse(text, out _),
				$"Unknown {name} {token}; known: {string.Join(", ", Enum.GetNames(typeof(T)))}.");
			Enum.TryParse(text, false, out T parsed);
			return parsed;
		}

		private sealed class Connection
		{
			// Socket send and read timeout in milliseconds; a client that stops
			// mid-message does not hang the host.
			private const int SocketTimeoutMilliseconds = 5000;

			// Frames the session's clock runs before the first attempt launches.
			private const int LaunchFrames = 64;

			// Screenshot size when the request does not give one.
			private const int DefaultScreenshotWidth = 1280;

			private const int DefaultScreenshotHeight = 720;

			private readonly float m_timestep;
			private SimAttempt m_attempt;
			private NetworkStream m_stream;
			private StreamWriter m_writer;

			public Scene Staging;
			public string ProfileRoot;
			public RationalTime Interval;
			public bool Shutdown { get; private set; }
			public bool Restart { get; private set; }

			// Whether an attempt has run on this session's clock.
			private bool m_clockUsed;

			public Connection(float timestep)
			{
				m_timestep = timestep;
			}

			public IEnumerator Serve(TcpClient client)
			{
				client.SendTimeout = SocketTimeoutMilliseconds;
				m_stream = client.GetStream();
				m_writer = new StreamWriter(m_stream, new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
				while (!Shutdown && !Restart)
				{
					// Blocks the frame: nothing in the game runs while the controller thinks.
					string line = ReadLine();
					if (line == null)
					{
						break;
					}
					JObject reply = null;
					Exception error = null;
					JObject request = null;
					try
					{
						request = JObject.Parse(line, s_strict);
					}
					catch (JsonException e)
					{
						error = e;
					}
					if (request != null)
					{
						// An exception ends the command, not the host.
						yield return Flatten(Handle(request, result => reply = result), e => error = e);
					}
					if (error != null)
					{
						reply = new JObject { ["ok"] = false, ["error"] = error is InvalidOperationException || error is JsonException ? error.Message : error.ToString() };
						if (m_attempt != null && !m_attempt.Ended && !(error is InvalidOperationException))
						{
							m_attempt.End("error");
						}
					}
					if (reply["ok"] == null && reply["restart"] != null)
					{
						reply["ok"] = false;
						reply["error"] = "This session's clock has run an attempt; reconnect for a fresh one.";
					}
					reply["ok"] ??= true;
					try
					{
						m_writer.WriteLine(reply.ToString(Formatting.None));
					}
					catch (IOException)
					{
						break;
					}
				}
				CloseStreams();
				// A controller that goes away takes its attempt with it.
				if (m_attempt != null)
				{
					yield return m_attempt.Unload();
					m_attempt = null;
				}
			}

			// Reads one line, with no timeout while the client is idle and a
			// five-second timeout only after a partial line has started. A whole
			// line longer than MaxLineLength closes the session.
			private string ReadLine()
			{
				var bytes = new List<byte>();
				bool started = false;
				m_stream.ReadTimeout = System.Threading.Timeout.Infinite;
				while (true)
				{
					int value;
					try
					{
						value = m_stream.ReadByte();
					}
					catch (IOException)
					{
						return null;
					}
					if (value < 0)
					{
						return null;
					}
					if (!started)
					{
						started = true;
						m_stream.ReadTimeout = SocketTimeoutMilliseconds;
					}
					if (value == '\n')
					{
						m_stream.ReadTimeout = System.Threading.Timeout.Infinite;
						return Encoding.UTF8.GetString(bytes.ToArray());
					}
					if (value == '\r')
					{
						continue;
					}
					if (bytes.Count >= MaxLineLength)
					{
						return null;
					}
					bytes.Add((byte)value);
				}
			}

			private void CloseStreams()
			{
				m_stream?.Dispose();
				m_writer?.Dispose();
				m_stream = null;
				m_writer = null;
			}

			public void Abandon()
			{
				CloseStreams();
				if (m_attempt != null)
				{
					// The host is ending with an error: leave no hook behind.
					ReplayFixture.HudInput = null;
					ReplayFixture.ContraptionInput = null;
					ReplayFixture.Scene = null;
					ReplayFixture.RealTime = null;
					ReplayFixture.AttemptSeed = null;
					ReplayAttempt.Current = null;
					if (m_attempt.Scene.IsValid() && m_attempt.Scene.isLoaded)
					{
						SceneManager.SetActiveScene(Staging);
						SceneManager.UnloadSceneAsync(m_attempt.Scene);
					}
					m_attempt = null;
				}
			}

			private IEnumerator Handle(JObject request, Action<JObject> done)
			{
				string command = (string)request["cmd"];
				var reply = new JObject();
				switch (command)
				{
					case "hello":
						Only(request, "cmd");
						ModSessionInfo sessionInfo = ModLoaderRuntime.Session;
						var loadedModsArray = new JArray();
						for (int i = 0; i < sessionInfo.LoadedModIds.Count; i++)
						{
							loadedModsArray.Add(sessionInfo.LoadedModIds[i]);
						}
						reply["protocol"] = ProtocolVersion;
						reply["unity"] = Application.unityVersion;
						reply["platform"] = Application.platform.ToString();
						reply["timestep"] = m_timestep;
						reply["modSession"] = new JObject
						{
							["kind"] = sessionInfo.Kind.ToString(),
							["profileName"] = sessionInfo.ProfileName ?? string.Empty,
							["loadedModIds"] = loadedModsArray,
						};
						break;
					case "inventory":
					{
						Only(request, "cmd", "level");
						yield return EndAttempt();
						JArray list = null;
						yield return SimAttempt.Inventory(Text(request, "level"), Staging, result => list = result);
						reply["blueprints"] = list;
						break;
					}
					case "load":
					{
						Only(request, "cmd", "level", "blueprint", "seed", "maxFrames", "fresh");
						bool fresh = request["fresh"] == null || (bool)request["fresh"];
						yield return EndAttempt();
						if (fresh && m_clockUsed)
						{
							reply["restart"] = true;
							Restart = true;
							break;
						}
						if (!m_clockUsed)
						{
							// Every fresh attempt launches from this tick, the strict
							// replay's start, so it repeats bit for bit. The acceptance run
							// varies attempts after the launch instead (rs_sim.py
							// Perturbation): the game starts the level and the contraption
							// at Play, so a later launch tick moved only float rounding.
							yield return AdvanceClock(Interval.Count * LaunchFrames);
						}
						m_clockUsed = true;
						string level = Text(request, "level");
						string blueprint = Text(request, "blueprint");
						int seed = Int(request, "seed");
						int maxFrames = request["maxFrames"] == null ? SimAttempt.DefaultMaxFrames : Int(request, "maxFrames");
						Require(maxFrames > 0, "maxFrames must be positive.");
						yield return SimAttempt.Load(level, blueprint, seed, maxFrames, m_timestep, Staging, ProfileRoot, loaded => m_attempt = loaded);
						reply["frame"] = m_attempt.Frame;
						reply["fresh"] = fresh;
						reply["launchTicks"] = Time.timeAsRational.Count;
						reply["structure"] = m_attempt.Structure();
						reply["events"] = NewEvents();
						break;
					}
					case "step":
					{
						Only(request, "cmd", "frames", "until");
						var running = Current();
						int frames = request["frames"] == null ? 1 : Int(request, "frames");
						Require(frames > 0, "frames must be positive.");
						var until = request["until"] == null ? new List<string>() : request["until"].Values<string>().ToList();
						yield return running.Step(frames, until);
						reply["frame"] = running.Frame;
						reply["ended"] = running.EndReason;
						reply["events"] = NewEvents();
						break;
					}
					case "act":
					{
						Only(request, "cmd", "action", "type", "direction", "part", "point", "delay");
						var action = new JObject(request.Properties().Where(property => property.Name != "cmd"));
						Current().Queue(action);
						reply["queued"] = action;
						break;
					}
					case "state":
						Only(request, "cmd", "kinds", "ids", "fields");
						reply["frame"] = Current().Frame;
						reply["records"] = Current().World.State(request);
						break;
					case "get":
						Only(request, "cmd", "id", "path");
						reply["value"] = Current().World.Get(Text(request, "id"), (string)request["path"]);
						break;
					case "describe":
						Only(request, "cmd", "kinds");
						reply["records"] = new JArray(Current().World.Describe(request["kinds"]?.Values<string>().ToList()));
						break;
					case "screenshot":
					{
						Only(request, "cmd", "width", "height", "camera", "rect");
						var running = Current();
						var shot = SimScreenshot.Capture(request["width"] == null ? DefaultScreenshotWidth : Int(request, "width"), request["height"] == null ? DefaultScreenshotHeight : Int(request, "height"),
							(string)request["camera"] ?? "follow", request["rect"] as JArray, running.Manager);
						shot["frame"] = running.Frame;
						reply.Merge(shot);
						break;
					}
					case "result":
						Only(request, "cmd");
						reply["result"] = Current().Result();
						break;
					case "hashes":
						Only(request, "cmd");
						reply["hashes"] = new JArray(Current().Hashes.Select(hash => hash.ToString("x16", CultureInfo.InvariantCulture)));
						break;
					case "end":
						Only(request, "cmd");
						reply["result"] = Current().Result();
						yield return EndAttempt();
						break;
					case "shutdown":
						Only(request, "cmd");
						yield return EndAttempt();
						Shutdown = true;
						break;
					default:
						throw new InvalidOperationException($"Unknown command {command ?? "(none)"}.");
				}
				done(reply);
			}

			private JArray NewEvents()
			{
				var list = new JArray(m_attempt.Events.Skip(m_attempt.EventsReported));
				m_attempt.EventsReported = m_attempt.Events.Count;
				return list;
			}

			private IEnumerator EndAttempt()
			{
				if (m_attempt != null)
				{
					var ending = m_attempt;
					m_attempt = null;
					yield return ending.Unload();
				}
				// The clock stands still until the next attempt.
				Time.timeScale = 0;
			}

			// Moves the scaled clock forward to a tick in one frame, as strict
			// replay does before its first attempt.
			private IEnumerator AdvanceClock(long targetTicks)
			{
				long elapsed = targetTicks - Time.timeAsRational.Count;
				Require(elapsed >= 0, "The game clock passed the launch tick before the first attempt.");
				if (elapsed == 0)
				{
					yield break;
				}
				Time.timeScale = 1;
				Time.maximumDeltaTime = (float)new RationalTime(elapsed, Interval.Ticks).ToDouble() + 1f;
				Time.captureDeltaTimeRational = new RationalTime(elapsed, Interval.Ticks);
				yield return null;
				Time.captureDeltaTimeRational = Interval;
				Time.maximumDeltaTime = m_timestep;
				Time.timeScale = 0;
			}

			private SimAttempt Current()
			{
				Require(m_attempt != null, "No attempt is loaded; send load first.");
				return m_attempt;
			}

			private static void Only(JObject request, params string[] names)
			{
				foreach (var property in request.Properties())
				{
					Require(names.Contains(property.Name), $"Unknown field {property.Name} for {request["cmd"]}.");
				}
			}

			private static string Text(JObject request, string name)
			{
				Require(request[name]?.Type == JTokenType.String, $"{request["cmd"]} needs the string {name}.");
				return (string)request[name];
			}

			private static int Int(JObject request, string name)
			{
				Require(request[name]?.Type == JTokenType.Integer, $"{request["cmd"]} needs the integer {name}.");
				return (int)request[name];
			}
		}
	}
}
