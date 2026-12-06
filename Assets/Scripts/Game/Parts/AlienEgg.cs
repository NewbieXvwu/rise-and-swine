using System;
using RiseAndSwine.Construction;

namespace RiseAndSwine.Parts
{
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
}
