using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Goes back to the main menu from the episode selection, or turns it between the episodes and the sandboxes.</summary>
	public sealed class CompactEpisodeSelectorAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			GoToMainMenu = 1,
			ReleaseRotation = 2,
		}

		[SerializeField]
		private CompactEpisodeSelector m_target;

		[SerializeField]
		private Kind m_kind;

		[SerializeField]
		private bool m_toggleRotation;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.GoToMainMenu:
					m_target.GoToMainMenu();
					break;
				case Kind.ReleaseRotation:
					m_target.ReleaseRotation(m_toggleRotation);
					break;
				default:
					Debug.LogError(nameof(CompactEpisodeSelectorAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
