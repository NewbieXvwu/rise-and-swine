using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Opens the level selection of an episode button's episode.</summary>
	public sealed class EpisodeButtonAction : PressAction
	{
		[SerializeField]
		private EpisodeButton m_target;

		// The level selection scene the button opens.
		[SerializeField]
		private string m_levelSelectionPage;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.GoToLevelSelection(m_levelSelectionPage);
		}
	}
}
