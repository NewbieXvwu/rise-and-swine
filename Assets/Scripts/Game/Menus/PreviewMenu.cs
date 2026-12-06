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
			int num = int.Parse(slot) - 2;
			if (num >= 0 && num <= 1)
			{
				WPFMonoBehaviour.levelManager.m_levelCompleteTutorialBookPagePrefab = m_challenges[num].m_tutorialBookPage;
				EventManager.Send(new UIEvent(UIEvent.Type.OpenTutorial));
			}
			else
			{
				WPFMonoBehaviour.levelManager.m_levelCompleteTutorialBookPagePrefab = m_goal.TutorialPage;
				EventManager.Send(new UIEvent(UIEvent.Type.OpenTutorial));
			}
		}

		private void OnEnable()
		{
			if (WPFMonoBehaviour.levelManager.m_sandbox || WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode)
			{
				GameObject gameObject = transform.Find("ObjectivePanel").gameObject;
				gameObject.SetActive(false);
				UpdateChallenges();
			}
		}

		private void Start()
		{
			GameObject gameObject = transform.Find("ObjectivePanel").gameObject;
			if (WPFMonoBehaviour.levelManager.m_sandbox)
			{
				gameObject.SetActive(false);
				return;
			}
			m_objectiveOne = gameObject.transform.Find("ObjectiveSlot1").GetComponent<ObjectiveSlot>();
			m_objectiveTwo = gameObject.transform.Find("ObjectiveSlot2").GetComponent<ObjectiveSlot>();
			m_objectiveThree = gameObject.transform.Find("ObjectiveSlot3").GetComponent<ObjectiveSlot>();
			if (m_challenges.Count >= 2)
			{
				bool flag = GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[0].ChallengeNumber);
				bool flag2 = GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[1].ChallengeNumber);
				if (!flag && flag2)
				{
					Challenge value = m_challenges[0];
					m_challenges[0] = m_challenges[1];
					m_challenges[1] = value;
				}
			}
			if (m_challenges == null || m_challenges.Count == 0)
			{
				return;
			}
			string currentSceneName = Singleton<GameManager>.Instance.CurrentSceneName;
			bool flag3 = GameProgress.HasCollectedSnoutCoins(currentSceneName, 0);
			bool flag4 = GameProgress.HasCollectedSnoutCoins(currentSceneName, m_challenges[0].ChallengeNumber);
			bool flag5 = GameProgress.HasCollectedSnoutCoins(currentSceneName, m_challenges[1].ChallengeNumber);
			m_objectiveOne.ShowSnoutReward(!flag3, 1, false);
			m_objectiveTwo.ShowSnoutReward(!flag4, 1, false);
			m_objectiveThree.ShowSnoutReward(!flag5, 1, false);
			bool flag6 = GameProgress.IsLevelCompleted(Singleton<GameManager>.Instance.CurrentSceneName);
			if (flag6)
			{
				m_objectiveOne.SetSucceededImmediate();
			}
			m_objectiveOne.SetChallenge(m_goal);
			if (m_challenges.Count >= 1)
			{
				m_objectiveTwo.SetChallenge(m_challenges[0]);
				bool flag7 = GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[0].ChallengeNumber);
				if (flag7)
				{
					m_objectiveTwo.SetSucceededImmediate();
				}
			}
			if (m_challenges.Count >= 2)
			{
				m_objectiveThree.SetChallenge(m_challenges[1]);
				bool flag8 = GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[1].ChallengeNumber);
				if (flag8)
				{
					m_objectiveThree.SetSucceededImmediate();
				}
			}
		}

		public void UpdateChallenges()
		{
			if (WPFMonoBehaviour.levelManager.m_sandbox || WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode)
			{
				return;
			}
			GameObject gameObject = transform.Find("ObjectivePanel").gameObject;
			m_challenges = WPFMonoBehaviour.levelManager.Challenges;
			m_objectiveTwo = gameObject.transform.Find("ObjectiveSlot2").GetComponent<ObjectiveSlot>();
			m_objectiveThree = gameObject.transform.Find("ObjectiveSlot3").GetComponent<ObjectiveSlot>();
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
