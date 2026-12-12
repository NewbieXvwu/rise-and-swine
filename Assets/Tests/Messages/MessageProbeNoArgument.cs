using RiseAndSwine.Messages;

namespace RiseAndSwine.MessageTests
{
#if UNITY_EDITOR
	/// <summary>A receiver without a parameter, like TextMeshSpriteIcons.TextUpdated().</summary>
	public class MessageProbeNoArgument : MessageProbeBase, ITextUpdatedReceiver
	{
		public void TextUpdated()
		{
			Record(label);
		}
	}
#endif
}
