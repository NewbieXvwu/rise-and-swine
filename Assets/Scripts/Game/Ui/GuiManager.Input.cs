using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Presentation;
using RiseAndSwine.Replay;
using UnityEngine;
using UnityEngine.InputSystem;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace RiseAndSwine.Ui
{
	public partial class GuiManager
	{
		public void GrabPointer(object obj)
		{
			GuiManager.pointerGrabCount++;
			m_pointerGrabList.Add(obj);
		}

		public void ReleasePointer(object obj)
		{
			GuiManager.pointerGrabCount--;
			m_pointerGrabList.Remove(obj);
		}

		public void ResetFocus()
		{
			foreach (FocusData focusData in m_focusData)
			{
				if (focusData.mouseOver != null)
				{
					focusData.mouseOver.SendInput(new InputEvent(InputEvent.EventType.MouseLeave, InputManager.MousePosition));
					focusData.mouseOver = null;
				}
				focusData.target = null;
				focusData.fingerId = -1;
				focusData.primary = false;
			}
		}

		private void MouseInput()
		{
			FocusData focusData = m_focusData[0];
			focusData.primary = true;
			var mouse = Mouse.current;
			var primaryButton = mouse?.leftButton;
			var secondaryButton = mouse?.rightButton;
			bool pressed = primaryButton?.isPressed == true;
			bool released = primaryButton?.wasReleasedThisFrame == true;
			PointerInput(0, true, primaryButton?.wasPressedThisFrame == true, released, pressed, InputManager.MousePosition, 0, focusData, m_pointers[0]);
			m_pointers[0].secondaryDown = secondaryButton?.wasPressedThisFrame == true;
			m_pointers[0].secondaryUp = secondaryButton?.wasReleasedThisFrame == true;
			m_pointers[0].secondaryDragging = secondaryButton?.isPressed == true;
			if (pressed || released)
			{
				m_touchCount = 1;
			}
			else
			{
				m_touchCount = 0;
			}
		}

		private void TouchInput()
		{
			m_touchCount = 0;
			for (int pointerIndex = 0; pointerIndex < m_touchIds.Count; pointerIndex++)
			{
				int touchIndex = FindTouch(pointerIndex);
				if (touchIndex != -1)
				{
					Touch touch = Touch.activeTouches[touchIndex];
					m_touchIds[pointerIndex] = touch.touchId;
					bool ended = touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled;
					FocusData focusData = GetFocusData(touch.touchId);
					if (pointerIndex == 0)
					{
						focusData.primary = true;
					}
					PointerInput(pointerIndex, true, touch.phase == TouchPhase.Began, ended, !ended, touch.screenPosition, touch.touchId, focusData, m_pointers[pointerIndex]);
					m_touchCount++;
				}
				else
				{
					m_touchIds[pointerIndex] = -1;
					PointerInput(pointerIndex, false, false, false, false, Vector3.zero, -1, null, m_pointers[pointerIndex]);
				}
			}
		}

		private FocusData GetFocusData(int fingerId)
		{
			for (int focusIndex = 0; focusIndex < m_focusData.Count; focusIndex++)
			{
				if (m_focusData[focusIndex].fingerId == fingerId)
				{
					return m_focusData[focusIndex];
				}
			}
			for (int freeSlotIndex = 0; freeSlotIndex < m_focusData.Count; freeSlotIndex++)
			{
				if (m_focusData[freeSlotIndex].fingerId == -1)
				{
					m_focusData[freeSlotIndex].fingerId = fingerId;
					return m_focusData[freeSlotIndex];
				}
			}
			return new FocusData();
		}

		private int FindTouch(int touchIdIndex)
		{
			int matchIndex = -1;
			for (int activeTouchIndex = 0; activeTouchIndex < Touch.activeTouches.Count; activeTouchIndex++)
			{
				Touch touch = Touch.activeTouches[activeTouchIndex];
				if (m_touchIds[touchIdIndex] == -1 || m_touchIds[touchIdIndex] == touch.touchId)
				{
					bool claimed = false;
					for (int earlierPointerIndex = 0; earlierPointerIndex < touchIdIndex; earlierPointerIndex++)
					{
						if (touch.touchId == m_touchIds[earlierPointerIndex])
						{
							claimed = true;
							break;
						}
					}
					if (!claimed)
					{
						matchIndex = activeTouchIndex;
						break;
					}
				}
			}
			return matchIndex;
		}

		private bool OverlayCapturesPointer(bool usesTouchInput)
		{
			if (!usesTouchInput)
			{
				return DesktopSettingsPanel.CapturesPointer(InputManager.MousePosition);
			}
			if (DesktopSettingsPanel.IsOpen)
			{
				return true;
			}
			for (int touchIndex = 0; touchIndex < Touch.activeTouches.Count; touchIndex++)
			{
				if (DesktopSettingsPanel.CapturesPointer(Touch.activeTouches[touchIndex].screenPosition))
				{
					return true;
				}
			}
			return false;
		}

		private void ClearPointers()
		{
			m_touchCount = 0;
			m_doubleClickActive = false;
			for (int pointerIndex = 0; pointerIndex < m_pointers.Count; pointerIndex++)
			{
				Pointer pointer = m_pointers[pointerIndex];
				pointer.touching = false;
				pointer.down = false;
				pointer.up = false;
				pointer.dragging = false;
				pointer.secondaryDown = false;
				pointer.secondaryUp = false;
				pointer.secondaryDragging = false;
				pointer.doubleClick = false;
				pointer.onWidget = false;
				pointer.touchUsed = false;
				pointer.widget = null;
			}
		}

		private void HandleDoubleClick()
		{
			if (m_touchCount == 1)
			{
				Pointer pointer = m_pointers[0];
				if (pointer.secondaryDragging)
				{
					m_doubleClickActive = false;
				}
				else if (!m_doubleClickActive)
				{
					if (pointer.up)
					{
						m_doubleClickActive = true;
						m_doubleClickStartTime = Time.time;
						m_doubleClickPosition = pointer.position;
					}
				}
				else if (pointer.up)
				{
					// 100 logical pixels, i.e. 200 physical pixels on a 2x Retina display.
					float doubleClickDistance = DisplayMetrics.Scale(DoubleClickLogicalPixels);
					if (Time.time - m_doubleClickStartTime < DoubleClickSeconds && (pointer.position - m_doubleClickPosition).sqrMagnitude < doubleClickDistance * doubleClickDistance)
					{
						m_doubleClickActive = false;
						pointer.doubleClick = true;
					}
					else
					{
						m_doubleClickActive = true;
						m_doubleClickStartTime = Time.time;
						m_doubleClickPosition = pointer.position;
					}
				}
			}
			else if (m_touchCount > 1)
			{
				m_doubleClickActive = false;
			}
		}

		private void PointerInput(int pointerIndex, bool touching, bool pointerDown, bool pointerUp, bool dragging, Vector3 position, int fingerId, FocusData focus, Pointer pointer)
		{
			Widget widget = RayCast(position);
			pointer.touching = touching;
			pointer.down = pointerDown;
			pointer.up = pointerUp;
			pointer.dragging = dragging;
			pointer.position = position;
			pointer.fingerId = fingerId;
			pointer.onWidget = (widget != null);
			pointer.widget = widget;
			pointer.doubleClick = false;
			if (widget && pointerDown)
			{
				pointer.touchUsed = true;
			}
			else if (pointerUp || !touching)
			{
				pointer.touchUsed = false;
			}
			if (widget != null && focus != null && !focus.primary && !widget.AllowMultitouch())
			{
				widget = null;
			}
			if (pointerDown)
			{
				if (widget)
				{
					focus.target = widget;
					focus.target.SendInput(new InputEvent(InputEvent.EventType.Press, position));
				}
				else
				{
					focus.target = null;
				}
			}
			if (pointerUp)
			{
				if (widget && widget == focus.target)
				{
					widget.SendInput(new InputEvent(InputEvent.EventType.Release, position));
				}
				focus.target = null;
			}
			if (touching)
			{
				if (widget != null && focus.mouseOver != widget && (focus.target == null || focus.target == widget))
				{
					if (focus.mouseOver != null)
					{
						focus.mouseOver.SendInput(new InputEvent(InputEvent.EventType.MouseLeave, position));
					}
					focus.mouseOver = widget;
					widget.SendInput(new InputEvent(InputEvent.EventType.MouseEnter, position));
					if (widget == focus.target && !pointerDown)
					{
						widget.SendInput(new InputEvent(InputEvent.EventType.MouseReturn, position));
					}
				}
				if (focus.mouseOver != null && widget != focus.mouseOver)
				{
					focus.mouseOver.SendInput(new InputEvent(InputEvent.EventType.MouseLeave, position));
					focus.mouseOver = null;
				}
			}
			if (pointerUp)
			{
				if (focus.mouseOver != null)
				{
					focus.mouseOver.SendInput(new InputEvent(InputEvent.EventType.MouseLeave, InputManager.MousePosition));
				}
				focus.mouseOver = null;
				focus.target = null;
				focus.fingerId = -1;
				focus.primary = false;
			}
			if (focus != null && focus.target != null)
			{
				focus.target.SendInput(new InputEvent(InputEvent.EventType.Drag, position));
			}
		}
	}
}
