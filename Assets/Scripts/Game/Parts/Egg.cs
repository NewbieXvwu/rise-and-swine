using System;

namespace RiseAndSwine.Parts
{
	/// <summary>The egg part. It can be put inside a frame.</summary>
	public class Egg : BasePart
	{
		public override bool CanBeEnclosed()
		{
			return true;
		}
	}
}
