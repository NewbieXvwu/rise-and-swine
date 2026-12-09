using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.CakeRace
{
	public class CakeRacePersonalBestDialog : WPFMonoBehaviour
	{
		private void Start()
		{
			if (!(WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode))
			{
				gameObject.SetActive(false);
			}
		}

		private void OnEnable()
		{
			if (!(WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode))
			{
				return;
			}
			SetScore((WPFMonoBehaviour.levelManager.CurrentGameMode as CakeRaceMode).PersonalBest());
		}

		private void SetScore(CakeRaceReplay replay)
		{
			if (replay == null)
			{
				for (int i = 0; i < m_cakes.Length; i++)
				{
					m_cakes[i].SetActive(false);
				}
				m_score.text = "-";
				m_kingsFavorite.SetActive(false);
			}
			else
			{
				for (int j = 0; j < m_cakes.Length; j++)
				{
					m_cakes[j].SetActive(replay.CakesCollected > j);
				}
				m_score.text = string.Format("{0:N0}", CakeRaceReplay.TotalScore(replay));
				m_kingsFavorite.SetActive(replay.HasKingsFavoritePart);
			}
		}

		private void OnUIEvent(UIEvent data)
		{
			if (!(WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode))
			{
				return;
			}
			switch (data.type)
			{
				case UIEvent.Type.Building:
				case UIEvent.Type.Play:
				case UIEvent.Type.Pause:
					gameObject.SetActive(false);
					break;
				case UIEvent.Type.Preview:
					SetScore((WPFMonoBehaviour.levelManager.CurrentGameMode as CakeRaceMode).PersonalBest());
					gameObject.SetActive(true);
					break;
			}
		}

		[FormerlySerializedAs("cakes")]
		[SerializeField]
		private GameObject[] m_cakes;

		[FormerlySerializedAs("score")]
		[SerializeField]
		private TextMeshPro m_score;

		[FormerlySerializedAs("kingsFavorite")]
		[SerializeField]
		private GameObject m_kingsFavorite;
	}
}
