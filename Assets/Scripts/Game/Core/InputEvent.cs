using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>One pointer event that GuiManager passes to the widget under the pointer.</summary>
	public struct InputEvent
	{
		public InputEvent(EventType type, Vector3 position)
		{
			this.type = type;
			this.position = position;
		}

		public EventType type;

		public Vector3 position;

		/// <summary>What the pointer did.</summary>
		public enum EventType
		{
			Press,
			Release,
			MouseEnter,
			MouseLeave,
			MouseReturn,
			Drag
		}
	}
}
