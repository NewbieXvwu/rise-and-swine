using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class GoalChallenge : WPFMonoBehaviour
	{
		public Challenge.IconPlacement Icon
		{
			get
			{
				return m_icon;
			}
		}

		public GameObject TutorialPage
		{
			get
			{
				return m_tutorialPage;
			}
		}

		[SerializeField]
		private Challenge.IconPlacement m_icon;

		[SerializeField]
		private GameObject m_tutorialPage;
	}
}
