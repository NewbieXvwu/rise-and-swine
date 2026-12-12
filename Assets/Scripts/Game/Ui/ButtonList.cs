using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RiseAndSwine.Ui
{
	public class ButtonList : MonoBehaviour
	{
		// Half the camera's 20 world units of height; with the aspect ratio it
		// gives half the visible width.
		private const float HalfReferenceScreenHeight = 10f;

		// When the buttons do not fit, the spacing between them shrinks to
		// this fraction before the whole list is scaled down.
		private const float CompressedSpacingFactor = 0.25f;

		// The screen size the editor gizmo lays the buttons out for.
		private const float GizmoScreenWidth = 1024f;

		private const float GizmoScreenHeight = 768f;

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
			float halfVisibleWidth = HalfReferenceScreenHeight * screenWidth / screenHeight - 0.5f * stepWidth;
			if (firstButtonOffset < -halfVisibleWidth)
			{
				stepWidth = m_spriteSize.x + CompressedSpacingFactor * m_spacing;
				firstButtonOffset = (transform.position - 0.5f * ((float)(enabledCount - 1) * stepWidth) * Vector3.right).x - transform.position.x;
				halfVisibleWidth = HalfReferenceScreenHeight * screenWidth / screenHeight - 0.5f * stepWidth;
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
				PlaceButtons(GizmoScreenWidth, GizmoScreenHeight);
				m_refreshPlacementInEditor = false;
			}
		}

		[SerializeField]
		private float m_spacing = 1f;

		[SerializeField]
		private List<GameObject> m_buttons;

		[SerializeField]
		private bool m_refreshPlacementInEditor;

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
