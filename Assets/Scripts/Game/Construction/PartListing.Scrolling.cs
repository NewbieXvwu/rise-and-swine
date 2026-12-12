using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Construction
{
	public partial class PartListing
	{
		private float MoveLimit
		{
			get
			{
				return WPFMonoBehaviour.hudCamera.orthographicSize * (float)Screen.width / (float)Screen.height - sideMargin;
			}
		}

		private float RightLimit
		{
			get
			{
				return -MoveLimit;
			}
		}

		private float LeftLimit
		{
			get
			{
				if (RightLimit < -(totalWidth - MoveLimit))
				{
					return RightLimit;
				}
				return -(totalWidth - MoveLimit);
			}
		}

		public float LastMovement
		{
			get
			{
				return lastMovement;
			}
		}

		public void SetRelativePosition(float x)
		{
			scrollDeltaX = 0f;
			targetPosition = GetTargetPosition(-Mathf.Abs(LeftLimit - RightLimit) * x + RightLimit);
		}

		// Two-finger swipes (either axis) and the mouse wheel browse the part list;
		// it snaps back to a column once the scrolling stops.
		private void HandleScrollInput()
		{
			if (Singleton<InputManager>.Instance.UsesTouchInput || scrollPivot == null)
			{
				return;
			}
			Vector2 scrollDelta = TrackpadInput.ScrollDelta;
			if (scrollDelta == Vector2.zero || !IsPointerWithinListHeight(InputManager.MousePosition))
			{
				return;
			}
			float scrollAmount = (Mathf.Abs(scrollDelta.x) <= Mathf.Abs(scrollDelta.y)) ? scrollDelta.y : scrollDelta.x;
			float scrollWorld;
			if (TrackpadInput.IsPreciseScroll)
			{
				scrollWorld = TrackpadInput.LinesToPixels(scrollAmount) * 2f * WPFMonoBehaviour.hudCamera.orthographicSize / (float)Screen.height;
			}
			else
			{
				float columnWidth = (columnPositions.Count <= 1) ? 2f : (totalWidth / (float)columnPositions.Count);
				scrollWorld = scrollAmount * Mathf.Max(1f, columnWidth);
			}
			scrollDeltaX = 0f;
			snapVelocityX = 0f;
			Move(scrollWorld, true);
			scrollActiveUntil = Time.unscaledTime + 0.15f;
			TrackpadInput.ClaimScroll();
		}

		private bool IsPointerWithinListHeight(Vector3 pointerPos)
		{
			Vector3 localPointer = transform.InverseTransformPoint(WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(pointerPos));
			return localPointer.y < 6.5f && localPointer.y > -6f;
		}

		private void Move(float delta, bool checkTarget = true)
		{
			if (checkTarget && scrollPivot.localPosition.x < LeftLimit - limitMargin && delta < 0f)
			{
				scrollDeltaX = 0f;
				targetPosition = GetTargetPosition();
			}
			else if (checkTarget && scrollPivot.localPosition.x > RightLimit + limitMargin && delta > 0f)
			{
				scrollDeltaX = 0f;
				targetPosition = GetTargetPosition();
			}
			else
			{
				scrollPivot.localPosition = new Vector3(scrollPivot.localPosition.x + delta, scrollPivot.localPosition.y, scrollPivot.localPosition.z);
				if (OnPartListingMoved != null)
				{
					OnPartListingMoved(CalculateRelativePosition(scrollPivot.localPosition.x));
				}
			}
			if (checkTarget)
			{
				targetPosition = GetTargetPosition();
			}
		}

		private void MoveToPart(Transform targetTf)
		{
			if (targetTf == null)
			{
				return;
			}
			targetPosition = GetTargetPosition(-targetTf.localPosition.x);
			float distance = scrollPivot.localPosition.x - targetPosition;
			scrollDeltaX = 0f;
			Move(-distance, false);
		}

		private float GetTargetPosition(float forPosition)
		{
			float closestDistance = float.MaxValue;
			int columnIndex = 0;
			while (columnIndex < columnPositions.Count)
			{
				if (closestDistance > Mathf.Abs(forPosition + columnPositions[columnIndex] - RightLimit))
				{
					closestDistance = Mathf.Abs(forPosition + columnPositions[columnIndex] - RightLimit);
					columnIndex++;
				}
				else
				{
					if (columnIndex == 1)
					{
						return Mathf.Clamp(-columnPositions[columnIndex - 1] + RightLimit, LeftLimit, RightLimit);
					}
					return Mathf.Clamp(-columnPositions[columnIndex - 1] + RightLimit - sideMargin + iconScale, LeftLimit, RightLimit);
				}
			}
			return Mathf.Clamp(-closestDistance, LeftLimit, RightLimit);
		}

		private float GetTargetPosition()
		{
			return GetTargetPosition(scrollPivot.localPosition.x);
		}

		private float CalculateRelativePosition(float position)
		{
			float distanceToRight = Mathf.Abs(position - RightLimit);
			float range = Mathf.Abs(LeftLimit - RightLimit);
			if (range == 0f)
			{
				return 0.5f;
			}
			if (position > RightLimit)
			{
				return Mathf.Clamp01(-(distanceToRight / range));
			}
			return Mathf.Clamp01(distanceToRight / range);
		}
	}
}
