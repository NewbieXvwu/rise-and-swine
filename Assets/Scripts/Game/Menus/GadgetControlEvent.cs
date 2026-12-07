using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;

namespace RiseAndSwine.Menus
{
	public struct GadgetControlEvent : EventManager.Event
	{
		public GadgetControlEvent(ResourceId partId, BasePart.Direction direction)
		{
			this.partId = partId;
			this.direction = direction;
		}

		public ResourceId partId;

		public BasePart.Direction direction;
	}
}
