using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class ButtonGrid : MonoBehaviour
	{
		public void AddButton(Button button)
		{
			buttons.Add(button.gameObject);
		}

		public void Clear()
		{
			foreach (GameObject obj in buttons)
			{
				Destroy(obj);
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
			int num = 0;
			Vector3 position = transform.position;
			position.x -= 0.5f * ((float)(horizontalCount - 1) * offset.x);
			position.y -= 0.5f * buttonPrefab.GetComponent<Sprite>().Size.y;
			Vector3 vector = position;
			int num2 = count;
			if (action == ButtonGrid.Action.Place)
			{
				num2 = buttons.Count;
			}
			for (int i = 0; i < num2; i++)
			{
				if (action == ButtonGrid.Action.Place)
				{
					buttons[i].transform.position = vector;
				}
				else
				{
					Gizmos.DrawWireCube(vector, buttonPrefab.GetComponent<Sprite>().Size);
				}
				vector.x += offset.x;
				num++;
				if (num >= horizontalCount)
				{
					num = 0;
					vector.x = position.x;
					vector.y -= offset.y;
				}
			}
		}

		public GameObject buttonPrefab;

		public int horizontalCount = 5;

		public Vector2 offset = new Vector2(10f, 10f);

		public int count = 20;

		private List<GameObject> buttons = new List<GameObject>();

		private enum Action
		{
			Place,
			DrawGizmos
		}
	}
}
