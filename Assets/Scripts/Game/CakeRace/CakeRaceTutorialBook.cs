using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>The cake race tutorial book.</summary>
	public class CakeRaceTutorialBook : TutorialBook
	{
		protected override void Awake()
		{
			if (CakeRaceMenu.WeeklyTrackIdentifiers == null)
			{
				return;
			}
			List<GameObject> pages = new List<GameObject>();
			for (int i = 0; i < CakeRaceMenu.WeeklyTrackIdentifiers.Length; i++)
			{
				CakeRaceInfo? cakeRaceInfo;
				if (WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(CakeRaceMenu.WeeklyTrackIdentifiers[i], out cakeRaceInfo))
				{
					if (cakeRaceInfo.Value.TutorialBookPrefab != null)
					{
						GameObject bookPrefab = cakeRaceInfo.Value.TutorialBookPrefab;
						GameObject nextPage = m_pages[m_pages.IndexOf(bookPrefab) + 1];
						if (!pages.Contains(bookPrefab) && !pages.Contains(nextPage))
						{
							pages.Add(bookPrefab);
							pages.Add(nextPage);
						}
						if (CakeRaceMenu.WinCount <= i)
						{
							m_lastOpenedPage = ((pages.IndexOf(bookPrefab) <= m_lastOpenedPage) ? m_lastOpenedPage : pages.IndexOf(bookPrefab));
						}
						if (CakeRaceMode.CurrentCakeRaceInfo.UniqueIdentifier == CakeRaceMenu.WeeklyTrackIdentifiers[i])
						{
							m_currentPage = pages.IndexOf(bookPrefab);
						}
					}
				}
			}
			if (pages.Count >= 2)
			{
				m_pages = pages;
			}
			else
			{
				m_lastOpenedPage = m_pages.Count;
			}
			m_initialized = true;
			Initialize();
		}

		private void OnEnable()
		{
			if (!m_initialized)
			{
				gameObject.SetActive(false);
			}
		}

		public override void TurnPageLeft()
		{
			base.TurnPageLeft();
		}

		public override void TurnPageRight()
		{
			base.TurnPageRight();
		}

		private bool m_initialized;
	}
}
