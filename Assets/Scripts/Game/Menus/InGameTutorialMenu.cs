using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class InGameTutorialMenu : WPFMonoBehaviour
	{
		private void OnEnable()
		{
			if (WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode)
			{
				m_tutorialBook = Instantiate<GameObject>(m_cakeRaceTutorialBookPrefab);
			}
			else
			{
				m_tutorialBook = Instantiate<GameObject>(m_tutorialBookPrefab);
			}
			m_tutorialBook.transform.parent = transform;
		}

		private void OnDisable()
		{
			Destroy(m_tutorialBook);
			if (WPFMonoBehaviour.levelManager.ShowPowerupTutorial)
			{
				WPFMonoBehaviour.levelManager.ShowPowerupTutorial = false;
				GameProgress.SetBool(ProgressKeys.PowerupTutorialShown, true, GameProgress.Location.Local);
			}
			Resources.UnloadUnusedAssets();
		}

		[SerializeField]
		private GameObject m_tutorialBookPrefab;

		[SerializeField]
		private GameObject m_cakeRaceTutorialBookPrefab;

		private GameObject m_tutorialBook;
	}
}
