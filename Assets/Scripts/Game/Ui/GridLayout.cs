using System;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	[ExecuteInEditMode]
	public class GridLayout : MonoBehaviour
	{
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
			int num = 0;
			for (int i = 0; i < transform.childCount; i++)
			{
				if (transform.GetChild(i).gameObject.activeInHierarchy)
				{
					num++;
				}
			}
			float num2 = 0f;
			GridAlign gridAlign = this.gridAlign;
			if (gridAlign != GridLayout.GridAlign.Center)
			{
				if (gridAlign == GridLayout.GridAlign.Right)
				{
					num2 = (float)Mathf.Clamp(num - 1, 0, items - 1) * horizontalGap;
				}
			}
			else
			{
				num2 = (float)Mathf.Clamp(num - 1, 0, items - 1) * horizontalGap * 0.5f;
			}
			int num3 = 0;
			int num4 = 0;
			int num5 = 0;
			for (int j = 0; j < transform.childCount; j++)
			{
				Transform child = transform.GetChild(j);
				if (child.gameObject.activeInHierarchy)
				{
					if (num5 > 0 && num5 % items == 0)
					{
						num3++;
						num4 = 0;
					}
					GridType gridType = this.gridType;
					if (gridType != GridLayout.GridType.Horizontal)
					{
						if (gridType == GridLayout.GridType.Vertical)
						{
							child.localPosition = -Vector3.up * (verticalGap * (float)num4) + Vector3.right * (horizontalGap * (float)num3);
						}
					}
					else
					{
						child.localPosition = Vector3.right * (horizontalGap * (float)num4 - num2) - Vector3.up * (verticalGap * (float)num3);
					}
					num4++;
					num5++;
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
		private int items = 5;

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
