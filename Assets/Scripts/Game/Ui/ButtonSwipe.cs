using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(Button))]
	public class ButtonSwipe : MonoBehaviour
	{
		private void OnEnable()
		{
			m_button = GetComponent<Button>();
			m_button.SetInputDelegate(new Button.InputDelegate(OnButtonInput));
			if (m_disableButtonRelease)
			{
				m_button.SetActivateOnRelease(false);
			}
		}

		private void OnButtonInput(InputEvent input)
		{
			if (input.type == InputEvent.EventType.Press)
			{
				m_dragStart = input.position;
			}
			if (input.type == InputEvent.EventType.Drag)
			{
				Vector3 vector = input.position - m_dragStart;
				vector /= (float)Screen.height;
				float num;
				if (m_directional)
				{
					num = Vector3.Dot(m_direction.normalized, vector);
				}
				else
				{
					num = vector.magnitude;
				}
				if (num > m_thresholdDistance)
				{
					m_button.Activate();
				}
			}
		}

		public bool m_directional = true;

		public Vector3 m_direction;

		public float m_thresholdDistance = 0.3f;

		public bool m_disableButtonRelease;

		private Button m_button;

		private Vector3 m_dragStart;
	}
}
