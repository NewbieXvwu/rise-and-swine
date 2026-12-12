using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using RiseAndSwine.Modding;
using UnityEngine;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using GridLayout = RiseAndSwine.Ui.GridLayout;

namespace RiseAndSwine.Menus
{
	public partial class LevelComplete : WPFMonoBehaviour
	{
		public CoinsCollected CoinsCollectedNow
		{
			get
			{
				return coinsCollected;
			}
		}

		public void SetGoal(GoalChallenge challenge)
		{
			m_goal = challenge;
		}

		public void SetChallenges(List<Challenge> challenges)
		{
			m_challenges = challenges;
		}

		public void OpenObjectiveTutorial(string slot)
		{
			int num = int.Parse(slot) - 2;
			if (num >= 0 && num <= 1)
			{
				WPFMonoBehaviour.levelManager.LevelCompleteTutorialBookPagePrefab = m_challenges[num].m_tutorialBookPage;
				EventManager.Send(new UIEvent(UIEvent.Type.OpenTutorial));
			}
			else
			{
				WPFMonoBehaviour.levelManager.LevelCompleteTutorialBookPagePrefab = m_goal.TutorialPage;
				EventManager.Send(new UIEvent(UIEvent.Type.OpenTutorial));
			}
		}

		private void OnEnable()
		{
			KeyListener.keyPressed += HandleKeyListenerkeyPressed;
			if (m_music)
			{
				AudioOutput.Play(m_music.GetComponent<AudioSource>());
			}
		}

		private void OnDisable()
		{
			KeyListener.keyPressed -= HandleKeyListenerkeyPressed;
		}

		private void HandleKeyListenerkeyPressed(KeyCode obj)
		{
			if (obj == KeyCode.Escape)
			{
				EventManager.Send(new UIEvent(UIEvent.Type.LevelSelection));
			}
		}

		private void ReportLeaderboardScoreCallback(bool result)
		{
		}

		private void Awake()
		{
			doubleRewardButton.LevelComplete = this;
		}

