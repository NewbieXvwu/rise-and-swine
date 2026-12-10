#if UNITY_EDITOR
using System.Reflection;
using RiseAndSwine.Ui;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// PullButton.Activate's call of its press action, which replaced its
	/// SendMessage of methodToCall
	/// (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md,
	/// batch 9): a pull calls the action once, after it has stopped
	/// dragging, and a pull button without an action calls nothing. It drives
	/// the private Activate on an inactive GameObject in Edit mode, so no
	/// Awake, OnEnable or Update runs, and without an end sound: playing one
	/// needs the game's data, which Edit mode does not load, so the sound's
	/// place after the action is only kept by the code. Null when it holds.
	/// </summary>
	public static class PullButtonActionCheck
	{
		private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		public static string Run()
		{
			MethodInfo activate = typeof(PullButton).GetMethod("Activate", Private);
			FieldInfo isDragging = typeof(PullButton).GetField("isDragging", Private);
			if (activate == null || isDragging == null)
			{
				return "PullButton has no private Activate or isDragging";
			}
			GameObject holder = new GameObject("PullButtonActionCheck");
			holder.SetActive(false);
			try
			{
				PullButton pull = holder.AddComponent<PullButton>();
				PressRecorder recorder = holder.AddComponent<PressRecorder>();
				recorder.Observed = pull;
				RecordingPressAction action = holder.AddComponent<RecordingPressAction>().Set(recorder);

				isDragging.SetValue(pull, true);
				activate.Invoke(pull, null);
				if (recorder.Calls != 0)
				{
					return "a pull button without an action called one";
				}
				if ((bool)isDragging.GetValue(pull))
				{
					return "a pull without an action left the button dragging";
				}

				SerializedObject serialized = new SerializedObject(pull);
				serialized.FindProperty("m_action").objectReferenceValue = action;
				serialized.ApplyModifiedPropertiesWithoutUndo();
				if (pull.Action != action)
				{
					return "PullButton.Action is not the action m_action holds";
				}
				isDragging.SetValue(pull, true);
				activate.Invoke(pull, null);
				if (recorder.Calls != 1)
				{
					return "a pull called its action " + recorder.Calls + " times, not once";
				}
				if (recorder.DraggingWhenCalled)
				{
					return "a pull called its action while the button still counted as dragging";
				}
				return null;
			}
			finally
			{
				Object.DestroyImmediate(holder);
			}
		}
	}
}
#endif
