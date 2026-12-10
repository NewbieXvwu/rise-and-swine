#if UNITY_EDITOR
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>A press action that tells a PressRecorder it was called (PullButtonActionCheck).</summary>
	public sealed class RecordingPressAction : PressAction
	{
		[SerializeField]
		private PressRecorder m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Record();
		}

		public RecordingPressAction Set(PressRecorder target)
		{
			RequireTarget(target);
			m_target = target;
			return this;
		}
	}
}
#endif
