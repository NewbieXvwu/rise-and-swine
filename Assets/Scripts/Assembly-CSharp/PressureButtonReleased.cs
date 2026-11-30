public struct PressureButtonReleased : EventManager.Event
{
	public PressureButtonReleased(int _id)
	{
		id = _id;
	}

	public int id;
}
