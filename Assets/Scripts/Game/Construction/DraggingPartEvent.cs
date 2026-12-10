using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	/// <summary>Sent while the player drags a part, with where it is.</summary>
	public struct DraggingPartEvent : EventManager.Event
	{
		public DraggingPartEvent(ResourceId partId, Vector3 position)
		{
			this.partId = partId;
			this.position = position;
		}

		public ResourceId partId;

		public Vector3 position;
	}
}
