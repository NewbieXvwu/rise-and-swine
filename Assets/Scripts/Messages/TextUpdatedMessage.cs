using UnityEngine;

namespace RiseAndSwine.Messages
{
	/// <summary>Sends the TextUpdated message the way each of its original senders did.</summary>
	// "TextUpdated" was sent two ways, and SendMessage treats them differently:
	//  * with the text object as its value (TextMeshLocale, upwards): methods with
	//    and without a parameter are called, in component order;
	//  * without a value (TextDialog, SandboxSkullLevelButton): only methods without
	//    a parameter are called. Unity logs "Calling function TextUpdated with no
	//    parameters but the function requires 1." for the others and skips them;
	//    no shipped prefab puts such a receiver on those texts.
	// A component should implement only one of the two interfaces.
	public static class TextUpdatedMessage
	{
		public static void SendUpwards(GameObject textObject)
		{
			MessageDispatch.SendUpwards<MonoBehaviour>(textObject, behaviour =>
			{
				if (behaviour is ITextObjectUpdatedReceiver withObject)
				{
					withObject.TextUpdated(textObject);
				}
				else if (behaviour is ITextUpdatedReceiver receiver)
				{
					receiver.TextUpdated();
				}
			});
		}

		public static void Send(Component text)
		{
			MessageDispatch.Send<ITextUpdatedReceiver>(text, receiver => receiver.TextUpdated());
		}
	}
}
