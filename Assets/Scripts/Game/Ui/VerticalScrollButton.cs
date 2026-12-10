using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class VerticalScrollButton : Widget
	{
		private const float DefaultDragStartLimit = 0.2f;

		public void SetScroller(VerticalScroller scroller)
		{
			m_scroller = scroller;
		}

		protected override void OnInput(InputEvent input)
		{
			InputEvent.EventType type = input.type;
			if (type != InputEvent.EventType.Press)
			{
				if (type != InputEvent.EventType.Release)
				{
					if (type == InputEvent.EventType.Drag)
					{
						if (Mathf.Abs(m_dragStartedAt - input.position.y) > m_dragStartLimit)
						{
							m_dragStartedAt = -1f;
							m_scroller.OnDrag(input.position);
						}
					}
				}
				else
				{
					m_scroller.OnRelease();
					if (Mathf.Abs(m_dragStartedAt - input.position.y) <= m_dragStartLimit)
					{
						MessageDispatch.Send<IVerticalScrollButtonReceiver>(gameObject, r => r.VerticalScrollButtonActivate());
					}
				}
			}
			else
			{
				m_scroller.OnPress(input.position);
				m_dragStartedAt = input.position.y;
			}
		}

		[FormerlySerializedAs("dragStartLimit")]
		[SerializeField]
		private float m_dragStartLimit = DefaultDragStartLimit;

		private float m_dragStartedAt = -1f;

		private VerticalScroller m_scroller;
	}
}
