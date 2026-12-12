using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class PageSelector : MonoBehaviour
	{
		// Fraction of the remaining distance the page covers per second.
		private const float PageSettleSpeed = 4f;

		// Drag distance, in world units, that hides the navigation buttons.
		private const float ScrollButtonHideDistance = 0.2f;

		// A swipe shorter than this fraction of the screen width is a drag, not a
		// page turn.
		private const int SwipeWidthDivisor = 16;

		// Edge margin used when the regular gap between elements would be too small.
		private const float CompactEdgeMargin = 2.5f;

		// The page dots sit this far below the camera centre (orthographic size / value).
		private const float PageDotsHeightDivisor = 1.25f;

		// Horizontal distance between two page dots, and their depth in front of
		// the page.
		private const float PageDotSpacing = 1.2f;

		private const float PageDotDepth = -95f;

		// The area that counts as interactive, as fractions of the screen height.
		private const float InteractiveAreaBottomFraction = 0.1f;

		private const float InteractiveAreaTopFraction = 0.8f;

		// Defaults for the serialized layout fields below.
		private const float DefaultGap = 6f;

		private const float DefaultEdgeMargin = 0.65f;

		public bool LockScrolling { get; set; }

		public int CurrentPage
		{
			get
			{
				return Mathf.Clamp(Mathf.RoundToInt(m_scrollPivot.transform.localPosition.x / -m_hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width, 0f, 0f)).x), 0, m_pageCount - 1);
			}
		}

		public List<GameObject> Elements
		{
			get
			{
				return m_pageElements;
			}
		}

		private void Awake()
		{
			if (m_instantiateMenuBackground)
			{
				Singleton<GameManager>.Instance.CreateMenuBackground();
			}
			m_hudCamera = GameObject.FindGameObjectWithTag("HUDCamera").GetComponent<Camera>();
			m_scrollPivot = transform.Find("ScrollPivot").gameObject;
			m_screenWidth = Screen.width;
			m_screenHeight = Screen.height;
			Layout();
			if (m_pageCount > 1)
			{
				CreatePageDots();
			}
			SetPage(UserSettings.GetInt(SettingsKeys.ActivePage(Singleton<GameManager>.Instance.CurrentSceneName), 0));
		}

		private void SetPage(int page)
		{
			m_page = Mathf.Clamp(page, 0, m_pageCount - 1);
			Vector3 pagePosition = new Vector3(-m_hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width / 2 + Screen.width * m_page), 0f, 0f)).x, m_scrollPivot.transform.localPosition.y, m_scrollPivot.transform.localPosition.z);
			m_scrollPivot.transform.position = pagePosition;
			for (int dotIndex = 0; dotIndex < m_dotsList.Count; dotIndex++)
			{
				if (dotIndex == m_page)
				{
					m_dotsList[dotIndex].Enable();
				}
				else
				{
					m_dotsList[dotIndex].Disable();
				}
			}
		}

		public void NextPage()
		{
			m_page = Mathf.Clamp(m_page + 1, 0, m_pageCount - 1);
			for (int dotIndex = 0; dotIndex < m_dotsList.Count; dotIndex++)
			{
				if (dotIndex == m_page)
				{
					m_dotsList[dotIndex].Enable();
				}
				else
				{
					m_dotsList[dotIndex].Disable();
				}
			}
		}

		public void PreviousPage()
		{
			m_page = Mathf.Clamp(m_page - 1, 0, m_pageCount - 1);
			for (int dotIndex = 0; dotIndex < m_dotsList.Count; dotIndex++)
			{
				if (dotIndex == m_page)
				{
					m_dotsList[dotIndex].Enable();
				}
				else
				{
					m_dotsList[dotIndex].Disable();
				}
			}
		}

		private void OnEnable()
		{
			KeyListener.keyReleased += HandleKeyListenerkeyReleased;
			KeyListener.mouseScroll += HandleKeyListenerMouseScroll;
		}

		private void OnDisable()
		{
			KeyListener.keyReleased -= HandleKeyListenerkeyReleased;
			KeyListener.mouseScroll -= HandleKeyListenerMouseScroll;
		}

		private void Update()
		{
			if (m_screenWidth != Screen.width || m_screenHeight != Screen.height)
			{
				m_screenWidth = Screen.width;
				m_screenHeight = Screen.height;
				// Keep the page the player was looking at; the layout (and possibly the
				// number of pages) changes with the window size, the page does not.
				int currentPage = m_page;
				Layout();
				RebuildPageDots();
				SetPage(currentPage);
				m_interacting = false;
			}
			if (m_pageCount <= 1)
			{
				return;
			}
			// Two-finger trackpad swipe: the pages follow the fingers like a mouse
			// drag and settle on the next / previous page when the fingers lift.
			bool swipeEnded;
			float swipeDelta = m_trackpadSwipe.Update(out swipeEnded);
			if (swipeDelta != 0f && !m_interacting && !LockScrolling)
			{
				float worldDelta = swipeDelta * 2f * m_hudCamera.orthographicSize / (float)Screen.height;
				m_scrollPivot.transform.localPosition = new Vector3(Mathf.Clamp(m_scrollPivot.transform.localPosition.x + worldDelta, m_rightDragLimit, m_leftDragLimit), m_scrollPivot.transform.localPosition.y, m_scrollPivot.transform.localPosition.z);
				if (!Singleton<InputManager>.Instance.UsesTouchInput)
				{
					m_rightScroll.SetActive(false);
					m_leftScroll.SetActive(false);
				}
			}
			if (swipeEnded && !m_interacting)
			{
				int pageStep = m_trackpadSwipe.PageStep();
				if (pageStep > 0)
				{
					NextPage();
				}
				else if (pageStep < 0)
				{
					PreviousPage();
				}
			}
			if (!m_interacting && !m_trackpadSwipe.Active)
			{
				Vector3 targetPosition = new Vector3(-m_hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width / 2 + Screen.width * m_page), 0f, 0f)).x, m_scrollPivot.transform.localPosition.y, m_scrollPivot.transform.localPosition.z);
				m_scrollPivot.transform.position += (targetPosition - m_scrollPivot.transform.position) * Time.deltaTime * PageSettleSpeed;
				float distance = (targetPosition - m_scrollPivot.transform.position).magnitude;
				if (distance < 1f)
				{
					if (UserSettings.GetInt(SettingsKeys.ActivePage(Singleton<GameManager>.Instance.CurrentSceneName), -1) != m_page)
					{
						UserSettings.SetInt(SettingsKeys.ActivePage(Singleton<GameManager>.Instance.CurrentSceneName), m_page);
					}
					if (!Singleton<InputManager>.Instance.UsesTouchInput)
					{
						m_rightScroll.SetActive(true);
						m_leftScroll.SetActive(true);
					}
				}
				else if (!Singleton<InputManager>.Instance.UsesTouchInput)
				{
					m_rightScroll.SetActive(false);
					m_leftScroll.SetActive(false);
				}
				if (!Singleton<InputManager>.Instance.UsesTouchInput)
				{
					if (CurrentPage == 0)
					{
						m_leftScroll.SetActive(false);
					}
					if (CurrentPage == m_pageCount - 1 || m_pageCount == 1)
					{
						m_rightScroll.SetActive(false);
					}
				}
			}
			if (LockScrolling)
			{
				return;
			}
			GuiManager.Pointer pointer = GuiManager.GetPointer();
			if (pointer.down && pointer.widget != m_leftScroll.GetComponent<Widget>() && pointer.widget != m_rightScroll.GetComponent<Widget>())
			{
				m_initialInputPos = pointer.position;
				m_lastInputPos = pointer.position;
				m_interacting = true;
			}
			if (pointer.dragging && m_interacting)
			{
				Vector3 previousPointerWorld = m_hudCamera.ScreenToWorldPoint(m_lastInputPos);
				Vector3 pointerWorld = m_hudCamera.ScreenToWorldPoint(pointer.position);
				m_lastInputPos = pointer.position;
				float dragDelta = pointerWorld.x - previousPointerWorld.x;
				m_scrollPivot.transform.localPosition = new Vector3(Mathf.Clamp(m_scrollPivot.transform.localPosition.x + dragDelta, m_rightDragLimit, m_leftDragLimit), m_scrollPivot.transform.localPosition.y, m_scrollPivot.transform.localPosition.z);
				Vector3 initialPointerWorld = m_hudCamera.ScreenToWorldPoint(m_initialInputPos);
				if (!Singleton<InputManager>.Instance.UsesTouchInput && Mathf.Abs(pointerWorld.x - initialPointerWorld.x) > ScrollButtonHideDistance)
				{
					m_rightScroll.SetActive(false);
					m_leftScroll.SetActive(false);
				}
				if (Mathf.Abs(pointerWorld.x - initialPointerWorld.x) > 1f)
				{
					Singleton<GuiManager>.Instance.ResetFocus();
				}
			}
			if (pointer.up && m_interacting)
			{
				float releaseDelta = m_lastInputPos.x - m_initialInputPos.x;
				if (releaseDelta < (float)(-(float)Screen.width / SwipeWidthDivisor))
				{
					m_page++;
					m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
					for (int dotIndex = 0; dotIndex < m_dotsList.Count; dotIndex++)
					{
						if (dotIndex == m_page)
						{
							m_dotsList[dotIndex].Enable();
						}
						else
						{
							m_dotsList[dotIndex].Disable();
						}
					}
				}
				else if (releaseDelta > (float)(Screen.width / SwipeWidthDivisor))
				{
					m_page--;
					m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
					for (int dotIndex = 0; dotIndex < m_dotsList.Count; dotIndex++)
					{
						if (dotIndex == m_page)
						{
							m_dotsList[dotIndex].Enable();
						}
						else
						{
							m_dotsList[dotIndex].Disable();
						}
					}
				}
				m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
				m_interacting = false;
			}
		}

		private void Layout()
		{
			float screenWidth = 2f * m_hudCamera.orthographicSize * (float)Screen.width / (float)Screen.height;
			int elementCount = m_pageElements.Count;
			float sideInset = EdgeMargin + m_elementWidth / 2f + m_scrollButtonMargin;
			float rowY = 0f;
			Vector3 startPosition = new Vector3(-screenWidth / 2f + sideInset, rowY);
			float usableWidth = screenWidth - 2f * sideInset;
			float gap = usableWidth / (float)(elementCount - 1);
			if (gap < MinGap || m_maxElementsPerPage > 0)
			{
				EdgeMargin = CompactEdgeMargin;
				sideInset = EdgeMargin + m_elementWidth / 2f + m_scrollButtonMargin;
				rowY = 0f;
				startPosition = new Vector3(-screenWidth / 2f + sideInset, rowY);
				usableWidth = screenWidth - 2f * sideInset;
				m_elementsPerPage = (int)(usableWidth / MinGap) + 1;
				if (m_maxElementsPerPage > 0 && m_elementsPerPage > m_maxElementsPerPage)
				{
					m_elementsPerPage = m_maxElementsPerPage;
				}
				startPosition.x = -((float)(m_elementsPerPage - 1) * MinGap) / 2f;
				gap = MinGap;
				m_pageCount = m_pageElements.Count / m_elementsPerPage + ((m_pageElements.Count % m_elementsPerPage != 0) ? 1 : 0);
			}
			else if (gap > MaxGap)
			{
				m_pageCount = 1;
				startPosition.x += (gap - MaxGap) * (float)(elementCount - 1) / 2f;
				gap = MaxGap;
			}
			if (m_pageCount == 1)
			{
				for (int elementIndex = 0; elementIndex < elementCount; elementIndex++)
				{
					m_pageElements[elementIndex].transform.position = startPosition + Vector3.right * gap * (float)elementIndex;
				}
			}
			else
			{
				Vector3 rowPosition = startPosition;
				int elementIndex = 0;
				int pageIndex = 0;
				while (elementIndex < elementCount)
				{
					int pageElementCount = m_elementsPerPage;
					if (pageElementCount > elementCount - elementIndex)
					{
						pageElementCount = elementCount - elementIndex;
					}
					rowPosition.x = -((float)(pageElementCount - 1) * MinGap) / 2f;
					startPosition = rowPosition + (float)pageIndex * screenWidth * Vector3.right;
					for (int columnIndex = 0; columnIndex < pageElementCount; columnIndex++)
					{
						m_pageElements[elementIndex].transform.position = startPosition + Vector3.right * gap * (float)columnIndex;
						elementIndex++;
						if (elementIndex >= elementCount)
						{
							break;
						}
					}
					pageIndex++;
				}
			}
			m_rightDragLimit = -m_hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width * m_pageCount) - EdgeMargin, 0f, 0f)).x;
			m_leftDragLimit = -m_hudCamera.ScreenToWorldPoint(new Vector3(EdgeMargin, 0f, 0f)).x;
			if (Singleton<InputManager>.Instance.UsesTouchInput || m_pageCount <= 1)
			{
				m_leftScroll.SetActive(false);
				m_rightScroll.SetActive(false);
			}
		}

		public int GetElementPage(GameObject element)
		{
			float screenWidth = 2f * m_hudCamera.orthographicSize * (float)Screen.width / (float)Screen.height;
			float sideInset = EdgeMargin + m_elementWidth / 2f + m_scrollButtonMargin;
			float usableWidth = screenWidth - 2f * sideInset;
			int elementsPerPage = (int)(usableWidth / MinGap) + 1;
			if (m_maxElementsPerPage > 0 && elementsPerPage > m_maxElementsPerPage)
			{
				elementsPerPage = m_maxElementsPerPage;
			}
			for (int elementIndex = 0; elementIndex < m_pageElements.Count; elementIndex++)
			{
				if (m_pageElements[elementIndex] == element)
				{
					return elementIndex / elementsPerPage;
				}
			}
			return 0;
		}

		private void RebuildPageDots()
		{
			Transform dotsRoot = base.transform.Find("PageDots");
			// The first build has no dots to remove.
			if (dotsRoot != null)
			{
				dotsRoot.name = "PageDots (stale)";
				Destroy(dotsRoot.gameObject);
			}
			m_dotsList.Clear();
			if (m_pageCount > 1)
			{
				CreatePageDots();
			}
		}

		private void CreatePageDots()
		{
			Vector3 dotsPosition = -Vector3.up * m_hudCamera.orthographicSize / PageDotsHeightDivisor;
			GameObject dotsRoot = Instantiate<GameObject>(new GameObject(), dotsPosition, Quaternion.identity);
			dotsRoot.name = "PageDots";
			dotsRoot.transform.parent = transform;
			float dotStartX = -(float)m_pageCount / 2f * PageDotSpacing;
			for (int dotIndex = 0; dotIndex < m_pageCount; dotIndex++)
			{
				GameObject dot = Instantiate<GameObject>(m_pageDot);
				dot.transform.parent = dotsRoot.transform;
				dot.transform.localPosition = new Vector3(dotStartX + (float)dotIndex * PageDotSpacing, 0f, PageDotDepth);
				dot.name = "Dot" + dotIndex + 1;
				PageDot pageDot = dot.GetComponent<PageDot>();
				m_dotsList.Add(pageDot);
				if (dotIndex == m_page)
				{
					m_dotsList[dotIndex].Enable();
				}
				else
				{
					m_dotsList[dotIndex].Disable();
				}
			}
		}

		private bool isInInteractiveArea(Vector2 touchPos)
		{
			return touchPos.y > (float)Screen.height * InteractiveAreaBottomFraction && touchPos.y < (float)Screen.height * InteractiveAreaTopFraction;
		}

		private void HandleKeyListenerkeyReleased(KeyCode obj)
		{
			if (LockScrolling || m_interacting || Singleton<InputManager>.Instance.UsesTouchInput)
			{
				return;
			}
			if (obj == KeyCode.RightArrow && m_page < m_pageCount - 1)
			{
				NextPage();
			}
			else if (obj == KeyCode.LeftArrow && m_page > 0)
			{
				PreviousPage();
			}
		}

		private void HandleKeyListenerMouseScroll(Vector2 delta)
		{
			// Trackpad swipes are handled by m_trackpadSwipe; this is for wheels.
			if (TrackpadInput.IsPreciseScroll)
			{
				return;
			}
			if (m_interacting || LockScrolling || m_pageCount <= 1)
			{
				m_scrollPager.Reset();
				return;
			}
			int pageStep = m_scrollPager.Feed(delta);
			if (pageStep > 0 && m_page < m_pageCount - 1)
			{
				NextPage();
			}
			else if (pageStep < 0 && m_page > 0)
			{
				PreviousPage();
			}
		}

		[SerializeField]
		private List<GameObject> m_pageElements = new List<GameObject>();

		[SerializeField]
		private float MinGap = DefaultGap;

		[SerializeField]
		private float MaxGap = DefaultGap;

		[SerializeField]
		private float EdgeMargin = DefaultEdgeMargin;

		[SerializeField]
		private GameObject m_pageDot;

		[SerializeField]
		private GameObject m_leftScroll;

		[SerializeField]
		private GameObject m_rightScroll;

		[SerializeField]
		private float m_scrollButtonMargin = 0.5f;

		[SerializeField]
		private float m_elementWidth = 1f;

		[SerializeField]
		private bool m_instantiateMenuBackground = true;

		[SerializeField]
		private int m_maxElementsPerPage;

		private int m_screenWidth;

		private int m_screenHeight;

		private Camera m_hudCamera;

		private int m_elementsPerPage;

		private int m_pageCount;

		private int m_page;

		private List<PageDot> m_dotsList = new List<PageDot>();

		private bool m_interacting;

		private Vector2 m_initialInputPos;

		private Vector2 m_lastInputPos;

		private float m_leftDragLimit;

		private float m_rightDragLimit;

		private GameObject m_scrollPivot;

		private readonly ScrollPager m_scrollPager = new ScrollPager();

		private readonly TrackpadSwipe m_trackpadSwipe = new TrackpadSwipe();
	}
}
