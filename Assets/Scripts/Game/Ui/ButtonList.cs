using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RiseAndSwine.Ui
{
	public class ButtonList : MonoBehaviour
	{
		public IEnumerable<GameObject> Buttons
		{
			get
			{
				return m_buttons;
			}
		}

		private void Start()
		{
			if (m_buttons.Count > 0)
			{
				m_spriteSize = m_buttons[0].GetComponent<Sprite>().Size;
			}
		}

		public void Sort(IComparer<GameObject> comparer)
		{
			m_buttons.Sort(comparer);
			PlaceButtons((float)Screen.width, (float)Screen.height);
		}

		private void Update()
		{
			if (m_screenWidth != (float)Screen.width || m_screenHeight != (float)Screen.height)
			{
				PlaceButtons((float)Screen.width, (float)Screen.height);
				m_screenWidth = (float)Screen.width;
				m_screenHeight = (float)Screen.height;
			}
			if (Keyboard.current?.rKey.wasPressedThisFrame == true)
			{
				PlaceButtons((float)Screen.width, (float)Screen.height);
			}
		}

		private void PlaceButtons(float screenWidth, float screenHeight)
		{
			int enabledCount = 0;
			foreach (GameObject button in m_buttons)
			{
				if (button.GetComponent<Renderer>().enabled)
				{
					enabledCount++;
				}
			}
			float stepWidth = m_spriteSize.x + m_spacing;
			Vector3 buttonPosition = transform.position - 0.5f * ((float)(enabledCount - 1) * stepWidth) * Vector3.right;
			float horizontalScale = 1f;
			float firstButtonOffset = buttonPosition.x - transform.position.x;
			float halfVisibleWidth = 10f * screenWidth / screenHeight - 0.5f * stepWidth;
			if (firstButtonOffset < -halfVisibleWidth)
			{
				stepWidth = m_spriteSize.x + 0.25f * m_spacing;
				firstButtonOffset = (transform.position - 0.5f * ((float)(enabledCount - 1) * stepWidth) * Vector3.right).x - transform.position.x;
				halfVisibleWidth = 10f * screenWidth / screenHeight - 0.5f * stepWidth;
			}
			if (firstButtonOffset < -halfVisibleWidth)
			{
				horizontalScale = -halfVisibleWidth / firstButtonOffset;
				transform.localScale = new Vector3(horizontalScale, 1f, 1f);
			}
			else
			{
				transform.localScale = Vector3.one;
			}
			buttonPosition = transform.position - horizontalScale * (0.5f * ((float)(enabledCount - 1) * stepWidth) * Vector3.right);
			stepWidth *= horizontalScale;
			foreach (GameObject button in m_buttons)
			{
				if (button.GetComponent<Renderer>().enabled)
				{
					button.transform.position = buttonPosition;
					buttonPosition += stepWidth * Vector3.right;
				}
			}
		}

		private void OnDrawGizmos()
		{
			if (m_refreshPlacementInEditor)
			{
				Start();
				PlaceButtons(1024f, 768f);
				m_refreshPlacementInEditor = false;
			}
		}

		public float m_spacing = 1f;

		[SerializeField]
		private List<GameObject> m_buttons;

		public bool m_refreshPlacementInEditor;

		private Vector2 m_spriteSize;

		private float m_screenWidth;

		private float m_screenHeight;

		public class NameComparer : IComparer<GameObject>
		{
			public int Compare(GameObject obj1, GameObject obj2)
			{
				return string.Compare(obj1.name, obj2.name);
			}
		}
	}
}
