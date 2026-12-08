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
				return LightManager.instance;
			}
		}

		private void Awake()
		{
			LightManager.instance = this;
			m_nightVisionMask = Instantiate<GameObject>(Resources.Load<GameObject>("Prefabs/Lights/MaskQuadNightVision"));
			m_nightVisionMask.transform.parent = WPFMonoBehaviour.ingameCamera.transform;
			m_nightVisionMask.transform.localPosition = Vector3.forward * 0.5f;
			m_nightVisionMask.SetActive(false);
			EventManager.Connect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		public void Init(LevelManager _levelManager)
		{
			m_levelManager = _levelManager;
			mask = Instantiate<GameObject>(Resources.Load<GameObject>("Prefabs/Lights/MaskQuad"));
			mask.transform.parent = WPFMonoBehaviour.ingameCamera.transform;
			mask.transform.localPosition = Vector3.forward * 2.5f;
			m_pointLightPrefab = Resources.Load<GameObject>("Prefabs/Lights/PointLight");
			GameObject gameObject = Instantiate<GameObject>(Resources.Load<GameObject>("Prefabs/Lights/PointLightContainer"));
			if (gameObject != null)
			{
				gameObject.transform.position = WPFMonoBehaviour.ingameCamera.transform.position + Vector3.forward;
				m_container = gameObject.GetComponent<PointLightContainer>();
				if (m_container != null)
				{
					GameObject gameObject2 = Instantiate<GameObject>(m_pointLightPrefab);
					m_startLight = gameObject2.GetComponent<PointLightSource>();
					if (m_startLight != null)
					{
						m_startLight.size = 1f + 0.5f * (float)Mathf.Max(m_levelManager.GridWidth, m_levelManager.GridHeight);
						m_startLight.m_usesCurves = false;
					}
					if (gameObject2 != null)
					{
						gameObject2.name = "StartPointLight";
						Vector3 vector = m_levelManager.StartingPosition;
						vector += 0.5f * Vector3.up * (float)m_levelManager.GridHeight;
						vector -= Vector3.up * 0.5f;
						if (m_levelManager.GridWidth % 2 == 0)
						{
							vector += Vector3.right * 0.5f;
						}
						gameObject2.transform.position = vector;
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
			Renderer component = mask.GetComponent<Renderer>();
			component.sharedMaterial = ((!m_nightVisionOn) ? m_maskNormalMaterial : m_maskNightVisionMaterial);
			m_container.m_borderMaterial = ((!m_nightVisionOn) ? m_lightBorderNormalMaterial : m_lightBorderNightVisionMaterial);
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
					component.size = 2f;
					component.m_canCollide = true;
					component.m_canLightObjects = true;
					component.m_usesCurves = false;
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
					GameObject gameObject2 = Instantiate<GameObject>(m_pointLightPrefab);
					PointLightSource component2 = gameObject2.GetComponent<PointLightSource>();
					if (component2 != null)
					{
						component2.size = 2f;
						component2.m_canCollide = true;
						component2.m_canLightObjects = true;
						component2.m_usesCurves = false;
					}
					gameObject2.transform.parent = transform.Find("Graphics");
					gameObject2.transform.localPosition = Vector3.zero;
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
				foreach (TNTBox item2 in CreationKey.SortDescending(FindObjectsByType<TNTBox>()))
				{
					list.Add(item2);
				}
				foreach (DynamicTNTBox item3 in CreationKey.SortDescending(FindObjectsByType<DynamicTNTBox>()))
				{
					list.Add(item3);
				}
				foreach (WPFMonoBehaviour wpfmonoBehaviour in list)
				{
					GameObject gameObject3 = Instantiate<GameObject>(m_pointLightPrefab);
					PointLightSource component3 = gameObject3.GetComponent<PointLightSource>();
					component3.size = 4f;
					component3.m_canCollide = true;
					component3.m_canLightObjects = true;
					component3.IsEnabled = false;
					gameObject3.transform.parent = wpfmonoBehaviour.transform;
					gameObject3.transform.localPosition = Vector3.zero;
				}
				Rocket[] array4 = CreationKey.SortDescending(FindObjectsByType<Rocket>());
				foreach (Rocket rocket in array4)
				{
					GameObject gameObject4 = Instantiate<GameObject>(m_pointLightPrefab);
					PointLightSource component4 = gameObject4.GetComponent<PointLightSource>();
					component4.size = 2f;
					component4.m_canCollide = true;
					component4.m_canLightObjects = true;
					component4.IsEnabled = false;
					gameObject4.transform.parent = rocket.transform;
					gameObject4.transform.localPosition = Vector3.zero;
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
			LightManager.EnabledLightPositions = null;
			LightManager.instance = null;
		}

		public static List<Vector3> EnabledLightPositions;

		private static LightManager instance;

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

		private GameObject mask;

		private GameObject m_nightVisionMask;
	}
}
