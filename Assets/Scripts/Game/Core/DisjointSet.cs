namespace RiseAndSwine.Core
{
	/// <summary>A union-find structure over the integers 0 to count - 1, with path compression. Contraption uses it to find which parts are connected.</summary>
	public class DisjointSet
	{
		public DisjointSet(int count)
		{
			parents = new int[count];
			for (int i = 0; i < count; i++)
			{
				parents[i] = i;
			}
		}

		public int FindSet(int x)
		{
			int parent = parents[x];
			if (x == parent)
			{
				return parent;
			}
			return parents[x] = FindSet(parent);
		}

		public void Union(int x, int y)
		{
			parents[FindSet(x)] = FindSet(y);
		}

		private int[] parents;
	}
}