using System;
using RiseAndSwine.Core;
using RiseAndSwine.SpineBake;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.CakeRace
{
	public class KingsFavoriteBubble : MonoBehaviour
	{
		// The dialog sits this far in front of the HUD camera.
		private const float DialogDepth = 5f;

		private void Awake()
		{
			if (m_spinePlayback != null)
			{
				m_spinePlayback.gameObject.SetActive(false);
			}
		}

		private void Start()
		{
			CakeRaceKingsFavorite favorite = Singleton<CakeRaceKingsFavorite>.Instance;
			favorite.OnPartAcquired += new Action(ShowCurrentFavoritePart);
			ShowCurrentFavoritePart();
		}

		private void OnDestroy()
		{
			if (Singleton<CakeRaceKingsFavorite>.IsInstantiated())
			{
				CakeRaceKingsFavorite favorite = Singleton<CakeRaceKingsFavorite>.Instance;
				favorite.OnPartAcquired -= new Action(ShowCurrentFavoritePart);
			}
		}

		private void ShowCurrentFavoritePart()
		{
			if (Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite == null)
			{
				return;
			}
			if (m_partContainer.childCount > 0)
			{
				for (int i = 0; i < m_partContainer.childCount; i++)
				{
					Destroy(m_partContainer.GetChild(i).gameObject);
				}
			}
			GameObject partIcon = Instantiate<GameObject>(Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite.m_constructionIconSprite.gameObject);
			partIcon.transform.parent = m_partContainer;
			partIcon.transform.localPosition = Vector3.back * 0.5f;
			GameObject tierBackground = Instantiate<GameObject>(m_partTierBackgrounds[(int)Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite.m_partTier]);
			tierBackground.transform.parent = m_partContainer;
			tierBackground.transform.localScale = Vector3.one * 0.5f;
			tierBackground.transform.localPosition = Vector3.zero;
			if (m_spinePlayback != null)
			{
				m_spinePlayback.gameObject.SetActive(true);
				m_spinePlayback.State.SetAnimation(0, "Intro1", false);
			}
		}

		public void OpenDialog()
		{
			if (m_dialog == null)
			{
				m_dialog = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_kingsFavoriteDialog).GetComponent<KingsFavoriteDialog>();
				m_dialog.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * DialogDepth;
			}
			m_dialog.Open();
		}

		[FormerlySerializedAs("partContainer")]
		[SerializeField]
		private Transform m_partContainer;

		[FormerlySerializedAs("partTierBackgrounds")]
		[SerializeField]
		private GameObject[] m_partTierBackgrounds;

		[FormerlySerializedAs("anim")]
		[SerializeField]
		private SpineCompactPlayback m_spinePlayback;

		private KingsFavoriteDialog m_dialog;
	}
}
