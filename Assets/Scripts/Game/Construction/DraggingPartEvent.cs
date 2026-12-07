using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Construction
{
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
