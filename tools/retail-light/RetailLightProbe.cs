using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

// Compiled against the retail 2.3.6 assemblies and copied into the retail
// Assembly-CSharp.dll by RetailLightPatcher. It records the dark-level light
// pool as PointLightContainer builds it, and drives one level through load,
// the first Running, an in-level retry (back to Building, then Play again)
// and a full reload (UIEvent.ReplayLevel), then the same three steps again.
//
// The copy only takes this type's own methods and fields: no lambdas, LINQ,
// iterators or other compiler-generated nested types, and C# 5 only.
public static class RetailLightProbe
{
	private const string Tag = "RETAIL_LIGHT|";
	private const string SandboxIdentifier = "S-D";
	private const float SettleSeconds = 2.5f;
	private const float RunSeconds = 2.5f;
	private const float StuckSeconds = 30f;
	private const float GiveUpSeconds = 120f;

	private static int s_ticks;
	// Frames since the probe first ran (the stripped retail UnityEngine has
	// no Time.frameCount).
	private static int s_frames;
	private static int s_step;
	private static float s_stepStart;
	private static int s_done;
	private static string s_target;
	private static string s_outputName;
	private static int s_record;
	private static Dictionary<int, int> s_recordByObject;
	private static int s_collect;
	private static int s_initSeq;
	private static int s_lastState;
	private static int s_lastManager;
	private static int s_reloadFrom;
	private static int s_load;
	private static int s_play;
	private static bool s_nudged;
	private static FieldInfo s_lightSourcesField;
	private static FieldInfo s_triggerField;

	// GameProgress.Update, every frame once the game object exists.
	public static void Tick()
	{
		s_frames++;
		if (s_done != 0)
		{
			return;
		}
		try
		{
			Step();
		}
		catch (Exception exception)
		{
			s_done = 2;
			Line("error|" + Clean(exception.ToString()));
			Debug.LogError(Tag + "error|" + exception);
			WriteMarker("error", exception.ToString());
		}
	}

	private static void Step()
	{
		if (!GameManager.Initialized || !GameProgress.Initialized)
		{
			return;
		}
		s_ticks++;
		if (s_ticks < 180)
		{
			return;
		}
		LevelManager manager = UnityEngine.Object.FindObjectOfType<LevelManager>();
		TrackState(manager);
		float now = Time.realtimeSinceStartup;
		float elapsed = now - s_stepStart;
		switch (s_step)
		{
			case 0:
				Start();
				Next(now);
				break;
			case 1:
				if (elapsed < 3f || !SelectorReady())
				{
					CheckGiveUp(elapsed, "selector");
					return;
				}
				LoadTarget();
				Next(now);
				break;
			case 2:
				// Wait for the level, then let PointLightContainer.Start and any
				// load-time light update run before building.
				if (!InBuilding(manager, elapsed))
				{
					return;
				}
				if (elapsed < SettleSeconds)
				{
					return;
				}
				s_load++;
				Phase("loaded|load=" + s_load + "|manager=" + manager.GetInstanceID() + "|scene=" + Singleton<GameManager>.Instance.CurrentSceneName + "|dark=" + Flag(manager.m_darkLevel));
				BuildContraption(manager);
				Next(now);
				break;
			case 3:
				if (elapsed < 1f)
				{
					return;
				}
				SendPlay(manager);
				Next(now);
				break;
			case 4:
				if (!InRunning(manager, elapsed))
				{
					return;
				}
				if (elapsed < RunSeconds)
				{
					return;
				}
				if (s_play % 2 == 1)
				{
					Phase("retry|load=" + s_load + "|send=Building");
					EventManager.Send<UIEvent>(new UIEvent(UIEvent.Type.Building));
					s_step = 5;
					s_stepStart = now;
					s_nudged = false;
				}
				else if (s_load == 1)
				{
					Phase("full-reload|load=" + s_load + "|send=ReplayLevel");
					s_reloadFrom = manager.GetInstanceID();
					EventManager.Send<UIEvent>(new UIEvent(UIEvent.Type.ReplayLevel));
					s_step = 6;
					s_stepStart = now;
					s_nudged = false;
				}
				else
				{
					Phase("done");
					s_done = 1;
					WriteMarker("done", "done\n");
				}
				break;
			case 5:
				if (!InBuilding(manager, elapsed) || elapsed < SettleSeconds)
				{
					return;
				}
				SendPlay(manager);
				s_step = 4;
				s_stepStart = now;
				s_nudged = false;
				break;
			case 6:
				// The reload destroys this manager; wait for the next one.
				if (manager == null || manager.GetInstanceID() == s_reloadFrom)
				{
					CheckGiveUp(elapsed, "reload");
					return;
				}
				s_step = 2;
				s_stepStart = now;
				s_nudged = false;
				break;
		}
	}

