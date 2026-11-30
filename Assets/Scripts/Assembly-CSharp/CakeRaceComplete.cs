using System.Collections;
using Spine.Unity;
using UnityEngine;

public class CakeRaceComplete : WPFMonoBehaviour
{
	private void Awake()
	{
		originalControlsPanelPosition = controlsPanel.localPosition;
		controlsPanel.localPosition = originalControlsPanelPosition - Vector3.up * 10f;
	}

	private void Start()
	{
		bannerAnimation.state.Event += OnAnimationEvent;
		judgeAnimation.state.Event += OnAnimationEvent;
		scoreAnimation.state.Event += OnAnimationEvent;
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
		for (int i = 0; i < hornAnimations.Length; i++)
		{
			hornAnimations[i].gameObject.SetActive(false);
		}
		StartCoroutine(CakeRaceEndScreenSequence());
	}

	private void OnDisabled()
	{
		if (bannerRenderer)
		{
			bannerRenderer.enabled = false;
		}
		hornAnimations[0].state.Event -= OnAnimationEvent;
	}

	private void OnDestroy()
	{
		bannerAnimation.state.Event -= OnAnimationEvent;
		judgeAnimation.state.Event -= OnAnimationEvent;
		scoreAnimation.state.Event -= OnAnimationEvent;
	}

