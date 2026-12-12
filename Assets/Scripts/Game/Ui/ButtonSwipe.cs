using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(Button))]
	public class ButtonSwipe : MonoBehaviour
	{
		private const float DefaultThresholdDistance = 0.3f;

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
				Vector3 dragVector = input.position - m_dragStart;
				dragVector /= (float)Screen.height;
				float swipeDistance;
				if (m_directional)
				{
					swipeDistance = Vector3.Dot(m_direction.normalized, dragVector);
				}
				else
				{
					swipeDistance = dragVector.magnitude;
				}
				if (swipeDistance > m_thresholdDistance)
				{
					m_button.Activate();
				}
			}
		}

		[SerializeField]
		private bool m_directional = true;

		[SerializeField]
		private Vector3 m_direction;

		[SerializeField]
		private float m_thresholdDistance = DefaultThresholdDistance;

		[SerializeField]
		private bool m_disableButtonRelease;

		private Button m_button;

		private Vector3 m_dragStart;
	}
}
