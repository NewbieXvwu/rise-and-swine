using RiseAndSwine.Core;
using RiseAndSwine.Modding;

namespace RiseAndSwine.Construction
{
	public struct DragStartedEvent : EventManager.Event
	{
		public DragStartedEvent(ResourceId partId)
		{
			this.partId = partId;
		}

		public ResourceId partId;
	}
}
