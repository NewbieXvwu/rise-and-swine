using System.Collections.Generic;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class ExtendedScrollList : Widget, WidgetListener
	{
		// Content is centred on the list, so its left edge is minus half its width.
		private const float ContentLeftEdgeFactor = -0.5f;

		// Within this distance of a scroll limit, a scroll button scrolls this
		// much further, so a nearly finished page does not stop just short.
		private const float EdgeSnapMargin = 3f;

		// A scroll that would pass a limit stops this far inside it.
		private const float EdgeClearance = 0.01f;

		// The camera shows this many world units vertically; with the aspect
		// ratio it gives the width of a list that fills the screen.
		private const float ReferenceScreenHeight = 20f;

		private const float HalfReferenceScreenHeight = 10f;

		// The scroll area is the screen less two and a half scroll button widths.
		private const float ScrollButtonsWidthFactor = 2.5f;

		// A page scroll takes at least this fraction of its full duration, and
		// covers a page at this rate per second.
		private const float MinimumScrollProgress = 0.1f;

		private const float ScrollTargetSpeed = 4f;

		// Drag samples older than this are dropped from the release velocity.
		private const float ScrollHistorySeconds = 0.1f;

		// A drag that moves less sideways than this times its vertical movement
		// is a vertical drag and does not scroll the list.
		private const float VerticalDragRatio = 2.5f;

		// Inertia stops below this speed; above it the speed keeps this
		// fraction per 60 Hz frame (Time.deltaTime / ReferenceFrameSeconds frames).
		private const float MinimumInertiaVelocity = 0.01f;

		private const float InertiaDampingPerFrame = 0.9f;

		private const float ReferenceFrameSeconds = 0.0166666675f;

		// Half the width of a 4:3 screen in world units, for the editor gizmo.
		private const float ReferenceHalfScreenWidth = 13.333333f;

		// How far the content may sit past a limit before it is clamped back.
		private const float BorderTolerance = 0.001f;

		// Columns of the scroll area kept free before the list wraps into rows.
		private const int ReservedColumns = 3;

		// Buttons beyond the used rows are parked this far off screen.
		private const float OffscreenX = 100000f;

		// Serialized defaults.
		private const int DefaultHorizontalCount = 10;

		private const float DefaultButtonSpacing = 10f;

		private const int DefaultCount = 20;

		public int UsedRows
		{
			get
			{
				return m_usedRows;
			}
		}

		public GameObject LeftButton => m_leftButton;

		public GameObject RightButton => m_rightButton;

		public void SetButtonScale(float buttonScale)
		{
			m_buttonScale = buttonScale;
			m_offset *= buttonScale;
		}

		public void SetMaxRows(int rows)
		{
			m_maxRows = rows;
		}

		public void ScrollLeft()
		{
			m_scrollTargetOffset = m_scrollOffset - 0.5f * m_scrollAreaWidth;
			m_updatePlacement = true;
			m_onRightBorder = false;
			float contentLeftEdge = ContentLeftEdgeFactor * (float)m_horizontalCount * m_offset.x;
			float halfViewportWidth = ScreenWidth() * 0.5f;
			float targetLeftEdge = contentLeftEdge - m_scrollTargetOffset;
			float leftScrollLimit = -halfViewportWidth + m_scrollButtonWidth;
			if (Mathf.Abs(targetLeftEdge - leftScrollLimit) < EdgeSnapMargin)
			{
				m_scrollTargetOffset -= EdgeSnapMargin;
			}
			if (targetLeftEdge > leftScrollLimit)
			{
				m_scrollTargetOffset = contentLeftEdge - leftScrollLimit - EdgeClearance;
			}
			m_scrollTargetSet = true;
			m_scrollTargetStart = m_scrollOffset;
			m_scrollTargetSetTime = Time.time;
		}

		public void ScrollRight()
		{
			m_scrollTargetOffset = m_scrollOffset + 0.5f * m_scrollAreaWidth;
			m_updatePlacement = true;
			m_onLeftBorder = false;
			float contentRightEdge = 0.5f * (float)m_horizontalCount * m_offset.x;
			float halfViewportWidth = ScreenWidth() * 0.5f;
			float targetRightEdge = contentRightEdge - m_scrollTargetOffset;
			float rightScrollLimit = halfViewportWidth - m_scrollButtonWidth;
			if (Mathf.Abs(targetRightEdge - rightScrollLimit) < EdgeSnapMargin)
			{
				m_scrollTargetOffset += EdgeSnapMargin;
			}
			if (targetRightEdge < rightScrollLimit)
			{
				m_scrollTargetOffset = contentRightEdge - rightScrollLimit + EdgeClearance;
			}
			m_scrollTargetSet = true;
			m_scrollTargetStart = m_scrollOffset;
			m_scrollTargetSetTime = Time.time;
		}

		public override void SetListener(WidgetListener listener)
		{
			m_listener = listener;
		}

		protected override void OnInput(InputEvent input)
		{
			if (input.type == InputEvent.EventType.Press && m_canScroll)
			{
				m_dragging = true;
				m_dragStart = Singleton<GuiManager>.Instance.FindCamera().ScreenToWorldPoint(GuiManager.GetPointer().position);
				m_scrollOffsetAtDragStart = m_scrollOffset;
				m_dragDirectionDetected = false;
				m_dragLocked = false;
			}
		}

		public GameObject FindButton(object dragObject)
		{
			foreach (GameObject buttonObject in m_buttons)
			{
				DraggableButton draggableButton = buttonObject.GetComponent<DraggableButton>();
				if (draggableButton && draggableButton.DragObject == dragObject)
				{
					return draggableButton.gameObject;
				}
			}
			return null;
		}

		public void SetSelection(object targetObject)
		{
			foreach (GameObject buttonObject in m_buttons)
			{
				DraggableButton draggableButton = buttonObject.GetComponent<DraggableButton>();
				if (draggableButton && draggableButton.DragObject == targetObject)
				{
					Select(draggableButton, targetObject);
					draggableButton.Select();
				}
			}
		}

		public void Select(Widget widget, object targetObject)
		{
			foreach (GameObject buttonObject in m_buttons)
			{
				Widget buttonWidget = buttonObject.GetComponent<Widget>();
				if (buttonWidget && buttonWidget != widget)
				{
					buttonWidget.Deselect();
				}
			}
			if (m_listener != null)
			{
				m_listener.Select(widget, targetObject);
			}
			if (targetObject is ConstructionUI.PartDesc)
			{
				EventManager.Send(new PartSelectedEvent((targetObject as ConstructionUI.PartDesc).part.Id));
			}
		}

		public void ResetSelection()
		{
			foreach (GameObject buttonObject in m_buttons)
			{
				Widget buttonWidget = buttonObject.GetComponent<Widget>();
				if (buttonWidget)
				{
					buttonWidget.Deselect();
				}
			}
		}

		public void StartDrag(Widget widget, object targetObject)
		{
			if (m_listener != null)
			{
				m_listener.StartDrag(widget, targetObject);
			}
		}

		public void CancelDrag(Widget widget, object targetObject)
		{
			if (m_listener != null)
			{
				m_listener.CancelDrag(widget, targetObject);
			}
		}

		public void Drop(Widget widget, Vector3 dropPosition, object targetObject)
		{
			if (m_listener != null)
			{
				m_listener.Drop(widget, dropPosition, targetObject);
			}
		}

		public void AddButton(Widget button)
		{
			button.transform.localScale *= m_buttonScale;
			button.SetListener(this);
			m_buttons.Add(button.gameObject);
			PlaceButtons(ExtendedScrollList.Action.Place);
		}

		public void RemoveButton(Widget button)
		{
			button.SetListener(null);
			m_buttons.Remove(button.gameObject);
			Destroy(button.gameObject);
			PlaceButtons(ExtendedScrollList.Action.Place);
		}

		private float ScreenWidth()
		{
			if (m_fillScreenWidth)
			{
				return ReferenceScreenHeight * (float)Screen.width / (float)Screen.height - m_leftMargin - m_rightMargin;
			}
			if (m_screenWidth <= 0f)
			{
				float leftButtonMinX = m_leftButton.transform.Find("Button").GetComponent<Collider>().bounds.min.x;
				float rightButtonMaxX = m_rightButton.transform.Find("Button").GetComponent<Collider>().bounds.max.x;
				m_screenWidth = Mathf.Abs(leftButtonMinX - rightButtonMaxX);
			}
			return m_screenWidth;
		}

		private void Start()
		{
			Vector3 leftButtonSize = m_leftButton.transform.Find("Button").GetComponent<Sprite>().Size;
			m_scrollButtonWidth = Mathf.Abs((m_leftButton.transform.Find("Button").transform.rotation * leftButtonSize).x);
			if (m_fillScreenWidth)
			{
				float halfContentWidth = (float)m_horizontalCount * m_offset.x * 0.5f;
				if (halfContentWidth > HalfReferenceScreenHeight * (float)Screen.width / (float)Screen.height - m_leftMargin - m_rightMargin)
				{
					m_marginShiftApplied = true;
					Vector3 layoutPosition = transform.localPosition;
					layoutPosition.x += 0.5f * m_leftMargin;
					layoutPosition.x -= 0.5f * m_rightMargin;
					transform.localPosition = layoutPosition;
					layoutPosition = m_scrollButtonOffset.transform.localPosition;
					layoutPosition.x += 0.5f * m_leftMargin;
					layoutPosition.x -= 0.5f * m_rightMargin;
					m_scrollButtonOffset.transform.localPosition = layoutPosition;
				}
			}
			m_scrollAreaWidth = ScreenWidth() - ScrollButtonsWidthFactor * m_scrollButtonWidth;
			float contentLeftEdge = ContentLeftEdgeFactor * (float)m_horizontalCount * m_offset.x;
			float halfViewportWidth = ScreenWidth() * 0.5f;
			float leftScrollLimit = -halfViewportWidth + m_scrollButtonWidth;
			m_scrollOffset = contentLeftEdge - leftScrollLimit - EdgeClearance;
			SetBorderStates();
			m_lastScreenWidth = Screen.width;
			m_lastScreenHeight = Screen.height;
			started = true;
		}

		// The list was laid out for the window size at Start(); re-run that layout
		// when the window is resized (e.g. while the shop is open) instead of keeping
		// stale margins, scroll limits and button positions.
		private void OnScreenResized()
		{
			if (m_fillScreenWidth)
			{
				float halfContentWidth = (float)m_horizontalCount * m_offset.x * 0.5f;
				bool needsMarginShift = halfContentWidth > HalfReferenceScreenHeight * (float)Screen.width / (float)Screen.height - m_leftMargin - m_rightMargin;
				if (needsMarginShift != m_marginShiftApplied)
				{
					float marginShift = (!needsMarginShift) ? (-(0.5f * m_leftMargin - 0.5f * m_rightMargin)) : (0.5f * m_leftMargin - 0.5f * m_rightMargin);
					Vector3 layoutPosition = transform.localPosition;
					layoutPosition.x += marginShift;
					transform.localPosition = layoutPosition;
					layoutPosition = m_scrollButtonOffset.transform.localPosition;
					layoutPosition.x += marginShift;
					m_scrollButtonOffset.transform.localPosition = layoutPosition;
					m_marginShiftApplied = needsMarginShift;
				}
			}
			m_scrollAreaWidth = ScreenWidth() - ScrollButtonsWidthFactor * m_scrollButtonWidth;
			m_scrollTargetSet = false;
			m_scrollVelocity = 0f;
			m_onLeftBorder = false;
			m_onRightBorder = false;
			PlaceButtons(ExtendedScrollList.Action.Place);
			SetBorderStates();
		}

		// Two-finger trackpad swipes (either axis) and the mouse wheel scroll the list
		// while the pointer is over it.
		private void HandleScrollInput()
		{
			if (!m_canScroll || m_dragging || Singleton<InputManager>.Instance.UsesTouchInput)
			{
				return;
			}
			Vector2 scrollInput = TrackpadInput.ScrollDelta;
			if (scrollInput == Vector2.zero)
			{
				return;
			}
			Camera guiCamera = Singleton<GuiManager>.Instance.FindCamera();
			if (guiCamera == null || !IsPointerOver(guiCamera))
			{
				return;
			}
			float dominantDelta = (Mathf.Abs(scrollInput.x) <= Mathf.Abs(scrollInput.y)) ? scrollInput.y : scrollInput.x;
			float worldScrollDelta = (!TrackpadInput.IsPreciseScroll) ? (dominantDelta * m_offset.x) : (TrackpadInput.LinesToPixels(dominantDelta) * 2f * guiCamera.orthographicSize / (float)Screen.height);
			m_scrollOffset -= worldScrollDelta;
			m_scrollVelocity = 0f;
			m_scrollTargetSet = false;
			m_onLeftBorder = false;
			m_onRightBorder = false;
			PlaceButtons(ExtendedScrollList.Action.Place);
			TrackpadInput.ClaimScroll();
		}

		private bool IsPointerOver(Camera camera)
		{
			Widget hovered = GuiManager.HoveredWidget;
			if (hovered != null)
			{
				return hovered.transform.IsChildOf(transform);
			}
			Vector3 pointerWorld = camera.ScreenToWorldPoint(InputManager.MousePosition);
			float buttonHeight = m_buttonPrefab.GetComponent<Sprite>().Size.y;
			float rowSpacing = Mathf.Max(m_offset.y, buttonHeight);
			float contentCenterY = transform.position.y - 0.5f * buttonHeight + 0.5f * (float)(m_usedRows - 1) * m_offset.y;
			float contentHalfHeight = 0.5f * (float)m_usedRows * rowSpacing;
			return Mathf.Abs(pointerWorld.y - contentCenterY) <= contentHalfHeight && Mathf.Abs(pointerWorld.x - transform.position.x) <= 0.5f * ScreenWidth();
		}

		private void Update()
		{
			if (started && (m_lastScreenWidth != Screen.width || m_lastScreenHeight != Screen.height))
			{
				m_lastScreenWidth = Screen.width;
				m_lastScreenHeight = Screen.height;
				OnScreenResized();
			}
			HandleScrollInput();
			if (m_scrollTargetSet)
			{
				float targetProgress = Mathf.Abs(m_scrollTargetStart - m_scrollTargetOffset) / (0.5f * m_scrollAreaWidth);
				if (targetProgress < MinimumScrollProgress)
				{
					targetProgress = MinimumScrollProgress;
				}
				float easedProgress = ScrollTargetSpeed * (Time.time - m_scrollTargetSetTime) / targetProgress;
				if (easedProgress > 1f)
				{
					easedProgress = 1f;
					m_scrollTargetSet = false;
				}
				m_scrollOffset = Mathf.Lerp(m_scrollTargetStart, m_scrollTargetOffset, easedProgress);
				PlaceButtons(ExtendedScrollList.Action.Place);
			}
			if (m_dragging)
			{
				Vector3 pointerWorldPosition = Singleton<GuiManager>.Instance.FindCamera().ScreenToWorldPoint(GuiManager.GetPointer().position);
				if (m_dragDirectionDetected && m_dragLocked)
				{
					float dragDeltaX = m_dragStart.x - pointerWorldPosition.x;
					if (dragDeltaX != 0f)
					{
						m_onLeftBorder = false;
						m_onRightBorder = false;
					}
					m_scrollOffset = m_scrollOffsetAtDragStart + dragDeltaX;
					while (m_scrollHistory.Count > 0)
					{
						ScrollInfo historyEntry = m_scrollHistory.Peek();
						if (historyEntry.time >= Time.time - ScrollHistorySeconds)
						{
							float historyAge = Time.time - historyEntry.time;
							if (historyAge > 0f)
							{
								m_scrollVelocity = (m_scrollOffset - historyEntry.offset) / historyAge;
							}
							break;
						}
						m_scrollHistory.Dequeue();
					}
					m_scrollHistory.Enqueue(new ScrollInfo(Time.time, m_scrollOffset));
					PlaceButtons(ExtendedScrollList.Action.Place);
				}
				if (!m_dragDirectionDetected && Vector3.Distance(m_dragStart, pointerWorldPosition) > 0.5f)
				{
					m_dragDirectionDetected = true;
					bool isVerticalDrag = Mathf.Abs(m_dragStart.x - pointerWorldPosition.x) < VerticalDragRatio * (pointerWorldPosition.y - m_dragStart.y);
					if (isVerticalDrag)
					{
						m_dragging = false;
					}
					else
					{
						m_dragLocked = true;
					}
				}
				if (GuiManager.GetPointer().up || (m_dragDirectionDetected && !m_dragLocked))
				{
					m_dragging = false;
				}
			}
			else if (Mathf.Abs(m_scrollVelocity) > MinimumInertiaVelocity)
			{
				float inertiaDelta = Time.deltaTime * m_scrollVelocity;
				if (inertiaDelta != 0f)
				{
					m_onLeftBorder = false;
					m_onRightBorder = false;
				}
				m_scrollOffset += inertiaDelta;
				m_scrollVelocity *= FloatMath.Pow(InertiaDampingPerFrame, Time.deltaTime / ReferenceFrameSeconds);
				PlaceButtons(ExtendedScrollList.Action.Place);
			}
			SetBorderStates();
			if (m_updatePlacement)
			{
				PlaceButtons(ExtendedScrollList.Action.Place);
				m_updatePlacement = false;
			}
		}

		public void Clear()
		{
			foreach (GameObject buttonObject in m_buttons)
			{
				Destroy(buttonObject);
			}
			m_buttons.Clear();
		}

		private void OnDrawGizmos()
		{
			if (m_buttonPrefab)
			{
				PlaceButtons(ExtendedScrollList.Action.DrawGizmos);
			}
			if (!Application.isPlaying && m_fillScreenWidth)
			{
				float boundsHeight = 1f;
				if (m_leftButton)
				{
					boundsHeight = m_leftButton.transform.Find("Button").GetComponent<Collider>().bounds.size.y;
				}
				float screenLeftEdge = -ReferenceHalfScreenWidth + m_leftMargin;
				float screenRightEdge = ReferenceHalfScreenWidth + m_rightMargin;
				Vector3 boundsCenter = transform.position;
				boundsCenter.x = 0.5f * (screenLeftEdge + screenRightEdge);
				Gizmos.DrawWireCube(boundsCenter, new Vector3(screenRightEdge - screenLeftEdge, boundsHeight, 0f));
			}
		}

		private void SetBorderStates()
		{
			float contentLeftEdge = ContentLeftEdgeFactor * (float)m_horizontalCount * m_offset.x;
			float halfViewportWidth = ScreenWidth() * 0.5f;
			if (contentLeftEdge > -halfViewportWidth)
			{
				if (m_leftButton.activeInHierarchy || m_rightButton.activeInHierarchy)
				{
					if (m_scrollOffset != 0f || m_scrollVelocity != 0f)
					{
						m_scrollOffset = 0f;
						m_scrollVelocity = 0f;
						PlaceButtons(ExtendedScrollList.Action.Place);
					}
					m_leftButton.SetActive(false);
					m_rightButton.SetActive(false);
					m_canScroll = false;
				}
			}
			else if (!m_leftButton.activeInHierarchy || !m_rightButton.activeInHierarchy)
			{
				m_leftButton.SetActive(true);
				EnableScrollButtonLeft(true);
				m_rightButton.SetActive(true);
				EnableScrollButtonRight(true);
				m_canScroll = true;
			}
			if (m_canScroll)
			{
				float currentLeftEdge = contentLeftEdge - m_scrollOffset;
				float leftScrollLimit = -halfViewportWidth + m_scrollButtonWidth;
				if (currentLeftEdge - leftScrollLimit > BorderTolerance)
				{
					m_scrollOffset = contentLeftEdge - leftScrollLimit;
					m_scrollVelocity = 0f;
					EnableScrollButtonLeft(false);
					m_onLeftBorder = true;
					PlaceButtons(ExtendedScrollList.Action.Place);
				}
				else if (!m_onLeftBorder)
				{
					EnableScrollButtonLeft(true);
				}
				float contentRightEdge = -contentLeftEdge;
				float currentRightEdge = contentRightEdge - m_scrollOffset;
				float rightScrollLimit = halfViewportWidth - m_scrollButtonWidth;
				if (currentRightEdge - rightScrollLimit < -BorderTolerance)
				{
					m_scrollOffset = contentRightEdge - rightScrollLimit;
					m_scrollVelocity = 0f;
					EnableScrollButtonRight(false);
					m_onRightBorder = true;
					PlaceButtons(ExtendedScrollList.Action.Place);
				}
				else if (!m_onRightBorder)
				{
					EnableScrollButtonRight(true);
				}
			}
			else
			{
				m_scrollOffset = 0f;
			}
		}

		private void EnableScrollButtonLeft(bool enable)
		{
			if (m_isLeftEnabled != enable)
			{
				m_isLeftEnabled = enable;
				EnableRendererRecursively(m_leftButton, enable);
			}
		}

		private void EnableScrollButtonRight(bool enable)
		{
			if (m_isRightEnabled != enable)
			{
				m_isRightEnabled = enable;
				EnableRendererRecursively(m_rightButton, enable);
			}
		}

		private void EnableRendererRecursively(GameObject obj, bool enable)
		{
			Renderer rendererComponent = obj.GetComponent<Renderer>();
			if (rendererComponent)
			{
				rendererComponent.enabled = enable;
			}
			Collider colliderComponent = obj.GetComponent<Collider>();
			if (colliderComponent)
			{
				colliderComponent.enabled = enable;
			}
			for (int childIndex = 0; childIndex < obj.transform.childCount; childIndex++)
			{
				EnableRendererRecursively(obj.transform.GetChild(childIndex).gameObject, enable);
			}
		}

		private void PlaceScrollButtons()
		{
			Vector3 scrollButtonPosition = m_scrollButtonOffset.transform.localPosition;
			if (m_usedRows > 1)
			{
				scrollButtonPosition.y = 0.5f * (float)(m_usedRows - 1) * m_offset.y;
			}
			else
			{
				scrollButtonPosition.y = 0f;
			}
			float halfViewportWidth = ScreenWidth() * 0.5f;
			Vector3 buttonPosition = m_leftButton.transform.localPosition;
			buttonPosition.x = -halfViewportWidth + m_scrollButtonWidth * 0.5f;
			m_leftButton.transform.localPosition = buttonPosition;
			buttonPosition = m_rightButton.transform.localPosition;
			buttonPosition.x = halfViewportWidth - m_scrollButtonWidth * 0.5f;
			m_rightButton.transform.localPosition = buttonPosition;
			m_scrollButtonOffset.transform.localPosition = scrollButtonPosition;
		}

		private void PlaceButtons(Action action)
		{
			if (action == ExtendedScrollList.Action.Place)
			{
				m_horizontalCount = m_buttons.Count;
				m_scrollAreaWidth = ScreenWidth() - ScrollButtonsWidthFactor * m_scrollButtonWidth;
				int visibleColumns = (int)m_scrollAreaWidth / (int)m_offset.x - ReservedColumns;
				if (m_horizontalCount > visibleColumns)
				{
					m_usedRows = m_maxRows;
					m_horizontalCount = m_horizontalCount / m_usedRows + ((m_horizontalCount % m_usedRows != 0) ? 1 : 0);
				}
				else
				{
					m_usedRows = 1;
				}
				PlaceScrollButtons();
			}
			int columnIndex = 0;
			int rowIndex = 0;
			Vector3 firstButtonPosition = transform.position;
			firstButtonPosition.x -= 0.5f * ((float)(m_horizontalCount - 1) * m_offset.x) + m_scrollOffset;
			firstButtonPosition.y -= 0.5f * m_buttonPrefab.GetComponent<Sprite>().Size.y;
			firstButtonPosition.y += (float)(m_usedRows - 1) * m_offset.y;
			Vector3 buttonPosition = firstButtonPosition;
			int buttonCount = count;
			if (action == ExtendedScrollList.Action.Place)
			{
				buttonCount = m_buttons.Count;
			}
			for (int buttonIndex = 0; buttonIndex < buttonCount; buttonIndex++)
			{
				if (action == ExtendedScrollList.Action.Place)
				{
					m_buttons[buttonIndex].transform.position = buttonPosition;
				}
				else
				{
					Gizmos.DrawWireCube(buttonPosition, m_buttonPrefab.GetComponent<Sprite>().Size);
				}
				buttonPosition.x += m_offset.x;
				columnIndex++;
				if (columnIndex >= m_horizontalCount)
				{
					columnIndex = 0;
					buttonPosition.x = firstButtonPosition.x;
					buttonPosition.y -= m_offset.y;
					rowIndex++;
					if (rowIndex >= m_usedRows)
					{
						buttonPosition = new Vector3(OffscreenX, 0f, 0f);
					}
				}
			}
		}

		private void OnEnable()
		{
			ScreenWidth();
			m_isLeftEnabled = (m_isRightEnabled = true);
			EnableScrollButtonLeft(false);
			EnableScrollButtonRight(false);
			SetBorderStates();
		}

		[FormerlySerializedAs("leftButton")]
		[SerializeField]
		private GameObject m_leftButton;

		[FormerlySerializedAs("rightButton")]
		[SerializeField]
		private GameObject m_rightButton;

		[FormerlySerializedAs("scrollButtonOffset")]
		[SerializeField]
		private GameObject m_scrollButtonOffset;

		[FormerlySerializedAs("buttonPrefab")]
		[SerializeField]
		private GameObject m_buttonPrefab;

		[FormerlySerializedAs("horizontalCount")]
		[SerializeField]
		private int m_horizontalCount = DefaultHorizontalCount;

		[FormerlySerializedAs("offset")]
		[SerializeField]
		private Vector2 m_offset = new Vector2(DefaultButtonSpacing, DefaultButtonSpacing);

		[SerializeField]
		private int count = DefaultCount;

		[FormerlySerializedAs("maxRows")]
		[SerializeField]
		private int m_maxRows = 1;

		[FormerlySerializedAs("fillScreenWidth")]
		[SerializeField]
		private bool m_fillScreenWidth = true;

		[FormerlySerializedAs("leftMargin")]
		[SerializeField]
		private float m_leftMargin;

		[FormerlySerializedAs("rightMargin")]
		[SerializeField]
		private float m_rightMargin;

		private WidgetListener m_listener;

		private List<GameObject> m_buttons = new List<GameObject>();

		private bool m_dragging;

		private bool m_dragDirectionDetected;

		private bool m_dragLocked;

		private Vector3 m_dragStart;

		private float m_scrollOffsetAtDragStart;

		private float m_scrollOffset;

		private float m_scrollTargetOffset;

		private float m_scrollTargetStart;

		private bool m_scrollTargetSet;

		private float m_scrollTargetSetTime;

		private float m_scrollVelocity;

		private Queue<ScrollInfo> m_scrollHistory = new Queue<ScrollInfo>();

		private bool m_canScroll = true;

		private float m_scrollButtonWidth;

		private float m_scrollAreaWidth;

		private bool m_onLeftBorder;

		private bool m_onRightBorder;

		private bool m_updatePlacement;

		private int m_usedRows = 1;

		private float m_buttonScale = 1f;

		private float m_screenWidth = -1f;

		private bool m_isLeftEnabled;

		private bool m_isRightEnabled;

		private bool started;

		private bool m_marginShiftApplied;

		private int m_lastScreenWidth;

		private int m_lastScreenHeight;

		private enum Action
		{
			Place,
			DrawGizmos
		}

		private struct ScrollInfo
		{
			public ScrollInfo(float time, float offset)
			{
				this.time = time;
				this.offset = offset;
			}

			public float time;

			public float offset;
		}
	}
}
