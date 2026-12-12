using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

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
			if (m_buttonPrefab)
			{
				PlaceButtons(Action.DrawGizmos);
			}
		}

		private void PlaceButtons(Action action)
		{
			int column = 0;
			Vector3 position = transform.position;
			position.x -= 0.5f * ((float)(m_horizontalCount - 1) * m_offset.x);
			position.y -= 0.5f * m_buttonPrefab.GetComponent<Sprite>().Size.y;
			Vector3 cellPosition = position;
			int buttonCount = count;
			if (action == Action.Place)
			{
				buttonCount = buttons.Count;
			}
			for (int buttonIndex = 0; buttonIndex < buttonCount; buttonIndex++)
			{
				if (action == Action.Place)
				{
					buttons[buttonIndex].transform.position = cellPosition;
				}
				else
				{
					Gizmos.DrawWireCube(cellPosition, m_buttonPrefab.GetComponent<Sprite>().Size);
				}
				cellPosition.x += m_offset.x;
				column++;
				if (column >= m_horizontalCount)
				{
					column = 0;
					cellPosition.x = position.x;
					cellPosition.y -= m_offset.y;
				}
			}
		}

		[FormerlySerializedAs("buttonPrefab")]
		[SerializeField]
		private GameObject m_buttonPrefab;

		[FormerlySerializedAs("horizontalCount")]
		[SerializeField]
		private int m_horizontalCount = DefaultHorizontalCount;
		public int HorizontalCount => m_horizontalCount;

		[FormerlySerializedAs("offset")]
		[SerializeField]
		private Vector2 m_offset = new Vector2(DefaultCellSpacing, DefaultCellSpacing);

		public int count = DefaultCount;

		private List<GameObject> buttons = new List<GameObject>();

		private enum Action
		{
			Place,
			DrawGizmos
		}
	}
}
