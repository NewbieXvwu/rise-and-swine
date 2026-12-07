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
			int num = 0;
			foreach (GameObject gameObject in m_buttons)
			{
				if (gameObject.GetComponent<Renderer>().enabled)
				{
					num++;
				}
			}
			float num2 = m_spriteSize.x + m_spacing;
			Vector3 vector = transform.position - 0.5f * ((float)(num - 1) * num2) * Vector3.right;
			float num3 = 1f;
			float num4 = vector.x - transform.position.x;
			float num5 = 10f * screenWidth / screenHeight - 0.5f * num2;
			if (num4 < -num5)
			{
				num2 = m_spriteSize.x + 0.25f * m_spacing;
				num4 = (transform.position - 0.5f * ((float)(num - 1) * num2) * Vector3.right).x - transform.position.x;
				num5 = 10f * screenWidth / screenHeight - 0.5f * num2;
			}
			if (num4 < -num5)
			{
				num3 = -num5 / num4;
				transform.localScale = new Vector3(num3, 1f, 1f);
			}
			else
			{
				transform.localScale = Vector3.one;
			}
			vector = transform.position - num3 * (0.5f * ((float)(num - 1) * num2) * Vector3.right);
			num2 *= num3;
			foreach (GameObject gameObject2 in m_buttons)
			{
				if (gameObject2.GetComponent<Renderer>().enabled)
				{
					gameObject2.transform.position = vector;
					vector += num2 * Vector3.right;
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