	private static void Next(float now)
	{
		s_step++;
		s_stepStart = now;
		s_nudged = false;
	}

	private static void Start()
	{
		s_target = ReadIntentTarget();
		if (string.IsNullOrEmpty(s_target))
		{
			throw new InvalidOperationException("no rs_light_target extra in the launch intent");
		}
		s_outputName = s_target.Replace(' ', '_');
		Line("requested|" + s_target);
		Line("unity=" + Application.unityVersion + "|version=" + Application.version);
		if (s_target == SandboxIdentifier)
		{
			// The sandbox counts each part as the level data's count plus the
			// sandbox parts in the save. Add them without the unlock animation
			// so the level opens straight in Building.
			AddSandboxPart(BasePart.PartType.WoodenFrame, 4);
			AddSandboxPart(BasePart.PartType.TNT, 3);
			AddSandboxPart(BasePart.PartType.Rocket, 3);
			AddSandboxPart(BasePart.PartType.RedRocket, 3);
			AddSandboxPart(BasePart.PartType.PointLight, 2);
			Singleton<GameManager>.Instance.LoadSandboxLevelSelection();
			Line("startup|GameManager.LoadSandboxLevelSelection");
		}
		else
		{
			Singleton<GameManager>.Instance.LoadLevelSelection("Episode6LevelSelection", true);
			Line("startup|GameManager.LoadLevelSelection|Episode6LevelSelection");
		}
	}

	private static void AddSandboxPart(BasePart.PartType type, int count)
	{
		int total = GameProgress.AddSandboxParts(type, count, false);
		Line("sandbox-part|" + type + "|" + total);
	}

	private static bool SelectorReady()
	{
		if (s_target == SandboxIdentifier)
		{
			return UnityEngine.Object.FindObjectOfType<SandboxSelector>() != null;
		}
		return UnityEngine.Object.FindObjectOfType<LevelSelector>() != null;
	}

	private static void LoadTarget()
	{
		if (s_target == SandboxIdentifier)
		{
			Line("startup|GameManager.LoadSandboxLevel|" + s_target);
			Singleton<GameManager>.Instance.LoadSandboxLevel(s_target, 0);
		}
		else
		{
			Line("startup|GameManager.LoadLevel|" + s_target);
			Singleton<GameManager>.Instance.LoadLevel(s_target);
		}
	}

	private static bool InBuilding(LevelManager manager, float elapsed)
	{
		if (manager != null && manager.gameState == LevelManager.GameState.Building)
		{
			return true;
		}
		// A first-run dialog can hold the level in another state. Send the
		// game's own Building event once, then give up.
		if (manager != null && elapsed > StuckSeconds && !s_nudged)
		{
			s_nudged = true;
			Line("nudge|state=" + manager.gameState + "|send=Building");
			EventManager.Send<UIEvent>(new UIEvent(UIEvent.Type.Building));
		}
		CheckGiveUp(elapsed, "Building");
		return false;
	}

	private static bool InRunning(LevelManager manager, float elapsed)
	{
		if (manager != null && manager.gameState == LevelManager.GameState.Running)
		{
			return true;
		}
		CheckGiveUp(elapsed, "Running");
		return false;
	}

