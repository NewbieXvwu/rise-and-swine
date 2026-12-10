using RiseAndSwine.Core;
using RiseAndSwine.Modding;

namespace RiseAndSwine.Construction
{
	/// <summary>Sent when how many of a part the player can still place changes.</summary>
	public struct PartCountChanged : EventManager.Event
	{
		public PartCountChanged(ResourceId partId, int count)
		{
			this.partId = partId;
			this.count = count;
		}

		public ResourceId partId;

		public int count;
	}
}
