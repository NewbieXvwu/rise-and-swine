using System;
using RiseAndSwine.Construction;

namespace RiseAndSwine.Parts
{
	/// <summary>The alien egg: when the contraption has no regular glue it gets alien glue and becomes unbreakable.</summary>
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
