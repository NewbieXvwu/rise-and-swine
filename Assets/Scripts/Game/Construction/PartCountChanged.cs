using RiseAndSwine.Core;
using RiseAndSwine.Parts;

namespace RiseAndSwine.Construction
{
	public struct PartCountChanged : EventManager.Event
	{
		public PartCountChanged(BasePart.PartType partType, int count)
		{
			this.partType = partType;
			this.count = count;
		}

		public BasePart.PartType partType;

		public int count;
	}
}
