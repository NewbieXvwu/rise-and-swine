using System;

public class AlienEgg : Egg
{
	public override void Initialize()
	{
		if (!contraption.HasRegularGlue)
		{
			contraption.ApplySuperGlue(Glue.Type.Alien);
			contraption.MakeUnbreakable();
		}
	}
}
