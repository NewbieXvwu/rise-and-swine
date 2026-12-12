#if UNITY_EDITOR
using RiseAndSwine.Messages;
using UnityEngine;

namespace RiseAndSwine.MessageTests
{
	/// <summary>A receiver with a parameter, like TextMeshHelper.TextUpdated(GameObject).</summary>
	public class MessageProbe : MessageProbeBase, ITextObjectUpdatedReceiver
	{
		public bool logArgument;

		public void TextUpdated(GameObject textObject)
		{
			Record(logArgument ? $"{label}({(textObject == null ? "null" : textObject.name)})" : label);
		}

		private void Shadowed()
		{
			Log.Add("base.Shadowed");
		}

		private void OnlyInBase()
		{
			Log.Add("base.OnlyInBase");
		}
	}
}
#endif
