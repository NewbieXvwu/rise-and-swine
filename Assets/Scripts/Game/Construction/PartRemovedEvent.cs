using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	/// <summary>Sent when the player removes a part from the grid.</summary>
	public struct PartRemovedEvent : EventManager.Event
	{
		public PartRemovedEvent(ResourceId partId, Vector3 position)
		{
			this.partId = partId;
			this.position = position;
		}

		public ResourceId partId;

		public Vector3 position;
	}
}
