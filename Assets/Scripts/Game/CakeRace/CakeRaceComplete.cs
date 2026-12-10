using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Menus;
using RiseAndSwine.Rewards;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	public class CakeRaceComplete : WPFMonoBehaviour
	{
		// How far below its resting place the controls panel starts before it
		// slides in.
		private const float ControlsPanelDropDistance = 10f;

		// Viewport x positions of the two confetti bursts: a third and two
		// thirds of the way across the screen.
		private const float FirstConfettiViewportX = 0.333333343f;

		private const float SecondConfettiViewportX = 0.6666667f;

		// The experience particles burst out over this many seconds.
		private const float ExperienceBurstSeconds = 0.6f;

		// Where the reward crate sits on the cake holder, its scale, and its
		// roll in degrees.
		private const float RewardCrateOffsetX = 0.6f;

		private const float RewardCrateOffsetZ = -0.2f;

		private const float RewardCrateScale = 0.65f;

		private const float RewardCrateRoll = -90f;

		private void Awake()
		{
			// The opponent's name comes from a replay (the server or a mod).
			WorldText.DisableRichText(rightName);
			originalControlsPanelPosition = controlsPanel.localPosition;
			controlsPanel.localPosition = originalControlsPanelPosition - Vector3.up * ControlsPanelDropDistance;
		}

		private void Start()
		{
			bannerAnimation.State.Event += OnAnimationEvent;
			judgeAnimation.State.Event += OnAnimationEvent;
			scoreAnimation.State.Event += OnAnimationEvent;
		}

		private void OnEnable()
		{
			cakeRaceMode = (WPFMonoBehaviour.levelManager.CurrentGameMode as CakeRaceMode);
			if (cakeRaceMode == null)
			{
				return;
			}
			bannerRenderer = bannerAnimation.transform.GetComponent<MeshRenderer>();
			judgeRenderer = judgeAnimation.transform.GetComponent<MeshRenderer>();
			scoreRenderer = scoreAnimation.transform.GetComponent<MeshRenderer>();
			pillowRenderer = pillowSprite.GetComponent<MeshRenderer>();
			bannerRenderer.enabled = false;
			judgeRenderer.enabled = false;
			scoreRenderer.enabled = false;
			pillowRenderer.enabled = false;
			if (retryButton)
			{
				retryButton.SetActive(false);
			}
			for (int i = 0; i < compactHornAnimations.Length; i++)
			{
				compactHornAnimations[i].gameObject.SetActive(false);
			}
			StartCoroutine(CakeRaceEndScreenSequence());
		}

		private void OnDisabled()
		{
			if (bannerRenderer)
			{
				bannerRenderer.enabled = false;
			}
			compactHornAnimations[0].State.Event -= OnAnimationEvent;
		}

		private void OnDestroy()
		{
			bannerAnimation.State.Event -= OnAnimationEvent;
			judgeAnimation.State.Event -= OnAnimationEvent;
			scoreAnimation.State.Event -= OnAnimationEvent;
		}

		private void OnAnimationEvent(SpineCompactAnimationState state, int trackIndex, SpineCompactEvent e)
		{
			HandleAnimationEvent(e.Name);
		}

		private void HandleAnimationEvent(string eventName)
		{
			AudioSource audioSource = null;
			switch (eventName)
			{
				case "refereePig_fall":
					audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.refereePigFall;
					break;
				case "refereePig_flag":
					audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.refereePigFlag;
					break;
				case "refereePig_impact":
					audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.refereePigImpact;
					break;
				case "refereePig_whistle":
					audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.refereePigWhistle;
					break;
				case "safe_drop":
					audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.safeDrop;
					break;
				case "you_win_pillow_appear":
					audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.youWinPillowAppear;
					break;
				case "refereePig_fall_impact":
					audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.refereePigFallImpact;
					break;
				case "Anticipation":
					audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.scoreAnticipation[0];
					break;
				case "win_trumpet":
					{
						AudioSource[] winTrumpetClips = WPFMonoBehaviour.gameData.commonAudioCollection.winTrumpet;
						audioSource = winTrumpetClips[UnityEngine.Random.Range(0, winTrumpetClips.Length)];
						break;
					}
				case "confetti1":
					{
						GameObject confetti = Instantiate<GameObject>(confettiParticlesPrefab);
						LayerHelper.SetSortingLayer(confetti, "Popup", true);
						LayerHelper.SetLayer(confetti, base.gameObject.layer, true);
						confetti.transform.position = WPFMonoBehaviour.hudCamera.ViewportToWorldPoint(new Vector3(FirstConfettiViewportX, 0f));
						break;
					}
				case "confetti2":
					{
						GameObject confetti = Instantiate<GameObject>(confettiParticlesPrefab);
						LayerHelper.SetSortingLayer(confetti, "Popup", true);
						LayerHelper.SetLayer(confetti, gameObject.layer, true);
						confetti.transform.position = WPFMonoBehaviour.hudCamera.ViewportToWorldPoint(new Vector3(SecondConfettiViewportX, 0f));
						break;
					}
			}
			// The confetti events and any other event play no sound.
			if (audioSource != null)
			{
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(audioSource);
			}
		}

		private IEnumerator CakeRaceEndScreenSequence()
		{
			TextMeshHelper.UpdateTextMeshes(bannerLabel, string.Empty, false);
			SetScoreLabels(-1, -1);
			SetNameLabels(string.Empty, string.Empty, false);
			yield return new WaitForSeconds(0.5f);
			bool winner = cakeRaceMode.LocalPlayerIsWinner;
			judgeAnimation.State.SetAnimation(0, judgeAnimationIntro, false);
			judgeAnimation.State.AddAnimation(0, judgeAnimationIdle, true, 0f);
			yield return null;
			judgeRenderer.enabled = true;
			yield return new WaitForSeconds(1f);
			scoreAnimation.State.SetAnimation(0, (!winner) ? scoreAnimationOpponentWins : scoreAnimationPlayerWins, false);
			scoreAnimation.State.Event += OnScoreAnimationEvent;
			yield return null;
			scoreRenderer.enabled = true;
			yield return new WaitForSeconds(1f);
			judgeAnimation.State.SetAnimation(0, (!winner) ? judgeAnimationOpponentWins : judgeAnimationPlayerWins, false);
			judgeAnimation.State.AddAnimation(0, (!winner) ? judgeAnimationOpponentWinsIdle : judgeAnimationPlayerWinsIdle, true, 0f);
			yield return new WaitForSeconds(2f);
			SetScoreLabels(cakeRaceMode.CurrentScore, cakeRaceMode.OpponentScore);
			SetNameLabels("CAKE_RACE_YOU", CakeRaceMode.OpponentReplay.GetPlayerName(), true, CakeRaceMode.OpponentReplay.IsLocallyGenerated);
			WPFMonoBehaviour.levelManager.StopAmbient();
			Singleton<AudioManager>.Instance.SpawnLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.starLoops[(!winner) ? 0 : 1], transform);
			bannerAnimation.State.SetAnimation(0, (!winner) ? bannerAnimationOpponentWins : bannerAnimationPlayerWins, false);
			yield return null;
			Localizer.LocaleParameters winLabelParams = Singleton<Localizer>.Instance.Resolve((!winner) ? bannerLoseLocalizationKey : bannerWinLocalizationKey, null);
			TextMeshHelper.UpdateTextMeshes(bannerLabel, winLabelParams.translation, false);
			yield return null;
			bannerRenderer.enabled = true;
			if (winner)
			{
				for (int i = 0; i < compactHornAnimations.Length; i++)
				{
					compactHornAnimations[i].gameObject.SetActive(true);
					compactHornAnimations[i].State.SetAnimation(0, hornAnimationPlayerWins, false);
				}
				pillowRenderer.enabled = true;
				compactHornAnimations[0].State.Event += OnAnimationEvent;
				yield return null;
			}
			nextOpponentButton.SetActive(!cakeRaceMode.LocalPlayerIsWinner);
			yield return new WaitForSeconds(0.5f);
			Vector3 fromPosition = controlsPanel.localPosition;
			float fade = 0f;
			while (fade < 1f)
			{
				fade += GameTime.RealTimeDelta * 2f;
				controlsPanel.localPosition = Vector3.Lerp(fromPosition, originalControlsPanelPosition, fade);
				yield return null;
			}
			controlsPanel.localPosition = originalControlsPanelPosition;
			if (PlayerProgressBar.Instance)
			{
				float burstRate = (float)cakeRaceMode.GainedXP / ExperienceBurstSeconds;
				PlayerProgressBar.Instance.AddParticles(scoreAnimation.gameObject, cakeRaceMode.GainedXP, 0f, burstRate, null);
			}
			SpawnReward();
			yield break;
		}

		private void OnScoreAnimationEvent(SpineCompactAnimationState state, int trackIndex, SpineCompactEvent e)
		{
			if (e.Name != "Score")
			{
				return;
			}
			scoreAnimation.State.Event -= OnScoreAnimationEvent;
			int opponentScore = cakeRaceMode.OpponentScore;
			int currentScore = cakeRaceMode.CurrentScore;
			float scoreRange = maxScore.position.x - minScore.position.x;
			float scoreCenter = (maxScore.position.x + minScore.position.x) / 2f;
			float scoreOffset;
			if (cakeRaceMode.OpponentScore > cakeRaceMode.CurrentScore)
			{
				scoreOffset = -1f + (float)cakeRaceMode.CurrentScore / (float)cakeRaceMode.OpponentScore;
			}
			else
			{
				scoreOffset = 1f - (float)cakeRaceMode.OpponentScore / (float)cakeRaceMode.CurrentScore;
			}
			Vector3 position = scoreSliderOverride.position;
			position.x = scoreCenter + scoreRange / 2f * scoreOffset;
			scoreSliderOverride.position = position;
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.scoreImpact);
		}

		private void SpawnReward()
		{
			if (CakeRaceMode.CurrentRewardCrate == LootCrateType.None)
			{
				return;
			}
			GameObject crate = LootCrateGraphicSpawner.CreateCrate(CakeRaceMode.CurrentRewardCrate, cakeHolder, new Vector3(RewardCrateOffsetX, 0f, RewardCrateOffsetZ), Vector3.one * RewardCrateScale, Quaternion.Euler(new Vector3(0f, 0f, RewardCrateRoll)));
			LayerHelper.SetLayer(crate, gameObject.layer, true);
		}

		private void SetScoreLabels(int score, int opponentScore)
		{
			if (leftScore != null)
			{
				TextMeshHelper.UpdateTextMeshes(leftScore, (score >= 0) ? string.Format("{0:n0}", score) : string.Empty, false);
			}
			if (rightScore != null)
			{
				TextMeshHelper.UpdateTextMeshes(rightScore, (opponentScore >= 0) ? string.Format("{0:n0}", opponentScore) : string.Empty, false);
			}
		}

		private void SetNameLabels(string left, string right, bool refreshLocalization, bool localizeRight = false)
		{
			if (refreshLocalization)
			{
				TextMeshHelper.EnsureTextMeshLocale(leftName);
			}
			if (localizeRight)
			{
				// The results screen's right label has no TextMeshLocale, so an
				// offline opponent key would be shown verbatim without this.
				TextMeshHelper.EnsureTextMeshLocale(rightName);
			}
			if (leftName != null)
			{
				TextMeshHelper.UpdateTextMeshes(leftName, left, refreshLocalization);
			}
			if (rightName != null)
			{
				TextMeshHelper.UpdateTextMeshes(rightName, right, localizeRight);
			}
		}

		[SerializeField]
		private SpineCompactPlayback bannerAnimation;

		private MeshRenderer bannerRenderer;

		[SerializeField]
		private string bannerAnimationPlayerWins;

		[SerializeField]
		private string bannerAnimationOpponentWins;

		[SerializeField]
		private TMP_Text[] bannerLabel;

		[SerializeField]
		private string bannerWinLocalizationKey;

		[SerializeField]
		private string bannerLoseLocalizationKey;

		[SerializeField]
		private SpineCompactPlayback judgeAnimation;

		private MeshRenderer judgeRenderer;

		[SerializeField]
		private string judgeAnimationIntro;

		[SerializeField]
		private string judgeAnimationIdle;

		[SerializeField]
		private string judgeAnimationPlayerWins;

		[SerializeField]
		private string judgeAnimationOpponentWins;

		[SerializeField]
		private string judgeAnimationPlayerWinsIdle;

		[SerializeField]
		private string judgeAnimationOpponentWinsIdle;

		[SerializeField]
		private SpineCompactPlayback scoreAnimation;

		private MeshRenderer scoreRenderer;

		[SerializeField]
		private string scoreAnimationPlayerWins;

		[SerializeField]
		private string scoreAnimationOpponentWins;

		[SerializeField]
		private SpineCompactPlayback[] compactHornAnimations;

		[SerializeField]
		private string hornAnimationPlayerWins;

		[SerializeField]
		private GameObject confettiParticlesPrefab;

		[SerializeField]
		private TMP_Text[] leftScore;

		[SerializeField]
		private TMP_Text[] leftName;

		[SerializeField]
		private TMP_Text[] rightScore;

		[SerializeField]
		private TMP_Text[] rightName;

		[SerializeField]
		private Transform controlsPanel;

		[SerializeField]
		private GameObject nextOpponentButton;

		[SerializeField]
		private GameObject retryButton;

		[SerializeField]
		private Transform cakeHolder;

		[SerializeField]
		private GameObject pillowSprite;

		private MeshRenderer pillowRenderer;

		[SerializeField]
		private Transform minScore;

		[SerializeField]
		private Transform maxScore;

		[SerializeField]
		private Transform scoreSliderOverride;

		private CakeRaceMode cakeRaceMode;

		private Vector3 originalControlsPanelPosition = Vector3.zero;
	}
}
