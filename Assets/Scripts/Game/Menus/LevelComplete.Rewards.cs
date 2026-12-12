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
	public partial class LevelComplete
	{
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
					m_unlockedPart = partCount.Id;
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
	}
}
