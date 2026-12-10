using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>The icon and tutorial page of a level's goal, shown next to its challenges.</summary>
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