	private void OnAnimationEvent(Spine.AnimationState state, int trackIndex, Spine.Event e)
	{
		AudioSource audioSource = null;
		string eventName = e.Data.Name;
		switch (eventName)
		{
			case "refereePig_fall":
				audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.refereePigFall;
				goto IL_282;
			case "refereePig_flag":
				audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.refereePigFlag;
				goto IL_282;
			case "refereePig_impact":
				audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.refereePigImpact;
				goto IL_282;
			case "refereePig_whistle":
				audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.refereePigWhistle;
				goto IL_282;
			case "safe_drop":
				audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.safeDrop;
				goto IL_282;
			case "you_win_pillow_appear":
				audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.youWinPillowAppear;
				goto IL_282;
			case "refereePig_fall_impact":
				audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.refereePigFallImpact;
				goto IL_282;
			case "Anticipation":
				audioSource = WPFMonoBehaviour.gameData.commonAudioCollection.scoreAnticipation[0];
				goto IL_282;
			case "win_trumpet":
				{
					AudioSource[] winTrumpetClips = WPFMonoBehaviour.gameData.commonAudioCollection.winTrumpet;
					audioSource = winTrumpetClips[UnityEngine.Random.Range(0, winTrumpetClips.Length)];
					goto IL_282;
				}
			case "confetti1":
				{
					GameObject confetti = Instantiate<GameObject>(confettiParticlesPrefab);
					LayerHelper.SetSortingLayer(confetti, "Popup", true);
					LayerHelper.SetLayer(confetti, base.gameObject.layer, true);
					confetti.transform.position = WPFMonoBehaviour.hudCamera.ViewportToWorldPoint(new Vector3(0.333333343f, 0f));
					goto IL_282;
				}
			case "confetti2":
				{
					GameObject confetti = Instantiate<GameObject>(confettiParticlesPrefab);
					LayerHelper.SetSortingLayer(confetti, "Popup", true);
					LayerHelper.SetLayer(confetti, gameObject.layer, true);
					confetti.transform.position = WPFMonoBehaviour.hudCamera.ViewportToWorldPoint(new Vector3(0.6666667f, 0f));
					goto IL_282;
				}
		}
		audioSource = null;
	IL_282:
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
		judgeAnimation.state.SetAnimation(0, judgeAnimationIntro, false);
		judgeAnimation.state.AddAnimation(0, judgeAnimationIdle, true, 0f);
		yield return null;
		judgeRenderer.enabled = true;
		yield return new WaitForSeconds(1f);
		scoreAnimation.state.SetAnimation(0, (!winner) ? scoreAnimationOpponentWins : scoreAnimationPlayerWins, false);
		scoreAnimation.state.Event += OnScoreAnimationEvent;
		yield return null;
		scoreRenderer.enabled = true;
		yield return new WaitForSeconds(1f);
		judgeAnimation.state.SetAnimation(0, (!winner) ? judgeAnimationOpponentWins : judgeAnimationPlayerWins, false);
		judgeAnimation.state.AddAnimation(0, (!winner) ? judgeAnimationOpponentWinsIdle : judgeAnimationPlayerWinsIdle, true, 0f);
		yield return new WaitForSeconds(2f);
		SetScoreLabels(cakeRaceMode.CurrentScore, cakeRaceMode.OpponentScore);
		SetNameLabels("CAKE_RACE_YOU", CakeRaceMode.OpponentReplay.GetPlayerName(), true, CakeRaceMode.OpponentReplay.IsLocallyGenerated);
		WPFMonoBehaviour.levelManager.StopAmbient();
		Singleton<AudioManager>.Instance.SpawnLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.starLoops[(!winner) ? 0 : 1], transform);
		bannerAnimation.state.SetAnimation(0, (!winner) ? bannerAnimationOpponentWins : bannerAnimationPlayerWins, false);
		yield return null;
		Localizer.LocaleParameters winLabelParams = Singleton<Localizer>.Instance.Resolve((!winner) ? bannerLoseLocalizationKey : bannerWinLocalizationKey, null);
		TextMeshHelper.UpdateTextMeshes(bannerLabel, winLabelParams.translation, false);
		yield return null;
		bannerRenderer.enabled = true;
		if (winner)
		{
			for (int i = 0; i < hornAnimations.Length; i++)
			{
				hornAnimations[i].gameObject.SetActive(true);
				hornAnimations[i].state.SetAnimation(0, hornAnimationPlayerWins, false);
			}
			pillowRenderer.enabled = true;
			hornAnimations[0].state.Event += OnAnimationEvent;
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
			float burstRate = (float)cakeRaceMode.GainedXP / 0.6f;
			PlayerProgressBar.Instance.AddParticles(scoreAnimation.gameObject, cakeRaceMode.GainedXP, 0f, burstRate, null);
		}
		SpawnReward();
		yield break;
	}

	private void OnScoreAnimationEvent(Spine.AnimationState state, int trackIndex, Spine.Event e)
	{
		if (e.Data.Name != "Score")
		{
			return;
		}
		scoreAnimation.state.Event -= OnScoreAnimationEvent;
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
		GameObject crate = LootCrateGraphicSpawner.CreateCrate(CakeRaceMode.CurrentRewardCrate, cakeHolder, new Vector3(0.6f, 0f, -0.2f), Vector3.one * 0.65f, Quaternion.Euler(new Vector3(0f, 0f, -90f)));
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

	private const string REFEREE_PIG_FALL = "refereePig_fall";

	private const string REFEREE_PIG_IMPACT = "refereePig_impact";

	private const string REFEREE_PIG_FALL_IMPACT = "refereePig_fall_impact";

	private const string REFEREE_PIG_WHISTLE = "refereePig_whistle";

	private const string REFEREE_PIG_FLAG = "refereePig_flag";

	private const string SAFE_DROP = "safe_drop";

	private const string WIN_TRUMPET = "win_trumpet";

	private const string PILLOW_APPEAR = "you_win_pillow_appear";

	private const string CONFETTI1 = "confetti1";

	private const string CONFETTI2 = "confetti2";

	private const string SCORE_ANTICIPATION = "Anticipation";

	private const string SCORE = "Score";

	[SerializeField]
	private SkeletonAnimation bannerAnimation;

	private MeshRenderer bannerRenderer;

	[SerializeField]
	private string bannerAnimationPlayerWins;

	[SerializeField]
	private string bannerAnimationOpponentWins;

	[SerializeField]
	private TextMesh[] bannerLabel;

	[SerializeField]
	private string bannerWinLocalizationKey;

	[SerializeField]
	private string bannerLoseLocalizationKey;

	[SerializeField]
	private SkeletonAnimation judgeAnimation;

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
	private SkeletonAnimation scoreAnimation;

	private MeshRenderer scoreRenderer;

	[SerializeField]
	private string scoreAnimationPlayerWins;

	[SerializeField]
	private string scoreAnimationOpponentWins;

	[SerializeField]
	private SkeletonAnimation[] hornAnimations;

	[SerializeField]
	private string hornAnimationPlayerWins;

	[SerializeField]
	private GameObject confettiParticlesPrefab;

	[SerializeField]
	private TextMesh[] leftScore;

	[SerializeField]
	private TextMesh[] leftName;

	[SerializeField]
	private TextMesh[] rightScore;

	[SerializeField]
	private TextMesh[] rightName;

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
