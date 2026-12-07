using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class PreviewMenu : WPFMonoBehaviour
	{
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
			int objectiveIndex = int.Parse(slot) - 2;
			if (objectiveIndex >= 0 && objectiveIndex <= 1)
			{
				WPFMonoBehaviour.levelManager.LevelCompleteTutorialBookPagePrefab = m_challenges[objectiveIndex].m_tutorialBookPage;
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
			if (WPFMonoBehaviour.levelManager.IsSandbox || WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode)
			{
				GameObject objectivePanel = transform.Find("ObjectivePanel").gameObject;
				objectivePanel.SetActive(false);
				UpdateChallenges();
			}
		}

		private void Start()
		{
			GameObject objectivePanel = transform.Find("ObjectivePanel").gameObject;
			if (WPFMonoBehaviour.levelManager.IsSandbox)
			{
				objectivePanel.SetActive(false);
				return;
			}
			m_objectiveOne = objectivePanel.transform.Find("ObjectiveSlot1").GetComponent<ObjectiveSlot>();
			m_objectiveTwo = objectivePanel.transform.Find("ObjectiveSlot2").GetComponent<ObjectiveSlot>();
			m_objectiveThree = objectivePanel.transform.Find("ObjectiveSlot3").GetComponent<ObjectiveSlot>();
			if (m_challenges.Count >= 2)
			{
				bool firstChallengeCompleted = GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[0].ChallengeNumber);
				bool secondChallengeCompleted = GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[1].ChallengeNumber);
				if (!firstChallengeCompleted && secondChallengeCompleted)
				{
					Challenge firstChallenge = m_challenges[0];
					m_challenges[0] = m_challenges[1];
					m_challenges[1] = firstChallenge;
				}
			}
			if (m_challenges == null || m_challenges.Count == 0)
			{
				return;
			}
			string currentSceneName = Singleton<GameManager>.Instance.CurrentSceneName;
			bool firstSnoutCollected = GameProgress.HasCollectedSnoutCoins(currentSceneName, 0);
			bool secondSnoutCollected = GameProgress.HasCollectedSnoutCoins(currentSceneName, m_challenges[0].ChallengeNumber);
			bool thirdSnoutCollected = GameProgress.HasCollectedSnoutCoins(currentSceneName, m_challenges[1].ChallengeNumber);
			m_objectiveOne.ShowSnoutReward(!firstSnoutCollected, 1, false);
			m_objectiveTwo.ShowSnoutReward(!secondSnoutCollected, 1, false);
			m_objectiveThree.ShowSnoutReward(!thirdSnoutCollected, 1, false);
			bool levelCompleted = GameProgress.IsLevelCompleted(Singleton<GameManager>.Instance.CurrentSceneName);
			if (levelCompleted)
			{
				m_objectiveOne.SetSucceededImmediate();
			}
			m_objectiveOne.SetChallenge(m_goal);
			if (m_challenges.Count >= 1)
			{
				m_objectiveTwo.SetChallenge(m_challenges[0]);
				bool firstObjectiveCompleted = GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[0].ChallengeNumber);
				if (firstObjectiveCompleted)
				{
					m_objectiveTwo.SetSucceededImmediate();
				}
			}
			if (m_challenges.Count >= 2)
			{
				m_objectiveThree.SetChallenge(m_challenges[1]);
				bool secondObjectiveCompleted = GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[1].ChallengeNumber);
				if (secondObjectiveCompleted)
				{
					m_objectiveThree.SetSucceededImmediate();
				}
			}
		}

		public void UpdateChallenges()
		{
			if (WPFMonoBehaviour.levelManager.IsSandbox || WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode)
			{
				return;
			}
			GameObject objectivePanel = transform.Find("ObjectivePanel").gameObject;
			m_challenges = WPFMonoBehaviour.levelManager.Challenges;
			m_objectiveTwo = objectivePanel.transform.Find("ObjectiveSlot2").GetComponent<ObjectiveSlot>();
			m_objectiveThree = objectivePanel.transform.Find("ObjectiveSlot3").GetComponent<ObjectiveSlot>();
			if (m_challenges.Count >= 1)
			{
				m_objectiveTwo.SetChallenge(m_challenges[0]);
			}
			if (m_challenges.Count >= 2)
			{
				m_objectiveThree.SetChallenge(m_challenges[1]);
			}
		}

		private GoalChallenge m_goal;

		private List<Challenge> m_challenges = new List<Challenge>();

		private ObjectiveSlot m_objectiveOne;

		private ObjectiveSlot m_objectiveTwo;

		private ObjectiveSlot m_objectiveThree;
	}
}