		private IEnumerator Start()
		{
			bShakeCamera = false;
			PlayerProgressBar.Instance.CanLevelUp = false;
			m_objectiveOne.GetComponent<Collider>().enabled = false;
			m_objectiveTwo.GetComponent<Collider>().enabled = false;
			m_objectiveThree.GetComponent<Collider>().enabled = false;
			m_controlsPosition = m_controlsPanel.transform.position;
			m_controlsHidePosition = m_controlsPosition + new Vector3(0f, -5f, 0f);
			m_controlsPanel.transform.position = m_controlsHidePosition;
			m_starPanelPosition = m_starPanel.transform.position;
			m_starPanelHidePosition = m_starPanelPosition + new Vector3(0f, 12f, 0f);
			m_starPanel.transform.position = m_starPanelHidePosition;
			m_backgroundPosition = m_background.transform.position;
			m_backgroundHidePosition = m_backgroundPosition + new Vector3(0f, 12f, 0f);
			m_background.transform.position = m_backgroundHidePosition;
			m_hasDoubleRewards = Singleton<DoubleRewardManager>.Instance.HasDoubleReward;
			GameObject bestTimeStamp = transform.Find("StarPanel/NewBestTimeStamp").gameObject;
			bestTimeStamp.SetActive(false);
			GameObject resultTime = transform.Find("StarPanel/ResultTime").gameObject;
			if (!WPFMonoBehaviour.levelManager || WPFMonoBehaviour.levelManager.IsRaceLevel)
			{
				Transform transform = base.transform.Find("Rewards/Pig");
				transform.Translate(0f, -1.4f, 0f);
				float num = (!WPFMonoBehaviour.levelManager) ? 124.56f : WPFMonoBehaviour.levelManager.TimeElapsed;
				string text = RaceTimeCounter.FormatTime(num);
				resultTime.GetComponent<TextMeshPro>().text = text;
				resultTime.transform.Find("ResultTimeShadow").GetComponent<TextMeshPro>().text = text;
				if (GameProgress.HasBestTime(Singleton<GameManager>.Instance.CurrentSceneName))
				{
					float bestTime = GameProgress.GetBestTime(Singleton<GameManager>.Instance.CurrentSceneName);
					if (num < bestTime)
					{
						GameProgress.SetBestTime(Singleton<GameManager>.Instance.CurrentSceneName, num);
						bestTimeStamp.SetActive(true);
					}
				}
				else
				{
					GameProgress.SetBestTime(Singleton<GameManager>.Instance.CurrentSceneName, num);
					bestTimeStamp.SetActive(true);
				}
			}
			else
			{
				resultTime.GetComponent<Renderer>().enabled = false;
				resultTime.transform.Find("ResultTimeShadow").GetComponent<Renderer>().enabled = false;
			}
			m_starOne.SetActive(false);
			m_starTwo.SetActive(false);
			m_starThree.SetActive(false);
			if (m_challenges.Count >= 2 && m_challenges[1].IsCompleted() && !m_challenges[0].IsCompleted())
			{
				Challenge value = m_challenges[0];
				m_challenges[0] = m_challenges[1];
				m_challenges[1] = value;
			}
			float waitTime = 0.1f;
			while (!Mathf.Approximately(Time.timeScale, 1f) || waitTime > 0f)
			{
				waitTime -= Time.deltaTime;
				yield return null;
			}
			StartCoroutine(ShowStarPanel(1.5f));
			float coinEffectDelay = 0.875f;
			int challenge0SnoutCoinsCount = Singleton<GameConfigurationManager>.Instance.GetValue<int>("level_complete_snout_reward", "One");
			int challenge1SnoutCoinsCount = Singleton<GameConfigurationManager>.Instance.GetValue<int>("level_complete_snout_reward", "Two");
			int challenge2SnoutCoinsCount = Singleton<GameConfigurationManager>.Instance.GetValue<int>("level_complete_snout_reward", "Three");
			if (m_hasDoubleRewards)
			{
				challenge0SnoutCoinsCount *= 2;
				challenge1SnoutCoinsCount *= 2;
				challenge2SnoutCoinsCount *= 2;
			}
			float firstStarTime = 2f;
			string currentScene = Singleton<GameManager>.Instance.CurrentSceneName;
			bool levelCompletedPreviously = GameProgress.IsLevelCompleted(currentScene);
			bool challenge1CompletedPreviously = GameProgress.IsChallengeCompleted(currentScene, m_challenges[0].ChallengeNumber);
			bool challenge2CompletedPreviously = GameProgress.IsChallengeCompleted(currentScene, m_challenges[1].ChallengeNumber);
			bool challenge0SnoutCoinsCollected = GameProgress.HasCollectedSnoutCoins(currentScene, 0);
			bool challenge1SnoutCoinsCollected = GameProgress.HasCollectedSnoutCoins(currentScene, m_challenges[0].ChallengeNumber);
			bool challenge2SnoutCoinsCollected = GameProgress.HasCollectedSnoutCoins(currentScene, m_challenges[1].ChallengeNumber);
			bool challenge1Completed = m_challenges.Count >= 1 && m_challenges[0].IsCompleted();
			bool challenge2Completed = m_challenges.Count >= 2 && m_challenges[1].IsCompleted();
			m_objectiveOne.SetChallenge(m_goal);
			if (!challenge0SnoutCoinsCollected)
			{
				GameProgress.SetChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, 0, true, challenge0SnoutCoinsCount > 0);
			}
			if (m_challenges.Count >= 1)
			{
				m_objectiveTwo.SetChallenge(m_challenges[0]);
			}
			if (m_challenges.Count >= 2)
			{
				m_objectiveThree.SetChallenge(m_challenges[1]);
			}
			int snoutCoins = 0;
			int totalStars = 0;
			if (levelCompletedPreviously)
			{
				totalStars++;
			}
			if (challenge1CompletedPreviously)
			{
				totalStars++;
			}
			if (challenge2CompletedPreviously)
			{
				totalStars++;
			}
			if (!levelCompletedPreviously)
			{
				totalStars++;
			}
			if (challenge1Completed && !challenge1CompletedPreviously)
			{
				totalStars++;
			}
			if (challenge2Completed && !challenge2CompletedPreviously)
			{
				totalStars++;
			}
			int starsInThisrun = 1;
			if (challenge1Completed)
			{
				starsInThisrun++;
			}
			if (challenge2Completed)
			{
				starsInThisrun++;
			}
			int starSoundIndex = totalStars - starsInThisrun;
			string previousStars = "0";
			string newStars = "0";
			int newStarsThisRun = 0;
			if (levelCompletedPreviously)
			{
				StartCoroutine(PlayOldStarEffects(m_objectiveOne, m_starOne, firstStarTime, true, WPFMonoBehaviour.gameData.commonAudioCollection.starEffects[starSoundIndex], "StarAppearing"));
				starSoundIndex++;
				previousStars = "1";
			}
			else
			{
				LevelCompletedForFirstTime();
				firstStarTime += 0.2f;
				StartCoroutine(PlayStarEffects(m_objectiveOne, m_starOne, null, firstStarTime, WPFMonoBehaviour.gameData.commonAudioCollection.starEffects[starSoundIndex], "StarAppearing"));
				starSoundIndex++;
				GameProgress.SetLevelCompleted(Singleton<GameManager>.Instance.CurrentSceneName);
				newStars = "1";
				newStarsThisRun++;
			}
			if (!challenge0SnoutCoinsCollected)
			{
				snoutCoins += challenge0SnoutCoinsCount;
				coinsCollected |= LevelComplete.CoinsCollected.Challenge1;
				if (SnoutButton.Instance && m_starOne)
				{
					for (int i = 0; i < challenge0SnoutCoinsCount; i++)
					{
						SnoutButton.Instance.AddParticles(m_starOne, 1, firstStarTime + coinEffectDelay + 0.2f * (float)i, 0f);
					}
				}
			}
			m_objectiveOne.ShowSnoutReward(!challenge0SnoutCoinsCollected, challenge0SnoutCoinsCount, true);
			float secondStarTime = firstStarTime + 0.7f;
			if (challenge1CompletedPreviously)
			{
				bool snoutCoinsCollected = true;
				if (challenge1Completed && !challenge1SnoutCoinsCollected && challenge2SnoutCoinsCollected)
				{
					if (challenge2SnoutCoinsCount <= 0)
					{
						snoutCoinsCollected = false;
					}
					snoutCoins += challenge2SnoutCoinsCount;
					coinsCollected |= LevelComplete.CoinsCollected.Challenge3;
					if (SnoutButton.Instance && m_starTwo)
					{
						for (int j = 0; j < challenge2SnoutCoinsCount; j++)
						{
							SnoutButton.Instance.AddParticles(m_starTwo, 1, secondStarTime + coinEffectDelay + 0.2f * (float)j, 0f);
						}
					}
				}
				else if (challenge1Completed && !challenge1SnoutCoinsCollected && !challenge2SnoutCoinsCollected)
				{
					if (challenge1SnoutCoinsCount <= 0)
					{
						snoutCoinsCollected = false;
					}
					snoutCoins += challenge1SnoutCoinsCount;
					coinsCollected |= LevelComplete.CoinsCollected.Challenge2;
					if (SnoutButton.Instance && m_starTwo)
					{
						for (int k = 0; k < challenge1SnoutCoinsCount; k++)
						{
							SnoutButton.Instance.AddParticles(m_starTwo, 1, secondStarTime + coinEffectDelay + 0.2f * (float)k, 0f);
						}
					}
				}
				if (challenge1Completed && !challenge1SnoutCoinsCollected)
				{
					GameProgress.SetChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[0].ChallengeNumber, true, snoutCoinsCollected);
				}
				AudioSource starAudio = null;
				if (challenge1Completed)
				{
					starAudio = WPFMonoBehaviour.gameData.commonAudioCollection.starEffects[starSoundIndex];
					starSoundIndex++;
				}
				StartCoroutine(PlayOldStarEffects(m_objectiveTwo, m_starTwo, secondStarTime, challenge1Completed, starAudio, "StarAppearing2"));
				previousStars += ",2";
			}
			else if (challenge1Completed)
			{
				bool snoutCoinsCollected2 = true;
				if (!challenge1SnoutCoinsCollected && challenge2SnoutCoinsCollected)
				{
					if (challenge2SnoutCoinsCount <= 0)
					{
						snoutCoinsCollected2 = false;
					}
					snoutCoins += challenge2SnoutCoinsCount;
					coinsCollected |= LevelComplete.CoinsCollected.Challenge3;
					if (SnoutButton.Instance && m_starTwo)
					{
						for (int l = 0; l < challenge2SnoutCoinsCount; l++)
						{
							SnoutButton.Instance.AddParticles(m_starTwo, 1, secondStarTime + coinEffectDelay + 0.2f * (float)l, 0f);
						}
					}
				}
				else if (!challenge1SnoutCoinsCollected && !challenge2SnoutCoinsCollected)
				{
					if (challenge1SnoutCoinsCount <= 0)
					{
						snoutCoinsCollected2 = false;
					}
					snoutCoins += challenge1SnoutCoinsCount;
					coinsCollected |= LevelComplete.CoinsCollected.Challenge2;
					if (SnoutButton.Instance && m_starTwo)
					{
						for (int m = 0; m < challenge1SnoutCoinsCount; m++)
						{
							SnoutButton.Instance.AddParticles(m_starTwo, 1, secondStarTime + coinEffectDelay + 0.2f * (float)m, 0f);
						}
					}
				}
				StartCoroutine(PlayStarEffects(m_objectiveTwo, m_starTwo, m_challenges[0], secondStarTime, WPFMonoBehaviour.gameData.commonAudioCollection.starEffects[starSoundIndex], "StarAppearing2"));
				starSoundIndex++;
				GameProgress.SetChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[0].ChallengeNumber, true, snoutCoinsCollected2);
				newStars += ",2";
				newStarsThisRun++;
			}
			if (challenge1SnoutCoinsCollected)
			{
				m_objectiveTwo.ShowSnoutReward(false, 0, true);
			}
			else
			{
				m_objectiveTwo.ShowSnoutReward(true, (!challenge2SnoutCoinsCollected) ? challenge1SnoutCoinsCount : challenge2SnoutCoinsCount, true);
			}
			float thirdStarTime = secondStarTime + 0.7f;
			if (challenge2CompletedPreviously)
			{
				bool snoutCoinsCollected3 = true;
				if (challenge2Completed && !challenge2SnoutCoinsCollected && challenge1Completed)
				{
					if (challenge2SnoutCoinsCount <= 0)
					{
						snoutCoinsCollected3 = false;
					}
					snoutCoins += challenge2SnoutCoinsCount;
					coinsCollected |= LevelComplete.CoinsCollected.Challenge3;
					if (SnoutButton.Instance && m_starThree)
					{
						for (int n = 0; n < challenge2SnoutCoinsCount; n++)
						{
							SnoutButton.Instance.AddParticles(m_starThree, 1, thirdStarTime + coinEffectDelay + 0.2f * (float)n, 0f);
						}
					}
				}
				else if (challenge2Completed && !challenge2SnoutCoinsCollected && !challenge1SnoutCoinsCollected)
				{
					if (challenge1SnoutCoinsCount <= 0)
					{
						snoutCoinsCollected3 = false;
					}
					snoutCoins += challenge1SnoutCoinsCount;
					coinsCollected |= LevelComplete.CoinsCollected.Challenge2;
					if (SnoutButton.Instance && m_starThree)
					{
						for (int num3 = 0; num3 < challenge1SnoutCoinsCount; num3++)
						{
							SnoutButton.Instance.AddParticles(m_starThree, 1, thirdStarTime + coinEffectDelay + 0.2f * (float)num3, 0f);
						}
					}
				}
				if (challenge2Completed && !challenge2SnoutCoinsCollected)
				{
					GameProgress.SetChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[1].ChallengeNumber, true, snoutCoinsCollected3);
				}
				AudioSource starAudio2 = null;
				if (challenge2Completed)
				{
					starAudio2 = WPFMonoBehaviour.gameData.commonAudioCollection.starEffects[starSoundIndex];
					starSoundIndex++;
				}
				StartCoroutine(PlayOldStarEffects(m_objectiveThree, m_starThree, thirdStarTime, challenge2Completed, starAudio2, "StarAppearing3"));
				previousStars += ",3";
			}
			else if (challenge2Completed)
			{
				bool snoutCoinsCollected4 = true;
				if (!challenge2SnoutCoinsCollected && challenge1Completed)
				{
					if (challenge2SnoutCoinsCount <= 0)
					{
						snoutCoinsCollected4 = false;
					}
					snoutCoins += challenge2SnoutCoinsCount;
					coinsCollected |= LevelComplete.CoinsCollected.Challenge3;
					if (SnoutButton.Instance && m_starThree)
					{
						for (int num4 = 0; num4 < challenge2SnoutCoinsCount; num4++)
						{
							SnoutButton.Instance.AddParticles(m_starThree, 1, thirdStarTime + coinEffectDelay + 0.2f * (float)num4, 0f);
						}
					}
				}
				else if (!challenge2SnoutCoinsCollected && !challenge1SnoutCoinsCollected)
				{
					if (challenge1SnoutCoinsCount <= 0)
					{
						snoutCoinsCollected4 = false;
					}
					snoutCoins += challenge1SnoutCoinsCount;
					coinsCollected |= LevelComplete.CoinsCollected.Challenge2;
					if (SnoutButton.Instance && m_starThree)
					{
						for (int num5 = 0; num5 < challenge1SnoutCoinsCount; num5++)
						{
							SnoutButton.Instance.AddParticles(m_starThree, 1, thirdStarTime + coinEffectDelay + 0.2f * (float)num5, 0f);
						}
					}
				}
				StartCoroutine(PlayStarEffects(m_objectiveThree, m_starThree, m_challenges[1], thirdStarTime, WPFMonoBehaviour.gameData.commonAudioCollection.starEffects[starSoundIndex], "StarAppearing3"));
				starSoundIndex++;
				GameProgress.SetChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[1].ChallengeNumber, true, snoutCoinsCollected4);
				newStars += ",3";
				newStarsThisRun++;
			}
			if (challenge2SnoutCoinsCollected)
			{
				m_objectiveThree.ShowSnoutReward(false, 0, true);
			}
			else
			{
				m_objectiveThree.ShowSnoutReward(true, (!challenge1SnoutCoinsCollected && !challenge1Completed && challenge2Completed) ? challenge1SnoutCoinsCount : challenge2SnoutCoinsCount, true);
			}
			GameProgress.AddSnoutCoins(snoutCoins);
			bool isJokerLevel = LevelInfo.IsStarLevel(Singleton<GameManager>.Instance.CurrentEpisodeIndex, Singleton<GameManager>.Instance.CurrentLevel);
			PlayerProgress.ExperienceType xpTypeOneStar = (!isJokerLevel) ? PlayerProgress.ExperienceType.LevelComplete1Star : PlayerProgress.ExperienceType.JokerLevelComplete1Star;
			PlayerProgress.ExperienceType xpTypeTwoStars = (!isJokerLevel) ? PlayerProgress.ExperienceType.LevelComplete2Star : PlayerProgress.ExperienceType.JokerLevelComplete2Star;
			PlayerProgress.ExperienceType xpTypeThreeStars = (!isJokerLevel) ? PlayerProgress.ExperienceType.LevelComplete3Star : PlayerProgress.ExperienceType.JokerLevelComplete3Star;
			string sceneKey = Singleton<GameManager>.Instance.CurrentSceneName;
			if (GameProgress.ExperienceGiven(xpTypeOneStar, sceneKey) == 0)
			{
				GameProgress.ReportExperienceGiven(xpTypeOneStar, sceneKey);
				PlayerProgressBar.Instance.DelayUpdate();
				int count = Singleton<PlayerProgress>.Instance.AddExperience(xpTypeOneStar);
				AddExperienceParticles(m_starOne, count, firstStarTime + coinEffectDelay);
			}
			if ((challenge1CompletedPreviously || challenge1Completed || challenge2CompletedPreviously || challenge2Completed) && GameProgress.ExperienceGiven(xpTypeTwoStars, sceneKey) == 0)
			{
				GameProgress.ReportExperienceGiven(xpTypeTwoStars, sceneKey);
				PlayerProgressBar.Instance.DelayUpdate();
				int count2 = Singleton<PlayerProgress>.Instance.AddExperience(xpTypeTwoStars);
				AddExperienceParticles(m_starTwo, count2, secondStarTime + coinEffectDelay);
			}
			if (challenge1Completed && challenge2CompletedPreviously && GameProgress.ExperienceGiven(xpTypeThreeStars, sceneKey) == 0)
			{
				GameProgress.ReportExperienceGiven(xpTypeThreeStars, sceneKey);
				PlayerProgressBar.Instance.DelayUpdate();
				int count3 = Singleton<PlayerProgress>.Instance.AddExperience(xpTypeThreeStars);
				AddExperienceParticles(m_starTwo, count3, secondStarTime + coinEffectDelay);
			}
			else if (challenge1Completed && challenge2CompletedPreviously && GameProgress.ExperienceGiven(xpTypeThreeStars, sceneKey) == 0)
			{
				GameProgress.ReportExperienceGiven(xpTypeThreeStars, sceneKey);
				PlayerProgressBar.Instance.DelayUpdate();
				int count4 = Singleton<PlayerProgress>.Instance.AddExperience(xpTypeThreeStars);
				AddExperienceParticles(m_starThree, count4, thirdStarTime + coinEffectDelay);
			}
			else if ((challenge1CompletedPreviously || challenge1Completed) && (challenge2CompletedPreviously || challenge2Completed) && GameProgress.ExperienceGiven(xpTypeThreeStars, sceneKey) == 0)
			{
				GameProgress.ReportExperienceGiven(xpTypeThreeStars, sceneKey);
				PlayerProgressBar.Instance.DelayUpdate();
				int count5 = Singleton<PlayerProgress>.Instance.AddExperience(xpTypeThreeStars);
				AddExperienceParticles(m_starThree, count5, thirdStarTime + coinEffectDelay);
			}
			bool wasRowThreeStarred = Singleton<GameManager>.Instance.CurrentStarLevelUnlocked();
			GameProgress.SetInt(ProgressKeys.LevelStars(Singleton<GameManager>.Instance.CurrentSceneName), totalStars, GameProgress.Location.Local);
			bool isRowThreeStarred = Singleton<GameManager>.Instance.CurrentStarLevelUnlocked();
			m_jokerLevelUnlocked = (isRowThreeStarred && !wasRowThreeStarred);
			StartCoroutine(StartMusic(thirdStarTime + 1f, WPFMonoBehaviour.gameData.commonAudioCollection.starLoops[totalStars - 1]));
			StartCoroutine(ShowBackground(1.5f, thirdStarTime - 1.5f));
			ResourceId newRacePart = GetNewRacePart(newStarsThisRun);
			if (newRacePart != ResourceId.None)
			{
				m_unlockedRaceLevelPart = newRacePart;
			}
			if (!ShowRewards(ref thirdStarTime))
			{
				StartCoroutine(ShowLonelyPig(thirdStarTime + 1f, totalStars, true));
			}
			if (WPFMonoBehaviour.levelManager != null)
			{
				GameObject gameObject = GameObject.FindGameObjectWithTag("Goal");
				bool flag = gameObject != null && gameObject.transform.Find("Dessert") != null;
				if (flag)
				{
					string saveId = WPFMonoBehaviour.gameData.m_BonusDessert.GetComponent<Dessert>().saveId;
					GameProgress.AddDesserts(saveId, 1);
					WPFMonoBehaviour.levelManager.CollectedDessertsCount++;
				}
				if (WPFMonoBehaviour.levelManager.LevelDessertsCount > 0)
				{
					ShowDessertButton();
				}
			}
			StartCoroutine(CoroutineRunner.DelayActionSequence(delegate
			{
				PlayerProgressBar.Instance.CanLevelUp = true;
			}, thirdStarTime + 1.5f, false));
			StartCoroutine(ShowControls(thirdStarTime + 1.5f));
			StartCoroutine(ShowEpisodeThreeStarred(thirdStarTime + 2f));
			if (WPFMonoBehaviour.levelManager)
			{
				LevelComplete.SendLevelCompleteEvent(previousStars, newStars);
			}
			if ((challenge1Completed || challenge1CompletedPreviously) && m_challenges[0].Type == Challenge.ChallengeType.Time)
			{
				if (rewardVideoButton)
				{
					rewardVideoButton.SetActive(false);
				}
				if (extraCoinsRewardButton)
				{
					extraCoinsRewardButton.gameObject.SetActive(true);
				}
			}
			else if ((challenge2Completed || challenge2CompletedPreviously) && m_challenges[1].Type == Challenge.ChallengeType.Time)
			{
				if (rewardVideoButton)
				{
					rewardVideoButton.SetActive(false);
				}
				if (extraCoinsRewardButton)
				{
					extraCoinsRewardButton.gameObject.SetActive(true);
				}
			}
			else
			{
				bool flag3 = false;
				if (rewardVideoButton)
				{
					rewardVideoButton.SetActive(true);
					flag3 = true;
					hasTransformed = true;
				}
				if (extraCoinsRewardButton)
				{
					extraCoinsRewardButton.gameObject.SetActive(!flag3);
				}
			}
			if (m_buttonGridLayout)
			{
				m_buttonGridLayout.UpdateLayout();
			}
			yield break;
		}

		private void OnDestroy()
		{
		}

		public void LoadJokerLevel(string levelName)
		{
			SendSpecialLevelEnteredFlurryEvent(Singleton<GameManager>.Instance.CurrentLevelIdentifier, levelName);
			Singleton<GameManager>.Instance.LoadStarLevelTransition(levelName);
		}

		public void LoadSandboxLevelSelection(string levelName)
		{
			SendSpecialLevelEnteredFlurryEvent(Singleton<GameManager>.Instance.CurrentLevelIdentifier, "0");
			Singleton<GameManager>.Instance.LoadSandboxLevelSelection();
		}

		public void LoadRaceLevel(string identifier)
		{
			SendSpecialLevelEnteredFlurryEvent(Singleton<GameManager>.Instance.CurrentLevelIdentifier, identifier);
			if (Bundle.IsBundleLoaded("Episode_Race_Levels"))
			{
				Singleton<GameManager>.Instance.LoadRaceLevelFromLevelCompleteMenu(identifier);
			}
			else
			{
				StartCoroutine(LoadRaceLevelDelayed(identifier));
			}
		}

		private IEnumerator LoadRaceLevelDelayed(string identifier)
		{
			if (!Bundle.IsBundleLoaded("Episode_Race_Levels"))
			{
				Bundle.LoadBundleAsync("Episode_Race_Levels", null);
			}
			while (!Bundle.IsBundleLoaded("Episode_Race_Levels"))
			{
				yield return null;
			}
			Singleton<GameManager>.Instance.LoadRaceLevelFromLevelCompleteMenu(identifier);
			yield break;
		}

		public void LoadEndingCutscene()
		{
			Singleton<GameManager>.Instance.LoadEndingCutscene();
		}

		public void LoadMidCutscene()
		{
			Singleton<GameManager>.Instance.LoadMidCutscene(false);
		}

		public void SendUnlockedBonusLevelFlurryEvent(string played_id, string unlocked_id)
		{
		}

		public void SendUnlockedRaceLevelPartFlurryEvent(string played_level_id, string race_level_id, string part_id)
		{
		}

		public void SendSpecialLevelEnteredFlurryEvent(string played_level_id, string target_id)
		{
		}

		private static void SendLevelCompleteEvent(string previousStars, string newStars)
		{
		}

		private static void SendLevelFirstCompleted()
		{
		}

		private const string RACELEVEL_BUNDLE = "Episode_Race_Levels";

		[SerializeField]
		private GameObject m_starOne;

		[SerializeField]
		private GameObject m_starTwo;

		[SerializeField]
		private GameObject m_starThree;

		private GoalChallenge m_goal;

		private List<Challenge> m_challenges = new List<Challenge>();

		[SerializeField]
		private ObjectiveSlot m_objectiveOne;

		[SerializeField]
		private ObjectiveSlot m_objectiveTwo;

		[SerializeField]
		private ObjectiveSlot m_objectiveThree;

		[SerializeField]
		private GameObject m_controlsPanel;

		private Vector3 m_controlsPosition;

		[SerializeField]
		private GridLayout m_buttonGridLayout;

		private Vector3 m_hintHidePosition;

		private Vector3 m_hintPosition;

		private Vector3 m_controlsHidePosition;

		[SerializeField]
		private GameObject m_starPanel;

		private Vector3 m_starPanelPosition;

		private Vector3 m_starPanelHidePosition;

		[SerializeField]
		private GameObject m_background;

		private Vector3 m_backgroundPosition;

		private Vector3 m_backgroundHidePosition;

		private ResourceId m_unlockedPart;

		private ResourceId m_unlockedRaceLevelPart;

		private LevelDefinition m_raceLevelNumber;

		private bool m_sandboxUnlocked;

		[SerializeField]
		private GameObject m_episodeThreeStarStamp;

		private GameObject m_music;

		private bool m_jokerLevelUnlocked;

		private bool m_hasDoubleRewards;

		private bool challenge1CoinsCollected;

		private CoinsCollected coinsCollected;

		[SerializeField]
		private GameObject[] episodeTitles;

		[SerializeField]
		private GameObject roadHogsTitle;

		[SerializeField]
		private DoubleRewardButton doubleRewardButton;

		[SerializeField]
		private SpineCompactPlayback doubleRewardAnimation;

		[SerializeField]
		private ExtraCoinsRewardButton extraCoinsRewardButton;

		private bool bShakeCamera;

		public GameObject homeButton;

		private float originalHomeButtonX;

		public GameObject controlsPanel;

		public GameObject rewardVideoButton;

		private float originalBackgroundScaleX;

		private bool hasTransformed;

		public GameObject pigFeedButton;

		[Flags]
		public enum CoinsCollected
		{
			None = 0,
			Challenge1 = 1,
			Challenge2 = 2,
			Challenge3 = 4
		}

		private enum NextButtonState
		{
			NextLevelButton,
			CutsceneButton,
			UnlockNextLevelButton,
			None
		}

		// Read by the PlayMode smoke test's LevelCompleteButtonActionCheck,
		// which replays the MethodCaller.SetMethod and SetParameter calls this
		// class made.
		internal GameObject ControlsPanel => m_controlsPanel;

		internal bool JokerLevelUnlocked => m_jokerLevelUnlocked;

		internal bool PartUnlocked => m_unlockedPart != ResourceId.None;

		internal bool RaceLevelPartUnlocked => m_unlockedRaceLevelPart != ResourceId.None;

		internal LevelDefinition RaceLevelNumber => m_raceLevelNumber;

		internal bool SandboxUnlocked => m_sandboxUnlocked;
	}
}
