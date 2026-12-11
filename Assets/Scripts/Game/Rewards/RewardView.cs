using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Rewards
{
	public class RewardView : WPFMonoBehaviour
	{
		private void Awake()
		{
			// The part unlock views have no Locked child.
			if (transform.Find("Locked"))
			{
				m_locked = transform.Find("Locked").gameObject;
				EnableRendererRecursively(m_locked, false);
			}
			m_open = transform.Find("Open").gameObject;
			EnableRendererRecursively(m_open, false);
		}

		private void OnEnable()
		{
			if (m_animationPlaying)
			{
				m_animationPlaying.Play();
				PlaybackState state = m_animationPlaying.GetState(m_animationPlaying.Clip);
				if (state != null)
				{
					state.Time = m_animationTime;
				}
			}
		}

		private void Update()
		{
			if (m_animationTimerStarted)
			{
				m_animationTimer -= Time.deltaTime;
				if (m_animationTimer <= 0f)
				{
					m_animationTimerStarted = false;
					if (m_animationNode)
					{
						Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.sandboxLevelUnlocked);
						AnimationPlayback playback = m_animationNode.GetComponent<AnimationPlayback>();
						if (playback)
						{
							playback.Play();
							m_animationPlaying = playback;
						}
					}
					if (m_plusNode)
					{
						m_plusNode.GetComponent<Renderer>().enabled = false;
					}
				}
			}
			if (m_particleTimerStarted)
			{
				m_particleTimer -= Time.deltaTime;
				if (m_particleTimer <= 0f)
				{
					m_particleTimerStarted = false;
					if (m_particleNode)
					{
						m_particleNode.GetComponent<ParticleSystem>().Play();
					}
				}
			}
			if (m_animationPlaying)
			{
				if (m_animationPlaying.IsPlaying)
				{
					PlaybackState state = m_animationPlaying.GetState(m_animationPlaying.Clip);
					if (state != null)
					{
						m_animationTime = state.Time;
					}
				}
				else
				{
					m_animationPlaying = null;
				}
			}
		}

		public void SetPart(ResourceId part)
		{
			m_animationNode = transform.Find("Open").transform.Find("PartOffset").Find("AnimationNode").gameObject;
			m_plusNode = transform.Find("Open").transform.Find("PartOffset").transform.Find("Plus").gameObject;
			m_particleNode = transform.Find("Open").transform.Find("PartOffset").transform.Find("StarBurstEffect").gameObject;
			for (int i = 0; i < 3; i++)
			{
				GameObject background = Instantiate<GameObject>(m_partIconBackground);
				background.transform.parent = m_animationNode.transform;
				int backgroundMaterialIndex = (!background.GetComponent<Renderer>().sharedMaterial.name.StartsWith("IngameAtlas2")) ? 0 : 1;
				Material backgroundMaterial = AtlasMaterials.Instance.PartQueueZMaterials[backgroundMaterialIndex];
				background.GetComponent<Renderer>().material = backgroundMaterial;
				background.transform.localPosition = new Vector3(0f, 0f, 0.1f);
				background.transform.localScale = 3f * Vector3.one;
			}
			GameObject prefab = m_gameData.GetPart(part);
			Sprite constructionIconSprite = prefab.GetComponent<BasePart>().m_constructionIconSprite;
			GameObject icon = Instantiate<GameObject>(constructionIconSprite.gameObject);
			int iconMaterialIndex = (!icon.GetComponent<Renderer>().sharedMaterial.name.StartsWith("IngameAtlas2")) ? 0 : 1;
			Material iconMaterial = AtlasMaterials.Instance.PartQueueZMaterials[iconMaterialIndex];
			icon.GetComponent<Renderer>().material = iconMaterial;
			icon.transform.parent = m_animationNode.transform;
			icon.transform.localPosition = Vector3.zero;
			icon.transform.localScale = 2.75f * Vector3.one;
			m_animationTimerStarted = true;
			m_animationTimer = 2.8f;
			m_particleTimerStarted = true;
			m_particleTimer = 3.8f;
		}

		public bool HasLocked()
		{
			return m_locked != null;
		}

		public void ShowLocked()
		{
			EnableRendererRecursively(m_open, false);
			EnableRendererRecursively(m_locked, true);
		}

		public void ShowOpen()
		{
			if (m_locked)
			{
				EnableRendererRecursively(m_locked, false);
			}
			EnableRendererRecursively(m_open, true);
		}

		public void Hide()
		{
			EnableRendererRecursively(m_open, false);
			if (m_locked)
			{
				EnableRendererRecursively(m_locked, false);
			}
		}

		private void EnableRendererRecursively(GameObject obj, bool enable)
		{
			if (obj.GetComponent<Renderer>())
			{
				obj.GetComponent<Renderer>().enabled = enable;
			}
			if (obj.GetComponent<Collider>())
			{
				obj.GetComponent<Collider>().enabled = enable;
			}
			for (int i = 0; i < obj.transform.childCount; i++)
			{
				EnableRendererRecursively(obj.transform.GetChild(i).gameObject, enable);
			}
		}

		public GameData m_gameData;

		public GameObject m_partIconBackground;

		private GameObject m_locked;

		private GameObject m_open;

		private GameObject m_animationNode;

		private GameObject m_plusNode;

		private GameObject m_particleNode;

		private bool m_animationTimerStarted;

		private float m_animationTimer;

		private bool m_particleTimerStarted;

		private float m_particleTimer;

		private AnimationPlayback m_animationPlaying;

		private float m_animationTime;
	}
}
