using System.Collections.Generic;
using RiseAndSwine.Core;

namespace RiseAndSwine.Parts
{
	/// <summary>The base of the parts that push the contraption, such as fans, bellows and jet engines.</summary>
	public abstract class BasePropulsion : BasePart
	{
		public override bool ValidatePart()
		{
			if (!WPFMonoBehaviour.levelManager.RequireConnectedContraption)
			{
				return true;
			}
			List<BasePart> neighbours = contraption.FindNeighbours(m_coordX, m_coordY);
			int connectedCount = 0;
			foreach (BasePart neighbour in neighbours)
			{
				if (neighbour.IsPartOfChassis())
				{
					connectedCount++;
				}
			}
			return connectedCount >= 1;
		}
	}
}
