using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	public struct PartRemovedEvent : EventManager.Event
	{
		public PartRemovedEvent(BasePart.PartType partType, Vector3 position)
		{
			this.partType = partType;
			this.position = position;
		}

		public BasePart.PartType partType;

		public Vector3 position;
	}
}
