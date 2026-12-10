using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class TutorialBook : WPFMonoBehaviour
	{
		// The powerup tutorial pages: the book records pages up to this index as
		// opened, then opens at the first powerup spread.
		private const int PowerupTutorialLastPage = 119;

		private const int PowerupTutorialFirstPage = 110;

		// The left page sits this far left of the right page.
		private const float LeftPageOffsetX = 4.4f;

		// Sorting order added to the cover and to a turning page so they draw over
		// the pages lying flat.
		private const int TurningSortingOffset = 100;

		// Where the first page appears on the cover as the book opens, relative to
		// the left pages.
		private const float OpeningPageOffsetX = 0.43f;

		private const float OpeningPageOffsetY = 0.045f;

		// A page's content is mirrored on its back and shifted by this much to stay
		// inside the page.
		private const float MirroredContentOffsetX = 0.53f;

		// Hinge and page pivot angles, in degrees: the cover is open past three
		// quarters of a turn, a page swaps its face at a quarter turn and has landed
		// at a half turn.
		private const float CoverOpenedAngle = 270f;

		private const float QuarterTurnDegrees = 90f;

		private const float HalfTurnDegrees = 180f;

		public GameObject GetPage(int pageNumber)
		{
			int pageIndex = pageNumber - 1;
			if (pageIndex >= 0 && pageIndex < m_pages.Count)
			{
				return m_pages[pageIndex];
			}
			return null;
		}

		protected virtual void Awake()
		{
			bool showPowerupTutorial = WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.ShowPowerupTutorial;
			if (!showPowerupTutorial && WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.LevelCompleteTutorialBookPagePrefab != null)
			{
				m_currentPage = m_pages.IndexOf(WPFMonoBehaviour.levelManager.LevelCompleteTutorialBookPagePrefab);
				if (m_currentPage == -1)
				{
					m_currentPage = 0;
				}
				WPFMonoBehaviour.levelManager.LevelCompleteTutorialBookPagePrefab = null;
				if (m_currentPage > m_pages.Count - 1)
				{
					m_currentPage = m_pages.Count - 1;
				}
				if (m_currentPage % 2 != 0)
				{
					m_currentPage--;
				}
			}
			else if (!showPowerupTutorial && WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.TutorialBookPage != null)
			{
				m_currentPage = m_pages.IndexOf(WPFMonoBehaviour.levelManager.TutorialBookPage);
				if (m_currentPage == -1)
				{
					m_currentPage = 0;
				}
				if (m_currentPage > m_pages.Count - 1)
				{
					m_currentPage = m_pages.Count - 1;
				}
				if (m_currentPage % 2 != 0)
				{
					m_currentPage--;
				}
			}
			else if (showPowerupTutorial)
			{
				m_currentPage = PowerupTutorialLastPage;
			}
			m_lastOpenedPage = GameProgress.GetTutorialBookLastOpenedPage();
			if (m_currentPage > m_lastOpenedPage)
			{
				m_lastOpenedPage = m_currentPage;
				GameProgress.SetTutorialBookLastOpenedPage(m_lastOpenedPage);
			}
			m_firstOpenedPage = GameProgress.GetTutorialBookFirstOpenedPage();
			if (m_currentPage < m_firstOpenedPage)
			{
				m_firstOpenedPage = m_currentPage;
				GameProgress.SetTutorialBookFirstOpenedPage(m_firstOpenedPage);
			}
			if (showPowerupTutorial)
			{
				m_currentPage = PowerupTutorialFirstPage;
			}
			Initialize();
		}

		protected void Initialize()
		{
			m_hinge = transform.Find("Hinge").gameObject;
			m_leftPages = m_hinge.transform.Find("LeftPages").gameObject;
			m_cover = m_hinge.transform.Find("Cover").gameObject;
			m_pagePivot = transform.Find("PagePivot").gameObject;
			m_flippingPage = m_pagePivot.transform.Find("Page").gameObject;
			m_flippingPagePosition = m_flippingPage.transform.localPosition;
			m_rightPagePosition = m_flippingPage.transform.localPosition;
			m_leftPagePosition = m_rightPagePosition;
			m_leftPagePosition.x = m_leftPagePosition.x + -LeftPageOffsetX;
			m_cover.GetComponent<Renderer>().sortingOrder += TurningSortingOffset;
			SetRightPage(m_pages[m_currentPage + 1]);
			m_leftPages.GetComponent<Renderer>().enabled = false;
			m_opening = true;
			m_pageState = 0;
			m_buttonsPanel = transform.Find("Buttons").gameObject;
			m_nextPageButton = m_buttonsPanel.transform.Find("NextPageButton").gameObject;
			m_previousPageButton = m_buttonsPanel.transform.Find("PreviousPageButton").gameObject;
			m_buttonsPanel.SetActive(false);
		}

		private void Update()
		{
			if (m_currentPage == m_pages.Count - 2)
			{
				m_nextPageButton.SetActive(false);
			}
			if (m_opening)
			{
				if (m_pageState == 0 && m_hinge.transform.rotation.eulerAngles.y > CoverOpenedAngle)
				{
					m_leftPages.GetComponent<Renderer>().enabled = true;
					m_cover.GetComponent<Renderer>().enabled = false;
					m_flippingPage = Instantiate<GameObject>(m_pages[m_currentPage]);
					m_flippingPage.transform.parent = m_hinge.transform;
					m_flippingPage.transform.localPosition = m_leftPages.transform.localPosition + new Vector3(OpeningPageOffsetX, -OpeningPageOffsetY, 0f);
					m_flippingPage.transform.localRotation = Quaternion.AngleAxis(HalfTurnDegrees, Vector3.up);
					GameObject content = m_flippingPage.transform.Find("Content").gameObject;
					Vector3 contentScale = content.transform.localScale;
					contentScale.x *= -1f;
					content.transform.localScale = contentScale;
					content.transform.localPosition += new Vector3(-MirroredContentOffsetX, 0f, 0f);
					SetPageRenderOrder(m_flippingPage, TurningSortingOffset);
					m_cover.GetComponent<Renderer>().sortingOrder -= TurningSortingOffset;
					m_pageState = 1;
				}
				if (m_pageState == 1 && m_hinge.transform.rotation.eulerAngles.y == 0f)
				{
					Destroy(m_flippingPage);
					SetLeftPage(m_pages[m_currentPage]);
					m_opening = false;
					m_buttonsPanel.SetActive(true);
					if (m_currentPage >= m_lastOpenedPage - 1)
					{
						m_nextPageButton.SetActive(false);
					}
					if (m_currentPage < m_firstOpenedPage + 2)
					{
						m_previousPageButton.SetActive(false);
					}
				}
			}
			if (m_turningPageRight)
			{
				if (m_pageState == 0 && m_pagePivot.transform.rotation.eulerAngles.y > QuarterTurnDegrees)
				{
					Destroy(m_flippingPage);
					m_flippingPage = Instantiate<GameObject>(m_pages[m_currentPage]);
					SetPageRenderOrder(m_flippingPage, TurningSortingOffset);
					m_flippingPage.transform.parent = m_pagePivot.transform;
					m_flippingPage.transform.localPosition = m_flippingPagePosition;
					m_flippingPage.transform.localRotation = Quaternion.identity;
					GameObject content = m_flippingPage.transform.Find("Content").gameObject;
					Vector3 contentScale = content.transform.localScale;
					contentScale.x *= -1f;
					content.transform.localScale = contentScale;
					content.transform.localPosition += new Vector3(-MirroredContentOffsetX, 0f, 0f);
					m_pageState = 1;
				}
				if (m_pageState == 1 && m_pagePivot.transform.rotation.eulerAngles.y >= HalfTurnDegrees)
				{
					SetLeftPage(m_pages[m_currentPage]);
					Destroy(m_flippingPage);
					m_turningPageRight = false;
					m_previousPageButton.SetActive(true);
					if (m_currentPage >= m_lastOpenedPage - 1)
					{
						m_nextPageButton.SetActive(false);
					}
				}
			}
			if (m_turningPageLeft)
			{
				if (m_pageState == 0 && m_pagePivot.transform.rotation.eulerAngles.y < QuarterTurnDegrees)
				{
					Destroy(m_flippingPage);
					m_flippingPage = Instantiate<GameObject>(m_pages[m_currentPage + 1]);
					SetPageRenderOrder(m_flippingPage, TurningSortingOffset);
					m_flippingPage.transform.parent = m_pagePivot.transform;
					m_flippingPage.transform.localPosition = m_flippingPagePosition;
					m_flippingPage.transform.localRotation = Quaternion.identity;
					m_pageState = 1;
				}
				if (m_pageState == 1 && m_pagePivot.transform.rotation.eulerAngles.y <= 0f)
				{
					SetRightPage(m_pages[m_currentPage + 1]);
					Destroy(m_flippingPage);
					m_turningPageLeft = false;
					m_nextPageButton.SetActive(true);
					if (m_currentPage < m_firstOpenedPage + 2)
					{
						m_previousPageButton.SetActive(false);
					}
				}
			}
		}

		public virtual void TurnPageLeft()
		{
			if (m_opening || m_turningPageRight || m_turningPageLeft)
			{
				return;
			}
			if (m_currentPage >= m_firstOpenedPage + 2)
			{
				if (m_flippingPage)
				{
					Destroy(m_flippingPage);
				}
				m_flippingPage = Instantiate<GameObject>(m_pages[m_currentPage]);
				SetPageRenderOrder(m_flippingPage, TurningSortingOffset);
				m_flippingPage.transform.parent = m_pagePivot.transform;
				m_flippingPage.transform.localPosition = m_flippingPagePosition;
				m_flippingPage.transform.localRotation = Quaternion.identity;
				GameObject content = m_flippingPage.transform.Find("Content").gameObject;
				Vector3 contentScale = content.transform.localScale;
				contentScale.x *= -1f;
				content.transform.localScale = contentScale;
				content.transform.localPosition += new Vector3(-MirroredContentOffsetX, 0f, 0f);
				if (!Play(m_pagePivot, "PageTurnLeft"))
				{
					return;
				}
				Sample(m_pagePivot);
				m_turningPageLeft = true;
				m_pageState = 0;
				m_currentPage -= 2;
				SetLeftPage(m_pages[m_currentPage]);
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.tutorialFlip);
			}
			// No Resources.UnloadUnusedAssets() per page turn: it stalls the main
			// thread right during the page animation. InGameTutorialMenu unloads once
			// when the book closes.
		}

		public virtual void TurnPageRight()
		{
			if (m_opening || m_turningPageRight || m_turningPageLeft)
			{
				return;
			}
			if (m_currentPage < m_lastOpenedPage - 1)
			{
				if (m_flippingPage)
				{
					Destroy(m_flippingPage);
				}
				m_flippingPage = Instantiate<GameObject>(m_pages[m_currentPage + 1]);
				m_flippingPage.transform.parent = m_pagePivot.transform;
				m_flippingPage.transform.localPosition = m_flippingPagePosition;
				m_flippingPage.transform.localRotation = Quaternion.identity;
				SetPageRenderOrder(m_flippingPage, TurningSortingOffset);
				if (!Play(m_pagePivot))
				{
					return;
				}
				Sample(m_pagePivot);
				m_turningPageRight = true;
				m_pageState = 0;
				m_currentPage += 2;
				SetRightPage(m_pages[m_currentPage + 1]);
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.tutorialFlip);
			}
			// No Resources.UnloadUnusedAssets() per page turn: it stalls the main
			// thread right during the page animation. InGameTutorialMenu unloads once
			// when the book closes.
		}

		private void SetLeftPage(GameObject obj)
		{
			if (m_leftPage)
			{
				Destroy(m_leftPage);
			}
			m_leftPage = Instantiate<GameObject>(m_pages[m_currentPage]);
			m_leftPage.transform.parent = transform;
			m_leftPage.transform.localPosition = m_leftPagePosition;
			m_leftPage.GetComponent<Renderer>().enabled = false;
		}

		private void SetRightPage(GameObject obj)
		{
			if (m_rightPage)
			{
				Destroy(m_rightPage);
			}
			m_rightPage = Instantiate<GameObject>(m_pages[m_currentPage + 1]);
			m_rightPage.transform.parent = transform;
			m_rightPage.transform.localPosition = m_rightPagePosition;
			m_rightPage.GetComponent<Renderer>().enabled = false;
		}

		private void SetPageRenderOrder(GameObject obj, int sortingOrder)
		{
			if (obj.GetComponent<Renderer>())
			{
				obj.GetComponent<Renderer>().sortingOrder += sortingOrder;
			}
			for (int childIndex = 0; childIndex < obj.transform.childCount; childIndex++)
			{
				SetRenderQueueRecursively(obj.transform.GetChild(childIndex).gameObject, sortingOrder + 1);
			}
		}

		private void SetRenderQueueRecursively(GameObject obj, int sortingOrder)
		{
			if (obj.GetComponent<Renderer>())
			{
				obj.GetComponent<Renderer>().sortingOrder += sortingOrder;
			}
			for (int childIndex = 0; childIndex < obj.transform.childCount; childIndex++)
			{
				SetRenderQueueRecursively(obj.transform.GetChild(childIndex).gameObject, sortingOrder + 1);
			}
		}

		public List<GameObject> m_pages;

		protected int m_currentPage;

		private GameObject m_pagePivot;

		private Vector3 m_rightPagePosition;

		private Vector3 m_leftPagePosition;

		private GameObject m_leftPage;

		private GameObject m_rightPage;

		private GameObject m_flippingPage;

		private Vector3 m_flippingPagePosition;

		private bool m_opening;

		private bool m_turningPageRight;

		private bool m_turningPageLeft;

		private GameObject m_leftPages;

		private GameObject m_cover;

		private GameObject m_hinge;

		private int m_pageState;

		private GameObject m_buttonsPanel;

		private GameObject m_nextPageButton;

		private GameObject m_previousPageButton;

		protected int m_lastOpenedPage;

		protected int m_firstOpenedPage;

		private static bool Play(GameObject target, string clip)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				return playback.Play(clip);
			}
			Debug.LogError($"TutorialBook cannot play '{clip}': {PathOf(target)} has no AnimationPlayback.", target);
			return false;
		}

		private static bool Play(GameObject target)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				return playback.Play();
			}
			Debug.LogError($"TutorialBook cannot play its default clip: {PathOf(target)} has no AnimationPlayback.", target);
			return false;
		}

		private static void Sample(GameObject target)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				playback.Sample();
				return;
			}
			Debug.LogError($"TutorialBook cannot sample: {PathOf(target)} has no AnimationPlayback.", target);
		}

		private static string PathOf(GameObject target)
		{
			if (!target)
			{
				return "<missing>";
			}
			string path = target.name;
			for (Transform parent = target.transform.parent; parent; parent = parent.parent)
			{
				path = parent.name + "/" + path;
			}
			return path;
		}

	}
}
