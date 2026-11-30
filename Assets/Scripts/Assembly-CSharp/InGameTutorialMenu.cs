using UnityEngine;

public class InGameTutorialMenu : WPFMonoBehaviour
{
	private void OnEnable()
	{
		if (WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode)
		{
			m_tutorialBook = UnityEngine.Object.Instantiate<GameObject>(m_cakeRaceTutorialBookPrefab);
		}
		else
		{
			m_tutorialBook = UnityEngine.Object.Instantiate<GameObject>(m_tutorialBookPrefab);
		}
		m_tutorialBook.transform.parent = base.transform;
	}

	private void OnDisable()
	{
		UnityEngine.Object.Destroy(m_tutorialBook);
		if (WPFMonoBehaviour.levelManager.m_showPowerupTutorial)
		{
			WPFMonoBehaviour.levelManager.m_showPowerupTutorial = false;
			GameProgress.SetBool("PowerupTutorialShown", true, GameProgress.Location.Local);
		}
		Resources.UnloadUnusedAssets();
	}

	public GameObject m_tutorialBookPrefab;

	[SerializeField]
	private GameObject m_cakeRaceTutorialBookPrefab;

	private GameObject m_tutorialBook;
}