	private static void CheckGiveUp(float elapsed, string what)
	{
		if (elapsed > GiveUpSeconds)
		{
			throw new InvalidOperationException("timed out waiting for " + what + " at step " + s_step);
		}
	}

	private static void SendPlay(LevelManager manager)
	{
		s_play++;
		Contraption proto = manager.ContraptionProto;
		Phase("play|load=" + s_load + "|play=" + s_play + "|proto=" + Id(proto) + "|send=Play");
		EventManager.Send<UIEvent>(new UIEvent(UIEvent.Type.Play));
	}

	// Builds the shipped blueprint with the most light-related parts (TNT,
	// rockets, light parts), or a fixed sandbox contraption, the way the
	// blueprint button's auto build does: GameMode.BuildContraption.
	private static void BuildContraption(LevelManager manager)
	{
		Contraption proto = manager.ContraptionProto;
		if (proto != null && proto.FindPig() != null)
		{
			Line("contraption|kept|" + Parts(proto));
			return;
		}
		ContraptionDataset dataset;
		string source;
		if (manager.m_sandbox)
		{
			dataset = new ContraptionDataset();
			// Mixed order on purpose: hierarchy order differs from "all TNT,
			// then all rockets", so the pool can tell the two apart.
			dataset.AddPart(0, 0, (int)BasePart.PartType.WoodenFrame, 0, BasePart.GridRotation.Deg_0, false);
			dataset.AddPart(0, 0, (int)BasePart.PartType.Pig, 0, BasePart.GridRotation.Deg_0, false);
			dataset.AddPart(1, 0, (int)BasePart.PartType.RedRocket, 0, BasePart.GridRotation.Deg_0, false);
			dataset.AddPart(2, 0, (int)BasePart.PartType.TNT, 0, BasePart.GridRotation.Deg_0, false);
			dataset.AddPart(3, 0, (int)BasePart.PartType.WoodenFrame, 0, BasePart.GridRotation.Deg_0, false);
			dataset.AddPart(3, 0, (int)BasePart.PartType.PointLight, 0, BasePart.GridRotation.Deg_0, false);
			dataset.AddPart(4, 0, (int)BasePart.PartType.Rocket, 0, BasePart.GridRotation.Deg_0, false);
			dataset.AddPart(-1, 0, (int)BasePart.PartType.TNT, 0, BasePart.GridRotation.Deg_0, false);
			dataset.AddPart(0, 1, (int)BasePart.PartType.WoodenFrame, 0, BasePart.GridRotation.Deg_0, false);
			dataset.AddPart(1, 1, (int)BasePart.PartType.TNT, 0, BasePart.GridRotation.Deg_0, false);
			dataset.AddPart(-1, 1, (int)BasePart.PartType.RedRocket, 0, BasePart.GridRotation.Deg_0, false);
			source = "probe-sandbox";
		}
		else
		{
			dataset = null;
			source = null;
			int best = -1;
			List<TextAsset> candidates = new List<TextAsset>();
			if (manager.m_oneStarContraption != null)
			{
				candidates.Add(manager.m_oneStarContraption);
			}
			if (manager.m_threeStarContraption != null)
			{
				for (int i = 0; i < manager.m_threeStarContraption.Count; i++)
				{
					if (manager.m_threeStarContraption[i] != null)
					{
						candidates.Add(manager.m_threeStarContraption[i]);
					}
				}
			}
			for (int i = 0; i < candidates.Count; i++)
			{
				ContraptionDataset candidate = WPFPrefs.LoadContraptionDataset(candidates[i]);
				int score = LightScore(candidate);
				Line("blueprint|" + candidates[i].name + "|score=" + score + "|" + DatasetParts(candidate));
				if (score > best)
				{
					best = score;
					dataset = candidate;
					source = candidates[i].name;
				}
			}
			if (dataset == null)
			{
				throw new InvalidOperationException("the level has no shipped blueprint");
			}
		}
		manager.CurrentGameMode.BuildContraption(dataset);
		proto = manager.ContraptionProto;
		Line("contraption|built|" + source + "|proto=" + Id(proto) + "|" + Parts(proto));
		if (proto == null || proto.FindPig() == null)
		{
			throw new InvalidOperationException("the built contraption has no pig");
		}
	}

