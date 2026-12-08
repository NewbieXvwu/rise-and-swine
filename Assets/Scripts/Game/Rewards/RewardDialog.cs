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
				UpdateTextMeshLocale(errorText, "REWARD_ERROR", 24, string.Empty);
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
			panel.width = 16f;
			SetDayTexts(2);
			yield return null;
			SetDayTexts(-1);
			centerDayBG.localScale = Vector3.one + Vector3.right * 0.8f;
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
					UpdateTextMeshLocale(errorText, "REWARD_ERROR", 24, string.Empty);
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
				localeKey = BundleRewardInfo;
			}
			else
			{
				if (!RewardInfos.ContainsKey(prizeType))
				{
					infoTxt.text = string.Empty;
					return;
				}
				localeKey = RewardInfos[prizeType];
			}
			UpdateTextMeshLocale(infoTxt, localeKey, (!Singleton<Localizer>.Instance.CurrentLocale.Equals("ja-JP")) ? 24 : 18, string.Empty);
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
				gameObject.transform.localPosition = new Vector3((float)j * 6.8f, 0f);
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
				claimButtonSprite.m_id = claimButtonInactiveSprite;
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
				rewardContainer.localPosition = new Vector3(-(float)day * 6.8f, rewardContainer.localPosition.y);
				UpdateScales();
				panel.width = ((day > 0) ? 21f : 16f);
				hideFirstDayMask.enabled = (day <= 0);
				centerDayBG.localScale = Vector3.one + Vector3.right * ((day > 0) ? 0f : 0.8f);
				SetDayTexts(day);
				if (!Singleton<RewardSystem>.Instance.IsRewardReady())
				{
					UpdateTextMeshLocale(infoTxt, "REWARD_LATER", (!Singleton<Localizer>.Instance.CurrentLocale.Equals("ja-JP")) ? 24 : 18, string.Empty);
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
			float targetX = -(float)(day + 1) * 6.8f;
			float counter = 0f;
			float moveDistance = Mathf.Abs(rewardContainer.localPosition.x) - Mathf.Abs(targetX);
			float startX = rewardContainer.localPosition.x;
			if (moveSound != null && moveSound.GetComponent<AudioSource>() != null)
			{
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(moveSound.GetComponent<AudioSource>());
			}
			float startingPanelWidth = panel.width;
			float panelTargetWidth = (day >= 0) ? 21f : 16f;
			float startingDayBGWidth = centerDayBG.localScale.x - 1f;
			float dayBGTargetWidth = (day >= 0) ? 0f : 0.8f;
			bool updatedDayTexts = false;
			while (counter < translationTime)
			{
				panel.width = Mathf.Lerp(startingPanelWidth, panelTargetWidth, counter / (translationTime * 0.5f));
				centerDayBG.localScale = Vector3.one + Vector3.right * Mathf.Lerp(startingDayBGWidth, dayBGTargetWidth, (counter + 0.2f) / translationTime);
				rewardContainer.localPosition = new Vector3(startX + translationCurve.Evaluate(counter) * moveDistance, rewardContainer.localPosition.y, 0f);
				UpdateScales();
				if (!updatedDayTexts && counter > translationTime * 0.25f)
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
			UpdateTextMeshLocale(infoTxt, "REWARD_LATER", (!Singleton<Localizer>.Instance.CurrentLocale.Equals("ja-JP")) ? 24 : 18, string.Empty);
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
				if (dayNumber < 1 || dayNumber > 30)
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
				return (!firstDay) ? 0.8f : 0.65f;
			}
			string currentLocale = Singleton<Localizer>.Instance.CurrentLocale;
			if (currentLocale != null)
			{
				if (currentLocale == "en-EN")
				{
					return (!firstDay) ? 1f : 0.8f;
				}
				if (currentLocale == "ja-JP")
				{
					return (!firstDay) ? 0.9f : 0.9f;
				}
				if (currentLocale == "zh-CN")
				{
					return (!firstDay) ? 1.3f : 1f;
				}
			}
			return (!firstDay) ? 0.8f : 0.65f;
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
				reward.RewardIcon.claimNowSprite.SetActive(true);
				reward.RewardIcon.disabledSprite.SetActive(false);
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
			yield return new WaitForSeconds(0.2f);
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
				float scale = Mathf.Clamp(Mathf.Abs(dailyRewards[i].position.x - transform.position.x), 0f, 11f) / 11f;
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
				claimBtnTxt.transform.localScale = Vector3.one * 0.16f;
				claimBtnTxt.text = sb.ToString();
				claimButtonSprite.m_id = claimButtonInactiveSprite;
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
			claimButtonSprite.m_id = claimButtonActiveSprite;
			claimButtonSprite.RebuildMesh();
			claimBtnTxt.gameObject.SetActive(true);
			UpdateTextMeshLocale(claimBtnTxt, "REWARD_CLAIM", -1, string.Empty);
			claimBtnTxt.transform.localScale = Vector3.one * 0.24f;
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

		public readonly string BundleRewardInfo = "IAP_BUNDLES_PAGE_TEXT";

		public readonly Dictionary<PrizeType, string> RewardInfos = new Dictionary<PrizeType, string>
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

		private float waitTime = 15f;

		private StringBuilder sb;

		private int lastTimeUpdated;
	}
}
