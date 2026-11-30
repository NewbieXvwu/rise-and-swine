using UnityEngine;

public class RewardView : WPFMonoBehaviour
{
	private void Awake()
	{
		if (base.transform.Find("Locked"))
		{
			m_locked = base.transform.Find("Locked").gameObject;
			EnableRendererRecursively(m_locked, false);
		}
		m_open = base.transform.Find("Open").gameObject;
		EnableRendererRecursively(m_open, false);
	}

	private void OnEnable()
	{
		if (m_animationPlaying)
		{
			m_animationPlaying.Play();
			m_animationPlaying[m_animationPlaying.clip.name].time = m_animationTime;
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
					m_animationNode.GetComponent<Animation>().Play();
					m_animationPlaying = m_animationNode.GetComponent<Animation>();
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
			if (m_animationPlaying.isPlaying)
			{
				m_animationTime = m_animationPlaying[m_animationPlaying.clip.name].time;
			}
			else
			{
				m_animationPlaying = null;
			}
		}
	}

	public void SetPart(BasePart.PartType type)
	{
		m_animationNode = base.transform.Find("Open").transform.Find("PartOffset").Find("AnimationNode").gameObject;
		m_plusNode = base.transform.Find("Open").transform.Find("PartOffset").transform.Find("Plus").gameObject;
		m_particleNode = base.transform.Find("Open").transform.Find("PartOffset").transform.Find("StarBurstEffect").gameObject;
		for (int i = 0; i < 3; i++)
		{
			GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(m_partIconBackground);
			gameObject.transform.parent = m_animationNode.transform;
			int index = (!gameObject.GetComponent<Renderer>().sharedMaterial.name.StartsWith("IngameAtlas2")) ? 0 : 1;
			Material material = AtlasMaterials.Instance.PartQueueZMaterials[index];
			gameObject.GetComponent<Renderer>().material = material;
			gameObject.transform.localPosition = new Vector3(0f, 0f, 0.1f);
			gameObject.transform.localScale = 3f * Vector3.one;
		}
		GameObject part = m_gameData.GetPart(type);
		Sprite constructionIconSprite = part.GetComponent<BasePart>().m_constructionIconSprite;
		GameObject gameObject2 = UnityEngine.Object.Instantiate<GameObject>(constructionIconSprite.gameObject);
		int index2 = (!gameObject2.GetComponent<Renderer>().sharedMaterial.name.StartsWith("IngameAtlas2")) ? 0 : 1;
		Material material2 = AtlasMaterials.Instance.PartQueueZMaterials[index2];
		gameObject2.GetComponent<Renderer>().material = material2;
		gameObject2.transform.parent = m_animationNode.transform;
		gameObject2.transform.localPosition = Vector3.zero;
		gameObject2.transform.localScale = 2.75f * Vector3.one;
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

	private Animation m_animationPlaying;

	private float m_animationTime;
}
