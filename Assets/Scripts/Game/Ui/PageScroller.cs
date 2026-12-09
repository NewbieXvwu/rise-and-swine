using System;
using RiseAndSwine.Core;
using RiseAndSwine.Rewards;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class PageScroller : MonoBehaviour
	{
		// A horizontal swipe shorter than this fraction of the screen is a drag,
		// not a page turn.
		private const int SwipeWidthDivisor = 16;

		// Below this squared distance the page has settled.
		private const float SettleDistanceSquared = 1E-05f;

		// Fraction of the remaining distance the page covers per unscaled second.
		private const float SettleSpeed = 4f;

		public event PageChanged OnPageChanged;

		public int PageCount
		{
			get
			{
				return m_pageCount;
			}
			set
			{
				if (value > 0)
				{
					m_pageCount = value;
					if (m_page >= m_pageCount)
					{
						ScrollToPage(m_pageCount - 1);
					}
					return;
				}
				throw new ArgumentException("PageCount can't be less then 1");
			}
		}

		public int CurrentPage
		{
			get
			{
				return m_page;
			}
		}

		private void Start()
		{
			m_hudCamera = Singleton<GuiManager>.Instance.FindCamera();
		}

		private void OnEnable()
		{
			m_hudCamera = Singleton<GuiManager>.Instance.FindCamera();
		}

		public void ScrollToPage(int newPage)
		{
			if (newPage >= 0 && newPage < m_pageCount && newPage != m_page)
			{
				if (OnPageChanged != null)
				{
					OnPageChanged(m_page, newPage);
				}
				m_page = newPage;
			}
		}

		public void SetPage(int newPage)
		{
			if (newPage >= 0 && newPage < m_pageCount && newPage != m_page)
			{
				if (OnPageChanged != null)
				{
					OnPageChanged(m_page, newPage);
				}
				m_page = newPage;
				m_scrollPivot.localPosition = GetTargetPosition(m_page);
			}
		}

		private Vector3 GetTargetPosition(int pageNum)
		{
			if (!m_hudCamera)
			{
				m_hudCamera = Singleton<GuiManager>.Instance.FindCamera();
			}
			Vector3 targetPosition = new Vector3(-m_hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width / 2 + Screen.width * pageNum), 0f, 0f)).x + m_hudCamera.transform.position.x, m_scrollPivot.localPosition.y, m_scrollPivot.localPosition.z);
			return targetPosition;
		}

		private void Update()
		{
			GuiManager.Pointer pointer = GuiManager.GetPointer();
			if (pointer.down)
			{
				m_pointerDownPos = (m_lastInputPos = pointer.position);
			}
			if (pointer.dragging && !LootCrateOpenDialog.DialogOpen && !TextDialog.DialogOpen)
			{
				Vector3 previousWorldPosition = m_hudCamera.ScreenToWorldPoint(m_lastInputPos);
				Vector3 currentWorldPosition = m_hudCamera.ScreenToWorldPoint(pointer.position);
				m_lastInputPos = pointer.position;
				float dragDelta = currentWorldPosition.x - previousWorldPosition.x;
				m_scrollPivot.localPosition = new Vector3(m_scrollPivot.localPosition.x + dragDelta, m_scrollPivot.localPosition.y, m_scrollPivot.localPosition.z);
				Vector3 dragStartWorldPosition = m_hudCamera.ScreenToWorldPoint(m_pointerDownPos);
				if (Mathf.Abs(currentWorldPosition.x - dragStartWorldPosition.x) > 1f)
				{
					Singleton<GuiManager>.Instance.ResetFocus();
				}
			}
			if (pointer.up)
			{
				float swipeDistance = m_lastInputPos.x - m_pointerDownPos.x;
				if (Mathf.Abs(swipeDistance) > (float)(Screen.width / SwipeWidthDivisor))
				{
					int previousPage = m_page;
					m_page += ((swipeDistance >= 0f) ? -1 : 1);
					m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
					if (previousPage != m_page)
					{
						OnPageChanged(previousPage, m_page);
					}
				}
			}
			HandleTrackpad();
			if (!pointer.down && !pointer.dragging && !m_trackpadSwipe.Active)
			{
				Vector3 targetPosition = GetTargetPosition(m_page);
				if (Vector3.SqrMagnitude(targetPosition - m_scrollPivot.localPosition) > SettleDistanceSquared)
				{
					m_scrollPivot.localPosition += (targetPosition - m_scrollPivot.localPosition) * Time.unscaledDeltaTime * SettleSpeed;
				}
			}
		}

		// Shop pages: two-finger swipes follow the fingers and settle on a page,
		// a mouse wheel steps one page per notch.
		private void HandleTrackpad()
		{
			if (LootCrateOpenDialog.DialogOpen || TextDialog.DialogOpen || m_hudCamera == null)
			{
				return;
			}
			bool swiped;
			float swipeDelta = m_trackpadSwipe.Update(out swiped);
			if (swipeDelta != 0f)
			{
				float worldDelta = swipeDelta * 2f * m_hudCamera.orthographicSize / (float)Screen.height;
				m_scrollPivot.localPosition = new Vector3(m_scrollPivot.localPosition.x + worldDelta, m_scrollPivot.localPosition.y, m_scrollPivot.localPosition.z);
			}
			int pageStep = 0;
			if (swiped)
			{
				pageStep = m_trackpadSwipe.PageStep();
			}
			else if (!TrackpadInput.IsPreciseScroll && !Singleton<InputManager>.Instance.UsesTouchInput && !GuiManager.PointerGrabbed)
			{
				pageStep = m_scrollPager.Feed(TrackpadInput.ScrollDelta);
			}
			if (pageStep != 0)
			{
				ScrollToPage(Mathf.Clamp(m_page + pageStep, 0, m_pageCount - 1));
			}
		}

		private readonly TrackpadSwipe m_trackpadSwipe = new TrackpadSwipe();

		private readonly ScrollPager m_scrollPager = new ScrollPager();

		[SerializeField]
		private Transform m_scrollPivot;

		private Vector3 m_lastInputPos;

		private Vector3 m_pointerDownPos;

		private Camera m_hudCamera;

		private int m_page;

		private int m_pageCount = 1;

		public delegate void PageChanged(int oldPage, int newPage);
	}
}
