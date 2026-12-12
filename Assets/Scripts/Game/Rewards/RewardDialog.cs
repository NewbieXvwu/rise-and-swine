using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Modding;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Rewards
{
	public class RewardDialog : MonoBehaviour
	{
		// Row width, in characters, of the info and error texts; Japanese text
		// wraps on shorter rows.
		private const int InfoRowCharacters = 24;

		private const int JapaneseInfoRowCharacters = 18;

		// Width of the dialog panel: narrow before the first day is claimed,
		// wide once earlier days are shown to the left.
		private const float NarrowPanelWidth = 16f;

		private const float WidePanelWidth = 21f;

		// Extra width of the centre day background while the first day is shown.
		private const float CenterDayExtraWidth = 0.8f;

		// Horizontal distance between two days in the reward strip.
		private const float DaySpacing = 6.8f;

		// While the strip slides, the centre background resize runs this far
		// ahead (in seconds) of the slide, and the day texts switch once this
		// fraction of the slide has passed.
		private const float CenterDayResizeLead = 0.2f;

		private const float DayTextSwitchFraction = 0.25f;

		// Day labels outside 1..30 show a dash.
		private const int LastDayNumber = 30;

		// Scale of the day labels per locale, for other days and for the first
		// day; the first-day label is the longer text.
		private const float DefaultDayTextScale = 0.8f;

		private const float DefaultFirstDayTextScale = 0.65f;

		private const float EnglishFirstDayTextScale = 0.8f;

		private const float JapaneseDayTextScale = 0.9f;

		private const float ChineseDayTextScale = 1.3f;

		// Pause after a claimed reward settles, in seconds.
		private const float ClaimSettleSeconds = 0.2f;

		// Reward icons shrink with their horizontal distance from the dialog
		// centre, down to the scaling curve's end at this distance.
		private const float ScaleFalloffDistance = 11f;

		// Scale of the claim button text: smaller for the countdown, larger for
		// the claim prompt.
		private const float CountdownTextScale = 0.16f;

		private const float ClaimTextScale = 0.24f;

		// Seconds to wait for the reward server time before showing the error.
		private const float DefaultWaitSeconds = 15f;

		private void Awake()
		{
			infoTxt = infoText.GetComponent<TextMeshPro>();
			infoTxt.text = string.Empty;
			claimBtnTxt = claimButtonText.GetComponent<TextMeshPro>();
			sb = new StringBuilder();
		}

		private void UpdateTextMeshLocale(TextMeshPro textMesh, string localeKey, int maxRowCharacters = -1, string postfix = "")
		{
			if (textMesh == null)
			{
				return;
			}
			textMesh.text = localeKey;
			TextMeshLocale component = textMesh.GetComponent<TextMeshLocale>();
			if (component != null)
			{
				component.RefreshTranslation(null);
				if (TextMeshHelper.UsesKanjiCharacters() && localeKey.Equals("REWARD_DAY"))
				{
					component.Postfix = string.Empty;
					textMesh.text = string.Format(textMesh.text, postfix.Replace(" ", string.Empty));
				}
				else
				{
					component.Postfix = ((!string.IsNullOrEmpty(postfix)) ? postfix : string.Empty);
				}
			}
			TextMeshHelper.Wrap(textMesh, maxRowCharacters, false);
		}

		private void OnApplicationFocus(bool focus)
		{
			if (focus)
			{
				UpdateTextMeshLocale(errorText, "REWARD_ERROR", InfoRowCharacters, string.Empty);
			}
		}

		private void Start()
		{
			PopulateDailyRewards();
			UpdateScales();
			gameObject.SetActive(false);
		}

		private void OnEnable()
		{
			Singleton<GuiManager>.Instance.GrabPointer(this);
			Singleton<KeyListener>.Instance.GrabFocus(this);
			KeyListener.keyReleased += HandleKeyReleased;
			if (!Singleton<RewardSystem>.IsInstantiated())
			{
				Destroy(gameObject);
				return;
			}
			StartCoroutine(OnEnableRoutine());
		}

		private void OnDisable()
		{
			RewardSystem.FreezeResetTime = false;
			StopAllCoroutines();
			if (Singleton<GuiManager>.Instance != null)
			{
				Singleton<GuiManager>.Instance.ReleasePointer(this);
			}
			if (Singleton<KeyListener>.Instance != null)
			{
				Singleton<KeyListener>.Instance.ReleaseFocus(this);
			}
			KeyListener.keyReleased -= HandleKeyReleased;
		}

		private IEnumerator OnEnableRoutine()
		{
			loadingIcon.gameObject.SetActive(true);
			rewardContainer.gameObject.SetActive(false);
			infoTxt.text = string.Empty;
			claimButtonRenderer.gameObject.SetActive(false);
			closeButton.gameObject.SetActive(false);
			errorText.GetComponent<Renderer>().enabled = false;
			hideFirstDayMask.enabled = true;
			timedOut = false;
			panel.width = NarrowPanelWidth;
			SetDayTexts(2);
			yield return null;
			SetDayTexts(-1);
			centerDayBG.localScale = Vector3.one + Vector3.right * CenterDayExtraWidth;
			float timeLeftToShowCloseButton = 2f;
			bool isShowingCloseButton = false;
			bool canShowCloseButton = true;
			float timeCounter = 0f;
			if (Application.internetReachability == NetworkReachability.NotReachable)
			{
				timeCounter = waitTime;
			}
			while (!Singleton<RewardSystem>.Instance.HasTime)
			{
				timeLeftToShowCloseButton -= Time.unscaledDeltaTime;
				if (!isShowingCloseButton && timeLeftToShowCloseButton <= 0f)
				{
					isShowingCloseButton = false;
					closeButton.gameObject.SetActive(true);
				}
				timeCounter += Time.unscaledDeltaTime;
				if (timeCounter > waitTime)
				{
					isShowingCloseButton = false;
					errorText.GetComponent<Renderer>().enabled = true;
					closeButton.gameObject.SetActive(true);
					loadingIcon.gameObject.SetActive(false);
					timedOut = true;
					yield return null;
					UpdateTextMeshLocale(errorText, "REWARD_ERROR", InfoRowCharacters, string.Empty);
					yield break;
				}
				yield return null;
			}
			if (Singleton<RewardSystem>.Instance.IsRewardReady())
			{
				ReadyToClaim();
			}
			else
			{
				claimBtnTxt.text = string.Empty;
			}
			if (claimRewardSequencePlaying || waitingToClaimReward)
			{
				canShowCloseButton = false;
				closeButton.gameObject.SetActive(false);
			}
			RewardSystem.FreezeResetTime = true;
			rewardContainer.gameObject.SetActive(true);
			claimButtonRenderer.gameObject.SetActive(true);
			loadingIcon.gameObject.SetActive(false);
			PopulateDailyRewards();
			UpdateScales();
			SetDayActive(RewardSystem.CurrentLevel, true);
			if (!isShowingCloseButton && canShowCloseButton)
			{
				while (timeLeftToShowCloseButton > 0f)
				{
					timeLeftToShowCloseButton -= Time.deltaTime;
					yield return null;
				}
				closeButton.gameObject.SetActive(true);
			}
			yield break;
		}

		private void Update()
		{
			UpdateClaimText();
		}

		private void SetInfoText(PrizeType prizeType, bool isBundle = false)
		{
			string localeKey = string.Empty;
			if (isBundle)
			{
				localeKey = m_bundleRewardInfo;
			}
			else
			{
				if (!m_rewardInfos.ContainsKey(prizeType))
				{
					infoTxt.text = string.Empty;
					return;
				}
				localeKey = m_rewardInfos[prizeType];
			}
			UpdateTextMeshLocale(infoTxt, localeKey, (!Singleton<Localizer>.Instance.CurrentLocale.Equals("ja-JP")) ? InfoRowCharacters : JapaneseInfoRowCharacters, string.Empty);
		}

		private void PopulateDailyRewards()
		{
			List<DailyRewardBundle> rewards = Singleton<RewardSystem>.Instance.Rewards;
			if (dailyRewards != null)
			{
				for (int i = 0; i < dailyRewards.Length; i++)
				{
					if (dailyRewards[i] != null)
					{
						Destroy(dailyRewards[i].gameObject);
					}
				}
			}
			dailyRewards = new Transform[rewards.Count];
			UnityEngine.Object original = Resources.Load("UI/Amazon/DailyReward");
			for (int j = 0; j < rewards.Count; j++)
			{
				GameObject gameObject = Instantiate(original) as GameObject;
				gameObject.transform.parent = rewardContainer.transform;
				gameObject.transform.localPosition = new Vector3((float)j * DaySpacing, 0f);
				gameObject.layer = rewardContainer.gameObject.layer;
				Reward component = gameObject.GetComponent<Reward>();
				component.SetRewards(rewards[j].GetRewards(j));
				component.SetState(RewardSystem.GetRewardStateForDay(j));
				dailyRewards[j] = gameObject.transform;
			}
		}

		public void ClaimReward()
		{
			if (claimRewardSequencePlaying)
			{
				return;
			}
			if (Singleton<RewardSystem>.Instance.IsRewardReady())
			{
				claimBtnTxt.text = string.Empty;
				claimButtonSprite.Id = claimButtonInactiveSprite;
				claimButtonSprite.RebuildMesh();
				claimButtonRenderer.gameObject.SetActive(false);
				SetDayActive(RewardSystem.CurrentLevel, false);
				Singleton<RewardSystem>.Instance.ClaimReward();
				if (collectSound != null && collectSound.GetComponent<AudioSource>() != null)
				{
					Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(collectSound.GetComponent<AudioSource>());
				}
			}
		}

		public void Open()
		{
			gameObject.SetActive(true);
			mainMenu.gameObject.SetActive(false);
		}

		public void Close()
		{
			if (waitingToClaimReward)
			{
				return;
			}
			RewardSystem.FreezeResetTime = false;
			gameObject.SetActive(false);
			mainMenu.gameObject.SetActive(true);
		}

		public void SetDayActive(int day, bool instant)
		{
			if (instant)
			{
				rewardContainer.localPosition = new Vector3(-(float)day * DaySpacing, rewardContainer.localPosition.y);
				UpdateScales();
				panel.width = ((day > 0) ? WidePanelWidth : NarrowPanelWidth);
				hideFirstDayMask.enabled = (day <= 0);
				centerDayBG.localScale = Vector3.one + Vector3.right * ((day > 0) ? 0f : CenterDayExtraWidth);
				SetDayTexts(day);
				if (!Singleton<RewardSystem>.Instance.IsRewardReady())
				{
					UpdateTextMeshLocale(infoTxt, "REWARD_LATER", (!Singleton<Localizer>.Instance.CurrentLocale.Equals("ja-JP")) ? InfoRowCharacters : JapaneseInfoRowCharacters, string.Empty);
				}
			}
			else
			{
				Singleton<RewardSystem>.Instance.StartCoroutine(SetDay(day));
			}
		}

		private IEnumerator SetDay(int day)
		{
			closeButton.gameObject.SetActive(false);
			claimRewardSequencePlaying = true;
			waitingToClaimReward = false;
			yield return Singleton<RewardSystem>.Instance.StartCoroutine(ClaimRewardSequence(day));
			if (day + 1 >= RewardSystem.AmountOfDays)
			{
				PopulateDailyRewards();
				day = -1;
			}
			bool isShowingCloseButton = false;
			float timeLeftToShowCloseButton = 2f;
			while (!Singleton<RewardSystem>.Instance.HasTime)
			{
				timeLeftToShowCloseButton -= Time.deltaTime;
				if (!isShowingCloseButton && timeLeftToShowCloseButton <= 0f)
				{
					isShowingCloseButton = false;
					closeButton.gameObject.SetActive(true);
				}
				yield return null;
			}
			float targetX = -(float)(day + 1) * DaySpacing;
			float counter = 0f;
			float moveDistance = Mathf.Abs(rewardContainer.localPosition.x) - Mathf.Abs(targetX);
			float startX = rewardContainer.localPosition.x;
			if (moveSound != null && moveSound.GetComponent<AudioSource>() != null)
			{
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(moveSound.GetComponent<AudioSource>());
			}
			float startingPanelWidth = panel.width;
			float panelTargetWidth = (day >= 0) ? WidePanelWidth : NarrowPanelWidth;
			float startingDayBGWidth = centerDayBG.localScale.x - 1f;
			float dayBGTargetWidth = (day >= 0) ? 0f : CenterDayExtraWidth;
			bool updatedDayTexts = false;
			while (counter < translationTime)
			{
				panel.width = Mathf.Lerp(startingPanelWidth, panelTargetWidth, counter / (translationTime * 0.5f));
				centerDayBG.localScale = Vector3.one + Vector3.right * Mathf.Lerp(startingDayBGWidth, dayBGTargetWidth, (counter + CenterDayResizeLead) / translationTime);
				rewardContainer.localPosition = new Vector3(startX + translationCurve.Evaluate(counter) * moveDistance, rewardContainer.localPosition.y, 0f);
				UpdateScales();
				if (!updatedDayTexts && counter > translationTime * DayTextSwitchFraction)
				{
					hideFirstDayMask.enabled = false;
					updatedDayTexts = true;
					SetDayTexts(day + 1);
				}
				yield return null;
				counter += Time.deltaTime;
			}
			hideFirstDayMask.enabled = (day < 0);
			panel.width = panelTargetWidth;
			rewardContainer.localPosition = new Vector3(targetX, rewardContainer.localPosition.y);
			UpdateScales();
			UpdateTextMeshLocale(infoTxt, "REWARD_LATER", (!Singleton<Localizer>.Instance.CurrentLocale.Equals("ja-JP")) ? InfoRowCharacters : JapaneseInfoRowCharacters, string.Empty);
			claimRewardSequencePlaying = false;
			claimButtonRenderer.gameObject.SetActive(true);
			closeButton.gameObject.SetActive(true);
			yield break;
		}

		private void SetDayTexts(int day)
		{
			for (int i = 0; i < dayTexts.Length; i++)
			{
				dayTexts[i].transform.parent.gameObject.SetActive((day == 0 && i == 1) || day > 0);
				int dayNumber = day + i;
				if (dayNumber < 1 || dayNumber > LastDayNumber)
				{
					dayTexts[i].text = "-";
				}
				else if (i == 1 && day == 0)
				{
					dayTexts[i].transform.localScale = Vector3.one * GetLocalizationScale(true);
					SetDayText(dayTexts[i], "REWARD_FIRST_DAY", -1);
				}
				else
				{
					dayTexts[i].transform.localScale = Vector3.one * GetLocalizationScale(false);
					SetDayText(dayTexts[i], "REWARD_DAY", dayNumber);
				}
			}
		}

		private float GetLocalizationScale(bool firstDay)
		{
			if (Singleton<Localizer>.Instance == null)
			{
				return (!firstDay) ? DefaultDayTextScale : DefaultFirstDayTextScale;
			}
			string currentLocale = Singleton<Localizer>.Instance.CurrentLocale;
			if (currentLocale != null)
			{
				if (currentLocale == "en-EN")
				{
					return (!firstDay) ? 1f : EnglishFirstDayTextScale;
				}
				if (currentLocale == "ja-JP")
				{
					return (!firstDay) ? JapaneseDayTextScale : JapaneseDayTextScale;
				}
				if (currentLocale == "zh-CN")
				{
					return (!firstDay) ? ChineseDayTextScale : 1f;
				}
			}
			return (!firstDay) ? DefaultDayTextScale : DefaultFirstDayTextScale;
		}

		private void SetDayText(TextMeshPro tm, string localeKey, int day)
		{
			UpdateTextMeshLocale(tm, localeKey, -1, (day <= 0) ? string.Empty : string.Format(" {0}", day));
		}

		private IEnumerator ClaimRewardSequence(int day)
		{
			if (dailyRewards == null || day < 0 || day >= dailyRewards.Length)
			{
				yield break;
			}
			Reward reward = dailyRewards[day].GetComponent<Reward>();
			if (reward == null || reward.RewardIcon == null)
			{
				yield break;
			}
			List<DailyReward> dailyReward = Singleton<RewardSystem>.Instance.Rewards[day].GetRewards(day);
			bool isBundle = dailyReward.Count > 1;
			foreach (DailyReward rew in dailyReward)
			{
				AnimationPlayback rewardAnim = reward.GetComponentInChildren<AnimationPlayback>();
				if (rewardAnim == null)
				{
					Debug.LogError("RewardDialog could not find an AnimationPlayback on the reward prefab.", reward);
				}
				else if (!rewardAnim.Play())
				{
					Debug.LogError("RewardDialog could not play the reward animation.", rewardAnim);
				}
				Transform rewardTf = null;
				if (isBundle)
				{
					GameObject gameObject = Instantiate<GameObject>(reward.GetRewardPrefab(rew.Prize), reward.RewardIcon.transform.position, Quaternion.identity);
					rewardTf = gameObject.transform;
				}
				else
				{
					rewardTf = reward.RewardIcon.transform;
				}
				reward.RewardIcon.ClaimNowSprite.SetActive(true);
				reward.RewardIcon.DisabledSprite.SetActive(false);
				Vector3 originalIconPosition = rewardTf.localPosition;
				float startYIcon = originalIconPosition.y;
				Vector3 originalCountPosition = reward.RewardCount.transform.localPosition;
				float startYCount = originalCountPosition.y;
				reward.SetRewardCount(rew.PrizeCount, "+");
				float fade = 0f;
				while (fade < 1f)
				{
					rewardTf.localPosition = new Vector3(rewardTf.localPosition.x, startYIcon + translationCurve.Evaluate(fade) * 2f, originalIconPosition.z - 0.5f);
					reward.RewardCount.transform.localPosition = new Vector3(reward.RewardCount.transform.localPosition.x, startYCount + translationCurve.Evaluate(fade) * 2f, originalCountPosition.z - 1f);
					fade += Time.deltaTime;
					yield return null;
				}
				rewardTf.localPosition = originalIconPosition;
				reward.RewardCount.transform.localPosition = originalCountPosition;
				if (isBundle)
				{
					Destroy(rewardTf.gameObject);
				}
			}
			reward.SetState(RewardSystem.GetRewardStateForDay(day));
			yield return new WaitForSeconds(ClaimSettleSeconds);
			yield break;
		}

		private void UpdateScales()
		{
			if (dailyRewards == null)
			{
				return;
			}
			for (int i = 0; i < dailyRewards.Length; i++)
			{
				float scale = Mathf.Clamp(Mathf.Abs(dailyRewards[i].position.x - transform.position.x), 0f, ScaleFalloffDistance) / ScaleFalloffDistance;
				scale = scalingCurve.Evaluate(scale);
				dailyRewards[i].localScale = new Vector3(scale, scale, 1f);
			}
		}

		private void UpdateClaimText()
		{
			if (timedOut || waitingToClaimReward || claimRewardSequencePlaying || !Singleton<RewardSystem>.Instance.HasTime)
			{
				return;
			}
			int secondsToNextReward = Singleton<RewardSystem>.Instance.SecondsToNextReward();
			if (secondsToNextReward == lastTimeUpdated)
			{
				return;
			}
			lastTimeUpdated = secondsToNextReward;
			if (secondsToNextReward > 0)
			{
				TimeSpan timeSpan = new TimeSpan(0, 0, secondsToNextReward);
				sb.Remove(0, sb.Length);
				int hours = Mathf.RoundToInt((float)timeSpan.TotalHours);
				int minutes = timeSpan.Minutes;
				int seconds = timeSpan.Seconds;
				if (hours > 0)
				{
					sb.Append(string.Format("{0}h ", hours));
				}
				if (minutes > 0)
				{
					sb.Append(string.Format("{0}m ", minutes));
				}
				if (seconds >= 0)
				{
					sb.Append(string.Format("{0}s ", seconds));
				}
				claimBtnTxt.transform.localScale = Vector3.one * CountdownTextScale;
				claimBtnTxt.text = sb.ToString();
				claimButtonSprite.Id = claimButtonInactiveSprite;
				claimButtonSprite.RebuildMesh();
			}
			else
			{
				ReadyToClaim();
			}
		}

		private void ReadyToClaim()
		{
			waitingToClaimReward = true;
			closeButton.gameObject.SetActive(false);
			claimButtonSprite.Id = claimButtonActiveSprite;
			claimButtonSprite.RebuildMesh();
			claimBtnTxt.gameObject.SetActive(true);
			UpdateTextMeshLocale(claimBtnTxt, "REWARD_CLAIM", -1, string.Empty);
			claimBtnTxt.transform.localScale = Vector3.one * ClaimTextScale;
			int currentLevel = RewardSystem.CurrentLevel;
			if (dailyRewards == null || currentLevel < 0 || currentLevel >= dailyRewards.Length)
			{
				return;
			}
			Reward component = dailyRewards[currentLevel].GetComponent<Reward>();
			component.SetState(RewardSystem.GetRewardStateForDay(currentLevel));
			List<DailyReward> rewards = Singleton<RewardSystem>.Instance.Rewards[currentLevel].GetRewards(currentLevel);
			bool isBundle = rewards.Count > 1;
			SetInfoText(rewards[0].Prize, isBundle);
		}

		private void HandleKeyReleased(KeyCode obj)
		{
			if (obj == KeyCode.Escape)
			{
				Close();
			}
		}

		private readonly string m_bundleRewardInfo = "IAP_BUNDLES_PAGE_TEXT";

		private readonly Dictionary<PrizeType, string> m_rewardInfos = new Dictionary<PrizeType, string>
		{
			{
				PrizeType.SuperGlue,
				"IAP_SUPER_GLUE_PAGE_TEXT"
			},
			{
				PrizeType.SuperMagnet,
				"IAP_SUPER_MAGNET_PAGE_TEXT"
			},
			{
				PrizeType.SuperMechanic,
				"IAP_SUPER_BLUEPRINT_PAGE_TEXT"
			},
			{
				PrizeType.TurboCharge,
				"IAP_TURBO_CHARGE_PAGE_TEXT"
			},
			{
				PrizeType.NightVision,
				"IAP_NIGHTVISION_PAGE_TEXT"
			}
		};

		[SerializeField]
		private Transform rewardContainer;

		[SerializeField]
		private Transform mainMenu;

		[SerializeField]
		private Transform closeButton;

		[SerializeField]
		private float translationTime;

		[SerializeField]
		private Transform loadingIcon;

		[SerializeField]
		private AnimationCurve translationCurve;

		[SerializeField]
		private AnimationCurve scalingCurve;

		[SerializeField]
		private AnimationCurve giveRewardCurve;

		[SerializeField]
		private GameObject infoText;

		[SerializeField]
		private GameObject claimButtonText;

		[SerializeField]
		private Renderer claimButtonRenderer;

		[SerializeField]
		private Sprite claimButtonSprite;

		[SerializeField]
		private string claimButtonActiveSprite;

		[SerializeField]
		private string claimButtonInactiveSprite;

		[SerializeField]
		private TextMeshPro[] dayTexts;

		[SerializeField]
		private TextMeshPro errorText;

		[SerializeField]
		private Transform centerDayBG;

		[SerializeField]
		private Renderer hideFirstDayMask;

		[SerializeField]
		private CustomSpritePanel panel;

		[SerializeField]
		private GameObject collectSound;

		[SerializeField]
		private GameObject moveSound;

		private TextMeshPro infoTxt;

		private TextMeshPro claimBtnTxt;

		private Transform[] dailyRewards;

		private bool claimRewardSequencePlaying;

		private bool waitingToClaimReward;

		private bool timedOut;

		private float waitTime = DefaultWaitSeconds;

		private StringBuilder sb;

		private int lastTimeUpdated;
	}
}
