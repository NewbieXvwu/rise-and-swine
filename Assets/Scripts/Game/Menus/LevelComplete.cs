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
	public class LevelComplete : WPFMonoBehaviour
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

		private void AddExperienceParticles(GameObject target, int count, float delay)
		{
			if (!target && !Singleton<PlayerProgress>.IsInstantiated() && !PlayerProgressBar.Instance)
			{
				return;
			}
			PlayerProgressBar.Instance.AddParticles(target, count, delay, 0f, null);
		}

		private ResourceId GetNewRacePart(int newStars)
		{
			int num = GameProgress.GetAllStars() + GameProgress.GetRaceLevelUnlockedStars();
			ResourceId partId = ResourceId.None;
			int num2 = 0;
			string race_level_id = string.Empty;
			foreach (LevelDefinition raceLevel in LevelRegistry.LevelsOf(LevelRegistry.Race))
			{
				if (GameProgress.GetRaceLevelUnlocked(raceLevel.Identifier()))
				{
					IReadOnlyList<PartUnlock> tiers = raceLevel.UnlockableParts;
					for (int i = 0; i < tiers.Count; i++)
					{
						if (tiers[i].Stars > num - newStars && tiers[i].Stars <= num && tiers[i].Stars > num2)
						{
							partId = tiers[i].Part;
							if (!LegacyPartIds.TryToLegacy(partId, out _))
							{
								Debug.LogError($"{nameof(LevelComplete)}: the race level part '{tiers[i].Part}' is not one of the game's own parts.");
								partId = ResourceId.None;
							}
							num2 = tiers[i].Stars;
							m_raceLevelNumber = raceLevel;
							race_level_id = raceLevel.Identifier();
						}
					}
				}
			}
			if (partId != ResourceId.None)
			{
				// The analytics stub still takes the enum member name.
				SendUnlockedRaceLevelPartFlurryEvent(Singleton<GameManager>.Instance.CurrentLevelIdentifier, race_level_id, LegacyPartIds.SaveName(partId).ToString());
			}
			return partId;
		}

		private bool ShowRewards(ref float delay)
		{
			if (m_jokerLevelUnlocked)
			{
				string text = LevelSelector.DifferentiatedLevelLabel(Singleton<GameManager>.Instance.GetCurrentRowJokerLevelIndex());
				LevelDefinition currentRowJokerLevel = Singleton<GameManager>.Instance.GetCurrentRowJokerLevel();
				string text2 = string.Empty;
				int currentEpisodeIndex = Singleton<GameManager>.Instance.CurrentEpisodeIndex;
				if (currentEpisodeIndex != 4)
				{
					if (currentEpisodeIndex != 5)
					{
						text2 = "BonusLevelUnlock";
					}
					else
					{
						text2 = "BonusLevelUnlockGolden";
					}
				}
				else
				{
					text2 = "BonusLevelUnlockHalloween";
				}
				Button component = transform.Find("Rewards").Find(text2).Find("Open").Find("JokerLevelButton").GetComponent<Button>();
				component.SetAction(component.ActionOf<LevelCompleteAction>().Set(gameObject.GetComponent<LevelComplete>(), LevelCompleteAction.Kind.LoadJokerLevel, currentRowJokerLevel.SceneName()));
				component.transform.Find("LevelNumber").GetComponent<TextMeshPro>().text = text;
				string currentLevelIdentifier = Singleton<GameManager>.Instance.CurrentLevelIdentifier;
				SendUnlockedBonusLevelFlurryEvent(currentLevelIdentifier, Singleton<GameManager>.Instance.CurrentEpisodeLabel + "-" + text);
				StartCoroutine(ShowUnlockedLevel(delay, text2));
			}
			else if (RaceLevelPartUnlocked)
			{
				delay += 0.5f;
				StartCoroutine(ShowUnlockedRaceLevelPart(delay + 1f));
				delay += 0.5f;
			}
			else if (PartUnlocked)
			{
				delay += 0.5f;
				StartCoroutine(ShowUnlockedPart(delay + 1f));
				delay += 0.5f;
			}
			else
			{
				if (!m_sandboxUnlocked)
				{
					return false;
				}
				Button component2 = transform.Find("Rewards/SandboxUnlock/Open/Sandbox").GetComponent<Button>();
				component2.SetAction(component2.ActionOf<LevelCompleteAction>().Set(gameObject.GetComponent<LevelComplete>(), LevelCompleteAction.Kind.LoadSandboxLevelSelection));
				StartCoroutine(ShowUnlockedSandbox(delay + 1f));
			}
			return true;
		}

		private void LevelCompletedForFirstTime()
		{
			if (WPFMonoBehaviour.levelManager)
			{
				foreach (LevelManager.PartCount partCount in WPFMonoBehaviour.levelManager.PartsToUnlockOnCompletion)
				{
					// The key is built from the serialized enum, so a value without
					// an ID (MAX, a number no member has) keeps its own key.
					GameProgress.AddSandboxParts(partCount.PartType, partCount.Count, true);
					m_unlockedPart = LegacyPartIds.ToId(partCount.PartType);
				}
				string sandboxToOpenForCurrentLevel = Singleton<GameManager>.Instance.SandboxToOpenForCurrentLevel;
				if (sandboxToOpenForCurrentLevel != string.Empty)
				{
					GameProgress.SetSandboxUnlocked(sandboxToOpenForCurrentLevel, true);
					GameProgress.UnlockButton("EpisodeButtonSandbox");
					m_sandboxUnlocked = true;
				}
				if (Singleton<GameManager>.Instance.CurrentEpisodeType == GameManager.EpisodeType.Race && Singleton<GameManager>.Instance.HasNextLevel())
				{
					GameProgress.SetRaceLevelUnlocked(Singleton<GameManager>.Instance.NextRaceLevel(), true);
				}
			}
			LevelComplete.SendLevelFirstCompleted();
		}

		private void OnDestroy()
		{
		}

		private void SetNextLevelButtons()
		{
			if (m_controlsPanel == null)
			{
				return;
			}
			string[] names = Enum.GetNames(typeof(NextButtonState));
			Transform[] array = new Transform[names.Length];
			NextButtonState nextButtonState = LevelComplete.NextButtonState.None;
			if (Singleton<GameManager>.Instance.HasCutScene())
			{
				nextButtonState = LevelComplete.NextButtonState.CutsceneButton;
			}
			else if (Singleton<GameManager>.Instance.HasNextLevel())
			{
				nextButtonState = LevelComplete.NextButtonState.NextLevelButton;
			}
			for (int i = 0; i < names.Length; i++)
			{
				Transform transform = m_controlsPanel.transform.Find("ButtonList/" + names[i]);
				array[i] = transform;
				if (transform != null)
				{
					transform.gameObject.SetActive(nextButtonState == (NextButtonState)i);
				}
			}
			if (nextButtonState != LevelComplete.NextButtonState.NextLevelButton)
			{
				if (nextButtonState == LevelComplete.NextButtonState.CutsceneButton)
				{
					if (array[(int)nextButtonState] != null)
					{
						if (Singleton<GameManager>.Instance.LevelCount <= 15)
						{
							array[(int)nextButtonState].gameObject.SetActive(false);
							return;
						}
						if (Singleton<GameManager>.Instance.IsLastLevelInEpisode())
						{
							Button cutsceneButton = array[(int)nextButtonState].GetComponent<Button>();
							cutsceneButton.SetAction(cutsceneButton.ActionOf<LevelCompleteAction>().Set(this, LevelCompleteAction.Kind.LoadEndingCutscene));
							if (Singleton<BuildCustomizationLoader>.Instance.IsChina && GameProgress.GetInt(ProgressKeys.LevelStars(Singleton<GameManager>.Instance.CurrentSceneName), 0, GameProgress.Location.Local, null) != 3)
							{
								array[(int)nextButtonState].gameObject.SetActive(false);
								return;
							}
							GameProgress.SetInt(ProgressKeys.CutscenePlayed(Singleton<GameManager>.Instance.EndingCutscene), 1, GameProgress.Location.Local);
						}
						else if (Singleton<GameManager>.Instance.HasMidCutsceneEnabled())
						{
							Button cutsceneButton = array[(int)nextButtonState].GetComponent<Button>();
							cutsceneButton.SetAction(cutsceneButton.ActionOf<LevelCompleteAction>().Set(this, LevelCompleteAction.Kind.LoadMidCutscene));
							if (Singleton<BuildCustomizationLoader>.Instance.IsChina && GameProgress.GetInt(ProgressKeys.LevelStars(Singleton<GameManager>.Instance.CurrentSceneName), 0, GameProgress.Location.Local, null) != 3)
							{
								array[(int)nextButtonState].gameObject.SetActive(false);
								return;
							}
							GameProgress.SetInt(ProgressKeys.CutscenePlayed(Singleton<GameManager>.Instance.MidCutscene), 1, GameProgress.Location.Local);
						}
						array[(int)nextButtonState].position -= Vector3.forward * 8f;
					}
				}
			}
		}

		private IEnumerator ShowUnlockedLevel(float delay, string rewardBonusLevelName)
		{
			yield return new WaitForSeconds(delay);
			Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.jokerLevelUnlocked);
			RewardView part = GameObject.Find("Rewards").transform.Find("UnlockPart").GetComponent<RewardView>();
			part.Hide();
			RewardView reward = GameObject.Find("Rewards").transform.Find(rewardBonusLevelName).GetComponent<RewardView>();
			if (reward.HasLocked())
			{
				reward.ShowLocked();
				Play(GameObject.Find("Rewards"), "RewardAnimation");
				yield return new WaitForSeconds(0.75f);
			}
			Play(reward.transform.FindChildRecursively("JokerLevelButton").transform.Find("Lock"), "LevelCompleteLockAnimation");
			yield return new WaitForSeconds(0.75f);
			foreach (ParticleSystem particleSystem in GameObject.Find(rewardBonusLevelName).transform.Find("Open").GetComponentsInChildren<ParticleSystem>())
			{
				particleSystem.Play();
			}
			reward.ShowOpen();
			PlayLoop(GameObject.Find("PigLevelCompleteBL"), "PigLevelCompleteAnimation");
			PlayLoop(GameObject.Find("Pig_ShadowBL"), "LevelCompleteShadowAnimation");
			yield break;
		}

		public void ResumeAnimations()
		{
			SetNextLevelButtons();
			int @int = GameProgress.GetInt(ProgressKeys.LevelStars(Singleton<GameManager>.Instance.CurrentSceneName), 0, GameProgress.Location.Local, null);
			if (!GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[0].ChallengeNumber))
			{
				m_starTwo.GetComponent<Renderer>().enabled = false;
			}
			if (!GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[1].ChallengeNumber))
			{
				m_starThree.GetComponent<Renderer>().enabled = false;
			}
			if (!m_jokerLevelUnlocked && !PartUnlocked && !RaceLevelPartUnlocked && !m_sandboxUnlocked)
			{
				StartCoroutine(ShowLonelyPig(0f, @int, false));
			}
		}

		private IEnumerator ShowLonelyPig(float delay, int stars, bool bPlayRewardAnim = true)
		{
			yield return new WaitForSeconds(delay);
			Transform lonePig = transform.Find("Rewards/Pig/LonePig");
			Transform lp = transform.Find("Rewards/Pig/LonePig/LonePig1Star");
			Transform lp2 = transform.Find("Rewards/Pig/LonePig/LonePig2Star");
			Transform lp3 = transform.Find("Rewards/Pig/LonePig/LonePig3Star");
			ParticleSystem[] ps = transform.Find("Rewards/Pig/LonelyPigParticles").GetComponentsInChildren<ParticleSystem>();
			lonePig.GetComponent<Renderer>().enabled = true;
			lp.GetComponent<Renderer>().enabled = (stars == 1);
			lp2.GetComponent<Renderer>().enabled = (stars == 2);
			lp3.GetComponent<Renderer>().enabled = (stars == 3);
			if (bPlayRewardAnim)
			{
				Play(transform.Find("Rewards"), "RewardAnimation");
				yield return new WaitForSeconds(0.65f);
			}
			if (stars >= 2)
			{
				foreach (ParticleSystem particleSystem in ps)
				{
					particleSystem.Play();
				}
			}
			yield return new WaitForSeconds(0.1f);
			if (stars == 1)
			{
				Play(lp, "LevelCompleteLonePig1Star");
			}
			else if (stars == 2)
			{
				Play(lp2, "LevelCompleteLonePig1Star");
			}
			else
			{
				Play(lonePig, "PigLevelCompleteAnimation");
				Play(lp3, "LevelCompleteLonePig1Star");
				yield return new WaitForSeconds(0.73f);
				for (; ; )
				{
					foreach (ParticleSystem particleSystem2 in ps)
					{
						particleSystem2.Play();
					}
					yield return new WaitForSeconds(0.7f);
				}
			}
			yield break;
		}

		private void ShowDessertButton()
		{
			Transform transform = base.transform.FindChildRecursively("KingPigFeedButton");
			transform.gameObject.SetActive(WPFMonoBehaviour.levelManager.CollectedDessertsCount > 0);
			Transform transform2 = transform.Find("DessertReward");
			string text = "+" + WPFMonoBehaviour.levelManager.CollectedDessertsCount.ToString();
			transform2.Find("Icon/Text").GetComponent<TextMeshPro>().text = text;
			transform2.Find("Icon/Shadow").GetComponent<TextMeshPro>().text = text;
		}

		private IEnumerator ShowUnlockedSandbox(float delay)
		{
			yield return new WaitForSeconds(delay);
			Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.sandboxLevelUnlocked);
			RewardView part = GameObject.Find("Rewards").transform.Find("UnlockPart").GetComponent<RewardView>();
			part.Hide();
			RewardView reward = GameObject.Find("Rewards").transform.Find("SandboxUnlock").GetComponent<RewardView>();
			if (reward.HasLocked())
			{
				reward.ShowLocked();
				Play(GameObject.Find("Rewards"), "RewardAnimation");
				yield return new WaitForSeconds(0.75f);
			}
			Play(GameObject.Find("Sandbox").transform.Find("Lock"), "LevelCompleteLockAnimation");
			yield return new WaitForSeconds(0.6f);
			foreach (ParticleSystem particleSystem in GameObject.Find("SandboxUnlock").transform.Find("Open").GetComponentsInChildren<ParticleSystem>())
			{
				particleSystem.Play();
			}
			reward.ShowOpen();
			PlayLoop(GameObject.Find("PigLevelCompleteSB"), "PigLevelCompleteAnimation");
			PlayLoop(GameObject.Find("Pig_ShadowSB"), "LevelCompleteShadowAnimation");
			yield break;
		}

		private IEnumerator ShowUnlockedPart(float delay)
		{
			yield return new WaitForSeconds(delay);
			RewardView reward = GameObject.Find("Rewards").transform.Find("UnlockPart").GetComponent<RewardView>();
			reward.ShowOpen();
			reward.SetPart(m_unlockedPart);
			Play(GameObject.Find("Rewards"), "RewardAnimation");
			PlayLoop(GameObject.Find("PigLevelComplete"), "PigLevelCompleteAnimation");
			PlayLoop(GameObject.Find("Pig_Shadow"), "LevelCompleteShadowAnimation");
			yield break;
		}

		private IEnumerator ShowUnlockedRaceLevelPart(float delay)
		{
			yield return new WaitForSeconds(delay);
			RewardView reward = GameObject.Find("Rewards").transform.Find("UnlockRaceLevelPart").GetComponent<RewardView>();
			reward.ShowOpen();
			reward.SetPart(m_unlockedRaceLevelPart);
			if (m_raceLevelNumber != null)
			{
				// A race level's number is its identifier without the "R-", as
				// the level's own label is.
				reward.transform.Find("Open/RaceLevelButton/LevelNumber").GetComponent<TextMeshPro>().text = m_raceLevelNumber.Identifier().Substring(2);
				((LevelCompleteAction)reward.transform.Find("Open/RaceLevelButton").GetComponent<Button>().Action).SetArgument(m_raceLevelNumber.Identifier());
			}
			Play(GameObject.Find("Rewards"), "RewardAnimation");
			PlayLoop(GameObject.Find("PigLevelComplete"), "PigLevelCompleteAnimation");
			PlayLoop(GameObject.Find("Pig_Shadow"), "LevelCompleteShadowAnimation");
			yield break;
		}

		private IEnumerator ShowStarPanel(float delay)
		{
			yield return new WaitForSeconds(delay);
			float t = 0f;
			while (t < 1f)
			{
				t = Mathf.Min(t + Time.deltaTime / 0.3f, 1f);
				m_starPanel.transform.position = Vector3.Slerp(m_starPanelHidePosition, m_starPanelPosition, t);
				yield return 0;
			}
			yield break;
		}

		private IEnumerator ShowBackground(float delay1, float delay2)
		{
			yield return new WaitForSeconds(delay1);
			if (!WPFMonoBehaviour.levelManager || WPFMonoBehaviour.levelManager.IsRaceLevel)
			{
				m_backgroundPosition.y = m_backgroundPosition.y - 1.6f;
			}
			float t = 0f;
			while (t < 1f)
			{
				t = Mathf.Min(t + Time.deltaTime / 0.3f, 1f);
				m_background.transform.position = Vector3.Slerp(m_backgroundHidePosition, m_backgroundPosition, t);
				yield return 0;
			}
			if (!WPFMonoBehaviour.levelManager || WPFMonoBehaviour.levelManager.IsRaceLevel)
			{
				m_backgroundPosition.y = m_backgroundPosition.y + 1.6f;
			}
			yield return new WaitForSeconds(delay2);
			m_backgroundHidePosition = m_backgroundPosition;
			m_backgroundPosition.y = m_backgroundPosition.y - 12.5f;
			t = 0f;
			while (t < 1f)
			{
				t = Mathf.Min(t + Time.deltaTime / 0.3f, 1f);
				m_background.transform.position = Vector3.Slerp(m_backgroundHidePosition, m_backgroundPosition, t);
				yield return 0;
			}
			yield break;
		}

		private IEnumerator ShowControls(float delay)
		{
			SetNextLevelButtons();
			yield return new WaitForSeconds(delay);
			float t = 0f;
			while (t < 1f)
			{
				t = Mathf.Min(t + Time.deltaTime / 0.25f, 1f);
				m_controlsPanel.transform.position = Vector3.Slerp(m_controlsHidePosition, m_controlsPosition, t);
				yield return 0;
			}
			if (!m_hasDoubleRewards)
			{
				UpdateScreenPlacements(doubleRewardAnimation.transform.parent.gameObject);
				doubleRewardButton.gameObject.SetActive(true);
				doubleRewardButton.Show();
			}
			m_objectiveOne.GetComponent<Collider>().enabled = true;
			m_objectiveTwo.GetComponent<Collider>().enabled = true;
			m_objectiveThree.GetComponent<Collider>().enabled = true;
			if (SnoutButton.Instance != null)
			{
				SnoutButton.Instance.EnableButton(true);
			}
			yield break;
		}

		private void UpdateScreenPlacements(GameObject target)
		{
			ScreenPlacement[] componentsInChildren = target.GetComponentsInChildren<ScreenPlacement>();
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].gameObject.SetActive(false);
				componentsInChildren[i].gameObject.SetActive(true);
			}
		}

		private IEnumerator ShowEpisodeThreeStarred(float delay)
		{
			yield return new WaitForSeconds(delay);
			string episode = Singleton<GameManager>.Instance.CurrentEpisode;
			int episodeIndex = Singleton<GameManager>.Instance.CurrentEpisodeIndex;
			if (episode != string.Empty && Singleton<GameManager>.Instance.CurrentEpisodeThreeStarred() && !GameProgress.IsEpisodeThreeStarred(episode))
			{
				GameProgress.SetEpisodeThreeStarred(episode, true);
				Play(m_episodeThreeStarStamp);
				GameObject gameObject = (!(episode == "RaceLevelSelection")) ? Instantiate<GameObject>(episodeTitles[episodeIndex]) : Instantiate<GameObject>(roadHogsTitle);
				gameObject.transform.parent = m_episodeThreeStarStamp.transform;
				gameObject.transform.localPosition = new Vector3(0f, 0.345f, 0f);
				gameObject.transform.rotation = Quaternion.identity;
			}
			yield break;
		}

		private IEnumerator PlayStarEffects(ObjectiveSlot objective, GameObject star, Challenge challenge, float delay, AudioSource starAudio, string anim)
		{
			yield return new WaitForSeconds(delay);
			StartCoroutine(PlayStarEffects(objective, star, 0.25f, starAudio, anim));
			yield break;
		}

		private IEnumerator ShakeCamera(float power)
		{
			GameObject go = GameObject.Find("CameraSystem");
			bShakeCamera = true;
			Vector3 originalPos = go.transform.position;
			while (bShakeCamera)
			{
				Vector2 newPosition = UnityEngine.Random.insideUnitCircle * power;
				Vector3 pos = go.transform.position;
				go.transform.position = new Vector3(pos.x + newPosition.x * Time.deltaTime, pos.y + newPosition.y * Time.deltaTime, pos.z);
				yield return new WaitForEndOfFrame();
			}
			go.transform.position = originalPos;
			yield break;
		}

		private IEnumerator PlayStarEffects(ObjectiveSlot objective, GameObject star, float delay, AudioSource starAudio, string anim)
		{
			yield return new WaitForSeconds(delay);
			star.SetActive(true);
			Play(star, anim);
			yield return new WaitForSeconds(0.5f);
			Singleton<AudioManager>.Instance.Play2dEffect(starAudio);
			StartCoroutine(ShakeCamera(16f));
			foreach (ParticleSystem particleSystem in star.GetComponentsInChildren<ParticleSystem>())
			{
				particleSystem.Play();
			}
			yield return new WaitForSeconds(0.1f);
			objective.SetSucceeded();
			yield return new WaitForSeconds(0.2f);
			bShakeCamera = false;
			yield break;
		}

		private IEnumerator PlayOldStarEffects(ObjectiveSlot objective, GameObject star, float delay, bool completedInThisRun, AudioSource starAudio, string anim)
		{
			if (completedInThisRun)
			{
				yield return new WaitForSeconds(delay);
				star.SetActive(true);
				Play(star, anim);
				yield return new WaitForSeconds(0.5f);
				if (starAudio)
				{
					Singleton<AudioManager>.Instance.Play2dEffect(starAudio);
				}
				StartCoroutine(ShakeCamera(16f));
				foreach (ParticleSystem particleSystem in star.GetComponentsInChildren<ParticleSystem>())
				{
					particleSystem.Play();
				}
				yield return new WaitForSeconds(0.1f);
				objective.SetSucceeded();
				yield return new WaitForSeconds(0.2f);
				bShakeCamera = false;
			}
			else
			{
				star.SetActive(true);
			}
			yield break;
		}

		private IEnumerator StartMusic(float delay, AudioSource music)
		{
			yield return new WaitForSeconds(delay);
			WPFMonoBehaviour.levelManager.StopAmbient();
			m_music = Singleton<AudioManager>.Instance.SpawnLoopingEffect(music, transform);
			yield break;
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

		private static void Play(GameObject target, string clip)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				playback.Play(clip);
				return;
			}
			Debug.LogError($"LevelComplete cannot play '{clip}': {PathOf(target)} has no AnimationPlayback.", target);
		}

		private static void Play(Transform target, string clip)
		{
			Play(target ? target.gameObject : null, clip);
		}

		private static void Play(GameObject target)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				playback.Play();
				return;
			}
			Debug.LogError($"LevelComplete cannot play the default clip: {PathOf(target)} has no AnimationPlayback.", target);
		}



		private static string PathOf(GameObject target)
		{
			if (!target)
			{
				return "<missing>";
			}
			string path = target.name;
			for (Transform parent = target.transform.parent; parent; parent = parent.parent)
			{
				path = parent.name + "/" + path;
			}
			return path;
		}

		private static void Play(Transform target)
		{
			Play(target ? target.gameObject : null);
		}

		private static void PlayLoop(GameObject target, string clip)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				playback.WrapMode = PlaybackWrapMode.Loop;
				playback.Play(clip);
				return;
			}
			Debug.LogError($"LevelComplete cannot loop '{clip}': {PathOf(target)} has no AnimationPlayback.", target);
		}

		private static void PlayLoop(Transform target, string clip)
		{
			PlayLoop(target ? target.gameObject : null, clip);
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
