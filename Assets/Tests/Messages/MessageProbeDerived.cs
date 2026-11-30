#if UNITY_EDITOR
// Declares a private method with the same name as one in MessageProbe.
public class MessageProbeDerived : MessageProbe
{
	private void Shadowed()
	{
		Log.Add("derived.Shadowed");
	}
}
#endif
