using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Ui;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class LootCrateButton : Widget
	{
		// Tutorial pointer and click objects draw above the popup.
		private const int TutorialSortingOrder = 3002;

		// Tutorial pointer path: start below the target, wait, move, press,
		// release, hide.
		private const float TutorialStartOffset = 21f;

		private const float TutorialMoveDelay = 0.1f;

		private const float TutorialMoveDuration = 2.5f;

		private const float TutorialHideDelay = 0.75f;

		private const int ExplosionParticleCount = 5;

		// Serialized fallback for crates that do not override the count.
		private const int DefaultMaxRewardCount = 8;

		public int GainedXP { get; set; }

		private void Awake()
		{
			m_gameData = WPFMonoBehaviour.gameData;
			rewardElements = new List<LootRewardElement>();
			SpineCompactLootCrate marker = GetComponentInChildren<SpineCompactLootCrate>(true);
			m_skeletonAnimation = marker != null
				? marker.GetComponent<SpineCompactPlayback>()
				: throw new InvalidOperationException(name + " has no compact crate player.");
			m_collider = GetComponent<Collider>();
			const string pathFormat = "root/Item{0}_Adjustment/Item{0}/Item{0}_Socket{1}";
			m_iconRoots = new Transform[m_maxRewardCount];
			m_backfaceRoots = new Transform[m_maxRewardCount];
			for (int i = 1; i <= m_maxRewardCount; i++)
			{
				Transform iconRoot = m_skeletonAnimation.transform.Find(string.Format(pathFormat, i, string.Empty));
				Transform backfaceRoot = m_skeletonAnimation.transform.Find(string.Format(pathFormat, i, 2));
				m_iconRoots[i - 1] = iconRoot;
				m_backfaceRoots[i - 1] = backfaceRoot;
			}
			if (m_backfacePrefab != null && m_backfaceRoots != null && m_backfaceRoots.Length > 0)
			{
				for (int j = 0; j < m_backfaceRoots.Length; j++)
				{
					GameObject backface = Instantiate<GameObject>(m_backfacePrefab);
					backface.transform.parent = m_backfaceRoots[j];
					backface.transform.localPosition = Vector3.zero;
					backface.transform.localScale = m_backfacePrefab.transform.localScale;
				}
			}
			GameObject pointerObject = Instantiate<GameObject>(m_pointerPrefab);
			GameObject clickObject = Instantiate<GameObject>(m_clickPrefab);
			pointerObject.layer = gameObject.layer;
			clickObject.layer = gameObject.layer;
			pointerObject.GetComponentInChildren<Renderer>().sortingLayerName = "Popup";
			clickObject.GetComponentInChildren<Renderer>().sortingLayerName = "Popup";
			Tutorial.SetOrderInLayer(pointerObject, TutorialSortingOrder);
			Tutorial.SetOrderInLayer(clickObject, TutorialSortingOrder);
			m_pointer = new Tutorial.Pointer(pointerObject, clickObject);
			m_pointer.Show(false);
		}

		private void OnDestroy()
		{
			m_skeletonAnimation.State.Event -= OnAnimationEvent;
		}

		private void Start()
		{
			canBeHit = false;
		}

		public void Init(LootCrateType crateType)
		{
			m_openIndex = -1;
			m_hitCounter = 0;
			m_collider.enabled = true;
			m_lootCrateType = crateType;
			int skinIndex = (int)m_lootCrateType;
			m_skeletonAnimation.InitialSkinName = m_skinNames[skinIndex];
			m_skeletonAnimation.Initialize(true);
			m_skeletonAnimation.State.Event -= OnAnimationEvent;
			m_skeletonAnimation.State.Event += OnAnimationEvent;
		}

		public void PlayIntro()
		{
			m_skeletonAnimation.State.SetAnimation(0, m_introAnimationName, false);
			m_skeletonAnimation.State.Complete += OnIntroEnd;
		}

		private void OnIntroEnd(SpineCompactAnimationState state, int trackIndex, int loopCount)
		{
			m_skeletonAnimation.State.Complete -= OnIntroEnd;
			m_skeletonAnimation.State.SetAnimation(0, m_idleAnimationName, true);
			canBeHit = true;
			m_tutorial = CreateTutorial();
			StartCoroutine(TutorialCoroutine());
		}

		protected override void OnInput(InputEvent input)
		{
			if (canBeHit && input.type == InputEvent.EventType.Press)
			{
				if (m_hitAnimationNames != null && m_hitCounter < m_hitAnimationNames.Length)
				{
					if (m_tutorialRunning)
					{
						StopAllCoroutines();
					}
					StartCoroutine(TutorialCoroutine());
					m_skeletonAnimation.State.SetAnimation(0, m_hitAnimationNames[m_hitCounter], false);
					PlayHitSound(m_hitCounter);
					m_hitCounter++;
				}
				else if (m_openAnimationNames != null)
				{
					if (m_openIndex < 0 || m_openIndex >= m_openAnimationNames.Length)
					{
						m_openIndex = 0;
					}
					m_skeletonAnimation.State.SetAnimation(0, m_openAnimationNames[m_openIndex], false);
					PlayHitSound(m_hitCounter);
					m_skeletonAnimation.State.End += OnOpenEnd;
					m_tutorialRunning = false;
					canBeHit = false;
					m_collider.enabled = false;
					if (OpeningStarted != null)
					{
						OpeningStarted();
					}
				}
				else if (OpeningDone != null)
				{
					OpeningDone();
				}
			}
		}

		private void OnOpenEnd(SpineCompactAnimationState state, int trackIndex)
		{
			m_skeletonAnimation.State.End -= OnOpenEnd;
			if (OpeningDone != null)
			{
				OpeningDone();
			}
			StartCoroutine(ScrapDuplicateParts());
		}

		private IEnumerator ScrapDuplicateParts()
		{
			int rewardIndex = 0;
			foreach (LootRewardElement element in rewardElements)
			{
				if (element.IsDuplicatePart)
				{
					yield return element.WaitJumpAnimation();
					element.PlayScrapAnimation();
					float remainingWait = 2f;
					while (remainingWait > 0f)
					{
						remainingWait -= GameTime.RealTimeDelta;
						yield return null;
					}
					if (element.BlingEffect != null)
					{
						element.BlingEffect.Stop();
					}
					for (int i = m_iconRoots[rewardIndex].childCount - 1; i >= 0; i--)
					{
						m_iconRoots[rewardIndex].GetChild(i).gameObject.SetActive(true);
					}
				}
				rewardIndex++;
			}
			yield break;
		}

		public void SetScrapIcon(int index, GameObject iconPrefab, string label)
		{
			if (index >= 0 && index < rewardElements.Count)
			{
				GameObject scrapIcon = SetIcon(index, iconPrefab, label, 0, false, false);
				if (scrapIcon != null)
				{
					scrapIcon.SetActive(false);
				}
			}
		}

		public GameObject SetIcon(int index, GameObject iconPrefab, string label = "", int lootRewardPrefabIndex = 0, bool isDuplicatePart = false, bool addToRewardsList = true)
		{
			if (m_iconRoots == null || index < 0 || index >= m_iconRoots.Length || iconPrefab == null || m_lootRewardPrefabs == null || lootRewardPrefabIndex < 0 || lootRewardPrefabIndex >= m_lootRewardPrefabs.Length)
			{
				return null;
			}
			GameObject rewardElementObject = Instantiate<GameObject>(m_lootRewardPrefabs[lootRewardPrefabIndex]);
			rewardElementObject.transform.parent = m_iconRoots[index];
			rewardElementObject.transform.localPosition = Vector3.zero;
			rewardElementObject.transform.localScale = m_lootRewardPrefabs[lootRewardPrefabIndex].transform.localScale;
			LootRewardElement rewardElement = rewardElementObject.GetComponent<LootRewardElement>();
			if (rewardElement != null && addToRewardsList)
			{
				rewardElement.IsDuplicatePart = isDuplicatePart;
				rewardElement.InitElement(this);
				rewardElements.Add(rewardElement);
			}
			Transform labelTransform = rewardElementObject.transform.Find("Label");
			// Only LootReward has a Label; the common, rare and epic rewards do not.
			if (labelTransform)
			{
				if (string.IsNullOrEmpty(label))
				{
					labelTransform.gameObject.SetActive(false);
				}
				else
				{
					TMP_Text labelText = labelTransform.GetComponent<TMP_Text>();
					if (labelText != null)
					{
						labelText.text = label;
					}
				}
			}
			GameObject icon = Instantiate<GameObject>(iconPrefab);
			if (rewardElement != null)
			{
				icon.transform.parent = rewardElement.IconRoot;
			}
			else
			{
				icon.transform.parent = rewardElementObject.transform;
			}
			icon.transform.localPosition = -Vector3.forward * 0.5f;
			icon.transform.localScale = Vector3.one;
			Renderer[] renderers = icon.GetComponentsInChildren<Renderer>();
			for (int i = 0; i < renderers.Length; i++)
			{
				renderers[i].sortingLayerName = "Popup";
				renderers[i].sortingOrder = 1;
			}
			if (addToRewardsList)
			{
				m_openIndex++;
			}
			return rewardElementObject;
		}

		private Tutorial.PointerTimeLine CreateTutorial()
		{
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(m_pointer);
			List<Vector3> waypoints = new List<Vector3>();
			waypoints.Add(m_tutorialTarget.position + TutorialStartOffset * Vector3.down);
			waypoints.Add(m_tutorialTarget.position);
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(TutorialMoveDelay));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Move(waypoints, TutorialMoveDuration));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Press());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.5f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Release());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(TutorialHideDelay));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Hide());
			return pointerTimeLine;
		}

		private IEnumerator TutorialCoroutine()
		{
			float elapsed = 0f;
			m_tutorialRunning = true;
			m_pointer.Show(false);
			while (elapsed < m_tutorialDelay)
			{
				elapsed += Time.unscaledDeltaTime;
				yield return null;
			}
			m_tutorial.Start();
			while (m_tutorialRunning)
			{
				if (!m_tutorial.IsFinished())
				{
					m_tutorial.Update();
				}
				else
				{
					m_tutorial.Start();
				}
				yield return null;
			}
			m_pointer.Show(false);
			yield break;
		}

		private void PlayHitSound(int index)
		{
			AudioSource hitSound = null;
			switch (m_lootCrateType)
			{
				case LootCrateType.Wood:
				case LootCrateType.Cardboard:
					hitSound = m_gameData.commonAudioCollection.woodenCrateHits[index];
					break;
				case LootCrateType.Metal:
				case LootCrateType.Bronze:
					hitSound = m_gameData.commonAudioCollection.metalCrateHits[index];
					break;
				case LootCrateType.Gold:
					hitSound = m_gameData.commonAudioCollection.goldenCrateHits[index];
					break;
				case LootCrateType.Glass:
					hitSound = m_gameData.commonAudioCollection.glassCrateHits[index];
					break;
				case LootCrateType.Marble:
					hitSound = m_gameData.commonAudioCollection.marbleCrateHits[index];
					break;
			}
			if (hitSound != null)
			{
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(hitSound);
			}
		}

		private void OnAnimationEvent(SpineCompactAnimationState state, int trackIndex, SpineCompactEvent e)
		{
			string eventName = e.Name;
			if (eventName != null)
			{
				if (!(eventName == "Pillow_Drop"))
				{
					if (!(eventName == "Crate_Drop"))
					{
						if (!(eventName == "Crate_Explosion"))
						{
							if (eventName == "Item_Bounce")
							{
								AudioSource[] bounceClips = m_gameData.commonAudioCollection.rewardBounce;
								Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(bounceClips[UnityEngine.Random.Range(0, bounceClips.Length)]);
								if (m_bounceEffect)
								{
									m_bounceEffect.Emit(1);
								}
							}
						}
						else
						{
							if (m_explosionEffect)
							{
								m_explosionEffect.Emit(ExplosionParticleCount);
							}
							AudioSource laughSource = Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(m_openLaugh[UnityEngine.Random.Range(0, m_openLaugh.Length)]);
							if (laughSource != null)
							{
								laughSource.transform.position = WPFMonoBehaviour.hudCamera.transform.position;
							}
						}
					}
					else
					{
						AudioSource[] pillowHitClips = m_gameData.commonAudioCollection.cratePillowHit;
						AudioSource pillowHitSource = Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(pillowHitClips[UnityEngine.Random.Range(0, pillowHitClips.Length)]);
						if (pillowHitSource != null)
						{
							pillowHitSource.transform.position = WPFMonoBehaviour.hudCamera.transform.position;
						}
						if (PlayerProgressBar.Instance && m_pillow && GainedXP > 0)
						{
							PlayerProgressBar.Instance.AddParticles(m_pillow, GainedXP, 0f, 0f, null);
						}
					}
				}
				else
				{
					AudioSource[] pillowDropClips = m_gameData.commonAudioCollection.pillowDrops;
					AudioSource pillowDropSource = Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(pillowDropClips[UnityEngine.Random.Range(0, pillowDropClips.Length)]);
					if (pillowDropSource != null)
					{
						pillowDropSource.transform.position = WPFMonoBehaviour.hudCamera.transform.position;
					}
				}
			}
		}

		[FormerlySerializedAs("skinNames")]
		[SerializeField]
		private string[] m_skinNames;

		[FormerlySerializedAs("pointerPrefab")]
		[SerializeField]
		private GameObject m_pointerPrefab;

		[FormerlySerializedAs("clickPrefab")]
		[SerializeField]
		private GameObject m_clickPrefab;

		[FormerlySerializedAs("tutorialTarget")]
		[SerializeField]
		private Transform m_tutorialTarget;

		[FormerlySerializedAs("pillow")]
		[SerializeField]
		private GameObject m_pillow;

		[FormerlySerializedAs("lootRewardPrefabs")]
		[SerializeField]
		private GameObject[] m_lootRewardPrefabs;

		[FormerlySerializedAs("backfacePrefab")]
		[SerializeField]
		private GameObject m_backfacePrefab;

		private SpineCompactPlayback m_skeletonAnimation;

		[FormerlySerializedAs("tutorialDelay")]
		[SerializeField]
		private float m_tutorialDelay;

		[FormerlySerializedAs("introAnimationName")]
		[SerializeField]
		private string m_introAnimationName;

		[FormerlySerializedAs("idleAnimationName")]
		[SerializeField]
		private string m_idleAnimationName;

		[FormerlySerializedAs("hitAnimationNames")]
		[SerializeField]
		private string[] m_hitAnimationNames;

		[FormerlySerializedAs("openAnimationNames")]
		[SerializeField]
		private string[] m_openAnimationNames;

		[FormerlySerializedAs("maxRewardCount")]
		[SerializeField]
		private int m_maxRewardCount = DefaultMaxRewardCount;

		[FormerlySerializedAs("explosionEffect")]
		[SerializeField]
		private ParticleSystem m_explosionEffect;

		[FormerlySerializedAs("bounceEffect")]
		[SerializeField]
		private ParticleSystem m_bounceEffect;

		[FormerlySerializedAs("openLaugh")]
		[SerializeField]
		private AudioSource[] m_openLaugh;

		private Transform[] m_iconRoots;

		private Transform[] m_backfaceRoots;

		private List<LootRewardElement> rewardElements;

		private Tutorial.Pointer m_pointer;

		private Tutorial.PointerTimeLine m_tutorial;

		private bool m_tutorialRunning;

		private bool canBeHit;

		private int m_hitCounter;

		private int m_openIndex = -1;

		private Collider m_collider;

		private LootCrateType m_lootCrateType;

		private GameData m_gameData;

		public event Action OpeningDone;

		public event Action OpeningStarted;
	}
}
