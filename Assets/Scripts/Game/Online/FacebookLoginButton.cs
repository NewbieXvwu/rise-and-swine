using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class FacebookLoginButton : MonoBehaviour
	{
		private void Awake()
		{
			SetButtons(true);
		}

		private void SetButtons(bool showLogin)
		{
			loginButton.SetActive(showLogin);
			bubble.SetActive(showLogin);
			logoutButton.SetActive(!showLogin);
		}

		public void ButtonPressed()
		{
		}

		[SerializeField]
		private GameObject loginButton;

		[SerializeField]
		private GameObject bubble;

		[SerializeField]
		private GameObject logoutButton;

		[SerializeField]
		private GameObject hideOnOpen;

		private TextDialog disconnectDialog;
	}
}
