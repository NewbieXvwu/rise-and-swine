using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	public struct PartPlacedEvent : EventManager.Event
	{
		public PartPlacedEvent(ResourceId partId, BasePart.PartTier partTier, Vector3 position)
		{
			this.partId = partId;
			this.partTier = partTier;
			this.position = position;
		}

		public ResourceId partId;

		public BasePart.PartTier partTier;

		public Vector3 position;
	}
}
