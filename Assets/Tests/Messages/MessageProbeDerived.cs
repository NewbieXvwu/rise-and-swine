namespace RiseAndSwine.MessageTests
{
#if UNITY_EDITOR
	/// <summary>Declares a private method with the same name as one in MessageProbe.</summary>
	public class MessageProbeDerived : MessageProbe
	{
		private void Shadowed()
		{
			Log.Add("derived.Shadowed");
		}
	}
#endif
}
