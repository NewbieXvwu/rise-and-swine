using System;
using RiseAndSwine.Core;
using RiseAndSwine.SpineBake;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	public class KingsFavoriteBubble : MonoBehaviour
	{
		private void Awake()
		{
			if (anim != null)
			{
				anim.gameObject.SetActive(false);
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
			if (partContainer.childCount > 0)
			{
				for (int i = 0; i < partContainer.childCount; i++)
				{
					Destroy(partContainer.GetChild(i).gameObject);
				}
			}
			GameObject partIcon = Instantiate<GameObject>(Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite.m_constructionIconSprite.gameObject);
			partIcon.transform.parent = partContainer;
			partIcon.transform.localPosition = Vector3.back * 0.5f;
			GameObject tierBackground = Instantiate<GameObject>(partTierBackgrounds[(int)Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite.m_partTier]);
			tierBackground.transform.parent = partContainer;
			tierBackground.transform.localScale = Vector3.one * 0.5f;
			tierBackground.transform.localPosition = Vector3.zero;
			if (anim != null)
			{
				anim.gameObject.SetActive(true);
				anim.State.SetAnimation(0, "Intro1", false);
			}
		}

		public void OpenDialog()
		{
			if (dialog == null)
			{
				dialog = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_kingsFavoriteDialog).GetComponent<KingsFavoriteDialog>();
				dialog.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 5f;
			}
			dialog.Open();
		}

		[SerializeField]
		private Transform partContainer;

		[SerializeField]
		private GameObject[] partTierBackgrounds;

		[SerializeField]
		private SpineCompactPlayback anim;

		private KingsFavoriteDialog dialog;
	}
}
