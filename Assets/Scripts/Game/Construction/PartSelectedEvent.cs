using RiseAndSwine.Core;
using RiseAndSwine.Modding;

namespace RiseAndSwine.Construction
{
	public class PartSelectedEvent : EventManager.Event
	{
		public PartSelectedEvent(ResourceId partId)
		{
			this.partId = partId;
		}

		public ResourceId partId;
	}
}
