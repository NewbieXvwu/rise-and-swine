using System;
using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Construction
{
	/// <summary>The thumb of the part list's scroll bar: dragging it scrolls the list.</summary>
	public class PartListingScrollbutton : Widget
	{
		private void Update()
		{
			if (!interacting)
			{
				transform.position = thumbGraphicsTransform.position + Vector3.back;
			}
		}

		protected override void OnInput(InputEvent input)
		{
			if (input.type == InputEvent.EventType.Drag && !interacting)
			{
				interacting = true;
				if (OnDragBegin != null)
				{
					OnDragBegin();
				}
			}
			if (input.type == InputEvent.EventType.Drag)
			{
				Vector3 vector = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(input.position);
				vector = transform.parent.InverseTransformPoint(vector);
				vector.z = -1f;
				transform.localPosition = vector;
				if (OnDrag != null)
				{
					OnDrag(vector.x);
				}
			}
			if (input.type == InputEvent.EventType.Release && interacting)
			{
				interacting = false;
				if (OnDragEnd != null)
				{
					OnDragEnd();
				}
			}
			lastEvent = input.type;
			receivingInput = true;
		}

		private void LateUpdate()
		{
			if (!receivingInput && lastEvent != InputEvent.EventType.Release)
			{
				OnInput(new InputEvent(InputEvent.EventType.Release, InputManager.MousePosition));
			}
			else
			{
				receivingInput = false;
			}
		}

		[FormerlySerializedAs("graphicsTf")]
		[SerializeField]
		private Transform thumbGraphicsTransform;

		public Action<float> OnDrag;

		public Action OnDragBegin;

		public Action OnDragEnd;

		private bool interacting;

		private bool receivingInput;

		private InputEvent.EventType lastEvent;
	}
}
