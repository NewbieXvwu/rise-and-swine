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

namespace RiseAndSwine.Rewards
{
	public class LootCrateButton : Widget
	{
		public int GainedXP { get; set; }

		private void Awake()
		{
			gameData = WPFMonoBehaviour.gameData;
			rewardElements = new List<LootRewardElement>();
			SpineCompactLootCrate marker = GetComponentInChildren<SpineCompactLootCrate>(true);
			skeletonAnimation = marker != null
				? marker.GetComponent<SpineCompactPlayback>()
				: throw new InvalidOperationException(name + " has no compact crate player.");
			collider = GetComponent<Collider>();
			const string pathFormat = "root/Item{0}_Adjustment/Item{0}/Item{0}_Socket{1}";
			iconRoots = new Transform[maxRewardCount];
			backfaceRoots = new Transform[maxRewardCount];
			for (int i = 1; i <= maxRewardCount; i++)
			{
				Transform iconRoot = skeletonAnimation.transform.Find(string.Format(pathFormat, i, string.Empty));
				Transform backfaceRoot = skeletonAnimation.transform.Find(string.Format(pathFormat, i, 2));
				iconRoots[i - 1] = iconRoot;
				backfaceRoots[i - 1] = backfaceRoot;
			}
			if (backfacePrefab != null && backfaceRoots != null && backfaceRoots.Length > 0)
			{
				for (int j = 0; j < backfaceRoots.Length; j++)
				{
					GameObject backface = Instantiate<GameObject>(backfacePrefab);
					backface.transform.parent = backfaceRoots[j];
					backface.transform.localPosition = Vector3.zero;
					backface.transform.localScale = backfacePrefab.transform.localScale;
				}
			}
			GameObject pointerObject = Instantiate<GameObject>(pointerPrefab);
			GameObject clickObject = Instantiate<GameObject>(clickPrefab);
			pointerObject.layer = gameObject.layer;
			clickObject.layer = gameObject.layer;
			pointerObject.GetComponentInChildren<Renderer>().sortingLayerName = "Popup";
			clickObject.GetComponentInChildren<Renderer>().sortingLayerName = "Popup";
			Tutorial.SetOrderInLayer(pointerObject, 3002);
			Tutorial.SetOrderInLayer(clickObject, 3002);
			pointer = new Tutorial.Pointer(pointerObject, clickObject);
			pointer.Show(false);
		}

		private void OnDestroy()
		{
			skeletonAnimation.State.Event -= OnAnimationEvent;
		}

		private void Start()
		{
			canBeHit = false;
		}

		public void Init(LootCrateType crateType)
		{
			openIndex = -1;
			hitCounter = 0;
			collider.enabled = true;
			lootCrateType = crateType;
			int skinIndex = (int)lootCrateType;
			skeletonAnimation.InitialSkinName = skinNames[skinIndex];
			skeletonAnimation.Initialize(true);
			skeletonAnimation.State.Event -= OnAnimationEvent;
			skeletonAnimation.State.Event += OnAnimationEvent;
		}

		public void PlayIntro()
		{
			skeletonAnimation.State.SetAnimation(0, introAnimationName, false);
			skeletonAnimation.State.Complete += OnIntroEnd;
		}

		private void OnIntroEnd(SpineCompactAnimationState state, int trackIndex, int loopCount)
		{
			skeletonAnimation.State.Complete -= OnIntroEnd;
			skeletonAnimation.State.SetAnimation(0, idleAnimationName, true);
			canBeHit = true;
			tutorial = CreateTutorial();
			StartCoroutine(TutorialCoroutine());
		}

		protected override void OnInput(InputEvent input)
		{
			if (canBeHit && input.type == InputEvent.EventType.Press)
			{
				if (hitAnimationNames != null && hitCounter < hitAnimationNames.Length)
				{
					if (tutorialRunning)
					{
						StopAllCoroutines();
					}
					StartCoroutine(TutorialCoroutine());
					skeletonAnimation.State.SetAnimation(0, hitAnimationNames[hitCounter], false);
					PlayHitSound(hitCounter);
					hitCounter++;
				}
				else if (openAnimationNames != null)
				{
					if (openIndex < 0 || openIndex >= openAnimationNames.Length)
					{
						openIndex = 0;
					}
					skeletonAnimation.State.SetAnimation(0, openAnimationNames[openIndex], false);
					PlayHitSound(hitCounter);
					skeletonAnimation.State.End += OnOpenEnd;
					tutorialRunning = false;
					canBeHit = false;
					collider.enabled = false;
					if (onOpeningStart != null)
					{
						onOpeningStart();
					}
				}
				else if (onOpeningDone != null)
				{
					onOpeningDone();
				}
			}
		}

