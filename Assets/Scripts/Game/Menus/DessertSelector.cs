using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Menus
{
	public class DessertSelector : MonoBehaviour, WidgetListener
	{
		// A configured prize percentage is a whole percent.
		private const float PercentToFraction = 100f;

		// A dessert icon is scaled up in the list and again while it flies to
		// the pig, and sits slightly in front of the button.
		private const float IconScale = 1.75f;
		private const float FlyingIconScale = 2.5f;
		private const float IconDepth = -0.1f;
		private const int PartCountSortingOrder = 3;

		// The pig waits this long for food, and this long between idle barks.
		private const float WaitForFoodSeconds = 1.5f;
		private const float IdleWaitSeconds = 7f;

		// A coin or scrap reward bursts at this rate; the reward panel and its
		// particles share one delay.
		private const float BurstRate = 10f;
		private const float RewardShowDelay = 1.3f;
		private const float ParticleDuration = 1.3f;

		// Junk flies to the pig from this depth, one step after the drop.
		private const float JunkSpawnDepth = -2f;
		private const float JunkSpawnDelay = 0.2f;

		// How the pig grows for each dessert: an initial scale, a stepping
		// multiplier and a limit.
		private const float InitialScale = 3f;
		private const float GrowStepMultiplier = 1.1f;
		private const float GrowLimit = 6f;

		// Serialized defaults: the prize probabilities, the feeding prize table's
		// total width, the idle timers and the pig's initial weight.
		private const float DefaultPrizeProbability = 0.1f;
		private const float DefaultDesktopPrizeProbability = 0.25f;
		private const float DefaultTotalRangeWidth = 100f;
		private const float IdleTimeout = 5f;
		private const float IdleAnimationTimeoutMin = 5f;
		private const float IdleAnimationTimeoutMax = 10f;
		private const float DefaultKingPigWeight = 100f;

		private void Awake()
		{
			if (DeviceInfo.IsDesktop)
			{
				m_PrizeProbability = m_PrizeProbabilityDesktop;
			}
			m_scrollList = m_menu.transform.Find("ScrollList").GetComponent<ScrollList>();
			m_scrollList.SetListener(this);
			m_hudCam = Singleton<GuiManager>.Instance.FindCamera();
			m_mainCam = GameObject.FindGameObjectWithTag("MainCamera").GetComponent<Camera>();
			m_kingPig = (FindAnyObjectByType(typeof(KingPig)) as KingPig).gameObject;
			CapsuleCollider mouthCollider = GameObject.FindGameObjectWithTag("KingPigMouth").GetComponent<CapsuleCollider>();
			mouthCollider.enabled = true;
			m_CurGrowScale = GameProgress.GetFloat(ProgressKeys.KingPigFeedScale, m_InitialScale, GameProgress.Location.Local, null);
			m_kingPig.transform.parent.localScale = m_CurGrowScale * Vector3.one;
			int configuredPrizePercent = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_prize_probabilities", "Prize");
			if (configuredPrizePercent > 0)
			{
				m_PrizeProbability = (float)configuredPrizePercent / PercentToFraction;
			}
			float totalRangeWidth = 0f;
			List<FeedingPrize> prizes;
			if (Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				prizes = m_FeedingPrizesChina;
			}
			else if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				prizes = m_FeedingPrizesOdyssey;
			}
			else
			{
				prizes = m_FeedingPrizes;
			}
			foreach (FeedingPrize prize in prizes)
			{
				int configuredPrizeWeight = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_prize_probabilities", prize.type.ToString());
				if (configuredPrizeWeight > 0)
				{
					prize.rangeWidth = (float)configuredPrizeWeight;
				}
				totalRangeWidth += prize.rangeWidth;
			}
			m_totalRangeWidth = totalRangeWidth;
			ScrapButton.Instance.EnableButton(false);
		}

		private void Start()
		{
			CreateDessertButtonList();
			m_kingPig.GetComponent<KingPig>().SetExpression(Pig.Expressions.Normal);
			KeyListener.keyPressed += HandleKeyPressed;
		}

		private void OnDestroy()
		{
			KeyListener.keyPressed -= HandleKeyPressed;
		}

		private void CreateDessertButtonList()
		{
			availableDessertsCount = 0;
			foreach (GameObject dessert in m_gameData.m_desserts)
			{
				int dessertCount = GameProgress.DessertCount(dessert.GetComponent<Dessert>().saveId);
				availableDessertsCount += dessertCount;
				if (dessertCount > 0)
				{
					GameObject button = Instantiate<GameObject>(m_dessertButtonPrefab);
					GameObject icon = Instantiate<GameObject>(dessert.GetComponent<Dessert>().prefabIcon);
					icon.transform.parent = button.transform;
					icon.transform.localScale = new Vector3(IconScale, IconScale, 1f);
					icon.transform.localPosition = new Vector3(0f, 0f, IconDepth);
					icon.GetComponent<MeshRenderer>().sortingOrder = 1;
					button.GetComponent<DraggableButton>().Icon = icon;
					button.GetComponent<DraggableButton>().DragIconPrefab = icon;
					button.GetComponent<DraggableButton>().DragIconScale = IconScale;
					button.GetComponent<DraggableButton>().DragObject = dessert;
					Transform partCountTransform = button.transform.Find("PartCount");
					partCountTransform.GetComponent<TextMeshPro>().text = dessertCount.ToString();
					partCountTransform.GetComponent<MeshRenderer>().sortingOrder = PartCountSortingOrder;
					button.transform.parent = m_scrollList.transform;
					m_scrollList.AddButton(button.GetComponent<Widget>());
				}
			}
		}

		public void Select(Widget widget, object targetObject)
		{
		}

		public void StartDrag(Widget widget, object targetObject)
		{
			SetIdle(false);
			KingPig kingPig = m_kingPig.GetComponent<KingPig>();
			kingPig.FollowMouse = true;
			if (!IsEating)
			{
				kingPig.SetExpression(Pig.Expressions.WaitForFood);
			}
			m_defaultExpression = Pig.Expressions.WaitForFood;
			EventManager.Send(new DragStartedEvent(PartIds.Balloon));
			m_draggingDessert = true;
			m_waitForFoodTimer = WaitForFoodSeconds;
		}

		public void CancelDrag(Widget widget, object targetObject)
		{
			SetIdle(true);
			m_kingPig.GetComponent<KingPig>().FollowMouse = false;
			if (!IsEating)
			{
				m_kingPig.GetComponent<KingPig>().SetExpression(Pig.Expressions.Normal);
			}
			m_defaultExpression = Pig.Expressions.Normal;
			m_draggingDessert = false;
		}

		private void DelayAction(Action action, float time = 1f)
		{
			StartCoroutine(DelayActionCorutine(action, time));
		}

		private IEnumerator DelayActionCorutine(Action action, float time)
		{
			yield return new WaitForSeconds(time);
			action();
			yield break;
		}

		public void Drop(Widget widget, Vector3 position, object targetObject)
		{
			SetIdle(true);
			m_kingPig.GetComponent<KingPig>().FollowMouse = false;
			m_defaultExpression = Pig.Expressions.Normal;
			m_draggingDessert = false;
			Vector3 screenPoint = m_hudCam.WorldToScreenPoint(position);
			Vector3 worldPoint = m_mainCam.ScreenToWorldPoint(screenPoint);
			worldPoint.z = m_kingPig.transform.position.z;
			Rect screenRect = new Rect(0f, 0f, (float)m_hudCam.pixelWidth, (float)m_hudCam.pixelHeight);
			if (m_FoodPrefab && screenRect.Contains(screenPoint))
			{
				GameObject food = Instantiate<GameObject>(m_FoodPrefab, worldPoint, Quaternion.identity);
				food.GetComponent<DessertFood>().m_DessertButton = widget;
				food.GetComponent<DessertFood>().m_DessertSelector = this;
				GameObject icon = Instantiate<GameObject>(widget.GetComponent<DraggableButton>().Icon, worldPoint, Quaternion.identity);
				icon.transform.parent = food.transform;
				icon.layer = 0;
				icon.transform.localScale = new Vector3(FlyingIconScale, FlyingIconScale, 1f);
				m_dessertInScene = food;
			}
		}

		private void SetButtonCount(Widget button, int count)
		{
			Transform partCountTransform = button.transform.Find("PartCount");
			partCountTransform.GetComponent<TextMeshPro>().text = count.ToString();
		}

		private FeedingPrize SelectFeedingPrize()
		{
			float randomWidth = UnityEngine.Random.value * m_totalRangeWidth;
			float accumulatedWidth = 0f;
			List<FeedingPrize> prizes;
			if (Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				prizes = m_FeedingPrizesChina;
			}
			else if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				prizes = m_FeedingPrizesOdyssey;
			}
			else
			{
				prizes = m_FeedingPrizes;
			}
			foreach (FeedingPrize prize in prizes)
			{
				accumulatedWidth += prize.rangeWidth;
				if (randomWidth <= accumulatedWidth)
				{
					return prize;
				}
			}
			return null;
		}

		private FeedingPrize.PrizeType GiveReward(GameObject dessert)
		{
			FeedingPrize.PrizeType rewardPrizeType = FeedingPrize.PrizeType.None;
			int eatenDessertsCount = GameProgress.EatenDessertsCount();
			if (UnityEngine.Random.value < m_PrizeProbability || eatenDessertsCount <= 1 || dessert.name == "GoldenCake")
			{
				FeedingPrize selectedPrize;
				if (eatenDessertsCount <= 1)
				{
					selectedPrize = null;
					foreach (FeedingPrize candidatePrize in m_FeedingPrizes)
					{
						if (candidatePrize.type == FeedingPrize.PrizeType.SuperGlue)
						{
							selectedPrize = candidatePrize;
							break;
						}
					}
				}
				else
				{
					selectedPrize = SelectFeedingPrize();
				}
				FeedingPrize prize = selectedPrize;
				if (dessert.name == "GoldenCake" && prize.type == FeedingPrize.PrizeType.Junk)
				{
					prize = m_FeedingPrizes[1];
				}
				if (prize != null)
				{
					if (prize.type != FeedingPrize.PrizeType.Junk && prize.type != FeedingPrize.PrizeType.None)
					{
						GameObject animationNode = m_Reward.transform.Find("Offset/AnimationNode").gameObject;
						if (animationNode.transform.childCount > 0)
						{
							Destroy(animationNode.transform.GetChild(0).gameObject);
						}
						GameObject icon = Instantiate<GameObject>(prize.icon, animationNode.transform.position, animationNode.transform.rotation);
						icon.transform.parent = animationNode.transform;
						icon.transform.localScale = Vector3.one * prize.iconScale;
						CurrencyParticleBurst particleBurst = null;
						string rewardDescription = "King Pig feeding prize";
						switch (prize.type)
						{
							case FeedingPrize.PrizeType.SuperGlue:
								GameProgress.AddSuperGlue(1);
								break;
							case FeedingPrize.PrizeType.SuperMagnet:
								GameProgress.AddSuperMagnet(1);
								break;
							case FeedingPrize.PrizeType.TurboCharge:
								GameProgress.AddTurboCharge(1);
								break;
							case FeedingPrize.PrizeType.SuperMechanic:
								GameProgress.AddBluePrints(1);
								break;
							case FeedingPrize.PrizeType.NightVision:
								GameProgress.AddNightVision(1);
								break;
							case FeedingPrize.PrizeType.SnoutCoins:
								{
									int minimumCoins = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_snout_reward", "min");
									int maximumCoins = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_snout_reward", "max");
									int coinAmount = UnityEngine.Random.Range(minimumCoins, maximumCoins + 1);
									if (coinAmount > 0)
									{
										if (Singleton<DoubleRewardManager>.Instance.HasDoubleReward)
										{
											coinAmount *= 2;
										}
										GameProgress.AddSnoutCoins(coinAmount);
										GameObject mouthObject = GameObject.FindGameObjectWithTag("KingPigMouth");
										if (mouthObject != null)
										{
											Camera mainCamera = Camera.main;
											Camera hudCamera = Singleton<GuiManager>.Instance.FindCamera();
											if (mainCamera == null || hudCamera == null)
											{
												break;
											}
											Vector3 mouthPosition = mouthObject.transform.position * (1f / mainCamera.orthographicSize);
											icon.transform.parent = null;
											icon.transform.position = mouthPosition * hudCamera.orthographicSize;
										}
										particleBurst = icon.GetComponent<CurrencyParticleBurst>();
										if (particleBurst != null)
										{
											particleBurst.SetBurst(coinAmount, BurstRate, true);
										}
									}
									break;
								}
							case FeedingPrize.PrizeType.Scrap:
								{
									int minimumScrap = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_scrap_reward", "min");
									int maximumScrap = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_scrap_reward", "max");
									int scrapAmount = UnityEngine.Random.Range(minimumScrap, maximumScrap + 1);
									if (scrapAmount > 0)
									{
										GameProgress.AddScrap(scrapAmount);
										GameObject mouthObject = GameObject.FindGameObjectWithTag("KingPigMouth");
										if (mouthObject != null)
										{
											Camera mainCamera = Camera.main;
											Camera hudCamera = Singleton<GuiManager>.Instance.FindCamera();
											if (mainCamera == null || hudCamera == null)
											{
												break;
											}
											Vector3 mouthPosition = mouthObject.transform.position * (1f / mainCamera.orthographicSize);
											icon.transform.parent = null;
											icon.transform.position = mouthPosition * hudCamera.orthographicSize;
										}
										particleBurst = icon.GetComponent<CurrencyParticleBurst>();
										if (particleBurst != null)
										{
											particleBurst.SetBurst(scrapAmount, BurstRate, true);
										}
									}
									break;
								}
						}
						if (prize.type == FeedingPrize.PrizeType.SnoutCoins || prize.type == FeedingPrize.PrizeType.Scrap)
						{
							DelayAction(delegate
							{
								if (particleBurst != null)
								{
									particleBurst.Burst();
								}
							}, RewardShowDelay);
						}
						else
						{
							DelayAction(delegate
							{
								m_Reward.SetActive(true);
							}, m_GrowDuration);
						}
						if (PlayerProgressBar.Instance != null && Singleton<PlayerProgress>.IsInstantiated())
						{
							GameObject mouthObject = GameObject.FindGameObjectWithTag("KingPigMouth");
							Vector3 mouthPosition = mouthObject.transform.position * (1f / m_mainCam.orthographicSize);
							mouthPosition *= m_hudCam.orthographicSize;
							PlayerProgressBar.Instance.DelayUpdate();
							int experienceGained = Singleton<PlayerProgress>.Instance.AddExperience(PlayerProgress.ExperienceType.KingBurp);
							PlayerProgressBar.Instance.AddParticles(mouthPosition, experienceGained, ParticleDuration, 0f, null);
						}
					}
					rewardPrizeType = prize.type;
				}
			}
			return rewardPrizeType;
		}

		public bool IsEating => isEating;

		private void SetIdle(bool isEnabled)
		{
			if (m_IsIdleEnabled != isEnabled)
			{
				if (isEnabled)
				{
					m_IdleTime = 0f;
				}
				m_IsIdleEnabled = isEnabled;
			}
		}

		private IEnumerator PlayChewingAnim(float time)
		{
			KingPig kingPig = m_kingPig.GetComponent<KingPig>();
			PlayKingPigExpressionAudioEffect(Pig.Expressions.Chew);
			yield return StartCoroutine(kingPig.PlayAnimation(Pig.Expressions.Chew, time));
			kingPig.SetExpression(m_defaultExpression);
			yield break;
		}

		private IEnumerator PlayChewThenShrinkAndBurpAnim(float chewTime, float burpTime, FeedingPrize.PrizeType prizeType)
		{
			KingPig kingPig = m_kingPig.GetComponent<KingPig>();
			PlayKingPigExpressionAudioEffect(Pig.Expressions.Chew);
			yield return StartCoroutine(kingPig.PlayAnimation(Pig.Expressions.Chew, chewTime));
			DelayAction(delegate
			{
				scaleAnimTime = 0f;
				if (prizeType == FeedingPrize.PrizeType.Junk || prizeType == FeedingPrize.PrizeType.None)
				{
					GameObject mouthObject = GameObject.FindGameObjectWithTag("KingPigMouth");
					int junkPrizeIndex = UnityEngine.Random.Range(0, m_JunkPrizes.Length);
					Vector3 spawnPosition = mouthObject.transform.position;
					spawnPosition.z = JunkSpawnDepth;
					Instantiate<GameObject>(m_JunkPrizes[junkPrizeIndex], spawnPosition, Quaternion.identity);
				}
			}, JunkSpawnDelay);
			PlayKingPigExpressionAudioEffect(Pig.Expressions.Burp);
			yield return StartCoroutine(kingPig.PlayAnimation(Pig.Expressions.Burp, burpTime));
			kingPig.SetExpression(m_defaultExpression);
			yield break;
		}

		private IEnumerator PlayMissAnim(float time)
		{
			KingPig kingPig = m_kingPig.GetComponent<KingPig>();
			PlayKingPigExpressionAudioEffect(Pig.Expressions.Fear);
			yield return StartCoroutine(kingPig.PlayAnimation(Pig.Expressions.Fear, time));
			kingPig.SetExpression(m_defaultExpression);
			yield break;
		}

		private IEnumerator PlayIdleAnim()
		{
			KingPig kingPig = m_kingPig.GetComponent<KingPig>();
			Pig.Expressions idleExpression = m_IdleExpressions[UnityEngine.Random.Range(0, m_IdleExpressions.Length)];
			PlayKingPigExpressionAudioEffect(idleExpression);
			yield return StartCoroutine(kingPig.PlayAnimation(idleExpression));
			kingPig.SetExpression(m_defaultExpression);
			yield break;
		}

		private void PlayKingPigExpressionAudioEffect(Pig.Expressions expr)
		{
			if (m_LastExpressionSound)
			{
				if (m_LastAudioExpression == expr)
				{
					return;
				}
				if (m_LastAudioExpression == Pig.Expressions.WaitForFood)
				{
					AudioOutput.Stop(m_LastExpressionSound);
				}
			}
			PigExpressionSound pigExpressionSound = null;
			foreach (PigExpressionSound candidateSound in m_expressionSounds)
			{
				if (candidateSound.Expression == expr)
				{
					pigExpressionSound = candidateSound;
					break;
				}
			}
			if (pigExpressionSound != null && pigExpressionSound.SoundFx != null && pigExpressionSound.SoundFx.Length > 0)
			{
				AudioSource effectSource = pigExpressionSound.SoundFx[UnityEngine.Random.Range(0, pigExpressionSound.SoundFx.Length)];
				m_LastExpressionSound = Singleton<AudioManager>.Instance.Play2dEffect(effectSource);
				m_LastAudioExpression = expr;
			}
		}

		public void MissDessert(Widget widget)
		{
			if (IsEating)
			{
				return;
			}
			m_defaultExpression = Pig.Expressions.Normal;
			StartCoroutine(PlayMissAnim(0.5f));
		}

		public void EatDessert(Widget widget)
		{
			if (IsEating || widget == null)
			{
				return;
			}
			isEating = true;
			GameObject dessert = (GameObject)widget.GetComponent<DraggableButton>().DragObject;
			GameProgress.EatDesserts(dessert.GetComponent<Dessert>().saveId, 1);
			int remainingDesserts = GameProgress.DessertCount(dessert.GetComponent<Dessert>().saveId);
			SetButtonCount(widget, remainingDesserts);
			availableDessertsCount--;
			StartCoroutine(PlayChewingAnim(1f));
			if (remainingDesserts <= 0)
			{
				if (widget.GetComponent<DraggableButton>().isDragging)
				{
					CancelDrag(widget, null);
				}
				m_scrollList.RemoveButton(widget);
			}
			FeedingPrize.PrizeType prizeType = GiveReward(dessert);
			m_CurGrowScale = m_CurGrowScale * m_GrowStepMul + m_GrowStepAdd;
			if (m_CurGrowScale > m_GrowLimit || prizeType != FeedingPrize.PrizeType.None)
			{
				m_CurGrowScale = m_InitialScale;
				StartCoroutine(PlayChewThenShrinkAndBurpAnim(1f, m_GrowDuration, prizeType));
			}
			else
			{
				if (m_GrowSoundFx)
				{
					Singleton<AudioManager>.Instance.Play2dEffect(m_GrowSoundFx);
				}
				scaleAnimTime = 0f;
			}
			GameProgress.SetFloat(ProgressKeys.KingPigFeedScale, m_CurGrowScale, GameProgress.Location.Local);
			scaleStart = m_kingPig.transform.parent.localScale;
		}

		private void Update()
		{
			if (m_BuyButton != null)
			{
				if (Singleton<BuildCustomizationLoader>.Instance.IsChina && availableDessertsCount == 0)
				{
					m_BuyButton.SetActive(true);
				}
				else
				{
					m_BuyButton.SetActive(false);
				}
			}
			if (scaleAnimTime >= 0f)
			{
				scaleAnimTime += Time.deltaTime / m_GrowDuration;
				if (scaleAnimTime > 1f)
				{
					isEating = false;
					scaleAnimTime = -1f;
				}
				else
				{
					m_kingPig.transform.parent.localScale = Vector3.Lerp(scaleStart, Vector3.one * m_CurGrowScale, scaleAnimTime);
				}
			}
			if (m_IsIdleEnabled)
			{
				m_IdleTime += Time.deltaTime;
				if (m_IdleTime >= m_IdleTimeout)
				{
					m_IdleTime = m_IdleTimeout;
					m_IdleAnimTime += Time.deltaTime;
					if (m_IdleAnimTime > m_CurIdleAnimTimeOut)
					{
						m_IdleAnimTime = 0f;
						m_CurIdleAnimTimeOut = UnityEngine.Random.Range(m_IdleAnimTimeoutMin, m_IdleAnimTimeoutMax);
						StartCoroutine(PlayIdleAnim());
					}
				}
			}
			if (m_draggingDessert)
			{
				GuiManager.Pointer pointer = GuiManager.GetPointer();
				Vector3 pointerPosition = m_mainCam.ScreenToWorldPoint(pointer.position);
				EventManager.Send(new DraggingPartEvent(PartIds.Balloon, pointerPosition));
				KingPig kingPig = m_kingPig.GetComponent<KingPig>();
				if (kingPig.CurrentExpression == Pig.Expressions.Normal)
				{
					kingPig.SetExpression(Pig.Expressions.WaitForFood);
				}
				if (kingPig.CurrentExpression == Pig.Expressions.WaitForFood)
				{
					m_waitForFoodTimer -= Time.deltaTime;
					if (m_waitForFoodTimer <= 0f)
					{
						PlayKingPigExpressionAudioEffect(Pig.Expressions.WaitForFood);
						m_waitForFoodTimer = IdleWaitSeconds;
					}
				}
			}
			else if (m_dessertInScene)
			{
				Vector3 dessertPosition = m_dessertInScene.transform.position;
				EventManager.Send(new DraggingPartEvent(PartIds.Balloon, dessertPosition));
			}
		}

		private void HandleKeyPressed(KeyCode obj)
		{
		}

		private void OnApplicationPause(bool paused)
		{
			if (paused && m_scrollList)
			{
				m_scrollList.ResetSelection();
			}
		}

		[SerializeField]
		private GameObject m_dessertButtonPrefab;

		[SerializeField]
		private GameData m_gameData;

		[SerializeField]
		private GameObject m_Reward;

		[SerializeField]
		private GameObject m_FoodPrefab;

		[SerializeField]
		private GameObject m_menu;

		[SerializeField]
		private GameObject m_BuyButton;

		[SerializeField]
		private float m_InitialScale = InitialScale;

		[SerializeField]
		private float m_GrowStepMul = GrowStepMultiplier;

		[SerializeField]
		private float m_GrowStepAdd;

		[SerializeField]
		private float m_GrowLimit = GrowLimit;

		[SerializeField]
		private float m_GrowDuration = 0.5f;

		private float m_CurGrowScale = InitialScale;

		private float scaleAnimTime = -1f;

		private Vector3 scaleStart = Vector3.one;

		private bool isEating;

		private Pig.Expressions m_defaultExpression;

		private bool m_draggingDessert;

		private float m_waitForFoodTimer;

		private GameObject m_dessertInScene;

		[Range(0f, 1f)]
		[SerializeField]
		private float m_PrizeProbability = DefaultPrizeProbability;

		[Range(0f, 1f)]
		[SerializeField]
		private float m_PrizeProbabilityDesktop = DefaultDesktopPrizeProbability;

		[SerializeField]
		private List<FeedingPrize> m_FeedingPrizes = new List<FeedingPrize>();

		[SerializeField]
		private List<FeedingPrize> m_FeedingPrizesChina = new List<FeedingPrize>();

		[SerializeField]
		private List<FeedingPrize> m_FeedingPrizesOdyssey = new List<FeedingPrize>();

		[SerializeField]
		private GameObject[] m_JunkPrizes = new GameObject[0];

		private float m_totalRangeWidth = DefaultTotalRangeWidth;

		[SerializeField]
		private float m_IdleTimeout = IdleTimeout;

		[SerializeField]
		private float m_IdleAnimTimeoutMin = IdleAnimationTimeoutMin;

		[SerializeField]
		private float m_IdleAnimTimeoutMax = IdleAnimationTimeoutMax;

		private float m_IdleTime;

		private float m_IdleAnimTime;

		private float m_CurIdleAnimTimeOut;

		private bool m_IsIdleEnabled = true;

		[SerializeField]
		private Pig.Expressions[] m_IdleExpressions = new Pig.Expressions[]
		{
			Pig.Expressions.Blink,
			Pig.Expressions.Panting,
			Pig.Expressions.Laugh,
			Pig.Expressions.Snooze
		};

		[SerializeField]
		private AudioSource m_GrowSoundFx;

		[FormerlySerializedAs("expressionSounds")]
		[SerializeField]
		private PigExpressionSound[] m_expressionSounds;

		[HideInInspector]
		public readonly float KingPigInitialWeight = DefaultKingPigWeight;

		private ScrollList m_scrollList;

		private GameObject m_kingPig;

		private Camera m_hudCam;

		private Camera m_mainCam;

		private int availableDessertsCount;

		private AudioSource m_LastExpressionSound;

		private Pig.Expressions m_LastAudioExpression;
	}
}
