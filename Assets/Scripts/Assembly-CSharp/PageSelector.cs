using System.Collections.Generic;
using UnityEngine;

public class PageSelector : MonoBehaviour
{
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
		m_scrollPivot = base.transform.Find("ScrollPivot").gameObject;
		m_screenWidth = Screen.width;
		m_screenHeight = Screen.height;
		Layout();
		if (m_pageCount > 1)
		{
			CreatePageDots();
		}
		SetPage(UserSettings.GetInt(Singleton<GameManager>.Instance.CurrentSceneName + "_active_page", 0));
	}

	private void SetPage(int page)
	{
		m_page = Mathf.Clamp(page, 0, m_pageCount - 1);
		Vector3 position = new Vector3(-m_hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width / 2 + Screen.width * m_page), 0f, 0f)).x, m_scrollPivot.transform.localPosition.y, m_scrollPivot.transform.localPosition.z);
		m_scrollPivot.transform.position = position;
		for (int i = 0; i < m_dotsList.Count; i++)
		{
			if (i == m_page)
			{
				m_dotsList[i].Enable();
			}
			else
			{
				m_dotsList[i].Disable();
			}
		}
	}

	public void NextPage()
	{
		m_page = Mathf.Clamp(m_page + 1, 0, m_pageCount - 1);
		for (int i = 0; i < m_dotsList.Count; i++)
		{
			if (i == m_page)
			{
				m_dotsList[i].Enable();
			}
			else
			{
				m_dotsList[i].Disable();
			}
		}
	}

	public void PreviousPage()
	{
		m_page = Mathf.Clamp(m_page - 1, 0, m_pageCount - 1);
		for (int i = 0; i < m_dotsList.Count; i++)
		{
			if (i == m_page)
			{
				m_dotsList[i].Enable();
			}
			else
			{
				m_dotsList[i].Disable();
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
			int page = m_page;
			Layout();
			RebuildPageDots();
			SetPage(page);
			m_interacting = false;
		}
		if (m_pageCount <= 1)
		{
			return;
		}
		// Two-finger trackpad swipe: the pages follow the fingers like a mouse
		// drag and settle on the next / previous page when the fingers lift.
		bool flagSwipeEnded;
		float num0 = m_trackpadSwipe.Update(out flagSwipeEnded);
		if (num0 != 0f && !m_interacting && !LockScrolling)
		{
			float num00 = num0 * 2f * m_hudCamera.orthographicSize / (float)Screen.height;
			m_scrollPivot.transform.localPosition = new Vector3(Mathf.Clamp(m_scrollPivot.transform.localPosition.x + num00, m_rightDragLimit, m_leftDragLimit), m_scrollPivot.transform.localPosition.y, m_scrollPivot.transform.localPosition.z);
			if (!Singleton<InputManager>.Instance.UsesTouchInput)
			{
				m_rightScroll.SetActive(false);
				m_leftScroll.SetActive(false);
			}
		}
		if (flagSwipeEnded && !m_interacting)
		{
			int num01 = m_trackpadSwipe.PageStep();
			if (num01 > 0)
			{
				NextPage();
			}
			else if (num01 < 0)
			{
				PreviousPage();
			}
		}
		if (!m_interacting && !m_trackpadSwipe.Active)
		{
			Vector3 a = new Vector3(-m_hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width / 2 + Screen.width * m_page), 0f, 0f)).x, m_scrollPivot.transform.localPosition.y, m_scrollPivot.transform.localPosition.z);
			m_scrollPivot.transform.position += (a - m_scrollPivot.transform.position) * Time.deltaTime * 4f;
			float magnitude = (a - m_scrollPivot.transform.position).magnitude;
			if (magnitude < 1f)
			{
				if (UserSettings.GetInt(Singleton<GameManager>.Instance.CurrentSceneName + "_active_page", -1) != m_page)
				{
					UserSettings.SetInt(Singleton<GameManager>.Instance.CurrentSceneName + "_active_page", m_page);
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
			Vector3 vector = m_hudCamera.ScreenToWorldPoint(m_lastInputPos);
			Vector3 vector2 = m_hudCamera.ScreenToWorldPoint(pointer.position);
			m_lastInputPos = pointer.position;
			float num2 = vector2.x - vector.x;
			m_scrollPivot.transform.localPosition = new Vector3(Mathf.Clamp(m_scrollPivot.transform.localPosition.x + num2, m_rightDragLimit, m_leftDragLimit), m_scrollPivot.transform.localPosition.y, m_scrollPivot.transform.localPosition.z);
			Vector3 vector3 = m_hudCamera.ScreenToWorldPoint(m_initialInputPos);
			if (!Singleton<InputManager>.Instance.UsesTouchInput && Mathf.Abs(vector2.x - vector3.x) > 0.2f)
			{
				m_rightScroll.SetActive(false);
				m_leftScroll.SetActive(false);
			}
			if (Mathf.Abs(vector2.x - vector3.x) > 1f)
			{
				Singleton<GuiManager>.Instance.ResetFocus();
			}
		}
		if (pointer.up && m_interacting)
		{
			float num3 = m_lastInputPos.x - m_initialInputPos.x;
			if (num3 < (float)(-(float)Screen.width / 16))
			{
				m_page++;
				m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
				for (int j = 0; j < m_dotsList.Count; j++)
				{
					if (j == m_page)
					{
						m_dotsList[j].Enable();
					}
					else
					{
						m_dotsList[j].Disable();
					}
				}
			}
			else if (num3 > (float)(Screen.width / 16))
			{
				m_page--;
				m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
				for (int k = 0; k < m_dotsList.Count; k++)
				{
					if (k == m_page)
					{
						m_dotsList[k].Enable();
					}
					else
					{
						m_dotsList[k].Disable();
					}
				}
			}
			m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
			m_interacting = false;
		}
	}

	private void Layout()
	{
		float num = 2f * m_hudCamera.orthographicSize * (float)Screen.width / (float)Screen.height;
		int count = m_pageElements.Count;
		float num2 = EdgeMargin + m_elementWidth / 2f + m_scrollButtonMargin;
		float y = 0f;
		Vector3 vector = new Vector3(-num / 2f + num2, y);
		float num3 = num - 2f * num2;
		float num4 = num3 / (float)(count - 1);
		if (num4 < MinGap || m_maxElementsPerPage > 0)
		{
			EdgeMargin = 2.5f;
			num2 = EdgeMargin + m_elementWidth / 2f + m_scrollButtonMargin;
			y = 0f;
			vector = new Vector3(-num / 2f + num2, y);
			num3 = num - 2f * num2;
			m_elementsPerPage = (int)(num3 / MinGap) + 1;
			if (m_maxElementsPerPage > 0 && m_elementsPerPage > m_maxElementsPerPage)
			{
				m_elementsPerPage = m_maxElementsPerPage;
			}
			vector.x = -((float)(m_elementsPerPage - 1) * MinGap) / 2f;
			num4 = MinGap;
			m_pageCount = m_pageElements.Count / m_elementsPerPage + ((m_pageElements.Count % m_elementsPerPage != 0) ? 1 : 0);
		}
		else if (num4 > MaxGap)
		{
			m_pageCount = 1;
			vector.x += (num4 - MaxGap) * (float)(count - 1) / 2f;
			num4 = MaxGap;
		}
		if (m_pageCount == 1)
		{
			for (int i = 0; i < count; i++)
			{
				m_pageElements[i].transform.position = vector + Vector3.right * num4 * (float)i;
			}
		}
		else
		{
			Vector3 a = vector;
			int j = 0;
			int num5 = 0;
			while (j < count)
			{
				int num6 = m_elementsPerPage;
				if (num6 > count - j)
				{
					num6 = count - j;
				}
				a.x = -((float)(num6 - 1) * MinGap) / 2f;
				vector = a + (float)num5 * num * Vector3.right;
				for (int k = 0; k < num6; k++)
				{
					m_pageElements[j].transform.position = vector + Vector3.right * num4 * (float)k;
					j++;
					if (j >= count)
					{
						break;
					}
				}
				num5++;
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
		float num = 2f * m_hudCamera.orthographicSize * (float)Screen.width / (float)Screen.height;
		float num2 = EdgeMargin + m_elementWidth / 2f + m_scrollButtonMargin;
		float num3 = num - 2f * num2;
		int num4 = (int)(num3 / MinGap) + 1;
		if (m_maxElementsPerPage > 0 && num4 > m_maxElementsPerPage)
		{
			num4 = m_maxElementsPerPage;
		}
		for (int i = 0; i < m_pageElements.Count; i++)
		{
			if (m_pageElements[i] == element)
			{
				return i / num4;
			}
		}
		return 0;
	}

	private void RebuildPageDots()
	{
		Transform transform = base.transform.Find("PageDots");
		if (transform != null)
		{
			transform.name = "PageDots (stale)";
			UnityEngine.Object.Destroy(transform.gameObject);
		}
		m_dotsList.Clear();
		if (m_pageCount > 1)
		{
			CreatePageDots();
		}
	}

	private void CreatePageDots()
	{
		Vector3 position = -Vector3.up * m_hudCamera.orthographicSize / 1.25f;
		GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(new GameObject(), position, Quaternion.identity);
		gameObject.name = "PageDots";
		gameObject.transform.parent = base.transform;
		float num = -(float)m_pageCount / 2f * 1.2f;
		for (int i = 0; i < m_pageCount; i++)
		{
			GameObject gameObject2 = UnityEngine.Object.Instantiate<GameObject>(m_pageDot);
			gameObject2.transform.parent = gameObject.transform;
			gameObject2.transform.localPosition = new Vector3(num + (float)i * 1.2f, 0f, -95f);
			gameObject2.name = "Dot" + i + 1;
			PageDot component = gameObject2.GetComponent<PageDot>();
			m_dotsList.Add(component);
			if (i == m_page)
			{
				m_dotsList[i].Enable();
			}
			else
			{
				m_dotsList[i].Disable();
			}
		}
	}

	private bool isInInteractiveArea(Vector2 touchPos)
	{
		return touchPos.y > (float)Screen.height * 0.1f && touchPos.y < (float)Screen.height * 0.8f;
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
		int num = m_scrollPager.Feed(delta);
		if (num > 0 && m_page < m_pageCount - 1)
		{
			NextPage();
		}
		else if (num < 0 && m_page > 0)
		{
			PreviousPage();
		}
	}

	[SerializeField]
	private List<GameObject> m_pageElements = new List<GameObject>();

	[SerializeField]
	private float MinGap = 6f;

	[SerializeField]
	private float MaxGap = 6f;

	[SerializeField]
	private float EdgeMargin = 0.65f;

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
