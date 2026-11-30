using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ConfirmationPopup : MonoBehaviour
{
	public event Action PopupClosed;

	public void DismissDialog()
	{
		gameObject.SetActive(false);
		if (PopupClosed != null)
		{
			PopupClosed();
		}
	}

	public void ExitGame()
	{
		Application.Quit();
	}
}
