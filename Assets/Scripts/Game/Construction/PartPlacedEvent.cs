using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	public struct PartPlacedEvent : EventManager.Event
	{
		public PartPlacedEvent(BasePart.PartType partType, BasePart.PartTier partTier, Vector3 position)
		{
			this.partType = partType;
			this.partTier = partTier;
			this.position = position;
		}

		public BasePart.PartType partType;

		public BasePart.PartTier partTier;

		public Vector3 position;
	}
}
