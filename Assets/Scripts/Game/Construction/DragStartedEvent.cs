using RiseAndSwine.Core;
using RiseAndSwine.Parts;

namespace RiseAndSwine.Construction
{
	public struct DragStartedEvent : EventManager.Event
	{
		public DragStartedEvent(BasePart.PartType partType)
		{
			this.partType = partType;
		}

		public BasePart.PartType partType;
	}
}
