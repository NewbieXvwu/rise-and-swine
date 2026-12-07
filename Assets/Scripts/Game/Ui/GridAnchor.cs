using System;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class GridAnchor : MonoBehaviour
	{
		private void Awake()
		{
			OnUpdateLayout();
			if (grid != null)
			{
				GridLayout gridLayout = grid;
				gridLayout.onUpdateLayout += new Action(OnUpdateLayout);
			}
		}

		private void OnDestroy()
		{
			if (grid != null)
			{
				GridLayout gridLayout = grid;
				gridLayout.onUpdateLayout -= new Action(OnUpdateLayout);
			}
		}

		private void OnUpdateLayout()
		{
			SnapSide snapSide = snapToSide;
			if (snapSide == GridAnchor.SnapSide.Bottom)
			{
				transform.position = grid.transform.position + Vector3.down * (grid.VerticalGap * (float)grid.transform.childCount);
			}
		}

		[SerializeField]
		private GridLayout grid;

		[SerializeField]
		private SnapSide snapToSide = GridAnchor.SnapSide.Bottom;

		public enum SnapSide
		{
			Top,
			Bottom,
			Left,
			Right
		}
	}
}
