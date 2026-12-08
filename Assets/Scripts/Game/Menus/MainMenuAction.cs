using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>
	/// Opens a menu or a link from the main menu.
	/// </summary>
	public sealed class MainMenuAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes and prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			OpenLevelMenu = 1,
			OpenCakeRaceMenu = 2,
			OpenShop = 3,
			OpenCredits = 4,
			OpenGameCenter = 5,
			OpenToons = 6,
			OpenConfirmationPopup = 7,
			LaunchFacebook = 8,
			LaunchTwitter = 9,
			LaunchYoutubeFilm = 10,
			SetFullscreen = 11,
		}

		[SerializeField]
		private MainMenu m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		// Which method a press calls; tests find the main menu's buttons by it.
		public Kind CurrentKind => m_kind;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.OpenLevelMenu:
					m_target.OpenLevelMenu();
					break;
				case Kind.OpenCakeRaceMenu:
					m_target.OpenCakeRaceMenu();
					break;
				case Kind.OpenShop:
					m_target.OpenShop();
					break;
				case Kind.OpenCredits:
					m_target.OpenCredits();
					break;
				case Kind.OpenGameCenter:
					m_target.OpenGameCenter();
					break;
				case Kind.OpenToons:
					m_target.OpenToons();
					break;
				case Kind.OpenConfirmationPopup:
					m_target.OpenConfirmationPopup();
					break;
				case Kind.LaunchFacebook:
					m_target.LaunchFacebook();
					break;
				case Kind.LaunchTwitter:
					m_target.LaunchTwitter();
					break;
				case Kind.LaunchYoutubeFilm:
					m_target.LaunchYoutubeFilm();
					break;
				case Kind.SetFullscreen:
					m_target.SetFullscreen();
					break;
				default:
					Debug.LogError(nameof(MainMenuAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
