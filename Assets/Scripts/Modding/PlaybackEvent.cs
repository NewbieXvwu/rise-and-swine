using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// Read-only copy of one <see cref="AnimationEvent" /> as it was fired.
	/// A state that loops reports the same clip-local time on every pass.
	/// </summary>
	public sealed class PlaybackEvent
	{
		internal PlaybackEvent(AnimationEvent source)
		{
			FunctionName = source.functionName;
			Time = source.time;
			StringParameter = source.stringParameter;
			FloatParameter = source.floatParameter;
			IntParameter = source.intParameter;
			ObjectParameter = source.objectReferenceParameter;
		}

		public string FunctionName { get; }

		public float Time { get; }

		public string StringParameter { get; }

		public float FloatParameter { get; }

		public int IntParameter { get; }

		public Object ObjectParameter { get; }
	}
}