	private static int LightScore(ContraptionDataset dataset)
	{
		int score = 0;
		List<ContraptionDataset.ContraptionDatasetUnit> units = dataset.ContraptionDatasetList;
		for (int i = 0; i < units.Count; i++)
		{
			BasePart.PartType type = (BasePart.PartType)units[i].partType;
			if (type == BasePart.PartType.TNT || type == BasePart.PartType.Rocket || type == BasePart.PartType.RedRocket)
			{
				score += 10;
			}
			else if (type == BasePart.PartType.PointLight || type == BasePart.PartType.SpotLight)
			{
				score += 3;
			}
		}
		return score;
	}

	private static string DatasetParts(ContraptionDataset dataset)
	{
		StringBuilder text = new StringBuilder();
		List<ContraptionDataset.ContraptionDatasetUnit> units = dataset.ContraptionDatasetList;
		for (int i = 0; i < units.Count; i++)
		{
			if (i > 0)
			{
				text.Append(';');
			}
			text.Append((BasePart.PartType)units[i].partType).Append('@').Append(units[i].x).Append(',').Append(units[i].y);
		}
		return text.ToString();
	}

	private static string Parts(Contraption contraption)
	{
		if (contraption == null)
		{
			return "none";
		}
		StringBuilder text = new StringBuilder();
		Transform root = contraption.transform;
		for (int i = 0; i < root.childCount; i++)
		{
			BasePart part = root.GetChild(i).GetComponent<BasePart>();
			if (part == null)
			{
				continue;
			}
			if (text.Length > 0)
			{
				text.Append(';');
			}
			text.Append(part.m_partType).Append('@').Append(part.m_coordX).Append(',').Append(part.m_coordY).Append('#').Append(part.GetInstanceID());
		}
		return text.ToString();
	}

	private static void TrackState(LevelManager manager)
	{
		int id = manager == null ? 0 : manager.GetInstanceID();
		int state = manager == null ? -1 : (int)manager.gameState;
		if (id != s_lastManager && id != 0)
		{
			Line("manager|" + id + "|scene=" + Singleton<GameManager>.Instance.CurrentSceneName);
		}
		if (id != 0)
		{
			s_lastManager = id;
		}
		if (state != s_lastState)
		{
			s_lastState = state;
			string running = "0";
			if (manager != null && manager.ContraptionRunning != null)
			{
				running = manager.ContraptionRunning.GetInstanceID().ToString(CultureInfo.InvariantCulture);
			}
			Line("state|" + (manager == null ? "none" : manager.gameState.ToString()) + "|manager=" + id + "|frame=" + s_frames + "|running=" + running);
		}
	}

