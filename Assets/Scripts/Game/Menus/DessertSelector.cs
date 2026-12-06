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

namespace RiseAndSwine.Menus
{
	public class DessertSelector : MonoBehaviour, WidgetListener
	{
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
			CapsuleCollider component = GameObject.FindGameObjectWithTag("KingPigMouth").GetComponent<CapsuleCollider>();
			component.enabled = true;
			m_CurGrowScale = GameProgress.GetFloat("KingPigFeedScale", m_InitialScale, GameProgress.Location.Local, null);
			m_kingPig.transform.parent.localScale = m_CurGrowScale * Vector3.one;
			int value = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_prize_probabilities", "Prize");
			if (value > 0)
			{
				m_PrizeProbability = (float)value / 100f;
			}
			float num = 0f;
			List<FeedingPrize> list;
			if (Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				list = m_FeedingPrizesChina;
			}
			else if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				list = m_FeedingPrizesOdyssey;
			}
			else
			{
				list = m_FeedingPrizes;
			}
			foreach (FeedingPrize feedingPrize in list)
			{
				int value2 = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_prize_probabilities", feedingPrize.type.ToString());
				if (value2 > 0)
				{
					feedingPrize.rangeWidth = (float)value2;
				}
				num += feedingPrize.rangeWidth;
			}
			m_totalRangeWidth = num;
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
			foreach (GameObject gameObject in m_gameData.m_desserts)
			{
				int num = GameProgress.DessertCount(gameObject.GetComponent<Dessert>().saveId);
				availableDessertsCount += num;
				if (num > 0)
				{
					GameObject gameObject2 = Instantiate<GameObject>(m_dessertButtonPrefab);
					GameObject gameObject3 = Instantiate<GameObject>(gameObject.GetComponent<Dessert>().prefabIcon);
					gameObject3.transform.parent = gameObject2.transform;
					gameObject3.transform.localScale = new Vector3(1.75f, 1.75f, 1f);
					gameObject3.transform.localPosition = new Vector3(0f, 0f, -0.1f);
					gameObject3.GetComponent<MeshRenderer>().sortingOrder = 1;
					gameObject2.GetComponent<DraggableButton>().Icon = gameObject3;
					gameObject2.GetComponent<DraggableButton>().DragIconPrefab = gameObject3;
					gameObject2.GetComponent<DraggableButton>().DragIconScale = 1.75f;
					gameObject2.GetComponent<DraggableButton>().DragObject = gameObject;
					Transform transform = gameObject2.transform.Find("PartCount");
					transform.GetComponent<TextMeshPro>().text = num.ToString();
					transform.GetComponent<MeshRenderer>().sortingOrder = 3;
					gameObject2.transform.parent = m_scrollList.transform;
					m_scrollList.AddButton(gameObject2.GetComponent<Widget>());
				}
			}
		}

		public void Select(Widget widget, object targetObject)
		{
		}

		public void StartDrag(Widget widget, object targetObject)
		{
			SetIdle(false);
			KingPig component = m_kingPig.GetComponent<KingPig>();
			component.m_followMouse = true;
			if (!IsEating())
			{
				component.SetExpression(Pig.Expressions.WaitForFood);
			}
			m_defaultExpression = Pig.Expressions.WaitForFood;
			EventManager.Send(new DragStartedEvent(BasePart.PartType.Balloon));
			m_draggingDessert = true;
			m_waitForFoodTimer = 1.5f;
		}

		public void CancelDrag(Widget widget, object targetObject)
		{
			SetIdle(true);
			m_kingPig.GetComponent<KingPig>().m_followMouse = false;
			if (!IsEating())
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
			m_kingPig.GetComponent<KingPig>().m_followMouse = false;
			m_defaultExpression = Pig.Expressions.Normal;
			m_draggingDessert = false;
			Vector3 vector = m_hudCam.WorldToScreenPoint(position);
			Vector3 position2 = m_mainCam.ScreenToWorldPoint(vector);
			position2.z = m_kingPig.transform.position.z;
			Rect rect = new Rect(0f, 0f, (float)m_hudCam.pixelWidth, (float)m_hudCam.pixelHeight);
			if (m_FoodPrefab && rect.Contains(vector))
			{
				GameObject gameObject = Instantiate<GameObject>(m_FoodPrefab, position2, Quaternion.identity);
				gameObject.GetComponent<DessertFood>().m_DessertButton = widget;
				gameObject.GetComponent<DessertFood>().m_DessertSelector = this;
				GameObject gameObject2 = Instantiate<GameObject>(widget.GetComponent<DraggableButton>().Icon, position2, Quaternion.identity);
				gameObject2.transform.parent = gameObject.transform;
				gameObject2.layer = 0;
				gameObject2.transform.localScale = new Vector3(2.5f, 2.5f, 1f);
				m_dessertInScene = gameObject;
			}
		}

		private void SetButtonCount(Widget button, int count)
		{
			Transform transform = button.transform.Find("PartCount");
			transform.GetComponent<TextMeshPro>().text = count.ToString();
		}

		private FeedingPrize SelectFeedingPrize()
		{
			float num = UnityEngine.Random.value * m_totalRangeWidth;
			float num2 = 0f;
			List<FeedingPrize> list;
			if (Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				list = m_FeedingPrizesChina;
			}
			else if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				list = m_FeedingPrizesOdyssey;
			}
			else
			{
				list = m_FeedingPrizes;
			}
			foreach (FeedingPrize feedingPrize in list)
			{
				num2 += feedingPrize.rangeWidth;
				if (num <= num2)
				{
					return feedingPrize;
				}
			}
			return null;
		}

		private FeedingPrize.PrizeType GiveReward(GameObject dessert)
		{
			FeedingPrize.PrizeType result = FeedingPrize.PrizeType.None;
			int num = GameProgress.EatenDessertsCount();
			if (UnityEngine.Random.value < m_PrizeProbability || num <= 1 || dessert.name == "GoldenCake")
			{
				FeedingPrize feedingPrize;
				if (num <= 1)
				{
					feedingPrize = null;
					foreach (FeedingPrize x in m_FeedingPrizes)
					{
						if (x.type == FeedingPrize.PrizeType.SuperGlue)
						{
							feedingPrize = x;
							break;
						}
					}
				}
				else
				{
					feedingPrize = SelectFeedingPrize();
				}
				FeedingPrize feedingPrize2 = feedingPrize;
				if (dessert.name == "GoldenCake" && feedingPrize2.type == FeedingPrize.PrizeType.Junk)
				{
					feedingPrize2 = m_FeedingPrizes[1];
				}
				if (feedingPrize2 != null)
				{
					if (feedingPrize2.type != FeedingPrize.PrizeType.Junk && feedingPrize2.type != FeedingPrize.PrizeType.None)
					{
						GameObject gameObject = m_Reward.transform.Find("Offset/AnimationNode").gameObject;
						if (gameObject.transform.childCount > 0)
						{
							Destroy(gameObject.transform.GetChild(0).gameObject);
						}
						GameObject gameObject2 = Instantiate<GameObject>(feedingPrize2.icon, gameObject.transform.position, gameObject.transform.rotation);
						gameObject2.transform.parent = gameObject.transform;
						gameObject2.transform.localScale = Vector3.one * feedingPrize2.iconScale;
						CurrencyParticleBurst burst = null;
						string text = "King Pig feeding prize";
						switch (feedingPrize2.type)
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
									int value = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_snout_reward", "min");
									int value2 = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_snout_reward", "max");
									int num2 = UnityEngine.Random.Range(value, value2 + 1);
									if (num2 > 0)
									{
										if (Singleton<DoubleRewardManager>.Instance.HasDoubleReward)
										{
											num2 *= 2;
										}
										GameProgress.AddSnoutCoins(num2);
										GameObject gameObject3 = GameObject.FindGameObjectWithTag("KingPigMouth");
										if (gameObject3 != null)
										{
											Camera main = Camera.main;
											Camera camera = Singleton<GuiManager>.Instance.FindCamera();
											if (main == null || camera == null)
											{
												break;
											}
											Vector3 a = gameObject3.transform.position * (1f / main.orthographicSize);
											gameObject2.transform.parent = null;
											gameObject2.transform.position = a * camera.orthographicSize;
										}
										burst = gameObject2.GetComponent<CurrencyParticleBurst>();
										if (burst != null)
										{
											burst.SetBurst(num2, 10f, true);
										}
									}
									break;
								}
							case FeedingPrize.PrizeType.Scrap:
								{
									int value3 = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_scrap_reward", "min");
									int value4 = Singleton<GameConfigurationManager>.Instance.GetValue<int>("king_pig_scrap_reward", "max");
									int num3 = UnityEngine.Random.Range(value3, value4 + 1);
									if (num3 > 0)
									{
										GameProgress.AddScrap(num3);
										GameObject gameObject4 = GameObject.FindGameObjectWithTag("KingPigMouth");
										if (gameObject4 != null)
										{
											Camera main2 = Camera.main;
											Camera camera2 = Singleton<GuiManager>.Instance.FindCamera();
											if (main2 == null || camera2 == null)
											{
												break;
											}
											Vector3 a2 = gameObject4.transform.position * (1f / main2.orthographicSize);
											gameObject2.transform.parent = null;
											gameObject2.transform.position = a2 * camera2.orthographicSize;
										}
										burst = gameObject2.GetComponent<CurrencyParticleBurst>();
										if (burst != null)
										{
											burst.SetBurst(num3, 10f, true);
										}
									}
									break;
								}
						}
						if (feedingPrize2.type == FeedingPrize.PrizeType.SnoutCoins || feedingPrize2.type == FeedingPrize.PrizeType.Scrap)
						{
							DelayAction(delegate
							{
								if (burst != null)
								{
									burst.Burst();
								}
							}, 1.3f);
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
							GameObject gameObject5 = GameObject.FindGameObjectWithTag("KingPigMouth");
							Vector3 vector = gameObject5.transform.position * (1f / m_mainCam.orthographicSize);
							vector *= m_hudCam.orthographicSize;
							PlayerProgressBar.Instance.DelayUpdate();
							int amount = Singleton<PlayerProgress>.Instance.AddExperience(PlayerProgress.ExperienceType.KingBurp);
							PlayerProgressBar.Instance.AddParticles(vector, amount, 1.3f, 0f, null);
						}
					}
					result = feedingPrize2.type;
				}
			}
			return result;
		}

		public bool IsEating()
		{
			return isEating;
		}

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
			KingPig kp = m_kingPig.GetComponent<KingPig>();
			PlayKingPigExpressionAudioEffect(Pig.Expressions.Chew);
			yield return StartCoroutine(kp.PlayAnimation(Pig.Expressions.Chew, time));
			kp.SetExpression(m_defaultExpression);
			yield break;
		}

		private IEnumerator PlayChewThenShrinkAndBurpAnim(float chewTime, float burpTime, FeedingPrize.PrizeType prizeType)
		{
			KingPig kp = m_kingPig.GetComponent<KingPig>();
			PlayKingPigExpressionAudioEffect(Pig.Expressions.Chew);
			yield return StartCoroutine(kp.PlayAnimation(Pig.Expressions.Chew, chewTime));
			DelayAction(delegate
			{
				scaleAnimTime = 0f;
				if (prizeType == FeedingPrize.PrizeType.Junk || prizeType == FeedingPrize.PrizeType.None)
				{
					GameObject gameObject = GameObject.FindGameObjectWithTag("KingPigMouth");
					int num = UnityEngine.Random.Range(0, m_JunkPrizes.Length);
					Vector3 position = gameObject.transform.position;
					position.z = -2f;
					Instantiate<GameObject>(m_JunkPrizes[num], position, Quaternion.identity);
				}
			}, 0.2f);
			PlayKingPigExpressionAudioEffect(Pig.Expressions.Burp);
			yield return StartCoroutine(kp.PlayAnimation(Pig.Expressions.Burp, burpTime));
			kp.SetExpression(m_defaultExpression);
			yield break;
		}

		private IEnumerator PlayMissAnim(float time)
		{
			KingPig kp = m_kingPig.GetComponent<KingPig>();
			PlayKingPigExpressionAudioEffect(Pig.Expressions.Fear);
			yield return StartCoroutine(kp.PlayAnimation(Pig.Expressions.Fear, time));
			kp.SetExpression(m_defaultExpression);
			yield break;
		}

		private IEnumerator PlayIdleAnim()
		{
			KingPig kp = m_kingPig.GetComponent<KingPig>();
			Pig.Expressions idleExp = m_IdleExpressions[UnityEngine.Random.Range(0, m_IdleExpressions.Length)];
			PlayKingPigExpressionAudioEffect(idleExp);
			yield return StartCoroutine(kp.PlayAnimation(idleExp));
			kp.SetExpression(m_defaultExpression);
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
			foreach (PigExpressionSound x in expressionSounds)
			{
				if (x.expression == expr)
				{
					pigExpressionSound = x;
					break;
				}
			}
			if (pigExpressionSound != null && pigExpressionSound.soundFx != null && pigExpressionSound.soundFx.Length > 0)
			{
				AudioSource effectSource = pigExpressionSound.soundFx[UnityEngine.Random.Range(0, pigExpressionSound.soundFx.Length)];
				m_LastExpressionSound = Singleton<AudioManager>.Instance.Play2dEffect(effectSource);
				m_LastAudioExpression = expr;
			}
		}

		public void MissDessert(Widget widget)
		{
			if (IsEating())
			{
				return;
			}
			m_defaultExpression = Pig.Expressions.Normal;
			StartCoroutine(PlayMissAnim(0.5f));
		}

		public void EatDessert(Widget widget)
		{
			if (IsEating() || widget == null)
			{
				return;
			}
			isEating = true;
			GameObject gameObject = (GameObject)widget.GetComponent<DraggableButton>().DragObject;
			GameProgress.EatDesserts(gameObject.GetComponent<Dessert>().saveId, 1);
			int num = GameProgress.DessertCount(gameObject.GetComponent<Dessert>().saveId);
			SetButtonCount(widget, num);
			availableDessertsCount--;
			StartCoroutine(PlayChewingAnim(1f));
			if (num <= 0)
			{
				if (widget.GetComponent<DraggableButton>().isDragging)
				{
					CancelDrag(widget, null);
				}
				m_scrollList.RemoveButton(widget);
			}
			FeedingPrize.PrizeType prizeType = GiveReward(gameObject);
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
			GameProgress.SetFloat("KingPigFeedScale", m_CurGrowScale, GameProgress.Location.Local);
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
				Vector3 position = m_mainCam.ScreenToWorldPoint(pointer.position);
				EventManager.Send(new DraggingPartEvent(BasePart.PartType.Balloon, position));
				KingPig component = m_kingPig.GetComponent<KingPig>();
				if (component.m_currentExpression == Pig.Expressions.Normal)
				{
					component.SetExpression(Pig.Expressions.WaitForFood);
				}
				if (component.m_currentExpression == Pig.Expressions.WaitForFood)
				{
					m_waitForFoodTimer -= Time.deltaTime;
					if (m_waitForFoodTimer <= 0f)
					{
						PlayKingPigExpressionAudioEffect(Pig.Expressions.WaitForFood);
						m_waitForFoodTimer = 7f;
					}
				}
			}
			else if (m_dessertInScene)
			{
				Vector3 position2 = m_dessertInScene.transform.position;
				EventManager.Send(new DraggingPartEvent(BasePart.PartType.Balloon, position2));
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

		public GameObject m_dessertButtonPrefab;

		public GameData m_gameData;

		public GameObject m_Reward;

		public GameObject m_FoodPrefab;

		public GameObject m_menu;

		public GameObject m_BuyButton;

		public float m_InitialScale = 3f;

		public float m_GrowStepMul = 1.1f;

		public float m_GrowStepAdd;

		public float m_GrowLimit = 6f;

		public float m_GrowDuration = 0.5f;

		private float m_CurGrowScale = 3f;

		private float scaleAnimTime = -1f;

		private Vector3 scaleStart = Vector3.one;

		private bool isEating;

		private Pig.Expressions m_defaultExpression;

		private bool m_draggingDessert;

		private float m_waitForFoodTimer;

		private GameObject m_dessertInScene;

		[Range(0f, 1f)]
		public float m_PrizeProbability = 0.1f;

		[Range(0f, 1f)]
		public float m_PrizeProbabilityDesktop = 0.25f;

		public List<FeedingPrize> m_FeedingPrizes = new List<FeedingPrize>();

		public List<FeedingPrize> m_FeedingPrizesChina = new List<FeedingPrize>();

		[SerializeField]
		private List<FeedingPrize> m_FeedingPrizesOdyssey = new List<FeedingPrize>();

		public GameObject[] m_JunkPrizes = new GameObject[0];

		private float m_totalRangeWidth = 100f;

		public float m_IdleTimeout = 5f;

		public float m_IdleAnimTimeoutMin = 5f;

		public float m_IdleAnimTimeoutMax = 10f;

		private float m_IdleTime;

		private float m_IdleAnimTime;

		private float m_CurIdleAnimTimeOut;

		private bool m_IsIdleEnabled = true;

		public Pig.Expressions[] m_IdleExpressions = new Pig.Expressions[]
		{
			Pig.Expressions.Blink,
			Pig.Expressions.Panting,
			Pig.Expressions.Laugh,
			Pig.Expressions.Snooze
		};

		public AudioSource m_GrowSoundFx;

		public PigExpressionSound[] expressionSounds;

		[HideInInspector]
		public readonly float KingPigInitialWeight = 100f;

		private ScrollList m_scrollList;

		private GameObject m_kingPig;

		private Camera m_hudCam;

		private Camera m_mainCam;

		private int availableDessertsCount;

		private AudioSource m_LastExpressionSound;

		private Pig.Expressions m_LastAudioExpression;
	}
}
