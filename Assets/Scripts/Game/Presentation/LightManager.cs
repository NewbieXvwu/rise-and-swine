using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class LightManager : MonoBehaviour
	{
		public bool NightVisionOn
		{
			get
			{
				return nvOn;
			}
		}

		public static LightManager Instance
		{
			get
			{
				return LightManager.instance;
			}
		}

		private void Awake()
		{
			LightManager.instance = this;
			nightVisionMask = Instantiate<GameObject>(Resources.Load<GameObject>("Prefabs/Lights/MaskQuadNightVision"));
			nightVisionMask.transform.parent = WPFMonoBehaviour.ingameCamera.transform;
			nightVisionMask.transform.localPosition = Vector3.forward * 0.5f;
			nightVisionMask.SetActive(false);
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		public void Init(LevelManager _levelManager)
		{
			levelManager = _levelManager;
			mask = Instantiate<GameObject>(Resources.Load<GameObject>("Prefabs/Lights/MaskQuad"));
			mask.transform.parent = WPFMonoBehaviour.ingameCamera.transform;
			mask.transform.localPosition = Vector3.forward * 2.5f;
			pointLightPrefab = Resources.Load<GameObject>("Prefabs/Lights/PointLight");
			GameObject gameObject = Instantiate<GameObject>(Resources.Load<GameObject>("Prefabs/Lights/PointLightContainer"));
			if (gameObject != null)
			{
				gameObject.transform.position = WPFMonoBehaviour.ingameCamera.transform.position + Vector3.forward;
				container = gameObject.GetComponent<PointLightContainer>();
				if (container != null)
				{
					GameObject startLightObject = Instantiate<GameObject>(pointLightPrefab);
					startPls = startLightObject.GetComponent<PointLightSource>();
					if (startPls != null)
					{
						startPls.size = 1f + 0.5f * (float)Mathf.Max(levelManager.GridWidth, levelManager.GridHeight);
						startPls.usesCurves = false;
					}
					if (startLightObject != null)
					{
						startLightObject.name = "StartPointLight";
						Vector3 vector = levelManager.StartingPosition;
						vector += 0.5f * Vector3.up * (float)levelManager.GridHeight;
						vector -= Vector3.up * 0.5f;
						if (levelManager.GridWidth % 2 == 0)
						{
							vector += Vector3.right * 0.5f;
						}
						startLightObject.transform.position = vector;
					}
				}
			}
			isInit = true;
		}

		[ContextMenu("Toggle Nightvision")]
		public void ToggleNightVision()
		{
			if (!isInit)
			{
				return;
			}
			nvOn = !nvOn;
			nightVisionMask.SetActive(nvOn);
			Renderer component = mask.GetComponent<Renderer>();
			component.sharedMaterial = ((!nvOn) ? maskNormalMaterial : maskNVMaterial);
			container.borderMaterial = ((!nvOn) ? lightBorderNormalMaterial : lightBorderNVMaterial);
			UpdateLights(true);
		}

		private void OnGameStateChanged(GameStateChanged newState)
		{
			if (!isInit)
			{
				return;
			}
			if (newState.state == LevelManager.GameState.Building)
			{
				if (startPls)
				{
					startPls.isEnabled = true;
				}
				if (disableNv && nvOn)
				{
					ToggleNightVision();
					disableNv = false;
				}
			}
			else if (newState.state == LevelManager.GameState.Running)
			{
				if (startPls)
				{
					startPls.isEnabled = false;
				}
				GameObject gameObject = Instantiate<GameObject>(pointLightPrefab);
				PointLightSource component = gameObject.GetComponent<PointLightSource>();
				if (component != null)
				{
					component.size = 2f;
					component.canCollide = true;
					component.canLitObjects = true;
					component.usesCurves = false;
				}
				if (nvOn)
				{
					disableNv = true;
				}
				if (gameObject != null)
				{
					gameObject.transform.parent = levelManager.ContraptionRunning.FindPig().transform;
					gameObject.transform.localPosition = Vector3.zero;
				}
				BasePart basePart = levelManager.ContraptionRunning.FindPart(PartIds.GoldenPig);
				if (basePart)
				{
					Transform transform = basePart.transform;
					GameObject goldenPigLightObject = Instantiate<GameObject>(pointLightPrefab);
					PointLightSource goldenPigLight = goldenPigLightObject.GetComponent<PointLightSource>();
					if (goldenPigLight != null)
					{
						goldenPigLight.size = 2f;
						goldenPigLight.canCollide = true;
						goldenPigLight.canLitObjects = true;
						goldenPigLight.usesCurves = false;
					}
					goldenPigLightObject.transform.parent = transform.Find("Graphics");
					goldenPigLightObject.transform.localPosition = Vector3.zero;
				}
				// Deliberate exception to CLAUDE.md's general FindObjectsByType rule:
				// Unity 6.7 returns an unsorted order that depends on allocation
				// history, whereas Unity 2017.4 sorted FindObjectsOfType by ascending
				// signed component instance ID (newest runtime-created owner first).
				// Sort each of the four owner queries individually newest-first while
				// preserving the batch sequence (TNT, TNTBox, DynamicTNTBox, then
				// Rocket) and the queries themselves, so PointLightContainer's
				// newest-first light sort puts each batch into the pool in its
				// owners' creation order (docs/research/retail-light-order.md).
				List<WPFMonoBehaviour> list = new List<WPFMonoBehaviour>();
				foreach (TNT item in CreationKey.SortDescending(FindObjectsByType<TNT>()))
				{
					list.Add(item);
				}
				foreach (TNTBox tntBox in CreationKey.SortDescending(FindObjectsByType<TNTBox>()))
				{
					list.Add(tntBox);
				}
				foreach (DynamicTNTBox dynamicTntBox in CreationKey.SortDescending(FindObjectsByType<DynamicTNTBox>()))
				{
					list.Add(dynamicTntBox);
				}
				foreach (WPFMonoBehaviour wpfmonoBehaviour in list)
				{
					GameObject tntLightObject = Instantiate<GameObject>(pointLightPrefab);
					PointLightSource tntLight = tntLightObject.GetComponent<PointLightSource>();
					tntLight.size = 4f;
					tntLight.canCollide = true;
					tntLight.canLitObjects = true;
					tntLight.isEnabled = false;
					tntLightObject.transform.parent = wpfmonoBehaviour.transform;
					tntLightObject.transform.localPosition = Vector3.zero;
				}
				Rocket[] rockets = CreationKey.SortDescending(FindObjectsByType<Rocket>());
				foreach (Rocket rocket in rockets)
				{
					GameObject rocketLightObject = Instantiate<GameObject>(pointLightPrefab);
					PointLightSource rocketLight = rocketLightObject.GetComponent<PointLightSource>();
					rocketLight.size = 2f;
					rocketLight.canCollide = true;
					rocketLight.canLitObjects = true;
					rocketLight.isEnabled = false;
					rocketLightObject.transform.parent = rocket.transform;
					rocketLightObject.transform.localPosition = Vector3.zero;
				}
				UpdateLights(true);
			}
			if (newState.state == LevelManager.GameState.Building && newState.prevState == LevelManager.GameState.Running)
			{
				UpdateLights(true);
			}
		}

		public void UpdateLights(bool waitOneFrame = true)
		{
			if (waitOneFrame)
			{
				// Keep every pending WaitAndUpdate handle individually so flushing skips future
				// coroutines while normal gameplay never collapses earlier crate or night-vision updates.
				PendingLightUpdate pending = new PendingLightUpdate();
				pendingLightUpdates.Add(pending);
				pending.Coroutine = StartCoroutine(WaitAndUpdate(pending));
				return;
			}
			container.UpdateMeshes();
		}

		// Kept in every build, not behind #if UNITY_EDITOR: LinuxPlayerBuild ships the same player for
		// the game and for the SimHost package and does not define RS_PLAYER_REPLAY (only
		// MacReplayBuild does), so a guarded version would leave this machinery out of the very build
		// that has to flush it. Normal play is unaffected: both variants start a coroutine that waits
		// WaitForEndOfFrame and then calls UpdateLights(false); this one only adds and removes a list
		// entry, and nothing reads that list unless the replay or the SimHost flushes it.
		private sealed class PendingLightUpdate
		{
			public Coroutine Coroutine;
		}

		private readonly List<PendingLightUpdate> pendingLightUpdates = new List<PendingLightUpdate>();

		internal void FlushPendingLightUpdates()
		{
			for (int i = 0; i < pendingLightUpdates.Count; i++)
			{
				if (pendingLightUpdates[i].Coroutine != null)
				{
					StopCoroutine(pendingLightUpdates[i].Coroutine);
				}
			}
			pendingLightUpdates.Clear();
			UpdateLights(false);
		}

		private IEnumerator WaitAndUpdate(PendingLightUpdate pending)
		{
			yield return new WaitForEndOfFrame();
			pendingLightUpdates.Remove(pending);
			UpdateLights(false);
		}

		// The SimHost draws one frame in 1,000, and Unity resumes WaitForEndOfFrame only on a
		// frame it draws, so a pending update would run at a frame that depends on how long the
		// host waited for its controller. The host calls this at the end of every frame instead:
		// each pending update runs there, as in a player that draws every frame.
		internal void RunPendingLightUpdates()
		{
			while (pendingLightUpdates.Count > 0)
			{
				PendingLightUpdate pending = pendingLightUpdates[0];
				pendingLightUpdates.RemoveAt(0);
				if (pending.Coroutine != null)
				{
					StopCoroutine(pending.Coroutine);
				}
				UpdateLights(false);
			}
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			LightManager.enabledLightPositions = null;
			LightManager.instance = null;
		}

		public static List<Vector3> enabledLightPositions;

		private static LightManager instance;

		[SerializeField]
		private Material maskNormalMaterial;

		[SerializeField]
		private Material maskNVMaterial;

		[SerializeField]
		private Material lightBorderNormalMaterial;

		[SerializeField]
		private Material lightBorderNVMaterial;

		private bool disableNv;

		private bool isInit;

		private bool nvOn;

		private PointLightContainer container;

		private GameObject pointLightPrefab;

		private LevelManager levelManager;

		private PointLightSource startPls;

		private GameObject mask;

		private GameObject nightVisionMask;
	}
}