		private void OnOpenEnd(SpineCompactAnimationState state, int trackIndex)
		{
			skeletonAnimation.State.End -= OnOpenEnd;
			if (onOpeningDone != null)
			{
				onOpeningDone();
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
					for (int i = iconRoots[rewardIndex].childCount - 1; i >= 0; i--)
					{
						iconRoots[rewardIndex].GetChild(i).gameObject.SetActive(true);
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
			if (iconRoots == null || index < 0 || index >= iconRoots.Length || iconPrefab == null || lootRewardPrefabs == null || lootRewardPrefabIndex < 0 || lootRewardPrefabIndex >= lootRewardPrefabs.Length)
			{
				return null;
			}
			GameObject rewardElementObject = Instantiate<GameObject>(lootRewardPrefabs[lootRewardPrefabIndex]);
			rewardElementObject.transform.parent = iconRoots[index];
			rewardElementObject.transform.localPosition = Vector3.zero;
			rewardElementObject.transform.localScale = lootRewardPrefabs[lootRewardPrefabIndex].transform.localScale;
			LootRewardElement rewardElement = rewardElementObject.GetComponent<LootRewardElement>();
			if (rewardElement != null && addToRewardsList)
			{
				rewardElement.IsDuplicatePart = isDuplicatePart;
				rewardElement.InitElement(this);
				rewardElements.Add(rewardElement);
			}
			Transform labelTransform = rewardElementObject.transform.Find("Label");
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
				openIndex++;
			}
			return rewardElementObject;
		}

		private Tutorial.PointerTimeLine CreateTutorial()
		{
			Tutorial.PointerTimeLine pointerTimeLine = new Tutorial.PointerTimeLine(pointer);
			List<Vector3> waypoints = new List<Vector3>();
			waypoints.Add(tutorialTarget.position + 21f * Vector3.down);
			waypoints.Add(tutorialTarget.position);
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.1f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Move(waypoints, 2.5f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Press());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.5f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Release());
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Wait(0.75f));
			pointerTimeLine.AddEvent(new Tutorial.PointerTimeLine.Hide());
			return pointerTimeLine;
		}

		private IEnumerator TutorialCoroutine()
		{
			float elapsed = 0f;
			tutorialRunning = true;
			pointer.Show(false);
			while (elapsed < tutorialDelay)
			{
				elapsed += Time.unscaledDeltaTime;
				yield return null;
			}
			tutorial.Start();
			while (tutorialRunning)
			{
				if (!tutorial.IsFinished())
				{
					tutorial.Update();
				}
				else
				{
					tutorial.Start();
				}
				yield return null;
			}
			pointer.Show(false);
			yield break;
		}

		private void PlayHitSound(int index)
		{
			AudioSource hitSound = null;
			switch (lootCrateType)
			{
				case LootCrateType.Wood:
				case LootCrateType.Cardboard:
					hitSound = gameData.commonAudioCollection.woodenCrateHits[index];
					break;
				case LootCrateType.Metal:
				case LootCrateType.Bronze:
					hitSound = gameData.commonAudioCollection.metalCrateHits[index];
					break;
				case LootCrateType.Gold:
					hitSound = gameData.commonAudioCollection.goldenCrateHits[index];
					break;
				case LootCrateType.Glass:
					hitSound = gameData.commonAudioCollection.glassCrateHits[index];
					break;
				case LootCrateType.Marble:
					hitSound = gameData.commonAudioCollection.marbleCrateHits[index];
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
								AudioSource[] bounceClips = gameData.commonAudioCollection.rewardBounce;
								Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(bounceClips[UnityEngine.Random.Range(0, bounceClips.Length)]);
								if (bounceEffect)
								{
									bounceEffect.Emit(1);
								}
							}
						}
						else
						{
							if (explosionEffect)
							{
								explosionEffect.Emit(5);
							}
							AudioSource laughSource = Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(openLaugh[UnityEngine.Random.Range(0, openLaugh.Length)]);
							if (laughSource != null)
							{
								laughSource.transform.position = WPFMonoBehaviour.hudCamera.transform.position;
							}
						}
					}
					else
					{
						AudioSource[] pillowHitClips = gameData.commonAudioCollection.cratePillowHit;
						AudioSource pillowHitSource = Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(pillowHitClips[UnityEngine.Random.Range(0, pillowHitClips.Length)]);
						if (pillowHitSource != null)
						{
							pillowHitSource.transform.position = WPFMonoBehaviour.hudCamera.transform.position;
						}
						if (PlayerProgressBar.Instance && pillow && GainedXP > 0)
						{
							PlayerProgressBar.Instance.AddParticles(pillow, GainedXP, 0f, 0f, null);
						}
					}
				}
				else
				{
					AudioSource[] pillowDropClips = gameData.commonAudioCollection.pillowDrops;
					AudioSource pillowDropSource = Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(pillowDropClips[UnityEngine.Random.Range(0, pillowDropClips.Length)]);
					if (pillowDropSource != null)
					{
						pillowDropSource.transform.position = WPFMonoBehaviour.hudCamera.transform.position;
					}
				}
			}
		}

		[SerializeField]
		private string[] skinNames;

		[SerializeField]
		private GameObject pointerPrefab;

		[SerializeField]
		private GameObject clickPrefab;

		[SerializeField]
		private Transform tutorialTarget;

		[SerializeField]
		private GameObject pillow;

		[SerializeField]
		private GameObject[] lootRewardPrefabs;

		[SerializeField]
		private GameObject backfacePrefab;

		private SpineCompactPlayback skeletonAnimation;

		[SerializeField]
		private float tutorialDelay;

		[SerializeField]
		private string introAnimationName;

		[SerializeField]
		private string idleAnimationName;

		[SerializeField]
		private string[] hitAnimationNames;

		[SerializeField]
		private string[] openAnimationNames;

		[SerializeField]
		private int maxRewardCount = 8;

		[SerializeField]
		private ParticleSystem explosionEffect;

		[SerializeField]
		private ParticleSystem bounceEffect;

		[SerializeField]
		private AudioSource[] openLaugh;

		private Transform[] iconRoots;

		private Transform[] backfaceRoots;

		private List<LootRewardElement> rewardElements;

		private Tutorial.Pointer pointer;

		private Tutorial.PointerTimeLine tutorial;

		private bool tutorialRunning;

		private bool canBeHit;

		private int hitCounter;

		private int openIndex = -1;

		private Collider collider;

		private LootCrateType lootCrateType;

		private GameData gameData;

		public Action onOpeningDone;

		public Action onOpeningStart;
	}
}