	// LevelLoader.Awake, before it reads the level data.
	public static void OnLoaderAwake(LevelLoader loader)
	{
		s_record = 0;
		s_recordByObject = new Dictionary<int, int>();
		Line("loader|" + loader.name + "|scene=" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
	}

	// LevelLoader.ReadObject: one call per record, children after their group.
	public static void OnReadObject()
	{
		s_record++;
	}

	// LevelLoader.ReadData: the object a prefab record just instantiated.
	public static void OnReadData(GameObject obj)
	{
		if (s_recordByObject == null)
		{
			s_recordByObject = new Dictionary<int, int>();
		}
		int record = s_record - 1;
		s_recordByObject[obj.GetInstanceID()] = record;
		PointLightSource[] lights = obj.GetComponentsInChildren<PointLightSource>(true);
		for (int i = 0; i < lights.Length; i++)
		{
			Line("record-light|" + record + "|" + lights[i].GetInstanceID() + "|" + obj.GetInstanceID() + "|" + Clean(obj.name) + "|" + Path(lights[i].transform) + "|" + Vec(lights[i].transform.position));
		}
	}

	// PointLightContainer.CollectMeshes: lightSources holds the pool in the
	// order UpdateMeshes collected it; Init runs over it next, in that order.
	public static void OnCollectMeshes(PointLightContainer container)
	{
		s_collect++;
		s_initSeq = 0;
		if (s_lightSourcesField == null)
		{
			s_lightSourcesField = typeof(PointLightContainer).GetField("lightSources", BindingFlags.Instance | BindingFlags.NonPublic);
		}
		List<PointLightSource> sources = (List<PointLightSource>)s_lightSourcesField.GetValue(container);
		LevelManager manager = UnityEngine.Object.FindObjectOfType<LevelManager>();
		string state = manager == null ? "none" : manager.gameState.ToString();
		string proto = manager == null ? "0" : Id(manager.ContraptionProto);
		string running = manager == null ? "0" : Id(manager.ContraptionRunning);
		Line("pool-begin|" + s_collect + "|" + sources.Count + "|state=" + state + "|frame=" + s_frames + "|load=" + s_load + "|play=" + s_play + "|proto=" + proto + "|running=" + running);
		for (int i = 0; i < sources.Count; i++)
		{
			PointLightSource source = sources[i];
			Transform transform = source.transform;
			LightTrigger trigger = source.GetComponentInChildren<LightTrigger>();
			Line("pool|" + s_collect + "|" + i + "|" + source.GetInstanceID() + "|" + source.gameObject.GetInstanceID() + "|" + Clean(source.name) + "|" + Path(transform) + "|" + Vec(transform.position) + "|" + source.lightType + "|collide=" + Flag(source.canCollide) + "|enabled=" + Flag(source.isEnabled) + "|static=" + Flag(source.gameObject.isStatic) + "|record=" + Owner(transform) + "|role=" + Role(transform) + "|trigger=" + (trigger == null ? "0" : trigger.GetInstanceID().ToString(CultureInfo.InvariantCulture)));
		}
	}

	public static void OnCollectMeshesDone()
	{
		Line("pool-end|" + s_collect + "|inits=" + s_initSeq);
	}

	// PointLightSource.Init at entry: whether it creates a new LightCollider.
	public static void OnInitBegin(PointLightSource source)
	{
		LightTrigger trigger = source.GetComponentInChildren<LightTrigger>();
		Line("init|" + s_collect + "|" + s_initSeq + "|" + source.GetInstanceID() + "|" + (source.canCollide ? (trigger == null ? "create" : "update") : "no-collider"));
		s_initSeq++;
	}

	// PointLightSource.Init at every return: the trigger it made or kept.
	public static void OnInitEnd(PointLightSource source)
	{
		if (!source.canCollide)
		{
			return;
		}
		if (s_triggerField == null)
		{
			s_triggerField = typeof(PointLightSource).GetField("lt", BindingFlags.Instance | BindingFlags.NonPublic);
		}
		LightTrigger trigger = (LightTrigger)s_triggerField.GetValue(source);
		if (trigger == null)
		{
			Line("init-end|" + source.GetInstanceID() + "|trigger=0");
			return;
		}
		GameObject obj = trigger.gameObject;
		Rigidbody body = obj.GetComponent<Rigidbody>();
		SphereCollider[] colliders = obj.GetComponents<SphereCollider>();
		StringBuilder text = new StringBuilder();
		for (int i = 0; i < colliders.Length; i++)
		{
			if (i > 0)
			{
				text.Append(';');
			}
			text.Append(colliders[i].GetInstanceID()).Append(':').Append(Num(colliders[i].radius)).Append(':').Append(Flag(colliders[i].enabled));
		}
		Line("init-end|" + source.GetInstanceID() + "|trigger=" + trigger.GetInstanceID() + "|object=" + obj.GetInstanceID() + "|body=" + (body == null ? "0" : body.GetInstanceID().ToString(CultureInfo.InvariantCulture)) + "|colliders=" + text);
	}

	// The loader record of the light's object or its nearest ancestor that a
	// record made, with how many levels up it is.
	private static string Owner(Transform transform)
	{
		if (s_recordByObject == null)
		{
			return "-";
		}
		int depth = 0;
		for (Transform current = transform; current != null; current = current.parent)
		{
			int record;
			if (s_recordByObject.TryGetValue(current.gameObject.GetInstanceID(), out record))
			{
				return record + "/" + depth;
			}
			depth++;
		}
		return "-";
	}

	// What the light is attached to: a contraption part (type, grid cell and
	// which contraption), a TNT box, or nothing the probe knows.
	private static string Role(Transform transform)
	{
		for (Transform current = transform; current != null; current = current.parent)
		{
			BasePart part = current.GetComponent<BasePart>();
			if (part != null)
			{
				Contraption contraption = null;
				for (Transform up = current.parent; up != null && contraption == null; up = up.parent)
				{
					contraption = up.GetComponent<Contraption>();
				}
				return "part:" + part.m_partType + "@" + part.m_coordX + "," + part.m_coordY + "#" + part.GetInstanceID() + ":contraption=" + Id(contraption);
			}
			TNTBox box = current.GetComponent<TNTBox>();
			if (box != null)
			{
				return "TNTBox#" + box.GetInstanceID();
			}
			DynamicTNTBox dynamicBox = current.GetComponent<DynamicTNTBox>();
			if (dynamicBox != null)
			{
				return "DynamicTNTBox#" + dynamicBox.GetInstanceID();
			}
		}
		return "-";
	}

	private static string ReadIntentTarget()
	{
		using (AndroidJavaClass player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
		{
			using (AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
			{
				using (AndroidJavaObject intent = activity.Call<AndroidJavaObject>("getIntent"))
				{
					return intent.Call<string>("getStringExtra", "rs_light_target");
				}
			}
		}
	}

	private static string Path(Transform transform)
	{
		string path = Clean(transform.name);
		for (Transform current = transform.parent; current != null; current = current.parent)
		{
			path = Clean(current.name) + "/" + path;
		}
		return "/" + path;
	}

	private static string Id(UnityEngine.Object obj)
	{
		return obj == null ? "0" : obj.GetInstanceID().ToString(CultureInfo.InvariantCulture);
	}

	private static string Flag(bool value)
	{
		return value ? "1" : "0";
	}

	private static string Num(float value)
	{
		return value.ToString("R", CultureInfo.InvariantCulture);
	}

	private static string Vec(Vector3 value)
	{
		return Num(value.x) + "," + Num(value.y) + "," + Num(value.z);
	}

	private static string Clean(string text)
	{
		return text == null ? string.Empty : text.Replace('|', '/').Replace('\n', ' ').Replace('\r', ' ');
	}

	private static void Phase(string text)
	{
		Debug.Log(Tag + "phase|" + text);
		Line("phase|" + text);
	}

	// Every line goes straight to a file in the app's data directory, so a
	// crash still leaves what came before it.
	private static void Line(string text)
	{
		try
		{
			string name = s_outputName == null ? "boot" : s_outputName;
			// The retail mscorlib is stripped: no File.AppendAllText.
			using (StreamWriter writer = new StreamWriter(System.IO.Path.Combine(Application.persistentDataPath, "retail-light-" + name + ".txt"), true))
			{
				writer.Write(Tag + text + "\n");
			}
		}
		catch (Exception exception)
		{
			Debug.LogError(Tag + "write failed|" + exception.Message);
		}
	}

	private static void WriteMarker(string kind, string text)
	{
		try
		{
			string name = s_outputName == null ? "boot" : s_outputName;
			File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath, "retail-light-" + kind + "-" + name + ".txt"), text);
		}
		catch (Exception exception)
		{
			Debug.LogError(Tag + "marker failed|" + exception.Message);
		}
	}
}
