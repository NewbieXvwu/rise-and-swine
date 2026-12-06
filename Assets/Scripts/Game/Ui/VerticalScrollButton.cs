using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class VerticalScrollButton : Widget
	{
		public void SetScroller(VerticalScroller scroller)
		{
			vScroller = scroller;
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
						if (Mathf.Abs(dragStartedAt - input.position.y) > dragStartLimit)
						{
							dragStartedAt = -1f;
							vScroller.OnDrag(input.position);
						}
					}
				}
				else
				{
					vScroller.OnRelease();
					if (Mathf.Abs(dragStartedAt - input.position.y) <= dragStartLimit)
					{
						MessageDispatch.Send<IVerticalScrollButtonReceiver>(gameObject, r => r.VerticalScrollButtonActivate());
					}
				}
			}
			else
			{
				vScroller.OnPress(input.position);
				dragStartedAt = input.position.y;
			}
		}

		[SerializeField]
		private float dragStartLimit = 0.2f;

		private float dragStartedAt = -1f;

		private VerticalScroller vScroller;
	}
}
