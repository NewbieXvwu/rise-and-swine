using RiseAndSwine.Messages;

#if UNITY_EDITOR
// A receiver without a parameter, like TextMeshSpriteIcons.TextUpdated().
public class MessageProbeNoArgument : MessageProbeBase, ITextUpdatedReceiver
{
	public void TextUpdated()
	{
		Record(label);
	}
}
#endif
