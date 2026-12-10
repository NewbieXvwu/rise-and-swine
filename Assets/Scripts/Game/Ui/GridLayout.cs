using System;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	[ExecuteInEditMode]
	public class GridLayout : MonoBehaviour
	{
		private const int DefaultItems = 5;

		public float HorizontalGap
		{
			get
			{
				return horizontalGap;
			}
		}

		public float VerticalGap
		{
			get
			{
				return verticalGap;
			}
		}

		private void Awake()
		{
			UpdateLayout();
		}

		public void UpdateLayout()
		{
			if (items <= 0)
			{
				items = 1;
			}
			int activeCount = 0;
			for (int childIndex = 0; childIndex < transform.childCount; childIndex++)
			{
				if (transform.GetChild(childIndex).gameObject.activeInHierarchy)
				{
					activeCount++;
				}
			}
			float alignOffset = 0f;
			GridAlign gridAlign = this.gridAlign;
			if (gridAlign != GridLayout.GridAlign.Center)
			{
				if (gridAlign == GridLayout.GridAlign.Right)
				{
					alignOffset = (float)Mathf.Clamp(activeCount - 1, 0, items - 1) * horizontalGap;
				}
			}
			else
			{
				alignOffset = (float)Mathf.Clamp(activeCount - 1, 0, items - 1) * horizontalGap * 0.5f;
			}
			int row = 0;
			int column = 0;
			int visibleIndex = 0;
			for (int childIndex = 0; childIndex < transform.childCount; childIndex++)
			{
				Transform child = transform.GetChild(childIndex);
				if (child.gameObject.activeInHierarchy)
				{
					if (visibleIndex > 0 && visibleIndex % items == 0)
					{
						row++;
						column = 0;
					}
					GridType gridType = this.gridType;
					if (gridType != GridLayout.GridType.Horizontal)
					{
						if (gridType == GridLayout.GridType.Vertical)
						{
							child.localPosition = -Vector3.up * (verticalGap * (float)column) + Vector3.right * (horizontalGap * (float)row);
						}
					}
					else
					{
						child.localPosition = Vector3.right * (horizontalGap * (float)column - alignOffset) - Vector3.up * (verticalGap * (float)row);
					}
					column++;
					visibleIndex++;
				}
			}
			if (onUpdateLayout != null)
			{
				onUpdateLayout();
			}
		}

		[SerializeField]
		private GridType gridType;

		[SerializeField]
		private GridAlign gridAlign;

		[SerializeField]
		private int items = DefaultItems;

		[SerializeField]
		private float horizontalGap = 2f;

		[SerializeField]
		private float verticalGap = 2f;

		public Action onUpdateLayout;

		private enum GridType
		{
			Horizontal,
			Vertical
		}

		private enum GridAlign
		{
			Left,
			Right,
			Center
		}
	}
}
