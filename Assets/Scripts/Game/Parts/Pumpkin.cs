using System;

namespace RiseAndSwine.Parts
{
	/// <summary>The pumpkin part. It can be put inside a frame.</summary>
	public class Pumpkin : BasePart
	{
		public override bool CanBeEnclosed()
		{
			return true;
		}
	}
}
