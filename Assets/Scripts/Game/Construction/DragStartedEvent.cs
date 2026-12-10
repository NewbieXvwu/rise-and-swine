using RiseAndSwine.Core;
using RiseAndSwine.Modding;

namespace RiseAndSwine.Construction
{
	/// <summary>Sent when the player starts dragging a part from the part list.</summary>
	public struct DragStartedEvent : EventManager.Event
	{
		public DragStartedEvent(ResourceId partId)
		{
			this.partId = partId;
		}

		public ResourceId partId;
	}
}
