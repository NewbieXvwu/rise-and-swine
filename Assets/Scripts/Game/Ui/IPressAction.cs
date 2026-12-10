namespace RiseAndSwine.Ui
{
	/// <summary>
	/// What a button does when it is pressed. Buttons call it where they used
	/// MethodCaller's GetComponent(string) and GetMethod(name) lookup, so a
	/// renamed method is a compile error instead of a button that fails when
	/// pressed (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md).
	/// </summary>
	public interface IPressAction
	{
		void Invoke();
	}
}
