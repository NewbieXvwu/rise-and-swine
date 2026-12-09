using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class ButtonGrid : MonoBehaviour
	{
		// Serialized defaults: columns, spacing between cells and button count.
		private const int DefaultHorizontalCount = 5;

		private const float DefaultCellSpacing = 10f;

		private const int DefaultCount = 20;

		public void AddButton(Button button)
		{
			buttons.Add(button.gameObject);
		}

		public void Clear()
		{
			foreach (GameObject button in buttons)
			{
				Destroy(button);
			}
			buttons.Clear();
		}

		private void OnDrawGizmos()
		{
			if (buttonPrefab)
			{
				PlaceButtons(ButtonGrid.Action.DrawGizmos);
			}
		}

		private void PlaceButtons(Action action)
		{
			int column = 0;
			Vector3 position = transform.position;
			position.x -= 0.5f * ((float)(horizontalCount - 1) * offset.x);
			position.y -= 0.5f * buttonPrefab.GetComponent<Sprite>().Size.y;
			Vector3 cellPosition = position;
			int buttonCount = count;
			if (action == ButtonGrid.Action.Place)
			{
				buttonCount = buttons.Count;
			}
			for (int buttonIndex = 0; buttonIndex < buttonCount; buttonIndex++)
			{
				if (action == ButtonGrid.Action.Place)
				{
					buttons[buttonIndex].transform.position = cellPosition;
				}
				else
				{
					Gizmos.DrawWireCube(cellPosition, buttonPrefab.GetComponent<Sprite>().Size);
				}
				cellPosition.x += offset.x;
				column++;
				if (column >= horizontalCount)
				{
					column = 0;
					cellPosition.x = position.x;
					cellPosition.y -= offset.y;
				}
			}
		}

		public GameObject buttonPrefab;

		public int horizontalCount = DefaultHorizontalCount;

		public Vector2 offset = new Vector2(DefaultCellSpacing, DefaultCellSpacing);

		public int count = DefaultCount;

		private List<GameObject> buttons = new List<GameObject>();

		private enum Action
		{
			Place,
			DrawGizmos
		}
	}
}
