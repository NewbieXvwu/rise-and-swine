using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	/// <summary>Sent when the player places a part on the grid.</summary>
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
