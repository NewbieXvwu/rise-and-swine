using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Parts;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class LightManager : MonoBehaviour
	{
		public bool NightVisionOn
		{
			get
			{
				return m_nightVisionOn;
			}
		}

		public static LightManager Instance
		{
			get
			{
				return LightManager.s_instance;
			}
		}

		private void Awake()
		{
			LightManager.s_instance = this;
			m_nightVisionMask = Instantiate<GameObject>(Resources.Load<GameObject>("Prefabs/Lights/MaskQuadNightVision"));
			m_nightVisionMask.transform.parent = WPFMonoBehaviour.ingameCamera.transform;
			m_nightVisionMask.transform.localPosition = Vector3.forward * 0.5f;
			m_nightVisionMask.SetActive(false);
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		public void Init(LevelManager _levelManager)
		{
			m_levelManager = _levelManager;
			m_mask = Instantiate<GameObject>(Resources.Load<GameObject>("Prefabs/Lights/MaskQuad"));
			m_mask.transform.parent = WPFMonoBehaviour.ingameCamera.transform;
			m_mask.transform.localPosition = Vector3.forward * 2.5f;
			m_pointLightPrefab = Resources.Load<GameObject>("Prefabs/Lights/PointLight");
			GameObject gameObject = Instantiate<GameObject>(Resources.Load<GameObject>("Prefabs/Lights/PointLightContainer"));
			if (gameObject != null)
			{
				gameObject.transform.position = WPFMonoBehaviour.ingameCamera.transform.position + Vector3.forward;
				m_container = gameObject.GetComponent<PointLightContainer>();
				if (m_container != null)
				{
					GameObject startLightObject = Instantiate<GameObject>(m_pointLightPrefab);
					m_startLight = startLightObject.GetComponent<PointLightSource>();
					if (m_startLight != null)
					{
						m_startLight.Size = 1f + 0.5f * (float)Mathf.Max(m_levelManager.GridWidth, m_levelManager.GridHeight);
						m_startLight.UsesCurves = false;
					}
					if (startLightObject != null)
					{
						startLightObject.name = "StartPointLight";
						Vector3 vector = m_levelManager.StartingPosition;
						vector += 0.5f * Vector3.up * (float)m_levelManager.GridHeight;
						vector -= Vector3.up * 0.5f;
						if (m_levelManager.GridWidth % 2 == 0)
						{
							vector += Vector3.right * 0.5f;
						}
						startLightObject.transform.position = vector;
					}
				}
			}
			m_initialized = true;
		}

		[ContextMenu("Toggle Nightvision")]
		public void ToggleNightVision()
		{
			if (!m_initialized)
			{
				return;
			}
			m_nightVisionOn = !m_nightVisionOn;
			m_nightVisionMask.SetActive(m_nightVisionOn);
			Renderer component = m_mask.GetComponent<Renderer>();
			component.sharedMaterial = ((!m_nightVisionOn) ? m_maskNormalMaterial : m_maskNightVisionMaterial);
			m_container.BorderMaterial = ((!m_nightVisionOn) ? m_lightBorderNormalMaterial : m_lightBorderNightVisionMaterial);
			UpdateLights(true);
		}

		private void OnGameStateChanged(GameStateChanged newState)
		{
			if (!m_initialized)
			{
				return;
			}
			if (newState.state == LevelManager.GameState.Building)
			{
				if (m_startLight)
				{
					m_startLight.IsEnabled = true;
				}
				if (m_disableNightVision && m_nightVisionOn)
				{
					ToggleNightVision();
					m_disableNightVision = false;
				}
			}
			else if (newState.state == LevelManager.GameState.Running)
			{
				if (m_startLight)
				{
					m_startLight.IsEnabled = false;
				}
				GameObject gameObject = Instantiate<GameObject>(m_pointLightPrefab);
				PointLightSource component = gameObject.GetComponent<PointLightSource>();
				if (component != null)
				{
					component.Size = 2f;
					component.CanCollide = true;
					component.CanLightObjects = true;
					component.UsesCurves = false;
				}
				if (m_nightVisionOn)
				{
					m_disableNightVision = true;
				}
				if (gameObject != null)
				{
					gameObject.transform.parent = m_levelManager.ContraptionRunning.FindPig().transform;
					gameObject.transform.localPosition = Vector3.zero;
				}
				BasePart basePart = m_levelManager.ContraptionRunning.FindPart(PartIds.GoldenPig);
				if (basePart)
				{
					Transform transform = basePart.transform;
					GameObject goldenPigLightObject = Instantiate<GameObject>(m_pointLightPrefab);
					PointLightSource goldenPigLight = goldenPigLightObject.GetComponent<PointLightSource>();
					if (goldenPigLight != null)
					{
						goldenPigLight.Size = 2f;
						goldenPigLight.CanCollide = true;
						goldenPigLight.CanLightObjects = true;
						goldenPigLight.UsesCurves = false;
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
					GameObject tntLightObject = Instantiate<GameObject>(m_pointLightPrefab);
					PointLightSource tntLight = tntLightObject.GetComponent<PointLightSource>();
					tntLight.Size = 4f;
					tntLight.CanCollide = true;
					tntLight.CanLightObjects = true;
					tntLight.IsEnabled = false;
					tntLightObject.transform.parent = wpfmonoBehaviour.transform;
					tntLightObject.transform.localPosition = Vector3.zero;
				}
				Rocket[] rockets = CreationKey.SortDescending(FindObjectsByType<Rocket>());
				foreach (Rocket rocket in rockets)
				{
					GameObject rocketLightObject = Instantiate<GameObject>(m_pointLightPrefab);
					PointLightSource rocketLight = rocketLightObject.GetComponent<PointLightSource>();
					rocketLight.Size = 2f;
					rocketLight.CanCollide = true;
					rocketLight.CanLightObjects = true;
					rocketLight.IsEnabled = false;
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
				m_pendingLightUpdates.Add(pending);
				pending.Coroutine = StartCoroutine(WaitAndUpdate(pending));
				return;
			}
			m_container.UpdateMeshes();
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

		private readonly List<PendingLightUpdate> m_pendingLightUpdates = new List<PendingLightUpdate>();

		internal void FlushPendingLightUpdates()
		{
			for (int i = 0; i < m_pendingLightUpdates.Count; i++)
			{
				if (m_pendingLightUpdates[i].Coroutine != null)
				{
					StopCoroutine(m_pendingLightUpdates[i].Coroutine);
				}
			}
			m_pendingLightUpdates.Clear();
			UpdateLights(false);
		}

		private IEnumerator WaitAndUpdate(PendingLightUpdate pending)
		{
			yield return new WaitForEndOfFrame();
			m_pendingLightUpdates.Remove(pending);
			UpdateLights(false);
		}

		// The SimHost draws one frame in 1,000, and Unity resumes WaitForEndOfFrame only on a
		// frame it draws, so a pending update would run at a frame that depends on how long the
		// host waited for its controller. The host calls this at the end of every frame instead:
		// each pending update runs there, as in a player that draws every frame.
		internal void RunPendingLightUpdates()
		{
			while (m_pendingLightUpdates.Count > 0)
			{
				PendingLightUpdate pending = m_pendingLightUpdates[0];
				m_pendingLightUpdates.RemoveAt(0);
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
			LightManager.s_enabledLightPositions = null;
			LightManager.s_instance = null;
		}

		private static List<Vector3> s_enabledLightPositions;
		public static List<Vector3> EnabledLightPositions { get => s_enabledLightPositions; set => s_enabledLightPositions = value; }

		private static LightManager s_instance;

		[FormerlySerializedAs("maskNormalMaterial")]
		[SerializeField]
		private Material m_maskNormalMaterial;

		[FormerlySerializedAs("maskNVMaterial")]
		[SerializeField]
		private Material m_maskNightVisionMaterial;

		[FormerlySerializedAs("lightBorderNormalMaterial")]
		[SerializeField]
		private Material m_lightBorderNormalMaterial;

		[FormerlySerializedAs("lightBorderNVMaterial")]
		[SerializeField]
		private Material m_lightBorderNightVisionMaterial;

		private bool m_disableNightVision;

		private bool m_initialized;

		private bool m_nightVisionOn;

		private PointLightContainer m_container;

		private GameObject m_pointLightPrefab;

		private LevelManager m_levelManager;

		private PointLightSource m_startLight;

		private GameObject m_mask;

		private GameObject m_nightVisionMask;
	}
}
