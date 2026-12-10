using RiseAndSwine.Core;
using RiseAndSwine.Modding;

namespace RiseAndSwine.Construction
{
	/// <summary>Sent when the player selects a part in the part list.</summary>
	public class PartSelectedEvent : EventManager.Event
	{
		public PartSelectedEvent(ResourceId partId)
		{
			this.partId = partId;
		}

		public ResourceId partId;
	}
}
