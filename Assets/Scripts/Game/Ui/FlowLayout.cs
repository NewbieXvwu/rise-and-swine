using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class FlowLayout : MonoBehaviour
	{
		private void Start()
		{
			Layout();
		}

		public void removeButton(GameObject button)
		{
			m_order.Remove(button);
			Destroy(button);
		}

		public void Layout()
		{
			Vector3 step = GetDirectionVector(m_direction) * m_gap;
			Vector3 position = Vector3.zero;
			if (m_direction == Direction.CenterHorizontal)
			{
				int visibleCount = 0;
				foreach (GameObject button in m_order)
				{
					if (button.activeSelf)
					{
						visibleCount++;
					}
				}
				position.x = (float)(-(float)(visibleCount - 1)) * m_gap / 2f;
			}
			else if (m_direction == Direction.CenterVertical)
			{
				int visibleCount = 0;
				foreach (GameObject button in m_order)
				{
					if (button.activeSelf)
					{
						visibleCount++;
					}
				}
				position.y = (float)(visibleCount - 1) * m_gap / 2f;
			}
			foreach (GameObject button in m_order)
			{
				if (button.activeSelf)
				{
					button.transform.localPosition = position;
					position += step;
				}
			}
		}

		private static Vector3 GetDirectionVector(Direction direction)
		{
			switch (direction)
			{
				case Direction.LeftToRight:
				case Direction.CenterHorizontal:
					return Vector3.right;
				case Direction.RightToLeft:
					return Vector3.left;
				case Direction.TopToBottom:
				case Direction.CenterVertical:
					return Vector3.down;
			}
			return Vector3.up;
		}

		[SerializeField]
		private Direction m_direction;

		[SerializeField]
		private float m_gap;

		[SerializeField]
		private List<GameObject> m_order;

		public enum Direction
		{
			LeftToRight,
			RightToLeft,
			TopToBottom,
			BottomToTop,
			CenterHorizontal,
			CenterVertical
		}
	}
}
