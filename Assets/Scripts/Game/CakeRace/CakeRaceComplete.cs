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
using UnityEngine.Serialization;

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
			WorldText.DisableRichText(m_rightName);
			m_originalControlsPanelPosition = m_controlsPanel.localPosition;
			m_controlsPanel.localPosition = m_originalControlsPanelPosition - Vector3.up * ControlsPanelDropDistance;
		}

		private void Start()
		{
			m_bannerAnimation.State.Event += OnAnimationEvent;
			m_judgeAnimation.State.Event += OnAnimationEvent;
			m_scoreAnimation.State.Event += OnAnimationEvent;
		}

		private void OnEnable()
		{
			m_cakeRaceMode = (WPFMonoBehaviour.levelManager.CurrentGameMode as CakeRaceMode);
			if (m_cakeRaceMode == null)
			{
				return;
			}
			m_bannerRenderer = m_bannerAnimation.transform.GetComponent<MeshRenderer>();
			m_judgeRenderer = m_judgeAnimation.transform.GetComponent<MeshRenderer>();
			m_scoreRenderer = m_scoreAnimation.transform.GetComponent<MeshRenderer>();
			m_pillowRenderer = m_pillowSprite.GetComponent<MeshRenderer>();
			m_bannerRenderer.enabled = false;
			m_judgeRenderer.enabled = false;
			m_scoreRenderer.enabled = false;
			m_pillowRenderer.enabled = false;
			if (m_retryButton)
			{
				m_retryButton.SetActive(false);
			}
			for (int i = 0; i < m_compactHornAnimations.Length; i++)
			{
				m_compactHornAnimations[i].gameObject.SetActive(false);
			}
			StartCoroutine(CakeRaceEndScreenSequence());
		}

		private void OnDisabled()
		{
			if (m_bannerRenderer)
			{
				m_bannerRenderer.enabled = false;
			}
			m_compactHornAnimations[0].State.Event -= OnAnimationEvent;
		}

		private void OnDestroy()
		{
			m_bannerAnimation.State.Event -= OnAnimationEvent;
			m_judgeAnimation.State.Event -= OnAnimationEvent;
			m_scoreAnimation.State.Event -= OnAnimationEvent;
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
						GameObject confetti = Instantiate<GameObject>(m_confettiParticlesPrefab);
						LayerHelper.SetSortingLayer(confetti, "Popup", true);
						LayerHelper.SetLayer(confetti, base.gameObject.layer, true);
						confetti.transform.position = WPFMonoBehaviour.hudCamera.ViewportToWorldPoint(new Vector3(FirstConfettiViewportX, 0f));
						break;
					}
				case "confetti2":
					{
						GameObject confetti = Instantiate<GameObject>(m_confettiParticlesPrefab);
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
			TextMeshHelper.UpdateTextMeshes(m_bannerLabel, string.Empty, false);
			SetScoreLabels(-1, -1);
			SetNameLabels(string.Empty, string.Empty, false);
			yield return new WaitForSeconds(0.5f);
			bool winner = m_cakeRaceMode.LocalPlayerIsWinner;
			m_judgeAnimation.State.SetAnimation(0, m_judgeAnimationIntro, false);
			m_judgeAnimation.State.AddAnimation(0, m_judgeAnimationIdle, true, 0f);
			yield return null;
			m_judgeRenderer.enabled = true;
			yield return new WaitForSeconds(1f);
			m_scoreAnimation.State.SetAnimation(0, (!winner) ? m_scoreAnimationOpponentWins : m_scoreAnimationPlayerWins, false);
			m_scoreAnimation.State.Event += OnScoreAnimationEvent;
			yield return null;
			m_scoreRenderer.enabled = true;
			yield return new WaitForSeconds(1f);
			m_judgeAnimation.State.SetAnimation(0, (!winner) ? m_judgeAnimationOpponentWins : m_judgeAnimationPlayerWins, false);
			m_judgeAnimation.State.AddAnimation(0, (!winner) ? m_judgeAnimationOpponentWinsIdle : m_judgeAnimationPlayerWinsIdle, true, 0f);
			yield return new WaitForSeconds(2f);
			SetScoreLabels(m_cakeRaceMode.CurrentScore, m_cakeRaceMode.OpponentScore);
			SetNameLabels("CAKE_RACE_YOU", CakeRaceMode.OpponentReplay.GetPlayerName(), true, CakeRaceMode.OpponentReplay.IsLocallyGenerated);
			WPFMonoBehaviour.levelManager.StopAmbient();
			Singleton<AudioManager>.Instance.SpawnLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.starLoops[(!winner) ? 0 : 1], transform);
			m_bannerAnimation.State.SetAnimation(0, (!winner) ? m_bannerAnimationOpponentWins : m_bannerAnimationPlayerWins, false);
			yield return null;
			Localizer.LocaleParameters winLabelParams = Singleton<Localizer>.Instance.Resolve((!winner) ? m_bannerLoseLocalizationKey : m_bannerWinLocalizationKey, null);
			TextMeshHelper.UpdateTextMeshes(m_bannerLabel, winLabelParams.translation, false);
			yield return null;
			m_bannerRenderer.enabled = true;
			if (winner)
			{
				for (int i = 0; i < m_compactHornAnimations.Length; i++)
				{
					m_compactHornAnimations[i].gameObject.SetActive(true);
					m_compactHornAnimations[i].State.SetAnimation(0, m_hornAnimationPlayerWins, false);
				}
				m_pillowRenderer.enabled = true;
				m_compactHornAnimations[0].State.Event += OnAnimationEvent;
				yield return null;
			}
			m_nextOpponentButton.SetActive(!m_cakeRaceMode.LocalPlayerIsWinner);
			yield return new WaitForSeconds(0.5f);
			Vector3 fromPosition = m_controlsPanel.localPosition;
			float fade = 0f;
			while (fade < 1f)
			{
				fade += GameTime.RealTimeDelta * 2f;
				m_controlsPanel.localPosition = Vector3.Lerp(fromPosition, m_originalControlsPanelPosition, fade);
				yield return null;
			}
			m_controlsPanel.localPosition = m_originalControlsPanelPosition;
			if (PlayerProgressBar.Instance)
			{
				float burstRate = (float)m_cakeRaceMode.GainedXP / ExperienceBurstSeconds;
				PlayerProgressBar.Instance.AddParticles(m_scoreAnimation.gameObject, m_cakeRaceMode.GainedXP, 0f, burstRate, null);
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
			m_scoreAnimation.State.Event -= OnScoreAnimationEvent;
			int opponentScore = m_cakeRaceMode.OpponentScore;
			int currentScore = m_cakeRaceMode.CurrentScore;
			float scoreRange = m_maxScore.position.x - m_minScore.position.x;
			float scoreCenter = (m_maxScore.position.x + m_minScore.position.x) / 2f;
			float scoreOffset;
			if (m_cakeRaceMode.OpponentScore > m_cakeRaceMode.CurrentScore)
			{
				scoreOffset = -1f + (float)m_cakeRaceMode.CurrentScore / (float)m_cakeRaceMode.OpponentScore;
			}
			else
			{
				scoreOffset = 1f - (float)m_cakeRaceMode.OpponentScore / (float)m_cakeRaceMode.CurrentScore;
			}
			Vector3 position = m_scoreSliderOverride.position;
			position.x = scoreCenter + scoreRange / 2f * scoreOffset;
			m_scoreSliderOverride.position = position;
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.scoreImpact);
		}

		private void SpawnReward()
		{
			if (CakeRaceMode.CurrentRewardCrate == LootCrateType.None)
			{
				return;
			}
			GameObject crate = LootCrateGraphicSpawner.CreateCrate(CakeRaceMode.CurrentRewardCrate, m_cakeHolder, new Vector3(RewardCrateOffsetX, 0f, RewardCrateOffsetZ), Vector3.one * RewardCrateScale, Quaternion.Euler(new Vector3(0f, 0f, RewardCrateRoll)));
			LayerHelper.SetLayer(crate, gameObject.layer, true);
		}

		private void SetScoreLabels(int score, int opponentScore)
		{
			if (m_leftScore != null)
			{
				TextMeshHelper.UpdateTextMeshes(m_leftScore, (score >= 0) ? string.Format("{0:n0}", score) : string.Empty, false);
			}
			if (m_rightScore != null)
			{
				TextMeshHelper.UpdateTextMeshes(m_rightScore, (opponentScore >= 0) ? string.Format("{0:n0}", opponentScore) : string.Empty, false);
			}
		}

		private void SetNameLabels(string left, string right, bool refreshLocalization, bool localizeRight = false)
		{
			if (refreshLocalization)
			{
				TextMeshHelper.EnsureTextMeshLocale(m_leftName);
			}
			if (localizeRight)
			{
				// The results screen's right label has no TextMeshLocale, so an
				// offline opponent key would be shown verbatim without this.
				TextMeshHelper.EnsureTextMeshLocale(m_rightName);
			}
			if (m_leftName != null)
			{
				TextMeshHelper.UpdateTextMeshes(m_leftName, left, refreshLocalization);
			}
			if (m_rightName != null)
			{
				TextMeshHelper.UpdateTextMeshes(m_rightName, right, localizeRight);
			}
		}

		[FormerlySerializedAs("bannerAnimation")]
		[SerializeField]
		private SpineCompactPlayback m_bannerAnimation;

		private MeshRenderer m_bannerRenderer;

		[FormerlySerializedAs("bannerAnimationPlayerWins")]
		[SerializeField]
		private string m_bannerAnimationPlayerWins;

		[FormerlySerializedAs("bannerAnimationOpponentWins")]
		[SerializeField]
		private string m_bannerAnimationOpponentWins;

		[FormerlySerializedAs("bannerLabel")]
		[SerializeField]
		private TMP_Text[] m_bannerLabel;

		[FormerlySerializedAs("bannerWinLocalizationKey")]
		[SerializeField]
		private string m_bannerWinLocalizationKey;

		[FormerlySerializedAs("bannerLoseLocalizationKey")]
		[SerializeField]
		private string m_bannerLoseLocalizationKey;

		[FormerlySerializedAs("judgeAnimation")]
		[SerializeField]
		private SpineCompactPlayback m_judgeAnimation;

		private MeshRenderer m_judgeRenderer;

		[FormerlySerializedAs("judgeAnimationIntro")]
		[SerializeField]
		private string m_judgeAnimationIntro;

		[FormerlySerializedAs("judgeAnimationIdle")]
		[SerializeField]
		private string m_judgeAnimationIdle;

		[FormerlySerializedAs("judgeAnimationPlayerWins")]
		[SerializeField]
		private string m_judgeAnimationPlayerWins;

		[FormerlySerializedAs("judgeAnimationOpponentWins")]
		[SerializeField]
		private string m_judgeAnimationOpponentWins;

		[FormerlySerializedAs("judgeAnimationPlayerWinsIdle")]
		[SerializeField]
		private string m_judgeAnimationPlayerWinsIdle;

		[FormerlySerializedAs("judgeAnimationOpponentWinsIdle")]
		[SerializeField]
		private string m_judgeAnimationOpponentWinsIdle;

		[FormerlySerializedAs("scoreAnimation")]
		[SerializeField]
		private SpineCompactPlayback m_scoreAnimation;

		private MeshRenderer m_scoreRenderer;

		[FormerlySerializedAs("scoreAnimationPlayerWins")]
		[SerializeField]
		private string m_scoreAnimationPlayerWins;

		[FormerlySerializedAs("scoreAnimationOpponentWins")]
		[SerializeField]
		private string m_scoreAnimationOpponentWins;

		[FormerlySerializedAs("compactHornAnimations")]
		[SerializeField]
		private SpineCompactPlayback[] m_compactHornAnimations;

		[FormerlySerializedAs("hornAnimationPlayerWins")]
		[SerializeField]
		private string m_hornAnimationPlayerWins;

		[FormerlySerializedAs("confettiParticlesPrefab")]
		[SerializeField]
		private GameObject m_confettiParticlesPrefab;

		[FormerlySerializedAs("leftScore")]
		[SerializeField]
		private TMP_Text[] m_leftScore;

		[FormerlySerializedAs("leftName")]
		[SerializeField]
		private TMP_Text[] m_leftName;

		[FormerlySerializedAs("rightScore")]
		[SerializeField]
		private TMP_Text[] m_rightScore;

		[FormerlySerializedAs("rightName")]
		[SerializeField]
		private TMP_Text[] m_rightName;

		[FormerlySerializedAs("controlsPanel")]
		[SerializeField]
		private Transform m_controlsPanel;

		[FormerlySerializedAs("nextOpponentButton")]
		[SerializeField]
		private GameObject m_nextOpponentButton;

		[FormerlySerializedAs("retryButton")]
		[SerializeField]
		private GameObject m_retryButton;

		[FormerlySerializedAs("cakeHolder")]
		[SerializeField]
		private Transform m_cakeHolder;

		[FormerlySerializedAs("pillowSprite")]
		[SerializeField]
		private GameObject m_pillowSprite;

		private MeshRenderer m_pillowRenderer;

		[FormerlySerializedAs("minScore")]
		[SerializeField]
		private Transform m_minScore;

		[FormerlySerializedAs("maxScore")]
		[SerializeField]
		private Transform m_maxScore;

		[FormerlySerializedAs("scoreSliderOverride")]
		[SerializeField]
		private Transform m_scoreSliderOverride;

		private CakeRaceMode m_cakeRaceMode;

		private Vector3 m_originalControlsPanelPosition = Vector3.zero;
	}
}
