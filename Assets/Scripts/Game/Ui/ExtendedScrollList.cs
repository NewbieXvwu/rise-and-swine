using System.Collections.Generic;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class ExtendedScrollList : Widget, WidgetListener
	{
		public int UsedRows
		{
			get
			{
				return usedRows;
			}
		}

		public void SetButtonScale(float buttonScale)
		{
			this.buttonScale = buttonScale;
			offset *= buttonScale;
		}

		public void SetMaxRows(int rows)
		{
			maxRows = rows;
		}

		public void ScrollLeft()
		{
			scrollTargetOffset = scrollOffset - 0.5f * scrollAreaWidth;
			updatePlacement = true;
			onRightBorder = false;
			float contentLeftEdge = -0.5f * (float)horizontalCount * offset.x;
			float halfViewportWidth = ScreenWidth() * 0.5f;
			float targetLeftEdge = contentLeftEdge - scrollTargetOffset;
			float leftScrollLimit = -halfViewportWidth + scrollButtonWidth;
			if (Mathf.Abs(targetLeftEdge - leftScrollLimit) < 3f)
			{
				scrollTargetOffset -= 3f;
			}
			if (targetLeftEdge > leftScrollLimit)
			{
				scrollTargetOffset = contentLeftEdge - leftScrollLimit - 0.01f;
			}
			scrollTargetSet = true;
			scrollTargetStart = scrollOffset;
			scrollTargetSetTime = Time.time;
		}

		public void ScrollRight()
		{
			scrollTargetOffset = scrollOffset + 0.5f * scrollAreaWidth;
			updatePlacement = true;
			onLeftBorder = false;
			float contentRightEdge = 0.5f * (float)horizontalCount * offset.x;
			float halfViewportWidth = ScreenWidth() * 0.5f;
			float targetRightEdge = contentRightEdge - scrollTargetOffset;
			float rightScrollLimit = halfViewportWidth - scrollButtonWidth;
			if (Mathf.Abs(targetRightEdge - rightScrollLimit) < 3f)
			{
				scrollTargetOffset += 3f;
			}
			if (targetRightEdge < rightScrollLimit)
			{
				scrollTargetOffset = contentRightEdge - rightScrollLimit + 0.01f;
			}
			scrollTargetSet = true;
			scrollTargetStart = scrollOffset;
			scrollTargetSetTime = Time.time;
		}

		public override void SetListener(WidgetListener listener)
		{
			m_listener = listener;
		}

		protected override void OnInput(InputEvent input)
		{
			if (input.type == InputEvent.EventType.Press && canScroll)
			{
				dragging = true;
				dragStart = Singleton<GuiManager>.Instance.FindCamera().ScreenToWorldPoint(GuiManager.GetPointer().position);
				scrollOffsetAtDragStart = scrollOffset;
				dragDirectionDetected = false;
				dragLocked = false;
			}
		}

		public GameObject FindButton(object dragObject)
		{
			foreach (GameObject buttonObject in buttons)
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
			foreach (GameObject buttonObject in buttons)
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
			foreach (GameObject buttonObject in buttons)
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
				EventManager.Send(new PartSelectedEvent((targetObject as ConstructionUI.PartDesc).part.m_partType));
			}
		}

		public void ResetSelection()
		{
			foreach (GameObject buttonObject in buttons)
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
			button.transform.localScale *= buttonScale;
			button.SetListener(this);
			buttons.Add(button.gameObject);
			PlaceButtons(ExtendedScrollList.Action.Place);
		}

		public void RemoveButton(Widget button)
		{
			button.SetListener(null);
			buttons.Remove(button.gameObject);
			Destroy(button.gameObject);
			PlaceButtons(ExtendedScrollList.Action.Place);
		}

		private float ScreenWidth()
		{
			if (fillScreenWidth)
			{
				return 20f * (float)Screen.width / (float)Screen.height - leftMargin - rightMargin;
			}
			if (screenWidth <= 0f)
			{
				float leftButtonMinX = leftButton.transform.Find("Button").GetComponent<Collider>().bounds.min.x;
				float rightButtonMaxX = rightButton.transform.Find("Button").GetComponent<Collider>().bounds.max.x;
				screenWidth = Mathf.Abs(leftButtonMinX - rightButtonMaxX);
			}
			return screenWidth;
		}

		private void Start()
		{
			Vector3 leftButtonSize = leftButton.transform.Find("Button").GetComponent<Sprite>().Size;
			scrollButtonWidth = Mathf.Abs((leftButton.transform.Find("Button").transform.rotation * leftButtonSize).x);
			if (fillScreenWidth)
			{
				float halfContentWidth = (float)horizontalCount * offset.x * 0.5f;
				if (halfContentWidth > 10f * (float)Screen.width / (float)Screen.height - leftMargin - rightMargin)
				{
					marginShiftApplied = true;
					Vector3 layoutPosition = transform.localPosition;
					layoutPosition.x += 0.5f * leftMargin;
					layoutPosition.x -= 0.5f * rightMargin;
					transform.localPosition = layoutPosition;
					layoutPosition = scrollButtonOffset.transform.localPosition;
					layoutPosition.x += 0.5f * leftMargin;
					layoutPosition.x -= 0.5f * rightMargin;
					scrollButtonOffset.transform.localPosition = layoutPosition;
				}
			}
			scrollAreaWidth = ScreenWidth() - 2.5f * scrollButtonWidth;
			float contentLeftEdge = -0.5f * (float)horizontalCount * offset.x;
			float halfViewportWidth = ScreenWidth() * 0.5f;
			float leftScrollLimit = -halfViewportWidth + scrollButtonWidth;
			scrollOffset = contentLeftEdge - leftScrollLimit - 0.01f;
			SetBorderStates();
			lastScreenWidth = Screen.width;
			lastScreenHeight = Screen.height;
			started = true;
		}

		// The list was laid out for the window size at Start(); re-run that layout
		// when the window is resized (e.g. while the shop is open) instead of keeping
		// stale margins, scroll limits and button positions.
		private void OnScreenResized()
		{
			if (fillScreenWidth)
			{
				float halfContentWidth = (float)horizontalCount * offset.x * 0.5f;
				bool needsMarginShift = halfContentWidth > 10f * (float)Screen.width / (float)Screen.height - leftMargin - rightMargin;
				if (needsMarginShift != marginShiftApplied)
				{
					float marginShift = (!needsMarginShift) ? (-(0.5f * leftMargin - 0.5f * rightMargin)) : (0.5f * leftMargin - 0.5f * rightMargin);
					Vector3 layoutPosition = transform.localPosition;
					layoutPosition.x += marginShift;
					transform.localPosition = layoutPosition;
					layoutPosition = scrollButtonOffset.transform.localPosition;
					layoutPosition.x += marginShift;
					scrollButtonOffset.transform.localPosition = layoutPosition;
					marginShiftApplied = needsMarginShift;
				}
			}
			scrollAreaWidth = ScreenWidth() - 2.5f * scrollButtonWidth;
			scrollTargetSet = false;
			scrollVelocity = 0f;
			onLeftBorder = false;
			onRightBorder = false;
			PlaceButtons(ExtendedScrollList.Action.Place);
			SetBorderStates();
		}

		// Two-finger trackpad swipes (either axis) and the mouse wheel scroll the list
		// while the pointer is over it.
		private void HandleScrollInput()
		{
			if (!canScroll || dragging || Singleton<InputManager>.Instance.UsesTouchInput)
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
			float worldScrollDelta = (!TrackpadInput.IsPreciseScroll) ? (dominantDelta * offset.x) : (TrackpadInput.LinesToPixels(dominantDelta) * 2f * guiCamera.orthographicSize / (float)Screen.height);
			scrollOffset -= worldScrollDelta;
			scrollVelocity = 0f;
			scrollTargetSet = false;
			onLeftBorder = false;
			onRightBorder = false;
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
			float buttonHeight = buttonPrefab.GetComponent<Sprite>().Size.y;
			float rowSpacing = Mathf.Max(offset.y, buttonHeight);
			float contentCenterY = transform.position.y - 0.5f * buttonHeight + 0.5f * (float)(usedRows - 1) * offset.y;
			float contentHalfHeight = 0.5f * (float)usedRows * rowSpacing;
			return Mathf.Abs(pointerWorld.y - contentCenterY) <= contentHalfHeight && Mathf.Abs(pointerWorld.x - transform.position.x) <= 0.5f * ScreenWidth();
		}

		private void Update()
		{
			if (started && (lastScreenWidth != Screen.width || lastScreenHeight != Screen.height))
			{
				lastScreenWidth = Screen.width;
				lastScreenHeight = Screen.height;
				OnScreenResized();
			}
			HandleScrollInput();
			if (scrollTargetSet)
			{
				float targetProgress = Mathf.Abs(scrollTargetStart - scrollTargetOffset) / (0.5f * scrollAreaWidth);
				if (targetProgress < 0.1f)
				{
					targetProgress = 0.1f;
				}
				float easedProgress = RiseAndSwine.Core.FloatMath.Pow(4f * (Time.time - scrollTargetSetTime) / targetProgress, 1f);
				if (easedProgress > 1f)
				{
					easedProgress = 1f;
					scrollTargetSet = false;
				}
				scrollOffset = Mathf.Lerp(scrollTargetStart, scrollTargetOffset, easedProgress);
				PlaceButtons(ExtendedScrollList.Action.Place);
			}
			if (dragging)
			{
				Vector3 pointerWorldPosition = Singleton<GuiManager>.Instance.FindCamera().ScreenToWorldPoint(GuiManager.GetPointer().position);
				if (dragDirectionDetected && dragLocked)
				{
					float dragDeltaX = dragStart.x - pointerWorldPosition.x;
					if (dragDeltaX != 0f)
					{
						onLeftBorder = false;
						onRightBorder = false;
					}
					scrollOffset = scrollOffsetAtDragStart + dragDeltaX;
					while (scrollHistory.Count > 0)
					{
						ScrollInfo historyEntry = scrollHistory.Peek();
						if (historyEntry.time >= Time.time - 0.1f)
						{
							float historyAge = Time.time - historyEntry.time;
							if (historyAge > 0f)
							{
								scrollVelocity = (scrollOffset - historyEntry.offset) / historyAge;
							}
							break;
						}
						scrollHistory.Dequeue();
					}
					scrollHistory.Enqueue(new ScrollInfo(Time.time, scrollOffset));
					PlaceButtons(ExtendedScrollList.Action.Place);
				}
				if (!dragDirectionDetected && Vector3.Distance(dragStart, pointerWorldPosition) > 0.5f)
				{
					dragDirectionDetected = true;
					bool isVerticalDrag = Mathf.Abs(dragStart.x - pointerWorldPosition.x) < 2.5f * (pointerWorldPosition.y - dragStart.y);
					if (isVerticalDrag)
					{
						dragging = false;
					}
					else
					{
						dragLocked = true;
					}
				}
				if (GuiManager.GetPointer().up || (dragDirectionDetected && !dragLocked))
				{
					dragging = false;
				}
			}
			else if (Mathf.Abs(scrollVelocity) > 0.01f)
			{
				float inertiaDelta = Time.deltaTime * scrollVelocity;
				if (inertiaDelta != 0f)
				{
					onLeftBorder = false;
					onRightBorder = false;
				}
				scrollOffset += inertiaDelta;
				scrollVelocity *= RiseAndSwine.Core.FloatMath.Pow(0.9f, Time.deltaTime / 0.0166666675f);
				PlaceButtons(ExtendedScrollList.Action.Place);
			}
			SetBorderStates();
			if (updatePlacement)
			{
				PlaceButtons(ExtendedScrollList.Action.Place);
				updatePlacement = false;
			}
		}

		public void Clear()
		{
			foreach (GameObject buttonObject in buttons)
			{
				Destroy(buttonObject);
			}
			buttons.Clear();
		}

		private void OnDrawGizmos()
		{
			if (buttonPrefab)
			{
				PlaceButtons(ExtendedScrollList.Action.DrawGizmos);
			}
			if (!Application.isPlaying && fillScreenWidth)
			{
				float boundsHeight = 1f;
				if (leftButton)
				{
					boundsHeight = leftButton.transform.Find("Button").GetComponent<Collider>().bounds.size.y;
				}
				float screenLeftEdge = -13.333333f + leftMargin;
				float screenRightEdge = 13.333333f + rightMargin;
				Vector3 boundsCenter = transform.position;
				boundsCenter.x = 0.5f * (screenLeftEdge + screenRightEdge);
				Gizmos.DrawWireCube(boundsCenter, new Vector3(screenRightEdge - screenLeftEdge, boundsHeight, 0f));
			}
		}

		private void SetBorderStates()
		{
			float contentLeftEdge = -0.5f * (float)horizontalCount * offset.x;
			float halfViewportWidth = ScreenWidth() * 0.5f;
			if (contentLeftEdge > -halfViewportWidth)
			{
				if (leftButton.activeInHierarchy || rightButton.activeInHierarchy)
				{
					if (scrollOffset != 0f || scrollVelocity != 0f)
					{
						scrollOffset = 0f;
						scrollVelocity = 0f;
						PlaceButtons(ExtendedScrollList.Action.Place);
					}
					leftButton.SetActive(false);
					rightButton.SetActive(false);
					canScroll = false;
				}
			}
			else if (!leftButton.activeInHierarchy || !rightButton.activeInHierarchy)
			{
				leftButton.SetActive(true);
				EnableScrollButtonLeft(true);
				rightButton.SetActive(true);
				EnableScrollButtonRight(true);
				canScroll = true;
			}
			if (canScroll)
			{
				float currentLeftEdge = contentLeftEdge - scrollOffset;
				float leftScrollLimit = -halfViewportWidth + scrollButtonWidth;
				if (currentLeftEdge - leftScrollLimit > 0.001f)
				{
					scrollOffset = contentLeftEdge - leftScrollLimit;
					scrollVelocity = 0f;
					EnableScrollButtonLeft(false);
					onLeftBorder = true;
					PlaceButtons(ExtendedScrollList.Action.Place);
				}
				else if (!onLeftBorder)
				{
					EnableScrollButtonLeft(true);
				}
				float contentRightEdge = -contentLeftEdge;
				float currentRightEdge = contentRightEdge - scrollOffset;
				float rightScrollLimit = halfViewportWidth - scrollButtonWidth;
				if (currentRightEdge - rightScrollLimit < -0.001f)
				{
					scrollOffset = contentRightEdge - rightScrollLimit;
					scrollVelocity = 0f;
					EnableScrollButtonRight(false);
					onRightBorder = true;
					PlaceButtons(ExtendedScrollList.Action.Place);
				}
				else if (!onRightBorder)
				{
					EnableScrollButtonRight(true);
				}
			}
			else
			{
				scrollOffset = 0f;
			}
		}

		private void EnableScrollButtonLeft(bool enable)
		{
			if (isLeftEnabled != enable)
			{
				isLeftEnabled = enable;
				EnableRendererRecursively(leftButton, enable);
			}
		}

		private void EnableScrollButtonRight(bool enable)
		{
			if (isRightEnabled != enable)
			{
				isRightEnabled = enable;
				EnableRendererRecursively(rightButton, enable);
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
			Vector3 scrollButtonPosition = scrollButtonOffset.transform.localPosition;
			if (usedRows > 1)
			{
				scrollButtonPosition.y = 0.5f * (float)(usedRows - 1) * offset.y;
			}
			else
			{
				scrollButtonPosition.y = 0f;
			}
			float halfViewportWidth = ScreenWidth() * 0.5f;
			Vector3 buttonPosition = leftButton.transform.localPosition;
			buttonPosition.x = -halfViewportWidth + scrollButtonWidth * 0.5f;
			leftButton.transform.localPosition = buttonPosition;
			buttonPosition = rightButton.transform.localPosition;
			buttonPosition.x = halfViewportWidth - scrollButtonWidth * 0.5f;
			rightButton.transform.localPosition = buttonPosition;
			scrollButtonOffset.transform.localPosition = scrollButtonPosition;
		}

		private void PlaceButtons(Action action)
		{
			if (action == ExtendedScrollList.Action.Place)
			{
				horizontalCount = buttons.Count;
				scrollAreaWidth = ScreenWidth() - 2.5f * scrollButtonWidth;
				int visibleColumns = (int)scrollAreaWidth / (int)offset.x - 3;
				if (horizontalCount > visibleColumns)
				{
					usedRows = maxRows;
					horizontalCount = horizontalCount / usedRows + ((horizontalCount % usedRows != 0) ? 1 : 0);
				}
				else
				{
					usedRows = 1;
				}
				PlaceScrollButtons();
			}
			int columnIndex = 0;
			int rowIndex = 0;
			Vector3 firstButtonPosition = transform.position;
			firstButtonPosition.x -= 0.5f * ((float)(horizontalCount - 1) * offset.x) + scrollOffset;
			firstButtonPosition.y -= 0.5f * buttonPrefab.GetComponent<Sprite>().Size.y;
			firstButtonPosition.y += (float)(usedRows - 1) * offset.y;
			Vector3 buttonPosition = firstButtonPosition;
			int buttonCount = count;
			if (action == ExtendedScrollList.Action.Place)
			{
				buttonCount = buttons.Count;
			}
			for (int buttonIndex = 0; buttonIndex < buttonCount; buttonIndex++)
			{
				if (action == ExtendedScrollList.Action.Place)
				{
					buttons[buttonIndex].transform.position = buttonPosition;
				}
				else
				{
					Gizmos.DrawWireCube(buttonPosition, buttonPrefab.GetComponent<Sprite>().Size);
				}
				buttonPosition.x += offset.x;
				columnIndex++;
				if (columnIndex >= horizontalCount)
				{
					columnIndex = 0;
					buttonPosition.x = firstButtonPosition.x;
					buttonPosition.y -= offset.y;
					rowIndex++;
					if (rowIndex >= usedRows)
					{
						buttonPosition = new Vector3(100000f, 0f, 0f);
					}
				}
			}
		}

		private void OnEnable()
		{
			ScreenWidth();
			isLeftEnabled = (isRightEnabled = true);
			EnableScrollButtonLeft(false);
			EnableScrollButtonRight(false);
			SetBorderStates();
		}

		public GameObject leftButton;

		public GameObject rightButton;

		public GameObject scrollButtonOffset;

		public GameObject buttonPrefab;

		public int horizontalCount = 10;

		public Vector2 offset = new Vector2(10f, 10f);

		public int count = 20;

		public int maxRows = 1;

		public bool fillScreenWidth = true;

		public float leftMargin;

		public float rightMargin;

		public WidgetListener m_listener;

		private List<GameObject> buttons = new List<GameObject>();

		private bool dragging;

		private bool dragDirectionDetected;

		private bool dragLocked;

		private Vector3 dragStart;

		private float scrollOffsetAtDragStart;

		private float scrollOffset;

		private float scrollTargetOffset;

		private float scrollTargetStart;

		private bool scrollTargetSet;

		private float scrollTargetSetTime;

		private float scrollVelocity;

		private Queue<ScrollInfo> scrollHistory = new Queue<ScrollInfo>();

		private bool canScroll = true;

		private float scrollButtonWidth;

		private float scrollAreaWidth;

		private bool onLeftBorder;

		private bool onRightBorder;

		private bool updatePlacement;

		private int usedRows = 1;

		private float buttonScale = 1f;

		private float screenWidth = -1f;

		private bool isLeftEnabled;

		private bool isRightEnabled;

		private bool started;

		private bool marginShiftApplied;

		private int lastScreenWidth;

		private int lastScreenHeight;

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
