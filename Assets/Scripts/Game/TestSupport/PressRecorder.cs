#if UNITY_EDITOR
using System.Reflection;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Counts the presses a RecordingPressAction passes on, and whether the
	/// observed pull button still counted as dragging at the time
	/// (PullButtonActionCheck).
	/// </summary>
	public sealed class PressRecorder : MonoBehaviour
	{
		public PullButton Observed { get; set; }

		public int Calls { get; private set; }

		public bool DraggingWhenCalled { get; private set; }

		public void Record()
		{
			Calls++;
			FieldInfo isDragging = typeof(PullButton).GetField("isDragging", BindingFlags.Instance | BindingFlags.NonPublic);
			DraggingWhenCalled = Observed != null && (bool)isDragging.GetValue(Observed);
		}
	}
}
#endif
