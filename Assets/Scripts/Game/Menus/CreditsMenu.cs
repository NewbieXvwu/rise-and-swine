using UnityEngine;

public class CreditsMenu : MonoBehaviour
{
	public void CloseCredits()
	{
		GameObject.Find("MainMenuLogic").GetComponent<MainMenu>().CloseCredits();
	}
}
